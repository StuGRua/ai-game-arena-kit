using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using _Code.Player;
using _Code.Infrastructure.TriggerObjects;
using _Code.Infrastructure.TriggerObjects.Objects;
using _Code.Infrastructure._NINAH__TriggerObjects.Objects;
using _Code.Infrastructure.Locations;

namespace Ninah.Native;

internal static class SemanticTriggers {
    static readonly HashSet<int> enteredZones = new();
    static int sceneHandle;
    static ELocation? area;
    public static bool Entered(ATriggerObject target) => enteredZones.Contains(target.GetInstanceID());
    public static void Remember(ATriggerObject target, bool exit) {
        if (exit) enteredZones.Remove(target.GetInstanceID()); else enteredZones.Add(target.GetInstanceID());
    }
    static string? Label(ATriggerObject target, bool exit) {
        if (target.TryCast<TriggerObjectGoToLocation>() is { } location)
            return location._location == ELocation.HouseInterior ? "通过通道返回房屋" :
                location._location == ELocation.Basement ? "通过通道进入地下室" : null;
        if (target.TryCast<TriggerObjectCloseScene>() != null) return "通过当前场景出口";
        if (target.TryCast<TriggerObjectOpenDoor>() != null) return "打开通路";
        if (target.TryCast<TriggerObjectCrouchZone>() != null) return exit ? "离开蹲行区域" : "进入蹲行区域";
        if (target.TryCast<TriggerObjectRunZone>() != null) return exit ? "离开奔跑区域" : "进入奔跑区域";
        if (target.TryCast<TriggerObjectFollowLight>() != null) return exit ? "离开光照区域" : "进入光照区域";
        return null;
    }
    static bool Available(ATriggerObject target, Presentation presentation, PlayerController player, Collider playerCollider, bool exit) {
        if (!presentation.Contains(target) || !presentation.Contains(player) || !Visibility.Active(playerCollider)) return false;
        var volume = target.GetComponent<Collider>();
        if (!Visibility.Active(volume) || !volume!.enabled || !volume.isTrigger) return false;
        if (exit) return Entered(target);
        if (target.TryCast<TriggerObjectGoToLocation>() is { } location)
            return location._locationsManager != null && !location._locationsManager.IsGoingThroughLocations &&
                location._locationsManager.CurrentLocation != location._location;
        if (target.TryCast<TriggerObjectCloseScene>() is { } close)
            return presentation.Special && close._sceneIndex == presentation.Scene.buildIndex;
        if (target.TryCast<TriggerObjectOpenDoor>() is { } door)
            return !door._isTriggered && door._doorTransform != null && door._doorTransform.gameObject.activeInHierarchy;
        if (target.TryCast<TriggerObjectCrouchZone>() != null) return !player._character.IsCrouched();
        if (target.TryCast<TriggerObjectRunZone>() != null) return !player._character.IsRunningAvailable;
        if (target.TryCast<TriggerObjectFollowLight>() is { } light)
            return !light._isEntered && Visibility.Active(light._lightTarget);
        return false;
    }
    public static void Add(Presentation presentation, InputHandling? input,
        List<TargetDescriptor> targets, Dictionary<string, ViewBinding> bindings) {
        if (sceneHandle != (int)presentation.Scene.handle || area != presentation.Location) {
            enteredZones.Clear(); sceneHandle = (int)presentation.Scene.handle; area = presentation.Location;
        }
        var players = Resources.FindObjectsOfTypeAll<PlayerController>().Where(p => presentation.Contains(p) && p._inputHandler == input).ToList();
        if (players.Count != 1) return;
        var player = players[0];
        var collider = player._character.GetComponent<Collider>();
        if (collider == null) return;
        foreach (var target in Resources.FindObjectsOfTypeAll<ATriggerObject>()) {
            if (!presentation.Contains(target)) continue;
            if (Entered(target) && Available(target, presentation, player, collider, false))
                enteredZones.Remove(target.GetInstanceID());
            bool exit = Entered(target);
            var label = Label(target, exit);
            if (label == null || !Available(target, presentation, player, collider, exit)) continue;
            string key = "route:" + target.GetInstanceID() + (exit ? ":exit" : ":enter");
            bool Ready() => Available(target, presentation, player, collider, exit);
            targets.Add(new TargetDescriptor(key, label, true));
            bindings[key] = new ViewBinding(key, Ready, null, "world_trigger", Trigger: target,
                TriggerPlayer: player, TriggerCollider: collider, ExitTrigger: exit);
        }
    }
}

