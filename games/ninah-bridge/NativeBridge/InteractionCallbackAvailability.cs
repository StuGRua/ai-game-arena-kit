using _Code.Infrastructure;

namespace Ninah.Native;

// These guards live inside the original callbacks, outside HardConditions/SoftConditions.
internal static class InteractionCallbackAvailability {
    public static bool Available(AInteractableObject item) {
        if (item.TryCast<DialogInteractable>() is { } dialog) {
            if (dialog._isOneTime && dialog._everTalked) return false;
            foreach (var time in dialog._prohibitedTimeOfDay)
                if (time == dialog._dayNightController.CurrentTimeOfDay) return false;
        }
        if (item.TryCast<WindowBoardsInteractable>() is { } boards && boards._hasAlreadyInteracted) return false;
        if (item.TryCast<TheHoleInteractable>() is { } hole && hole._isInteracting) return false;
        if (item.TryCast<CigaretteInteractable>() is { } cigarette &&
            (cigarette._isInteracting || cigarette._closeUpsController.Consumable.IsAnimating)) return false;
        if (item.TryCast<PhoneInteractable>() is { } phone && phone._closeUpsController.Phone.IsAnimating) return false;
        return true;
    }
}
