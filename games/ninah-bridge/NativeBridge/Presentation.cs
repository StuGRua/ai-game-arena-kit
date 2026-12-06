using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Cinemachine;
using _Code.Player;
using _Code.Menues.HUD;
using UnityEngine.Playables;
using UnityEngine.Video;
using _Code.Infrastructure;
using _Code.Infrastructure.Locations;
using _Code.Infrastructure.Pause;
using _Code.Menues.Titles;

namespace Ninah.Native;

internal sealed class Presentation {
    public Camera? Camera { get; private set; }
    public InputHandling? Input { get; private set; }
    public Scene Scene { get; private set; }
    public bool Settled { get; private set; }
    public bool Special { get; private set; }
    public ELocation? Location { get; private set; }
    int finiteScene;
    double finiteSince;
    public bool InHouse => !Special && Location == ELocation.HouseInterior;
    public bool Credits => Settled && Resources.FindObjectsOfTypeAll<TitlesControl>().Any(Contains);
    public string? LocationLabel => Special ? "当前特殊场景" : Location == ELocation.Basement ? "地下室" : null;
    public string Epoch => string.Join(",", Enumerable.Range(0, SceneManager.sceneCount)
        .Select(index => ((int)SceneManager.GetSceneAt(index).handle).ToString())) + ":" +
        (Settled ? ((int)Scene.handle).ToString() : "unsettled") + ":" + (Camera?.GetInstanceID() ?? 0) + ":" + (Input?.GetInstanceID() ?? 0);

    public void Refresh() {
        Input = null; Camera = null; Settled = false; Special = false; Location = null;
        var dreamTextures = Resources.FindObjectsOfTypeAll<HUDView>().Where(item => Visibility.Active(item) &&
            Visibility.Visible(item._dreamImage) && item._dreamImage.texture != null)
            .Select(item => item._dreamImage.texture).GroupBy(texture => texture.GetInstanceID()).Select(group => group.First()).ToList();
        var textureCameras = Resources.FindObjectsOfTypeAll<Camera>().Where(item => Visibility.Active(item) &&
            item.targetTexture != null && dreamTextures.Any(texture => texture == item.targetTexture)).ToList();
        if (dreamTextures.Count > 0) {
            if (textureCameras.Count != 1) return;
            Camera = textureCameras[0]; Scene = Camera.gameObject.scene; Special = true;
        }
        var brains = Resources.FindObjectsOfTypeAll<CinemachineBrain>()
            .Where(item => Visibility.Active(item) && Visibility.Active(item.OutputCamera) &&
                (Special ? item.OutputCamera == Camera : item.OutputCamera.targetTexture == null))
            .OrderByDescending(item => item.OutputCamera.depth).ToList();
        if (brains.Count > 0) {
            var brain = brains[0];
            if (brain.IsBlending) return;
            var live = brain.ActiveVirtualCamera?.TryCast<CinemachineVirtualCameraBase>();
            if (live == null || !live.gameObject.scene.IsValid()) return;
            Camera = brain.OutputCamera;
            Scene = live.gameObject.scene;
        } else if (!Special) {
            var cameras = Resources.FindObjectsOfTypeAll<Camera>().Where(item => Visibility.Active(item) &&
                item.targetTexture == null && item.cameraType == CameraType.Game && item.cullingMask != 0)
                .OrderByDescending(item => item.depth).ToList();
            if (cameras.Count == 0) return;
            Camera = cameras[0]; Scene = Camera.gameObject.scene;
            if (cameras.Count > 1 && cameras[1].depth == Camera.depth && cameras[1].gameObject.scene != Scene) return;
        }
        Settled = true;
        if ((int)Scene.handle != finiteScene) { finiteScene = (int)Scene.handle; finiteSince = Time.timeAsDouble; }
        var managers = Resources.FindObjectsOfTypeAll<HatchInteractable>().Where(item => item.gameObject.scene == Scene && item._locationsManager != null)
            .Select(item => item._locationsManager).Concat(Resources.FindObjectsOfTypeAll<PauseMenuView>()
                .Where(item => item.gameObject.scene == Scene && item._locationsManager != null).Select(item => item._locationsManager))
            .GroupBy(item => item.Pointer).Select(group => group.First()).ToList();
        if (managers.Count > 1) throw new InvalidOperationException("AMBIGUOUS_LOCATION_SERVICE");
        if (managers.Count == 1) {
            if (managers[0].IsGoingThroughLocations || Resources.FindObjectsOfTypeAll<HatchInteractable>()
                .Any(item => Visibility.Active(item) && item._locationsManager?.Pointer == managers[0].Pointer && item._isInteracting)) {
                Settled = false; return;
            }
            Location = managers[0].CurrentLocation;
        }
        var controllers = Resources.FindObjectsOfTypeAll<PlayerController>().Where(item => Visibility.Active(item) &&
            item.gameObject.scene == Scene && item.RealCamera == Camera && Visibility.Active(item._inputHandler)).ToList();
        if (controllers.Count == 1) Input = controllers[0]._inputHandler;
        else {
            var inputs = Resources.FindObjectsOfTypeAll<InputHandling>().Where(item => Contains(item) &&
                item._playerInput != null && item._playerInput.enabled).ToList();
            if (inputs.Count == 1) Input = inputs[0];
        }
    }
    public bool Contains(Component? component) => Settled && Visibility.Active(component) && component!.gameObject.scene == Scene;
    public string? FinitePlayback() {
        if (Credits) {
            var rolls = Resources.FindObjectsOfTypeAll<MoveTitlesUp>().Where(Contains)
                .OrderBy(item => item.GetInstanceID()).ToList();
            // Use the original credit roll's actual motion, so a frozen roll still times out.
            if (rolls.Count > 0) return "credits:" + string.Join(":", rolls.Select(item =>
                item.GetInstanceID() + "," + Math.Floor(item.transform.localPosition.y)));
        }
        var directors = Resources.FindObjectsOfTypeAll<PlayableDirector>().Where(item => Contains(item) &&
            item.state == PlayState.Playing && item.extrapolationMode != DirectorWrapMode.Loop &&
            double.IsFinite(item.duration) && item.duration > 0).ToList();
        if (directors.Count == 1) return "timeline:" + directors[0].GetInstanceID() + ":" + Math.Floor(directors[0].time * 2);
        // This fixed-version original sequence unloads itself after 20 + .5 game seconds.
        // Stop advancing the progress clock at its real duration so a broken return still stalls.
        if (Special && Scene.buildIndex == 6 && Time.timeAsDouble - finiteSince <= 20.5)
            return "native-timed-sequence:" + Math.Floor((Time.timeAsDouble - finiteSince) * 2);
        var videos = Resources.FindObjectsOfTypeAll<VideoPlayer>().Where(item => Visibility.Active(item) &&
            item.isPlaying && !item.isLooping && item.length > 0).ToList();
        return videos.Count == 1 ? "video:" + videos[0].GetInstanceID() + ":" + Math.Floor(videos[0].time * 2) : null;
    }
    public object Diagnostics() => new { settled = Settled, scene = Settled ? Scene.name : null,
        special = Special, location = Location?.ToString(), build_index = Settled ? Scene.buildIndex : -1, camera = Camera?.GetInstanceID(), input = Input?.GetInstanceID(),
        in_ui = Input?._inUiCounter, action_map = Input?._playerInput?.currentActionMap?.name,
        move_enabled = Input?._playerInputActions?.m_World_Move.enabled, cursor = Cursor.lockState.ToString(), epoch = Epoch };
}
