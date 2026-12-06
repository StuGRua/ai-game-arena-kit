using System;
using System.Collections.Generic;
using System.Linq;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

namespace Ninah.Native;

internal sealed record RoomEntry(ARoom Owner, ARoomView View, UIButton Button,
    CharacterRoomObjectView? Person, Func<bool> Available);

internal static class RoomEntryCatalog {
    public static IEnumerable<RoomEntry> InRoom(ARoom room) {
        var view=room.View.TryCast<ARoomView>();
        if(view==null) yield break;
        foreach(var button in view._uiButtons) {
            var person=view.CharacterViews.SingleOrDefault(row=>row._button.Pointer==button.Pointer);
            bool Available()=>button.IsActive && (person==null || RoomEntryAvailability.CanTalk(person,room));
            yield return new RoomEntry(room,view,button,person,Available);
        }
    }
    public static IEnumerable<RoomEntry> Remote(ARoom room, bool looking, bool exitingInspection) {
        foreach(var entry in InRoom(room)) {
            if(!RoomEntryAvailability.Available(entry.Button,entry.View,looking,exitingInspection && entry.View.HasDialogNow)) continue;
            if(entry.Person!=null && !RoomEntryAvailability.CanTalk(entry.Person,entry.Owner)) continue;
            yield return entry;
        }
    }
    public static IEnumerable<RoomEntry> Local(RoomDisplayer display, IRoomsManager manager) {
        // Local presentation selects from the same original room inventory as remote entries.
        var visibleButtons=display.GetComponentsInChildren<UIButton>(false).Select(button=>button.Pointer).ToHashSet();
        foreach(var room in SemanticPlaces.Names.Keys.Select(manager.GetRoom).Where(room=>room!=null)) {
            foreach(var entry in InRoom(room!)) {
                var button=entry.Button;
                if(!visibleButtons.Contains(button.Pointer) || !Visibility.Visible(button._image)) continue;
                if(entry.Person!=null && !RoomEntryAvailability.CanTalk(entry.Person,entry.Owner)) continue;
                bool Available()=>RoomEntryAvailability.LocalAvailable(button,display._isOpened,display._isBlocked,display._areClicksLocked) && entry.Available();
                yield return entry with { Available=Available };
            }
        }
    }
}
