using Ninah.Native;
using UnityEngine;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

int checks = 0;
void Check(bool condition, string name) { checks++; if (!condition) throw new Exception(name); }
var rooms = Enumerable.Range(0,6).Select(_ => new ARoomView()).ToArray();
var buttons = rooms.Select(room => new UIButton { transform = new Transform { parent = room.transform } }).ToArray();
foreach (var room in rooms) room.transform.gameObject.activeSelf = false;
Check(buttons.All(button => !button.IsActive), "closed rooms reproduce the original screen-input rejection");
Check(buttons.Select((button,i) => RoomEntryAvailability.Available(button,rooms[i],false)).All(value=>value), "all six closed rooms expose their current entries");
// Replay the original DoorTrigger enter/leave count changes without modifying the projection.
rooms[2].transform.gameObject.activeSelf = true;
buttons[2].IsActiveCount++;
Check(RoomEntryAvailability.Available(buttons[2],rooms[2],true), "arrival retains the same usable target");
Check(buttons.Where((_,i)=>i!=2).Select((button,i)=>button.IsActiveCount).All(count=>count==0), "enumeration has no activation side effects");
buttons[2].IsActiveCount--;
rooms[2].transform.gameObject.activeSelf = false;
Check(RoomEntryAvailability.Available(buttons[2],rooms[2],false), "leaving does not remove the remote entry");
buttons[0].IsActiveCount = -1;
Check(!RoomEntryAvailability.Available(buttons[0],rooms[0],false), "object-specific disabled count remains excluded");
buttons[0].IsActiveCount++;
Check(!RoomEntryAvailability.Available(buttons[0],rooms[0],true), "entering does not remove an object-specific lock");
buttons[1].transform.gameObject.activeSelf = false;
Check(!RoomEntryAvailability.Available(buttons[1],rooms[1],false), "unspawned person/object remains excluded");
buttons[3]._image.enabled = false;
Check(!RoomEntryAvailability.Available(buttons[3],rooms[3],false), "disabled image remains excluded");
buttons[4]._image.color = new Color { a = 0 };
Check(!RoomEntryAvailability.Available(buttons[4],rooms[4],false), "transparent object remains excluded");
buttons[5].transform.parent = new Transform { parent = rooms[5].transform, group = new CanvasGroup { alpha = 0 } };
Check(!RoomEntryAvailability.Available(buttons[5],rooms[5],false), "hidden subtree remains excluded");
Check(RoomEntryAvailability.CanExitInspection(true,true,false), "completed inspection permits selecting the next entry");
Check(!RoomEntryAvailability.CanExitInspection(true,true,true), "inspection choices require a model decision");
Check(!RoomEntryAvailability.CanExitInspection(true,false,false), "unfinished inspection remains open");
Check(!RoomEntryAvailability.CanExitInspection(false,true,false), "ordinary dialogue does not expose automatic exit");
buttons[0].IsActiveCount=0;
Check(RoomEntryAvailability.Available(buttons[0],rooms[0],true,true), "current room entries can be offered after the completed inspection");
buttons[0].IsActiveCount=-1;
Check(!RoomEntryAvailability.Available(buttons[0],rooms[0],true,true), "inspection exit preserves additional object restrictions");
var sparsePerson = new UIButton { IsActiveCount = 1 };
Check(RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,false), "semantic entry activates a visible person without sampling their sprite center");
Check(!RoomEntryAvailability.LocalAvailable(sparsePerson,true,true,false), "room story lock remains enforced");
Check(!RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,true), "original click lock remains enforced");
Check(!RoomEntryAvailability.LocalAvailable(sparsePerson,false,false,false), "semantic entry still requires arrival in the room");
sparsePerson.IsActiveCount = 0;
Check(!RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,false), "disabled native button cannot be activated");
sparsePerson.IsActiveCount = 1;sparsePerson._image.visible = false;
Check(!RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,false), "hidden person cannot be activated");
using (var source=typeof(RoomEntryAvailability).Assembly.GetManifestResourceStream("NullRoomDelegate")) {
    var failure=System.Text.Json.JsonDocument.Parse(source!);
    Check(failure.RootElement.GetProperty("snapshot").GetProperty("get_room").ValueKind==System.Text.Json.JsonValueKind.Null,
        "real failing process has a null GetRoom delegate");
    var manager=new IRoomsManager();
    foreach(var key in SemanticPlaces.Names.Keys) manager.Rooms[key]=new ARoom();
    manager.Rooms[ERoom.Entrance].View=new RoomView();
    manager.Rooms.Remove(ERoom.Pantry);
    var bedroom=manager.GetRoom(ERoom.Bedroom)!;
    var tv=new CharacterRoomObjectView { Data=new(),States=new[]{new RoomObjectState(0,false)} };
    bedroom.View.Cast<ARoomView>().CharacterViews=new[]{tv};
    bedroom.View.Cast<ARoomView>()._uiButtons=new[]{tv._button};
    Check(tv.GetRoom==null,"fixture preserves the native default instead of inventing a room callback");
    // Opening the bedroom to interact with its cabinet also enumerates its TV character view.
    var owner=RoomEntryCatalog.InRoom(bedroom).Single().Owner;
    Check(ReferenceEquals(owner,bedroom),"character ownership comes from the original room view");
    Check(RoomEntryAvailability.CanTalk(tv,owner),"bedroom read succeeds with null GetRoom and bound original owner");
    bedroom.KilledCharacters.Add(tv);
    Check(!RoomEntryAvailability.CanTalk(tv,owner),"null GetRoom does not bypass the original death gate");
    bedroom.KilledCharacters.Clear();
    Check(RoomEntryAvailability.CanTalk(tv,owner),"current original death collection is read each time");
    var neighbour=new CharacterRoomObjectView { Data=new(),States=new[]{new RoomObjectState(0,false)} };
    var kitchen=manager.GetRoom(ERoom.Kitchen)!;kitchen.View.Cast<ARoomView>().CharacterViews=new[]{neighbour};kitchen.View.Cast<ARoomView>()._uiButtons=new[]{neighbour._button};
    kitchen.KilledCharacters.Add(neighbour);
    Check(ReferenceEquals(RoomEntryCatalog.InRoom(kitchen).Single().Owner,kitchen),"second callback owner is not inferred from the selected room");
    Check(RoomEntryAvailability.CanTalk(tv,owner),"another room's dead character does not disable the bedroom");
}
var characterOwner = new ARoom();
var character = new CharacterRoomObjectView { Data = new(), SelectedState = 1,
    States = new[] { new RoomObjectState(1,false), new RoomObjectState(4,true), new RoomObjectState(9,true) } };
