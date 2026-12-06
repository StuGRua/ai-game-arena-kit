using UnityEngine;
using System.Linq;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

namespace Ninah.Native;

internal static class RoomEntryAvailability {
    public static bool CanTalk(CharacterRoomObjectView person, ARoom owner) => person.Data != null && !person._isGigaDisabled &&
        !owner.KilledCharacters.Contains(person) &&
        !person.States.Any(state => state.Name == person.SelectedState && state.CannotInteract);

    public static bool LocalAvailable(UIButton button, bool roomOpen, bool roomBlocked, bool clicksLocked) => roomOpen && !roomBlocked && !clicksLocked &&
        button.IsActive && Visibility.Visible(button._image);

    public static bool CanExitInspection(bool inspecting, bool canBack, bool hasOptions) => inspecting && canBack && !hasOptions;

    public static bool Available(UIButton button, ARoomView room, bool roomOpen, bool exitingInspection = false) {
        // DoorTrigger adds one activation on entry and removes it on exit. Project only
        // that presentation gate; object-specific negative counts still forbid entry.
        // A completed inspection can leave the active room's dialog presentation;
        // navigation still stops if closing it reveals another choice.
        if (button == null || button.IsActiveCount < (roomOpen && !exitingInspection ? 1 : 0)) return false;
        var image = button._image;
        if (image == null || !image.enabled || image.color.a <= .01f) return false;
        for (var node = button.transform; node != null && node != room.transform; node = node.parent) {
            var group = node.GetComponent<CanvasGroup>();
            if (!node.gameObject.activeSelf || group != null && (group.alpha <= .01f || !group.interactable)) return false;
        }
        return true;
    }
}
