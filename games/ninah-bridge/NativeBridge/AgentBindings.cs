using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using _Code.Infrastructure;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using _Code.Infrastructure.ActionableObjects;
using _Code.Infrastructure.Windows;
using _Code.ActionObjects.LookAtObject;
using _Code.Infrastructure.CloseUps.Views;
using _Code.Infrastructure.CloseUps.Views.Phone;
using _Code.Infrastructure.CloseUps.Views.Radio;
using _Code.Infrastructure._NINAH__CloseUps.Views.Consumables;
using _Code.Infrastructure.Consumables;
using _Code.Infrastructure.Locations;
using _Code.Infrastructure.Rooms;
using _Code.Infrastructure.TriggerObjects;
using _Code.Infrastructure.TriggerObjects.Objects;
using _Code.Infrastructure._NINAH__TriggerObjects.Objects;
using _Code.Rooms;

namespace Ninah.Native;

// Only this boundary describes public parameters. Native tokens still protect dispatch internally.
internal sealed class AgentBindings {
    readonly Dictionary<string, string> objectIds = new();
    readonly Dictionary<string, Component> owners = new();
    readonly Dictionary<IntPtr, string> observedPaths = new();
    readonly Dictionary<int, string> itemIds = new();
    readonly Dictionary<string, string> areaIds = new();
    static readonly Dictionary<string, string> rooms = new() {
        ["厨房"]="Kitchen", ["书房"]="Office", ["客厅"]="BigRoom", ["浴室"]="Bathroom",
        ["储藏室"]="Pantry", ["门口"]="Entrance", ["卧室"]="Bedroom"
    };
    string Item(int kind) {
        if (!itemIds.TryGetValue(kind, out var id)) itemIds[kind] = id = "item_" + (itemIds.Count + 1).ToString("D3");
        return id;
    }
    string Stable(Component component) {
        var scene = component.gameObject.scene;
        if (scene.buildIndex < 0) throw new InvalidOperationException("OBJECT_BINDING_FAILED");
        var parts = new List<string>();
        for (var node = component.transform; node != null; node = node.parent) {
            if (node.name.Contains("(Clone)", StringComparison.Ordinal)) throw new InvalidOperationException("OBJECT_BINDING_FAILED");
            // Duplicate sibling names cannot serve as a serialized identity.
            var siblings = node.parent == null ? scene.GetRootGameObjects().Select(x => x.transform) :
                Enumerable.Range(0, node.parent.childCount).Select(i => node.parent.GetChild(i));
            if (siblings.Count(x => x.name == node.name) != 1) throw new InvalidOperationException("OBJECT_BINDING_FAILED");
            parts.Add(node.name);
        }
        parts.Reverse();
        string key = scene.path + ":" + string.Join("/", parts) + ":" + component.GetIl2CppType().FullName;
        if (observedPaths.TryGetValue(component.Pointer, out var previous) && previous != key)
            throw new InvalidOperationException("OBJECT_BINDING_CHANGED");
        if (owners.TryGetValue(key, out var owner) && owner != null && owner != component)
            throw new InvalidOperationException("OBJECT_BINDING_FAILED");
        observedPaths[component.Pointer] = key; owners[key] = component;
        if (!objectIds.TryGetValue(key, out var id)) objectIds[key] = id = "object_" + (objectIds.Count + 1).ToString("D3");
        return id;
    }
    static NativeAction Interact(object target, string action) => new("game_interact", new { target, action });
    static NativeAction Object(string name, string action) => Interact(new { kind="object", @object=name }, action);
    NativeAction Reference(Component component, string kind, string action) => Interact(new { kind, object_ref=Stable(component) }, action);
    static WindowView Window(AActionableObjectView actor) =>
        actor.TryCast<WindowBlindsTrigger>()?._linkedWindow ?? actor.TryCast<WindowCurtainsTrigger>()?._linkedWindow
        ?? throw new InvalidOperationException("WINDOW_BINDING_FAILED");
    static int BoardWindow(WindowBoardsInteractable board) {
        // The original boards reference meshes, not WindowView. These three serialized scene paths
        // were paired with the original linked window views in the live window catalog.
        if (board.transform.parent?.name != "WindowBoards" || board.name is not ("Curtains" or "Blinds1" or "Blinds2"))
            throw new InvalidOperationException("WINDOW_BINDING_FAILED");
        var windows = Resources.FindObjectsOfTypeAll<WindowView>().Where(w => w.gameObject.scene == board.gameObject.scene &&
            w._linkedActionableObject?.transform.parent?.name == board.name &&
            w._linkedActionableObject.transform.parent.parent?.name == "Actionable objects").ToArray();
        if (windows.Length != 1) throw new InvalidOperationException("WINDOW_BINDING_FAILED");
        return windows[0]._windowIndex;
    }
    NativeAction? Target(TargetDescriptor row, ViewBinding binding, ViewState state) {
        if (row.NativeAction != null) return row.NativeAction;
        if (row.PersonId != null) return Interact(new { kind="character", character_id=row.PersonId }, "talk");
        if (binding.Kind == "phone") return new("game_dial", new { });
        if (binding.Kind == "phone_number") return new("game_dial", new { number=binding.VisiblePhoneNumber });
        if (binding.Kind == "radio_listen") return Object("Radio", "listen");
        if (binding.FridgeItem is { } fridgeItem) {
            int kind = (int)fridgeItem.ItemType;
            string name = row.Text.StartsWith("使用：", StringComparison.Ordinal) ? row.Text[3..] : "";
            bool revealed = Revealed(name);
            object item = revealed ? new { type=fridgeItem.ItemType.ToString() } : new { @ref=Item(kind) };
            return Interact(new { kind="item", container="Fridge", item }, "use");
        }
        if (state.CloseUp?.TryCast<ConsumableCloseUpView>() is { } consumable && consumable._selectedConsumable == EConsumable.Cigarette) {
            if (binding.UiButton == consumable._yesButton) return Interact(new { kind="confirmation", context="cigarette_use" }, "confirm_use");
            if (binding.UiButton == consumable._noButton) return Interact(new { kind="confirmation", context="cigarette_use" }, "cancel_use");
        }
        if (binding.RoomButton is { } button) {
            var narrative = Resources.FindObjectsOfTypeAll<NarrativeRoomObject>().SingleOrDefault(n => n._uiButton == button);
            if (narrative != null) return Interact(new { kind="narrative", @object=narrative._objectType.ToString() }, "interact");
            foreach (var bedroom in Resources.FindObjectsOfTypeAll<BedroomView>()) {
                string? name = bedroom._bed?._button == button ? "Bed" : bedroom._tvUiButton == button ? "TV" : null;
                if (name != null) return Interact(new { kind="room_object", room="Bedroom", @object=name }, "interact");
            }
            foreach (var kitchen in Resources.FindObjectsOfTypeAll<KitchenView>())
                if (kitchen._fridgeButton == button) return Interact(new { kind="room_object", room="Kitchen", @object="Fridge" }, "open");
            return Reference(button,"scene_object","interact");
        }
        var itemObject = binding.Interactable;
        if (itemObject != null) {
            if (itemObject.TryCast<PhoneInteractable>() != null) return Object("Phone","open");
            if (itemObject.TryCast<RadioInteractable>() != null) return Object("Radio","listen");
            if (itemObject.TryCast<CalendarInteractable>() != null) return Object("Calendar","view");
            if (itemObject.TryCast<CigaretteInteractable>() != null) return Object("Cigarette","open");
            if (itemObject.TryCast<MushroomInteractable>() != null) return Object("Mushroom","pick_up");
            if (itemObject.TryCast<TheHoleInteractable>() != null) return Object("Hole","dig_once");
            if (itemObject.TryCast<HatchInteractable>() is { } hatch)
                return new("game_interact",new { target=new {kind="object",@object="Hatch"}, action="traverse",
                    destination=hatch._locationsManager.CurrentLocation == ELocation.Basement ? "HouseInterior" : "Basement" });
            if (itemObject.TryCast<WindowBoardsInteractable>() is { } board)
                return Interact(new { kind="window", window_index=BoardWindow(board) },"board_up");
            if (itemObject.TryCast<ZoomInteractable>() != null) return Reference(itemObject,"zoom","view");
            if (itemObject.TryCast<CloseSceneInteractable>() != null) return Interact(new { kind="scene_exit" },"leave");
            if (itemObject.TryCast<DialogInteractable>() != null && Resources.FindObjectsOfTypeAll<CatInteractable>()
                .Any(cat => cat._raycastTarget != null && cat._raycastTarget == itemObject._raycastTarget)) return Object("Cat","interact");
            return Reference(itemObject,"scene_object","interact");
        }
        if (binding.Actionable is { } actor) {
            if (actor.TryCast<PeepholeTrigger>() != null) return Object("Peephole","look_out");
            if (actor.TryCast<WindowBlindsTrigger>() != null || actor.TryCast<WindowCurtainsTrigger>() != null)
                return Interact(new { kind="window", window_index=Window(actor)._windowIndex },"look_out");
        }
        if (binding.Trigger is { } trigger) {
            if (trigger.TryCast<TriggerObjectCloseScene>() != null) return Interact(new { kind="scene_exit" },"leave");
            string kind = trigger.TryCast<TriggerObjectOpenDoor>() != null ? "door" : trigger.TryCast<TriggerObjectGoToLocation>() != null ? "route" : "zone";
            return Reference(trigger,kind,kind == "door" ? "open" : binding.ExitTrigger ? "leave" : "enter");
        }
        // A native world-hover room entry duplicates the typed place, not a separate object.
        if (binding.Kind == "world_input" && row.Text.Contains("：",StringComparison.Ordinal)) return null;
        throw new InvalidOperationException("OBJECT_BINDING_FAILED");
    }
    sealed record Entry(string entry_ref, string text, string room, string room_name, string action, string? character_id);
    static NativeAction WithEntry(NativeAction action, string key) {
        var args = JsonSerializer.SerializeToElement(action.args).EnumerateObject().ToDictionary(row => row.Name, row => (object)row.Value);
        args["entry_ref"] = key;
        return action with { args = args };
    }
    List<Entry> Entries(ViewState state, Presentation presentation, PersonRegistry people) {
        var result = new List<Entry>();
        bool exitInspection = RoomEntryAvailability.CanExitInspection(state.Description.InspectionSubject != null,
            state.Description.CanBack,state.Description.Options.Any(row => row.Enabled));
        if (!presentation.InHouse || state.Runner != null && !exitInspection || state.Description.Phase == "transition" ||
            state.Description.Flow?.stage != null || state.Description.Phase is not ("world" or "menu" or "inspection")) return result;
        if (state.Description.Phase != "world" && !state.Description.CanBack) return result;
        var manager = SemanticPlaces.Manager();
        if (manager == null) return result;
        foreach (var place in SemanticPlaces.Names) {
            var room = manager.GetRoom(place.Key);
            var actor = room?._linkedActionableObject;
            if (actor == null || !presentation.Contains(actor) ||
                !(SemanticPlaces.Available(actor) || actor.IsLooking && !actor._isAnimating && !actor._isLocked)) continue;
            foreach (var entry in RoomEntryCatalog.Remote(room!,actor.IsLooking,exitInspection)) {
                var button = entry.Button;
                var person = entry.Person;
                var id = PersonIdentity.Observe(people, person?.Data);
                var label = id != null ? (people.Label(id) ?? id) : InteractionLabels.RoomObject(button);
                string key = "room:" + button.GetInstanceID();
                var binding = new ViewBinding(key, entry.Available, button.Click, "room_hotspot", RoomButton:button);
                var action = Target(new TargetDescriptor(key,label,true,PersonId:id),binding,state)!;
                var actionName = JsonSerializer.SerializeToElement(action.args).GetProperty("action").GetString()!;
                result.Add(new Entry(key,label,place.Key.ToString(),place.Value,actionName,id));
            }
        }
        var worldTargets = new List<TargetDescriptor>();
        var worldBindings = new Dictionary<string,ViewBinding>();
        SemanticInteractions.Add(presentation,presentation.Input,worldTargets,worldBindings,people);
        SemanticTriggers.Add(presentation,presentation.Input,worldTargets,worldBindings);
        foreach (var row in worldTargets.Where(row => row.Enabled)) {
            var action = Target(row,worldBindings[row.Key],state);
            if (action?.tool != "game_interact") continue;
            var actionName = JsonSerializer.SerializeToElement(action.args).GetProperty("action").GetString()!;
            result.Add(new Entry(row.Key,row.PersonId != null ? (people.Label(row.PersonId) ?? row.PersonId) : row.Text,
                "Hallway","走廊",actionName,row.PersonId));
        }
        return result;
    }
    public ViewState Describe(ViewState state, Presentation presentation, PersonRegistry people) {
        var errors = new List<string>();
        var targets = new List<TargetDescriptor>();
        foreach (var row in state.Description.Targets) {
            if (!row.Enabled) { targets.Add(row); continue; }
            try {
                if (!state.Bindings.TryGetValue(row.Key,out var binding)) throw new InvalidOperationException("OBJECT_BINDING_FAILED");
                var spec = Target(row,binding,state);
                if (spec != null) {
                    string actionLabel = row.PersonId != null ? people.Label(row.PersonId) ?? row.Text : row.Text;
                    if (binding.Interactable?.TryCast<WindowBoardsInteractable>() is { } board)
                        actionLabel = "封窗（窗户 " + BoardWindow(board) + "）";
                    else if (binding.Actionable is { } actor && (actor.TryCast<WindowBlindsTrigger>() != null || actor.TryCast<WindowCurtainsTrigger>() != null))
                        actionLabel = "向窗外观察（窗户 " + Window(actor)._windowIndex + "）";
                    targets.Add(row with { NativeAction=WithEntry(spec,row.Key), Text=actionLabel });
                }
            } catch (InvalidOperationException error) { targets.Add(row); errors.Add(error.Message); }
        }
        var location = new Dictionary<string,object>();
        if (!presentation.Special && presentation.Location is ELocation.HouseInterior or ELocation.Basement)
            location["area"] = presentation.Location.ToString()!;
        var label = state.Description.PlayerState?.location;
        if (label?.status == "visible" && label.value is string text) {
            if (rooms.TryGetValue(text,out var room)) { location["room"]=room; location["area"]="HouseInterior"; }
            else if (text == "地下室") location["area"]="Basement";
            else if (text == "走廊") location["area"]="HouseInterior";
        }
        object? view = null;
        if (state.Description.InspectionSubject != null) view = new { kind="inspection" };
        else if (state.Calendar != null) view = new { kind="closeup", @object="Calendar" };
        else if (state.CloseUp != null) {
            string? name = state.CloseUp.TryCast<PhoneCloseUpView>() != null ? "Phone" : state.CloseUp.TryCast<FridgeCloseUpView>() != null ? "Fridge" :
                state.CloseUp.TryCast<RadioCloseUpView>() != null ? "Radio" : state.CloseUp.TryCast<ConsumableCloseUpView>()?._selectedConsumable == EConsumable.Cigarette ? "Cigarette" : null;
            try { view = name != null ? new { kind="closeup", @object=name } : new { kind="closeup", object_ref=Stable(state.CloseUp) }; }
            catch (InvalidOperationException error) { errors.Add(error.Message); }
        } else if (state.Runner != null) view = new { kind="dialogue" };
        else if (state.ActiveActionable?.TryCast<PeepholeTrigger>() != null) view = new { kind="lookout", @object="Peephole" };
        else if (state.ActiveActionable != null && (state.ActiveActionable.TryCast<WindowBlindsTrigger>() != null || state.ActiveActionable.TryCast<WindowCurtainsTrigger>() != null))
            view = new { kind="lookout", window_index=Window(state.ActiveActionable)._windowIndex };
        else if (state.Description.Phase == "inspection") {
            var zoom = Resources.FindObjectsOfTypeAll<ZoomInteractable>().Where(z=>z._isOpened && z.gameObject.activeInHierarchy).ToArray();
            if (zoom.Length == 1) { try { view = new {kind="closeup",object_ref=Stable(zoom[0])}; } catch (InvalidOperationException error) { errors.Add(error.Message); } }
        } else if (state.Description.Phase == "world") view = new {kind="world"};
        else if (state.Description.Phase == "menu") view = state.ActiveActionable != null ? new {kind="room"} : new {kind="menu"};
        else if (state.Description.Phase == "transition" && state.Description.Flow?.stage is "movie" or "credits")
            view = new {kind="transition",presentation=state.Description.Flow.stage == "credits" ? "credits" : "ending_video"};
        if (view == null) errors.Add("VIEW_NOT_RECOGNIZED");
        if (location.Count == 0) {
            string areaKey = presentation.Scene.path + ":" + presentation.Scene.name;
            if (!areaIds.TryGetValue(areaKey, out var area)) areaIds[areaKey] = area = "area_" + (areaIds.Count + 1).ToString("D3");
            location["area_ref"] = area;
        }
        var items = new List<object>();
        foreach (var resource in state.Description.PlayerState?.resources ?? new()) {
            if (resource.status != "visible" || resource.key == null || !resource.key.StartsWith("fridge:",StringComparison.Ordinal) || resource.key.EndsWith(":total",StringComparison.Ordinal)) continue;
            int kind = int.Parse(resource.key.Split(':')[2]);
            items.Add(new {item_ref=Item(kind), type=Revealed(resource.name) ? ((EConsumable)kind).ToString() : null,
                display_name=resource.name,visible_count=resource.value,count_scope="current_fridge_view"});
        }
        var entries = Entries(state,presentation,people);
        var context = new { view, location, items, interaction_entries=entries,
            character_labels=targets.Where(x=>x.PersonId != null).Select(x=>x.PersonId!).Append(state.Description.PersonId ?? "").Distinct().Where(id=>people.Label(id)!=null).Select(id=>new {character_id=id,display_name=people.Label(id)}).ToArray(),
            disposition_results=CharacterAudit.PublicResults(),
            binding_errors=errors.Distinct().ToArray() };
        return state with { Description=state.Description with { Targets=targets, AgentContext=context } };
    }
    static bool Revealed(string name) => !name.Contains('?') && !name.Contains('？') && name.Any(char.IsLetterOrDigit);
}