sparsePerson._image.visible = true;
Check(RoomEntryAvailability.CanTalk(character,characterOwner), "living person can be listed");
Check((RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,false) && RoomEntryAvailability.CanTalk(character,characterOwner)), "living person can be dispatched");
foreach (var pose in new[]{9,4}) {
    character.SelectedState = pose;
    Check(!RoomEntryAvailability.CanTalk(character,characterOwner), "poses explicitly marked CannotInteract are not talk entries");
    Check(!(RoomEntryAvailability.LocalAvailable(sparsePerson,true,false,false) && RoomEntryAvailability.CanTalk(character,characterOwner)), "pose lock after observation prevents dispatch despite active button");
}
character.SelectedState = 1; character._isGigaDisabled = true;
Check(!RoomEntryAvailability.CanTalk(character,characterOwner), "original permanent disable remains enforced");
character._isGigaDisabled = false;character.Data = null;
Check(!RoomEntryAvailability.CanTalk(character,characterOwner), "empty character slot is not an entry");
using (var source=typeof(RoomEntryAvailability).Assembly.GetManifestResourceStream("DeadRoomEntries")) {
    var failures=System.Text.Json.JsonDocument.Parse(source!);
    foreach (var failure in failures.RootElement.GetProperty("cases").EnumerateArray()) {
        var owner=new ARoom();
        // Both real entries passed the former predicate. Do not substitute a made-up corpse pose for that evidence.
        var dead=new CharacterRoomObjectView { Data=new(), SelectedState=1, States=new[]{new RoomObjectState(1,false)} };
        var button=new UIButton { IsActiveCount=1 };
        Check(RoomEntryAvailability.CanTalk(dead,owner), "entry available before death: "+failure.GetProperty("name"));
        owner.KilledCharacters.Add(dead);
        Check(!RoomEntryAvailability.CanTalk(dead,owner), "dead remote entry excluded: "+failure.GetProperty("name"));
        Check(!(RoomEntryAvailability.LocalAvailable(button,true,false,false) && RoomEntryAvailability.CanTalk(dead,owner)), "dead local entry rejected before callback: "+failure.GetProperty("name"));
        int dispatched=0;
        if((RoomEntryAvailability.LocalAvailable(button,true,false,false) && RoomEntryAvailability.CanTalk(dead,owner))) dispatched++;
        Check(dispatched==0, "no no-op dialog is dispatched and no completion wait starts");
        var living=new CharacterRoomObjectView { Data=new(), SelectedState=1, States=new[]{new RoomObjectState(1,false)} };
        Check(RoomEntryAvailability.CanTalk(living,owner), "another living person in the same room remains available");
    }
}
var placeActor = new _Code.Infrastructure.ActionableObjects.AActionableObjectView();
Check(SemanticPlaces.Available(placeActor), "unlocked place can be entered");
Func<bool> destinationReady = () => SemanticPlaces.Available(placeActor);
placeActor._raycastTarget.IsLocked = true;
Check(!destinationReady(), "ray target locked after listing prevents dispatch despite unlocked actor");
var placeManager = new IRoomsManager();
placeManager.Rooms[ERoom.Kitchen] = new ARoom { _linkedActionableObject = placeActor };
placeActor.RoomsManager = placeManager;
UnityEngine.Resources.Objects = new object[]{placeActor};
var placeBindings = new Dictionary<string,ViewBinding>();
Check(!SemanticPlaces.Read(placeBindings).Single().Enabled, "locked destination is not offered as enabled");
placeActor._raycastTarget.IsLocked = false;
Check(placeBindings.Values.Single().Available(), "original unlock restores existing destination binding");
var dialogObject = new _Code.Infrastructure.DialogInteractable { _isOneTime = true };
Check(InteractionCallbackAvailability.Available(dialogObject), "one-time dialogue before first conversation");
Func<bool> dialogReady = () => InteractionCallbackAvailability.Available(dialogObject);
dialogObject._everTalked = true;
Check(!dialogReady(), "one-time callback no-op after conversation is excluded");
dialogObject._isOneTime = false;
Check(dialogReady(), "repeatable dialogue remains available after conversation");
dialogObject._prohibitedTimeOfDay = new[]{1};dialogObject._dayNightController.CurrentTimeOfDay = 1;
Check(!dialogReady(), "prohibited-time dialogue excluded despite true Hard/SoftConditions");
dialogObject._dayNightController.CurrentTimeOfDay = 0;
Check(dialogReady(), "permitted-time dialogue restored");
var boards = new _Code.Infrastructure.WindowBoardsInteractable();
Check(InteractionCallbackAvailability.Available(boards), "unused boards available");
boards._hasAlreadyInteracted = true;
Check(!InteractionCallbackAvailability.Available(boards), "spent boards excluded despite visible unlocked target");
var hole = new _Code.Infrastructure.TheHoleInteractable { _isInteracting=true };
Check(!InteractionCallbackAvailability.Available(hole), "digging callback no-op excluded");
hole._isInteracting = false;
Check(InteractionCallbackAvailability.Available(hole), "finished digging can be selected again");
var cigarette = new _Code.Infrastructure.CigaretteInteractable { _isInteracting=true };
Check(!InteractionCallbackAvailability.Available(cigarette), "busy cigarette callback excluded");
cigarette._isInteracting = false;cigarette._closeUpsController.Consumable.IsAnimating = true;
Check(!InteractionCallbackAvailability.Available(cigarette), "animating consumable callback excluded");
cigarette._closeUpsController.Consumable.IsAnimating = false;
Check(InteractionCallbackAvailability.Available(cigarette), "settled cigarette available");
var phone = new _Code.Infrastructure.PhoneInteractable();
phone._closeUpsController.Phone.IsAnimating = true;
Check(!InteractionCallbackAvailability.Available(phone), "animating phone callback excluded");
phone._closeUpsController.Phone.IsAnimating = false;
Check(InteractionCallbackAvailability.Available(phone), "settled phone available");
var replay=SceneReplay.Run(Check);
if(args.Length==1 && args[0]=="--export-replay") Console.WriteLine("ENTRY_REPLAY:"+System.Text.Json.JsonSerializer.Serialize(replay));
Console.WriteLine($"Room entry lifecycle checks passed: {checks}");

