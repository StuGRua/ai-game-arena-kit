using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using _Code.Infrastructure;
using _Code.Infrastructure.Consumables;
using _Code.Infrastructure.StateObjects;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using _Code.Infrastructure._NINAH__Cat;

namespace Ninah.Native;

// Snapshots stay inside the adapter. Only the resulting visible observation is sent to the player.
internal sealed class InteractionEffect {
    readonly AInteractableObject item;
    readonly Scene scene;
    readonly bool closesScene;
    readonly HatchInteractable? hatch;
    readonly int? location;
    readonly int? energy;
    readonly int ground, holeState, mushroomCount, cigaretteCount;
    readonly bool boardsShown, catParticles, catActive;
    readonly HashSet<int> playingVideos;

    static int? Energy(ViewState? view) {
        var value = view?.Description.PlayerState?.resources.FirstOrDefault(r => r.key == "energy" && r.status == "visible")?.value;
        return int.TryParse(value?.ToString(), out int result) ? result : null;
    }
    public InteractionEffect(AInteractableObject item, Presentation presentation, ViewState? view) {
        this.item = item; scene = presentation.Scene;
        closesScene = item.TryCast<CloseSceneInteractable>() != null;
        energy = Energy(view);
        hatch = item.TryCast<HatchInteractable>();
        location = hatch?._locationsManager == null ? null : (int)hatch._locationsManager.CurrentLocation;
        if (item.TryCast<TheHoleInteractable>() is { } hole) {
            ground = hole._stateObjectController.GetState(EStateObjectType.Ground);
            holeState = hole._stateObjectController.GetState(EStateObjectType.HoleInteract);
        }
        if (item.TryCast<MushroomInteractable>() is { } mushroom)
            mushroomCount = mushroom._consumablesController.Count(EConsumable.Mushroom);
        if (item.TryCast<CigaretteInteractable>() is { } cigarette)
            cigaretteCount = cigarette._consumablesController.Count(EConsumable.Cigarette);
        if (item.TryCast<WindowBoardsInteractable>() is { } boards) boardsShown = boards._boards?.activeSelf == true;
        if (item.TryCast<CatInteractable>() is { } cat) {
            catParticles = cat._particleSystem?.isPlaying == true;
            catActive = cat._catController?.TryCast<CatController>()?.IsCatActive == true;
        }
        playingVideos = item.TryCast<EndingLaunchInteractable>() == null && item.TryCast<WindowBoardsInteractable>() == null ? new() :
            Resources.FindObjectsOfTypeAll<VideoPlayer>().Where(v => Visibility.Active(v) && v.isPlaying)
                .Select(v => v.GetInstanceID()).ToHashSet();
    }

    public bool LocationTransitionInProgress => hatch != null &&
        (hatch._isInteracting || hatch._locationsManager?.IsGoingThroughLocations == true);

    public bool Confirm(Presentation presentation, ViewState? current) {
        if (!presentation.Settled || current == null) return false;
        if (closesScene) return DirectInteractionPolicy.SceneExited(presentation.Settled,
            scene.IsValid() && scene.isLoaded, scene.handle, presentation.Scene.handle);
        if (item.TryCast<EndingLaunchInteractable>() != null)
            return presentation.Credits || current.Description.Flow?.stage == "terminal_menu" ||
                Resources.FindObjectsOfTypeAll<VideoPlayer>().Any(v => Visibility.Active(v) && v.isPlaying && !playingVideos.Contains(v.GetInstanceID()));
        if (hatch != null && hatch._locationsManager is { } locations)
            return DirectInteractionPolicy.LocationChanged(location, (int)locations.CurrentLocation, LocationTransitionInProgress);
        if (item.TryCast<TheHoleInteractable>() is { } hole)
            return DirectInteractionPolicy.ProgressChanged(ground, hole._stateObjectController.GetState(EStateObjectType.Ground),
                holeState, hole._stateObjectController.GetState(EStateObjectType.HoleInteract), energy, Energy(current), hole._isInteracting);
        if (item.TryCast<WindowBoardsInteractable>() is { } boards)
            // The final board starts the ending instead of restoring movement.
            return DirectInteractionPolicy.WindowBoarded(boards._hasAlreadyInteracted, boardsShown,
                boards._boards?.activeSelf == true,
                boards._playerService?.TryCast<_Code.Infrastructure.Player.PlayerService>()?.CanMove == true,
                current.Description.Phase == "transition",
                current.Description.Flow?.stage == "movie" && !current.Description.Flow.can_skip_intro &&
                Resources.FindObjectsOfTypeAll<VideoPlayer>().Any(v => Visibility.Active(v) && v.isPlaying &&
                    !playingVideos.Contains(v.GetInstanceID())));
        if (item.TryCast<ZoomInteractable>() is { } zoom) return zoom._isOpened && current.Description.Phase == "inspection";
        bool dialogue = current.Runner != null && current.Description.Phase is "dialogue" or "choice" or "inspection";
        if (item.TryCast<DialogInteractable>() != null) return dialogue;
        if (item.TryCast<MushroomInteractable>() is { } mushroom)
            return mushroom._consumablesController.Count(EConsumable.Mushroom) > mushroomCount || dialogue;
        if (item.TryCast<CatInteractable>() is { } cat)
            return (!catParticles && cat._particleSystem?.isPlaying == true) ||
                (cat._catController?.TryCast<CatController>()?.IsCatActive == true) != catActive || dialogue;
        var closeUp = current.CloseUp;
        if (item.TryCast<PhoneInteractable>() != null)
            return DirectInteractionPolicy.PhoneEntered(presentation.Settled,
                closeUp?.TryCast<_Code.Infrastructure.CloseUps.Views.Phone.PhoneCloseUpView>() is { } phone && CloseUpViews.Ready(phone), dialogue);
        if (item.TryCast<RadioInteractable>() != null)
            return DirectInteractionPolicy.RadioEntered(presentation.Settled,
                closeUp?.TryCast<_Code.Infrastructure.CloseUps.Views.Radio.RadioCloseUpView>() is { } radio && CloseUpViews.Ready(radio), dialogue);
        if (item.TryCast<CigaretteInteractable>() is { } cigarette)
            return closeUp != null && CloseUpViews.Ready(closeUp) ||
                cigarette._consumablesController.Count(EConsumable.Cigarette) < cigaretteCount && !cigarette._isInteracting;
        return false;
    }
}