internal sealed class TriggerInteraction {
    readonly ATriggerObject target;
    readonly PlayerController player;
    readonly Collider collider;
    readonly bool exit;
    readonly bool closesScene;
    readonly Scene scene;
    readonly bool crouched, crouchEnabled, runEnabled, lightEntered;
    readonly Quaternion doorRotation;
    Quaternion lastDoorRotation;
    readonly double startedAt;
    double doorChangedAt;
    public TriggerInteraction(ViewBinding binding, Presentation presentation) {
        target = binding.Trigger!; player = binding.TriggerPlayer!; collider = binding.TriggerCollider!;
        exit = binding.ExitTrigger; scene = presentation.Scene;
        closesScene = target.TryCast<TriggerObjectCloseScene>() != null;
        crouched = player._character.IsCrouched(); crouchEnabled = player._character.canEverCrouch;
        runEnabled = player._character.IsRunningAvailable;
        lightEntered = target.TryCast<TriggerObjectFollowLight>()?._isEntered == true;
        doorRotation = target.TryCast<TriggerObjectOpenDoor>()?._doorTransform?.localRotation ?? Quaternion.identity;
        lastDoorRotation = doorRotation; startedAt = doorChangedAt = Time.timeAsDouble;
    }
    public void Submit() {
        // Use the original outer entry with the real player collider, never OnEnterInner or a scene setter.
        if (exit) target.OnTriggerExit(collider); else target.OnTriggerEnter(collider);
    }
    public bool Confirm(Presentation presentation) {
        // The exit object belongs to the scene being unloaded. Do not inspect it after submission.
        if (closesScene) return DirectInteractionPolicy.SceneExited(presentation.Settled,
            scene.IsValid() && scene.isLoaded, scene.handle, presentation.Scene.handle);
        if (!presentation.Settled) return false;
        bool effect;
        if (target.TryCast<TriggerObjectGoToLocation>() is { } location)
            effect = location._locationsManager.CurrentLocation == location._location && !location._locationsManager.IsGoingThroughLocations;
        else if (target.TryCast<TriggerObjectOpenDoor>() is { } door) {
            var rotation = door._doorTransform.localRotation;
            if (Quaternion.Angle(rotation, lastDoorRotation) > .01f) doorChangedAt = Time.timeAsDouble;
            lastDoorRotation = rotation;
            effect = door._isTriggered && Quaternion.Angle(rotation, doorRotation) > 1 &&
                Time.timeAsDouble - startedAt >= door._duration && Time.timeAsDouble - doorChangedAt >= .2;
        }
        else if (target.TryCast<TriggerObjectCrouchZone>() != null)
            effect = player._character.IsCrouched() != crouched || player._character.canEverCrouch != crouchEnabled;
        else if (target.TryCast<TriggerObjectRunZone>() != null) effect = player._character.IsRunningAvailable != runEnabled;
        else if (target.TryCast<TriggerObjectFollowLight>() is { } light) effect = light._isEntered != lightEntered;
        else effect = false;
        if (effect && target != null && (target.TryCast<TriggerObjectCrouchZone>() != null ||
            target.TryCast<TriggerObjectRunZone>() != null || target.TryCast<TriggerObjectFollowLight>() != null))
            SemanticTriggers.Remember(target, exit);
        return effect;
    }
}