namespace UnityEngine {
    public class GameObject { public bool activeSelf = true; }
    public class Transform {
        public GameObject gameObject = new(); public Transform? parent; public CanvasGroup? group;
        public T? GetComponent<T>() where T:class => group as T;
    }
    public class CanvasGroup { public float alpha = 1; public bool interactable = true; }
    public struct Color { public float a; }
    public class Image { public bool enabled = true; public bool visible = true; public Color color = new() { a = 1 }; }
}
namespace _Code.Rooms {
    public record RoomObjectState(int Name,bool CannotInteract);
    public class CharacterRoomObjectView { private static int nextPointer; public IntPtr Pointer=new(System.Threading.Interlocked.Increment(ref nextPointer));
        public UIButton _button=new(); public T[] GetComponentsInChildren<T>(bool inactive) => new object[]{_button}.OfType<T>().ToArray();
        public object? Data; public bool _isGigaDisabled; public int SelectedState; public RoomObjectState[] States = Array.Empty<RoomObjectState>();
        public Func<ARoom>? GetRoom;
    }
    public class UIButton { private static int nextPointer; public IntPtr Pointer=new(System.Threading.Interlocked.Increment(ref nextPointer)); public string Id="button"; public Transform transform = new(); public Image _image = new(); public int IsActiveCount; public bool IsActive => IsActiveCount >= 1; }
}
namespace _Code.Infrastructure.Rooms {
    public class RoomView { public T Cast<T>() where T:class => (T)(object)this; public T? TryCast<T>() where T:class => this as T; }
    public class RoomDisplayer { public UIButton[] Buttons=Array.Empty<UIButton>(); public bool _isOpened=true,_isBlocked,_areClicksLocked; public T[] GetComponentsInChildren<T>(bool inactive)=>Buttons.OfType<T>().ToArray(); }
    public class ARoomView : RoomView { public UIButton[] _uiButtons=Array.Empty<UIButton>(); public bool HasDialogNow; public Transform transform = new(); public CharacterRoomObjectView[] CharacterViews=Array.Empty<CharacterRoomObjectView>(); }
    public class NativeCharacterList : List<CharacterRoomObjectView> { public new bool Contains(CharacterRoomObjectView value)=>this.Any(row=>row.Pointer==value.Pointer); }
    public class ARoom { public RoomView View=new ARoomView(); public NativeCharacterList KilledCharacters = new(); public _Code.Infrastructure.ActionableObjects.AActionableObjectView? _linkedActionableObject; }
    public enum ERoom { Entrance, Bedroom, BigRoom, Kitchen, Bathroom, Office, Pantry }
    public class IRoomsManager {
        public IntPtr Pointer = new(1); public Dictionary<ERoom,ARoom> Rooms = new();
        public ARoom? GetRoom(ERoom room) => Rooms.GetValueOrDefault(room);
    }
}
namespace Ninah.Native { internal static class Visibility { public static bool Visible(Image image) => image.visible; public static bool Active(object? item) => item != null; } }

