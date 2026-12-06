using System.Text.Json;
using Ninah.Native;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

static class SceneReplay {
    public static object Run(Action<bool,string> check) {
        using var source=typeof(SceneReplay).Assembly.GetManifestResourceStream("NullRoomDelegate");
        var failure=JsonDocument.Parse(source!).RootElement;
        var manager=new IRoomsManager();
        foreach(var key in SemanticPlaces.Names.Keys) manager.Rooms[key]=new ARoom();
        var bedroom=manager.GetRoom(ERoom.Bedroom)!;
        var view=bedroom.View.Cast<ARoomView>();
        var cabinet=new UIButton { Id="cabinet" };
        var tv=new CharacterRoomObjectView { Data=new(),States=new[]{new RoomObjectState(0,false)},
            GetRoom=failure.GetProperty("snapshot").GetProperty("get_room").ValueKind==JsonValueKind.Null ? null : throw new Exception("fixture changed") };
        tv._button.Id="tv";
        view.CharacterViews=new[]{tv};view._uiButtons=new[]{cabinet,tv._button};
        foreach(var button in view._uiButtons) button.transform.parent=view.transform;
        var display=new RoomDisplayer { Buttons=view._uiButtons,_isOpened=false };
        var alias=new CharacterRoomObjectView {Pointer=tv.Pointer,Data=tv.Data,States=tv.States};
        alias._button=new UIButton { Pointer=tv._button.Pointer,Id="tv" };
        view.CharacterViews=new[]{alias};
        display.Buttons=new[]{new UIButton {Pointer=cabinet.Pointer},new UIButton {Pointer=tv._button.Pointer}};
        check(!ReferenceEquals(alias,tv) && alias.Pointer==tv.Pointer,"real IL2CPP shape: distinct wrappers for one native character");
        object Describe(RoomEntry entry,bool local) => new {
            entry_ref="room:"+entry.Button.Id, text=entry.Button.Id=="cabinet"?"床头柜":"TV",
            room="Bedroom",room_name="卧室",action=entry.Person==null?"interact":"talk",
            character_id=entry.Person==null?null:"character_001",
            enabled=local ? entry.Available() : true
        };
        var remote=RoomEntryCatalog.Remote(bedroom,false,false).ToArray();
        check(remote.Length==2,"closed-room production enumeration preserves cabinet and TV with null delegate");
        var before=remote.Select(row=>Describe(row,false)).ToArray();
        display._isOpened=true;
        foreach(var button in view._uiButtons) button.IsActiveCount++;
        var local=RoomEntryCatalog.Local(display,manager).ToArray();
        check(local.All(row=>ReferenceEquals(row.Owner,bedroom)),"local and remote inventory carry the same authoritative owner");
        var unregistered=new UIButton {Id="not-a-room-entry",IsActiveCount=1};
        display.Buttons=display.Buttons.Append(unregistered).ToArray();
        check(RoomEntryCatalog.Local(display,manager).All(row=>row.Button.Pointer!=unregistered.Pointer),"display-only objects do not create a second inventory");
        check(local.Length==2 && local.All(row=>row.Available()),"arrival enumerates every visible sibling, not only the requested cabinet");
        check(tv.GetRoom==null,"enumeration does not repair or populate the original optional delegate");
        var arrived=local.Select(row=>Describe(row,true)).ToArray();
        var tvBinding=local.Single(row=>row.Person?.Pointer==tv.Pointer);
        bedroom.KilledCharacters.Add(tv);
        check(!tvBinding.Available(),"existing production binding rechecks death before dispatch");
        var afterDeath=RoomEntryCatalog.Local(display,manager).ToArray();
        check(afterDeath.Length==1 && afterDeath[0].Button==cabinet,"death removes talk but preserves the unrelated cabinet");
        check(RoomEntryCatalog.Remote(bedroom,true,false).Count()==1,"global refresh also removes the dead sibling");
        var died=afterDeath.Select(row=>Describe(row,true)).ToArray();
        display._areClicksLocked=true;
        check(!afterDeath.Single().Available(),"original room lock invalidates an existing object binding");
        display._areClicksLocked=false;
        check(afterDeath.Single().Available(),"native unlock restores the same binding without index repair");
        using var identitySource=typeof(SceneReplay).Assembly.GetManifestResourceStream("NativeWrapperIdentity");
        var identity=JsonDocument.Parse(identitySource!).RootElement;
        check(identity.GetProperty("person").GetProperty("contains").GetBoolean(),"failure snapshot confirms native character is in its original room");
        var nativePerson=new CharacterRoomObjectView {Pointer=new IntPtr(Convert.ToInt64(identity.GetProperty("person").GetProperty("object").GetString()![2..],16)),Data=new(),States=new[]{new RoomObjectState(0,false)}};
        nativePerson._button.Pointer=new IntPtr(Convert.ToInt64(identity.GetProperty("person").GetProperty("button").GetString()![2..],16));
        var nativeButton=new UIButton {Pointer=nativePerson._button.Pointer,IsActiveCount=1};
        var bigRoom=manager.GetRoom(ERoom.BigRoom)!;var bigView=bigRoom.View.Cast<ARoomView>();
        nativeButton.transform.parent=bigView.transform;bigView._uiButtons=new[]{nativeButton};bigView.CharacterViews=new[]{nativePerson};
        var bigDisplay=new RoomDisplayer {Buttons=new[]{new UIButton {Pointer=nativeButton.Pointer}}};
        var actual=RoomEntryCatalog.Local(bigDisplay,manager).Single();
        check(actual.Person?.Pointer==nativePerson.Pointer && ReferenceEquals(actual.Owner,bigRoom),"real failure graph resolves across different button wrappers without reverse Contains");
        check(actual.Available(),"recorded living resident remains dispatchable");
        var observations=new List<object>();
        using var deathSource=typeof(SceneReplay).Assembly.GetManifestResourceStream("DeadRoomEntries");
        foreach(var fact in JsonDocument.Parse(deathSource!).RootElement.GetProperty("cases").EnumerateArray()) {
            var dead=new CharacterRoomObjectView { Data=new(),States=new[]{new RoomObjectState(0,false)} };
            dead._button.Id=fact.GetProperty("character_id").GetString()!;dead._button.IsActiveCount=1;
            dead._button.transform.parent=view.transform;
            view.CharacterViews=new[]{dead};view._uiButtons=new[]{dead._button};display.Buttons=view._uiButtons;
            bedroom.KilledCharacters.Add(dead);
            check(!RoomEntryCatalog.Remote(bedroom,true,false).Any(),"real dead-person case excluded by full remote enumeration: "+dead._button.Id);
            check(!RoomEntryCatalog.Local(display,manager).Any(),"real dead-person case excluded by full local enumeration: "+dead._button.Id);
            observations.Add(new {character_id=dead._button.Id,remote_count=0,local_count=0});
        }
        return new { source_run=failure.GetProperty("source_run").GetString(),
            boundary="Production room enumeration and availability closures; Unity presentation and time changes are offline stubs, not a full game replay.",
            before,arrived,died,dead_cases=observations };
    }
}
