using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using _Code.Infrastructure;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using _Code.Player;
using _Code.ActionObjects.LookAtObject;
using _Code.Infrastructure.ActionableObjects;

namespace Ninah.Native;

// Original 3D interactables directly available in the current free-roam view. The original
// enabled/lock/condition gates plus scene and input ownership decide availability. There is
// deliberately no distance, facing, raycast or collision probe and no synthetic approach:
// selecting the target calls the original Interact() once.
internal static class SemanticInteractions {
    static int namingScene;
    static readonly Dictionary<string, Dictionary<int, int>> numbers = new();
    static string Numbered(Component item, string label) {
        if (namingScene != (int)item.gameObject.scene.handle) { numbers.Clear(); namingScene = (int)item.gameObject.scene.handle; }
        if (!numbers.TryGetValue(label, out var entries)) numbers[label] = entries = new();
        if (!entries.TryGetValue(item.GetInstanceID(), out var number)) entries[item.GetInstanceID()] = number = entries.Count + 1;
        return label + "（" + number + "）";
    }
    static string? Label(AInteractableObject item, bool number = true) {
        if (!AccessPolicy.Component(item.GetIl2CppType().Name)) return null;
        // Static player-facing labels come from the original component type only; no number,
        // name, hidden identity or internal object name is read or exposed.
        if (item.TryCast<PhoneInteractable>() != null) return "使用电话";
        if (item.TryCast<RadioInteractable>() != null) return "打开收音机";
        if (item.TryCast<CalendarInteractable>() != null) return "查看日历";
        if (item.TryCast<DialogInteractable>() != null) {
            if (Resources.FindObjectsOfTypeAll<CatInteractable>().Any(cat => cat._raycastTarget != null && cat._raycastTarget == item._raycastTarget))
                return "与猫互动";
            return number ? Numbered(item, "与场景人物交谈") : "与场景人物交谈";
        }
        if (item.TryCast<EndingLaunchInteractable>() != null) return number ? Numbered(item, "与场景物件互动") : "与场景物件互动";
        if (item.TryCast<HatchInteractable>() != null) return "地下室通道";
        if (item.TryCast<TheHoleInteractable>() != null) return "挖掘一次（消耗精力）";
        if (item.TryCast<WindowBoardsInteractable>() != null) return number ? Numbered(item, "用木板封窗") : "用木板封窗";
        if (item.TryCast<CatInteractable>() != null) return "与猫互动";
        if (item.TryCast<CigaretteInteractable>() != null) return "使用香烟";
        if (item.TryCast<MushroomInteractable>() != null) return "拾取蘑菇";
        if (item.TryCast<ZoomInteractable>() != null) return number ? Numbered(item, "放大查看物件") : "放大查看物件";
        if (item.TryCast<CloseSceneInteractable>() != null) return "离开当前场景";
        return null;
    }

    static bool Available(AInteractableObject item, Presentation presentation, InputHandling? input) {
        if (item == null || input == null || item._inputHandler != input || !presentation.Contains(item)) return false;
        if (!InteractionCallbackAvailability.Available(item)) return false;
        if (item.TryCast<RadioInteractable>() is { } radio) {
            var view=radio._closeUpsController?.Radio;
            if (view == null || view.HasUsedToday) return false;
            // Show() marks the day used before InitNode; a missing node otherwise leaves
            // a locked radio without opening its view.
            if (!view._customYarnReader._project.Program.Nodes.ContainsKey($"radio_{view._dayNightController.Day}")) return false;
        }
        var target = item._raycastTarget;
        // Calendar is driven by its original UI control and has no raycast target.
        if (item.TryCast<CalendarInteractable>() is { } calendar)
            return item._isEnabled && item._lockCount == 0 && item.HardConditions && item.SoftConditions && !calendar._isOpened;
        return target != null && DirectInteractionPolicy.OriginalAvailable(
            item._isEnabled, item._lockCount, item.HardConditions, item.SoftConditions,
            Visibility.Active(target), target.IsLocked);
    }

    // True only for a supported type owned by the current scene and input. The world-input
    // path uses this to yield even when the object is currently unavailable, so it cannot add
    // a second, disabled entry for the same object.
    public static bool Handles(AInteractableObject item, Presentation presentation, InputHandling? input) =>
        item != null && input != null && item._inputHandler == input &&
        presentation.Contains(item) && Label(item, false) != null;

    public static void Add(Presentation presentation, InputHandling? input,
        List<TargetDescriptor> targets, Dictionary<string, ViewBinding> bindings, PersonRegistry people) {
        foreach (var item in Resources.FindObjectsOfTypeAll<AInteractableObject>()) {
            // The cat's own Interact is empty; its shared ray target opens the original dialogue.
            if (item.TryCast<CatInteractable>() != null) continue;
            if (!Handles(item, presentation, input) || !Available(item, presentation, input)) continue;
            string key = "world-direct:" + item.GetInstanceID();
            string label = Label(item)!;
            var character = item.TryCast<DialogInteractable>()?._character;
            string? personId = label == "与猫互动" ? null : PersonIdentity.Observe(people, character);
            if (personId != null) label = "与角色" + personId[10..] + "交谈";
            bool Ready() => Available(item, presentation, input);
            targets.Add(new TargetDescriptor(key, label, true, PersonId: personId));
            bindings[key] = new ViewBinding(key, Ready, null, "world_direct", Interactable: item);
        }
        foreach (var actor in Resources.FindObjectsOfTypeAll<AActionableObjectView>()) {
            if (!presentation.Contains(actor) || actor.InputHandler != input) continue;
            string? label = actor.TryCast<PeepholeTrigger>() != null ? "从门镜观察门外" :
                actor.TryCast<WindowBlindsTrigger>() != null ? "查看百叶窗外" :
                actor.TryCast<WindowCurtainsTrigger>() != null ? "查看窗帘外" : null;
            if (label == null || !SemanticPlaces.Available(actor)) continue;
            if (actor.TryCast<WindowBlindsTrigger>() != null) label = Numbered(actor, label);
            string key = "view:" + actor.GetInstanceID();
            bool Ready() => presentation.Contains(actor) && SemanticPlaces.Available(actor);
            targets.Add(new TargetDescriptor(key, label, true));
            bindings[key] = new ViewBinding(key, Ready, actor.Act, "world_view", Actionable: actor);
        }
    }
}