namespace UnityEngine {
    public static class Resources {
        public static object[] Objects = Array.Empty<object>();
        public static T[] FindObjectsOfTypeAll<T>() => Objects.OfType<T>().ToArray();
    }
}
namespace _Code.Infrastructure {
    public class AInteractableObject { public T? TryCast<T>() where T:class => this as T; }
    public class DayNight { public int Day; public int CurrentTimeOfDay; }
    public class DialogInteractable : AInteractableObject { public bool _isOneTime, _everTalked; public int[] _prohibitedTimeOfDay=Array.Empty<int>(); public DayNight _dayNightController=new(); }
    public class WindowBoardsInteractable : AInteractableObject { public bool _hasAlreadyInteracted; }
    public class TheHoleInteractable : AInteractableObject { public bool _isInteracting; }
    public class CloseUp { public bool IsAnimating; }
    public class CloseUpsController { public CloseUp Consumable=new(),Phone=new(); }
    public class CigaretteInteractable : AInteractableObject { public bool _isInteracting; public CloseUpsController _closeUpsController=new(); }
    public class PhoneInteractable : AInteractableObject { public CloseUpsController _closeUpsController=new(); }
}
namespace _Code.Infrastructure.ActionableObjects {
    public class RayTarget { public bool IsLocked; }
    public class AActionableObjectView {
        public bool IsLooking, _isLocked, _isAnimating; public bool CanShowHint=true;
        public DayNight DayNightController=new(); public object PlayerService=new(); public RayTarget _raycastTarget=new();
        public int[] ProhibitedDays=Array.Empty<int>(),ProhibitedToUseDaytime=Array.Empty<int>();
        public IRoomsManager? RoomsManager; public int GetInstanceID()=>1; public void Act() { }
    }
}
namespace Ninah.Native {
    public record NativeAction(string Tool,object Args);
    public record TargetDescriptor(string Key,string Text,bool Enabled,NativeAction? NativeAction=null);
    public record ViewBinding(string Key,Func<bool> Available,Action Submit,string Kind,_Code.Infrastructure.ActionableObjects.AActionableObjectView? Actionable=null);
}
