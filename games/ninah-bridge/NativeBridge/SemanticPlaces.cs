using System;
using System.Collections.Generic;
using UnityEngine;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;
using _Code.Infrastructure.ActionableObjects;

namespace Ninah.Native;

internal static class SemanticPlaces {
    public static readonly Dictionary<ERoom, string> Names = new() {
        [ERoom.Entrance] = "门口", [ERoom.Bedroom] = "卧室", [ERoom.BigRoom] = "客厅",
        [ERoom.Kitchen] = "厨房", [ERoom.Bathroom] = "浴室", [ERoom.Office] = "书房", [ERoom.Pantry] = "储藏室",
    };
    public static IRoomsManager? Manager() {
        IRoomsManager? manager = null;
        foreach (var actor in Resources.FindObjectsOfTypeAll<AActionableObjectView>()) {
            if (!Visibility.Active(actor) || actor.RoomsManager == null) continue;
            if (manager != null && manager.Pointer != actor.RoomsManager.Pointer)
                throw new InvalidOperationException("AMBIGUOUS_ROOMS_MANAGER");
            manager = actor.RoomsManager;
        }
        return manager;
    }
    public static string? Current(AActionableObjectView? active) {
        if (active == null) return null;
        var manager = Manager();
        if (manager == null) return null;
        foreach (var place in Names) {
            if (manager.GetRoom(place.Key)?._linkedActionableObject == active) return place.Value;
        }
        return null;
    }
    public static bool Available(AActionableObjectView actor) {
        if (!Visibility.Active(actor) || actor.IsLooking || actor._isLocked || actor._isAnimating ||
            actor.DayNightController == null || actor.PlayerService == null || !Visibility.Active(actor._raycastTarget) || actor._raycastTarget.IsLocked) return false;
        foreach (var value in actor.ProhibitedDays) if (value == actor.DayNightController.Day) return false;
        foreach (var value in actor.ProhibitedToUseDaytime) if (value == actor.DayNightController.CurrentTimeOfDay) return false;
        return actor.CanShowHint;
    }
    public static List<TargetDescriptor> Read(Dictionary<string, ViewBinding> bindings) {
        var result = new List<TargetDescriptor>();
        var manager = Manager();
        if (manager == null) return result;
        var seen = new HashSet<int>();
        foreach (var place in Names) {
            var actor = manager.GetRoom(place.Key)?._linkedActionableObject;
            if (!Visibility.Active(actor)) continue;
            if (!seen.Add(actor!.GetInstanceID())) throw new InvalidOperationException("AMBIGUOUS_PLACE_BINDING");
            string key = "place:" + actor.GetInstanceID();
            result.Add(new TargetDescriptor(key, place.Value, Available(actor), NativeAction: new("game_go_to", new { room = place.Key.ToString() })));
            bindings[key] = new ViewBinding(key, () => Available(actor), actor.Act, "place", Actionable: actor);
        }
        return result;
    }
}
