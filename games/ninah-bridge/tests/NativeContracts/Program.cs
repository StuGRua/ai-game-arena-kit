using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.Emit;
using Ninah.Native;

int checks = 0;
void Check(bool condition, string label) { checks++; if (!condition) throw new Exception(label); }
{
    // Scene assets: controller 5150, item 4496, cockroach 4679; OnItemUsed 18065E8D0, Kill 1806455A0.
        var item = new _Code.Infrastructure.CloseUps.Views.FridgeItemView { ItemType = _Code.Infrastructure.Consumables.EConsumable.Cockroach };
        var cockroach = new _Code.Infrastructure.CloseUps.Views.Cockroach { _fridgeItemView = item };
        var fixtureFridge = new _Code.Infrastructure.CloseUps.Views.FridgeCloseUpView { _cockroach = cockroach };
        var kind = item.ItemType;
        Check(FridgeInteraction.Allowed(kind, 0, false) && !FridgeInteraction.Allowed(kind, 0, true), "live cockroach entry is available and killed cockroach is unavailable");
        bool before = FridgeInteraction.KilledBefore(fixtureFridge, kind);
        bool accepted = fixtureFridge.OnItemUsed(kind, false);
        Check(!accepted && FridgeInteraction.Effect(fixtureFridge, item, kind, accepted, before), "original false return with kill transition completes");
        before = FridgeInteraction.KilledBefore(fixtureFridge, kind);
        accepted = fixtureFridge.OnItemUsed(kind, false);
        Check(!FridgeInteraction.Effect(fixtureFridge, item, kind, accepted, before), "repeated kill is not a new effect");
        cockroach._isKilled = false;
        Check(!FridgeInteraction.Effect(fixtureFridge, item, kind, false, false), "no state transition is not completed");
        cockroach._isKilled = true;
        Check(!FridgeInteraction.Effect(fixtureFridge, new _Code.Infrastructure.CloseUps.Views.FridgeItemView(), kind, false, false), "different item is not credited");
        var beer = _Code.Infrastructure.Consumables.EConsumable.Bobeer;
        Check(!FridgeInteraction.Allowed(beer, 0, false) && FridgeInteraction.Allowed(beer, 1, false), "beer day action gate remains");
        Check(!FridgeInteraction.Effect(fixtureFridge, item, beer, false, false) && FridgeInteraction.Effect(fixtureFridge, item, beer, true, false), "food result remains original return");
        Check(!FridgeInteraction.Allowed(_Code.Infrastructure.Consumables.EConsumable.Pills, 1, false), "unsupported item remains unavailable");
}
if (args.Contains("--fridge-only")) { Console.WriteLine($"Fridge checks passed: {checks}"); return; }
if (args.Length==2 && args[0]=="--host-wiring") {
    using var pe=new PEReader(File.OpenRead(args[1]));var metadata=pe.GetMetadataReader();
    var codes=typeof(OpCodes).GetFields().Where(f=>f.FieldType==typeof(OpCode)).Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(op=>(ushort)op.Value);
    string MethodName(EntityHandle h)=>h.Kind switch {
        HandleKind.MethodDefinition=>metadata.GetString(metadata.GetMethodDefinition((MethodDefinitionHandle)h).Name),
        HandleKind.MemberReference=>metadata.GetString(metadata.GetMemberReference((MemberReferenceHandle)h).Name),
        HandleKind.MethodSpecification=>MethodName(metadata.GetMethodSpecification((MethodSpecificationHandle)h).Method),_=>""};
    List<string> Calls(string method, string typeName = "NativeHost") {
        var type=metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Single(t=>metadata.GetString(t.Name)==typeName);
        var m=type.GetMethods().Select(metadata.GetMethodDefinition).Single(m=>metadata.GetString(m.Name)==method);
        var code=pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes()!;var result=new List<string>();
        for(int i=0;i<code.Length;) {
            ushort value=code[i++];if(value==254)value=(ushort)(0xfe00|code[i++]);var op=codes[value];
            int n=op.OperandType switch {OperandType.InlineNone=>0,OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget=>1,
                OperandType.InlineVar=>2,OperandType.InlineI8 or OperandType.InlineR=>8,OperandType.InlineSwitch=>4+4*BitConverter.ToInt32(code,i),_=>4};
            if(op.OperandType==OperandType.InlineMethod)result.Add(MethodName(MetadataTokens.EntityHandle(BitConverter.ToInt32(code,i))));i+=n;
        }
        return result;
    }
    var calls=Calls("Fault");
    Check(calls.IndexOf("Stop")<calls.IndexOf("Release"),"fault stops admission before releasing input");
    Check(calls.Contains("PublishHealth") && calls.IndexOf("PublishHealth")>calls.IndexOf("Finish"),"actual Fault publishes state after finalizing the unknown action");
    Check(calls.Contains("Flush") && calls.IndexOf("Flush")>calls.IndexOf("PublishHealth"),"actual Fault flushes its current health snapshot");
    Check(!Calls("PublishHealth").Contains("Read"),"fault health publication does not invoke the failed view reader");
    var updateCalls=Calls("Update");
    Check(updateCalls.IndexOf("TryDequeue")>=0 && updateCalls.IndexOf("Expire")>updateCalls.IndexOf("TryDequeue"),
        "compiled Update processes queued heartbeats before checking lease expiry");
    Check(Calls("CaptureFrame").Contains("CompleteCapture") && Calls("CompleteCapture").Contains("SendReply"),
        "compiled capture can deliver available frames without holding an action receipt");
    Check(Calls("FridgeUsing", "Plugin").Contains("KilledBefore"), "compiled fridge prefix captures original state");
    Check(Calls("FridgeUsed", "Plugin").Contains("FridgeUsed"), "compiled fridge postfix forwards to host");
    var fridgeCalls=Calls("FridgeUsed");
    Check(fridgeCalls.Contains("Effect") && fridgeCalls.Contains("Accepted") && fridgeCalls.IndexOf("Effect") < fridgeCalls.IndexOf("Accepted"),
        "compiled host evaluates fridge effect before accepting readback");
    var plugin=metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Single(t=>metadata.GetString(t.Name)=="Plugin");
    var load=plugin.GetMethods().Select(metadata.GetMethodDefinition).Single(m=>metadata.GetString(m.Name)=="Load");
    var loadBytes=pe.GetMethodBody(load.RelativeVirtualAddress).GetILBytes()!;
    var strings=new List<string>();
    for(int i=0;i<loadBytes.Length;) {
        ushort value=loadBytes[i++];if(value==254)value=(ushort)(0xfe00|loadBytes[i++]);var op=codes[value];
        int n=op.OperandType switch {OperandType.InlineNone=>0,OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget=>1,
            OperandType.InlineVar=>2,OperandType.InlineI8 or OperandType.InlineR=>8,OperandType.InlineSwitch=>4+4*BitConverter.ToInt32(loadBytes,i),_=>4};
        if(op.OperandType==OperandType.InlineString)strings.Add(metadata.GetUserString(MetadataTokens.UserStringHandle(BitConverter.ToInt32(loadBytes,i)&0xffffff)));i+=n;
    }
    int onItemUsed=strings.IndexOf("OnItemUsed");
    Check(onItemUsed>=0 && strings.Skip(onItemUsed+1).Take(2).SequenceEqual(new[]{"FridgeUsing","FridgeUsed"}) && Calls("Load","Plugin").Contains("Patch"),
        "compiled plugin registers fridge prefix and postfix");
    Console.WriteLine($"Native host binary wiring checks passed: {checks}");return;
}
if (args.Contains("--ui-cache-only")) {
    var cache=new UiTextCache();
    cache.Remember("zh","fullscreen_settings_ExclusiveFullScreen","独占全屏");
    cache.Remember("en","fullscreen_settings_ExclusiveFullScreen","Exclusive fullscreen");
    Check(cache.TryGet("zh","fullscreen_settings_ExclusiveFullScreen",out var zh)&&zh=="独占全屏","Original Chinese text survives without Unity assets");
    Check(cache.TryGet("en","fullscreen_settings_ExclusiveFullScreen",out var en)&&en=="Exclusive fullscreen","Locale keys remain separate");
    Check(!cache.TryGet("zh","unseen",out _),"Unseen keys remain original lookups");
    Check(!cache.TryGet("ru","fullscreen_settings_ExclusiveFullScreen",out _),"Unseen locale remains original lookup");
    Check(UiTextCache.IsScreenLabel("fullscreen_settings_ExclusiveFullScreen"),"Known screen setting label is cacheable");
    Check(!UiTextCache.IsScreenLabel("dynamic_ui_text"),"Other UI text is not cached");
    Console.WriteLine($"UI cache checks passed: {checks}");return;
}
if (args.Contains("--diagnostics-only")) {
    string directory=Path.Combine(Directory.GetCurrentDirectory(),"runtime","verification","ninah-health-"+Guid.NewGuid());Directory.CreateDirectory(directory);
    try {
        using(var health=new BridgeDiagnostics(directory)) {
            health.Publish(new {pid=123,frame=42,observation_id="fixture:9",in_flight="fixture-action"});
            health.Stage("fixture.blocked");
            Thread.Sleep(1200);
            using var json=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"bridge-health.json")));
            Check(json.RootElement.GetProperty("stage").GetString()=="fixture.blocked","Background writer preserves stage while main loop is blocked");
            Check(json.RootElement.GetProperty("state").GetProperty("frame").GetInt32()==42,"No fake new frame while loop blocked");
            long observationAt=json.RootElement.GetProperty("state_utc_ms").GetInt64();
            Thread.Sleep(20);
            var faultConnection=new ConnectionLifecycle();
            faultConnection.Attach("controller",123,456,0,0,(_,_)=>true);
            faultConnection.Stop();
            bool rejectedSuspend=false;
            try { faultConnection.Require("controller",1); } catch(InvalidOperationException error) { rejectedSuspend=error.Message=="RUN_STOPPED"; }
            Check(rejectedSuspend,"real fault state reproduces the former suspend rejection");
            faultConnection.RequireStop("controller",1);
            health.Publish(new {frame=42,observation_id="fixture:9",observation_utc_ms=observationAt,
                connection=faultConnection.Snapshot(),failed=true,failure="Sequence contains no matching element",
                in_flight=(string?)null,unresolved_action="fixture-action",input_active=false});
            health.Stage("fault");health.Flush();
            using var fault=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"bridge-health.json")));
            long faultAt=fault.RootElement.GetProperty("state_utc_ms").GetInt64();
            Check(faultAt>observationAt,"control state update has its own time, independent from last good observation");
            var state=fault.RootElement.GetProperty("state");
            Check(state.GetProperty("failed").GetBoolean() && state.GetProperty("connection").GetProperty("state").GetString()=="stopped",
                "fault health identifies stopped control state instead of former running state");
            Check(state.GetProperty("in_flight").ValueKind==System.Text.Json.JsonValueKind.Null && state.GetProperty("unresolved_action").GetString()=="fixture-action",
                "finished unknown action stays unresolved but is no longer in flight");
            Thread.Sleep(20);health.Flush();
            using var later=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"bridge-health.json")));
            Check(later.RootElement.GetProperty("state_utc_ms").GetInt64()==faultAt && later.RootElement.GetProperty("utc_ms").GetInt64()>faultAt,
                "timer/file refresh cannot manufacture a newer control snapshot");
            Check(later.RootElement.GetProperty("state").GetProperty("observation_utc_ms").GetInt64()==observationAt,
                "last successful observation retains its old timestamp after failure");
        }
        Console.WriteLine($"Bridge diagnostic checks passed: {checks}");
    } finally {Directory.Delete(directory,true);}
    return;
}
if (args.Contains("--ending-only")) {
    var ending=new EndingCompletion();
    ending.Begin(true);ending.Observe(true,false);Check(!ending.EndedEvent,"Presentation alone is not an Ended event");
    ending.End(false);Check(ending.EndedEvent,"Record the original event");
    ending.Begin(false);Check(!ending.EndedEvent,"New playback clears previous event");
    ending.Observe(true,true);ending.End(false);
    Check(System.Text.Json.JsonSerializer.Serialize(ending.Snapshot).Contains("\"original_skip_flag_seen\":true"),"Retain a skip after original flag reset");
    Console.WriteLine($"Ending event checks passed: {checks}");return;
}
if (args.Contains("--scene-exit-only")) {
    Check(DirectInteractionPolicy.SceneExited(true, false, -3602, -602), "Unloaded special scene and settled house confirm exit");
    Check(!DirectInteractionPolicy.SceneExited(false, false, -3602, -602), "Transition is not completion");
    Check(!DirectInteractionPolicy.SceneExited(true, true, -3602, -602), "New camera with old scene loaded is not exit");
    Check(!DirectInteractionPolicy.SceneExited(true, false, -3602, -3602), "Same scene is not an exit");
    Console.WriteLine($"Scene exit checks passed: {checks}");
    return;
}
static StateDescription State(string epoch = "scene-1", bool enabled = true, float x = .1f) => new(
    epoch, "choice", new() { new TextBlock("dialogue", "当前可见对白", true) },
    new() { new TargetDescriptor("internal-instance-7", "选择", enabled, new[] { x, .1f, .2f, .1f }) },
    new(), false, false);
if (args.Contains("--reveal-only")) {
    Check(IdentityRevealPolicy.Evaluate(true,true,true,true,true,9,11,10)=="human", "Visible MakeCorpse Bags denotes human");
    Check(IdentityRevealPolicy.Evaluate(true,true,true,true,true,4,11,10)=="visitor", "Visible MakeCorpse Corpse denotes visitor");
    for(int revealCondition=0;revealCondition<5;revealCondition++) {
        var flags=new[]{true,true,true,true,true};flags[revealCondition]=false;
        Check(IdentityRevealPolicy.Evaluate(flags[0],flags[1],flags[2],flags[3],flags[4],9,11,10)==null,"Each perception/causality prerequisite is required");
    }
    Check(IdentityRevealPolicy.Evaluate(true,true,true,true,true,9,10,10)==null,"State mutation is not yet a rendered frame");
    Check(IdentityRevealPolicy.Evaluate(true,true,true,true,true,1,11,10)==null,"A non-result pose does not reveal identity");
    Console.WriteLine($"Reveal gate checks passed: {checks}");return;
}
if (args.Contains("--persons-only")) {
    var people = new PersonRegistry();
    Check(people.Known(999) == null, "Membership reads must not allocate identities for unseen people");
    Check(people.Label("character_999") == null, "Unseen labels cannot allocate identities");
    Check(CharacterLabels.For(5)=="高低肩" && CharacterLabels.For(10)=="苍白男", "Anxiety and SuperFake must not be confused");
    Check(CharacterLabels.For(44)=="妈宝男" && CharacterLabels.For(56)=="矿工" && CharacterLabels.For(63)=="晒黑男" && CharacterLabels.For(33)=="坏疽男", "Approved labels stay fixed");
    Check(CharacterLabels.For(0)==null, "Sanya remains unbound");
    var a = people.Encounter(47);
    var b = people.Encounter(12);
    Check(a == "character_001" && b == "character_002", "Encounter order must hide original character enum values");
    Check(people.Encounter(47) == a && people.Encounter(12) == b, "Re-encounter must preserve identity");
    Check(people.Known(47) == a && people.Known(999) == null, "Known lookup must retain encounter identity without inventing another");
    var ledger = new StateLedger("persons-run");
    var room = State("room-a") with { Targets = new() { new TargetDescriptor("seat-1", "人物001", true, PersonId: a) } };
    var old = ledger.Capture(room);
    var moved = ledger.Capture(room with { Epoch = "room-b", Targets = new() { new TargetDescriptor("new-view", "人物001", true, PersonId: people.Encounter(47)) } });
    Check(old.targets[0].character_id == moved.targets[0].character_id && old.targets[0].id != moved.targets[0].id, "New view and action token must preserve person identity");
    var replaced = ledger.Capture(room with { Targets = new() { new TargetDescriptor("seat-1", "人物002", true, PersonId: b) } });
    Check(replaced.targets[0].character_id != old.targets[0].character_id, "A reused seat must not reuse a person ID");
    var dialog = ledger.Capture(State() with { PersonId = a, Options = new() { new TargetDescriptor("answer", "检查", true, PersonId: a) } });
    Check(dialog.character_id == a && dialog.options[0].character_id == a, "Dialogue and choices must retain person identity");
    ledger.Suspend(); ledger.Resume();
    Check(people.Encounter(47) == a, "Controller reconnect must not reset the game-session registry");
    Check(new PersonRegistry().Encounter(12) == "character_001", "A new game must have its own encounter order");
    Console.WriteLine($"Person identity checks passed: {checks}");
    return;
}
var gate = new StateLedger("test-run");
var first = gate.Capture(State());
var shifted = gate.Capture(State(x: .2f));
Check(first.id == shifted.id, "Moving pixels must not replace unchanged semantic choice tokens");
Check(shifted.options[0].bounds![0] == .2f, "Fresh observation must use current bounds");
Check(!shifted.options[0].id.Contains("internal-instance"), "Native object identity must not be exposed");
var captionGate = new StateLedger("captions");
var captionState = State();
var captionBefore = captionGate.Capture(captionState);
var captionAfter = captionGate.Capture(captionState with { Texts = new() {
    new TextBlock("dialogue", "当前可见对白", true), new TextBlock("subtitle", "今晚没有访客了。", true) } });
Check(captionBefore.id == captionAfter.id, "Transient captions must not invalidate unchanged action bindings");
Check(captionAfter.texts.Count == 2, "Current captions must still be returned to the observer");
var sceneChanged = gate.Capture(State("scene-2"));
Check(sceneChanged.id != first.id, "Scene change must invalidate old observation");
var stale = gate.Admit("stale", "s1", first.id, first.options[0].id, out _);
Check(stale?.reason == "STALE_OBSERVATION", "Stale selection must be rejected");
var admitted = gate.Admit("one", "s2", sceneChanged.id, sceneChanged.options[0].id, out var binding);
Check(admitted == null && binding == "internal-instance-7", "Admitted selection must resolve exactly one native binding");
Check(gate.Admit("one", "s2", sceneChanged.id, sceneChanged.options[0].id, out _)?.reason == "ACTION_IN_FLIGHT", "In-flight duplicate must not execute");
gate.Finish(new NativeResult(true, "completed", "one"));
Check(gate.Admit("one", "s2", sceneChanged.id, sceneChanged.options[0].id, out _)?.execution == "completed", "Completed duplicate must reuse receipt");
Check(gate.Admit("one", "changed", sceneChanged.id, sceneChanged.options[0].id, out _)?.reason == "ACTION_ID_REUSED", "Different request cannot reuse action id");
var disabled = gate.Capture(State("scene-2", false));
Check(gate.Admit("disabled", "s3", disabled.id, disabled.options[0].id, out _)?.reason == "TARGET_UNAVAILABLE", "Disabled choice cannot resolve a token");
var enabledAgain = gate.Capture(State("scene-2"));
Check(gate.Admit("uncertain", "s4", enabledAgain.id, enabledAgain.options[0].id, out _) == null, "Unknown test admission");
gate.Finish(new NativeResult(false, "unknown", "uncertain", "NO_CONFIRMED_READBACK"));
Check(gate.Suspended && !gate.Stopped, "Unknown result must suspend admission without pretending the game ended");
Check(gate.Admit("later", "s5", enabledAgain.id, enabledAgain.options[0].id, out _)?.reason == "RUN_SUSPENDED", "Suspended gate must reject future actions");
try { gate.Resume(); throw new Exception("Unknown action resumed"); }
catch (InvalidOperationException error) { Check(error.Message == "ACTION_RECONCILIATION_REQUIRED", "Unknown native effects remain blocked"); }
var recoverable = new StateLedger("recoverable");
var oldView = recoverable.Capture(State());
recoverable.Admit("completed-before-disconnect", "signature", oldView.id, oldView.options[0].id, out _);
recoverable.Finish(new NativeResult(true, "completed", "completed-before-disconnect"));
recoverable.Suspend(); recoverable.Resume();
var freshView = recoverable.Capture(State());
Check(freshView.id != oldView.id, "Reconnection invalidates old observations even when the world looks unchanged");
Check(recoverable.Admit("completed-before-disconnect", "signature", oldView.id, oldView.options[0].id, out _)?.execution == "completed",
    "Completed actions retain their original receipt across reconnection");
Check(recoverable.Admit("stale-after-reconnect", "new", oldView.id, oldView.options[0].id, out _)?.reason == "STALE_OBSERVATION",
    "Old observation tokens cannot create a new action after reconnect");
var connection = new ConnectionLifecycle(10);
connection.Attach("owner-one", 10, 100, 0, 0, (_, _) => false);
Check(connection.Snapshot().state == "running" && connection.Generation == 1, "First controller obtains an exclusive generation");
try { connection.Attach("owner-two", 11, 101, 1, 1, (_, _) => true); throw new Exception("Double writer admitted"); }
catch (InvalidOperationException error) { Check(error.Message == "CONTROLLER_STILL_ACTIVE", "Live writer cannot be stolen"); }
Check(connection.Expire(11, (_, _) => true) && connection.State == "suspended", "Heartbeat loss suspends the bridge");
try { connection.Attach("owner-two", 11, 101, 1, 12, (_, _) => true); throw new Exception("Live stale writer stolen"); }
catch (InvalidOperationException error) { Check(error.Message == "CONTROLLER_STILL_ACTIVE", "Lease expiry does not prove the old process exited"); }
connection.Attach("owner-two", 11, 101, 1, 12, (_, _) => false);
try { connection.Require("owner-one", 1); throw new Exception("Stale owner accepted"); }
catch (InvalidOperationException error) { Check(error.Message == "CONTROLLER_BINDING_MISMATCH", "Old controller generation is rejected"); }
connection.Heartbeat("owner-two", 2, 13);
Check(!connection.Expire(20, (_, _) => true), "Valid heartbeats keep the same lease");
connection.Suspend("recording_failed", true);
connection.RequireStop("owner-two", 2);
Check(connection.State == "suspended", "The latest released controller may still formally end its suspended run");
try { connection.RequireStop("owner-one", 1); throw new Exception("Stale finalizer accepted"); }
catch (InvalidOperationException error) { Check(error.Message == "CONTROLLER_BINDING_MISMATCH", "Old controller cannot end a later generation"); }
connection.Attach("owner-three", 12, 102, 2, 21, (_, _) => true);
Check(connection.Generation == 3, "Explicit handoff permits another connection without resetting generations");
var defaultLease = new ConnectionLifecycle();
defaultLease.Attach("owner-default", 14, 104, 0, 100, (_, _) => true);
Check(!defaultLease.Expire(124, (_, _) => true) && defaultLease.Expire(125, (_, _) => true),
    "Default ConnectionLifecycle keeps lease alive until 25s");
connection.Stop(); recoverable.Stop();
try { connection.Attach("owner-four", 13, 103, 3, 22, (_, _) => false); throw new Exception("Terminal connection resumed"); }
catch (InvalidOperationException error) { Check(error.Message == "RUN_PERMANENTLY_STOPPED", "Formal ending cannot be resumed"); }
try { recoverable.Resume(); throw new Exception("Terminal ledger resumed"); }
catch (InvalidOperationException error) { Check(error.Message == "RUN_PERMANENTLY_STOPPED", "Formal ledger ending stays permanent"); }
var readback = new ActionReadback("choose", "choose", 1, 0);
Check(readback.Poll(2, true, false, 1, false) == null, "A changed view without native acceptance is not success");
readback.Accepted();
Check(readback.Poll(2, false, false, 2, false) == null, "Held input is not completed");
Check(readback.Poll(2, true, false, 3, false)?.execution == "completed", "Native acceptance and changed view confirm completion");
var delayedChoice = new ActionReadback("delayed-choice", "choose", 627, 0);
var delayedHighlight = new ChoiceHighlight();
delayedHighlight.Begin(300, 0);
Check(delayedHighlight.Due(4.01), "A delayed frame still submits the highlighted choice");
delayedChoice.BeginReadback(4.01);
delayedChoice.Accepted();
Check(delayedChoice.Poll(628, false, false, 8.02, false) == null,
    "The first changed frame after delayed submission must have time to settle");
Check(delayedChoice.Poll(628, true, false, 12.03, false)?.execution == "completed",
    "The next frame confirms the accepted choice once the changed view is stable");
Check(delayedChoice.Poll(627, true, false, 12.03, false)?.reason == "READBACK_NOT_CONFIRMED",
    "A delayed choice still times out without a changed view");
var timed = new ActionReadback("timed", "interact", 1, 0);
timed.Accepted();
Check(timed.Poll(1, true, false, 9, false)?.execution == "unknown", "No readback is uncertain, never success");
var transition = new ActionReadback("go-to", "go_to", 10, 0);
transition.Accepted();
Check(transition.Poll(10, false, false, 4.01, false, transitionInProgress: true) == null &&
    transition.Poll(10, false, false, 8.02, false, transitionInProgress: true) == null &&
    transition.Poll(11, false, false, 12.03, false, transitionInProgress: false) == null &&
    transition.Poll(11, true, false, 16.04, false, transitionInProgress: false)?.execution == "completed",
    "Slow-frame transitions latch a 20s readback window until the destination settles");
var stuckTransition = new ActionReadback("stuck-go-to", "go_to", 10, 0);
stuckTransition.Accepted();
Check(stuckTransition.Poll(10, false, false, 4.01, false, transitionInProgress: true) == null &&
    stuckTransition.Poll(10, false, false, 19.9, false, transitionInProgress: true) == null &&
    stuckTransition.Poll(10, false, false, 20.0, false, transitionInProgress: true)?.reason == "READBACK_NOT_CONFIRMED",
    "A stuck transition expires at 20s even when transitionInProgress stays active");
var shiftedTransition = new ActionReadback("shifted-choice", "choose", 10, 0);
shiftedTransition.BeginReadback(4.01);
shiftedTransition.Accepted();
Check(shiftedTransition.Poll(10, false, false, 20.0, false, transitionInProgress: true) == null &&
    shiftedTransition.Poll(10, false, false, 24.01, false, transitionInProgress: true)?.reason == "READBACK_NOT_CONFIRMED",
    "BeginReadback shifts the 20s transition deadline to submission time");
var longTransition = new ActionReadback("seq", "sequence", 10, 0, timeoutSeconds: 30);
longTransition.Accepted();
Check(longTransition.Poll(10, false, false, 25.0, false, transitionInProgress: true) == null &&
    longTransition.Poll(10, false, false, 30.0, false, transitionInProgress: true)?.reason == "READBACK_NOT_CONFIRMED",
    "Actions with a 30s readback window retain 30s when transitionInProgress is observed");
var effect = new ActionReadback("use", "interact", 1, 0);
Check(effect.Poll(1, true, false, 1, false, true) == null, "Effect receipt still requires the original handler's acceptance");
effect.Accepted();
Check(effect.Poll(1, true, false, 1, false, true)?.reason == "ORIGINAL_EFFECT_CONFIRMED", "Original consumable result can confirm an effect without changing control tokens");
var move = new ActionReadback("move", "move", 1, 0);
move.Accepted();
Check(move.Poll(1, true, false, 1, false)?.reason == "NO_VISIBLE_MOTION", "No camera motion must not be labelled movement");
Check(move.Poll(1, true, true, 1, true)?.execution == "unknown", "Disconnected caller takes precedence over success");

var dayTransition = new DayTransitionGate();
Check(DialogueAdvance.CanContinue(true, false, true, 0),
    "A visible photo waiting on an empty Yarn line must offer the original advance/return action");
Check(!DialogueAdvance.CanContinue(false, false, true, 0),
    "A picture without a pending Yarn line must not invent an advance action");
Check(!DialogueAdvance.CanContinue(true, false, true, 1),
    "An inspection with a choice must not bypass that choice");
Check(!DialogueAdvance.CanContinue(true, false, false, 0),
    "An invisible empty line outside inspection must retain the existing wait behavior");
Check(DialogueAdvance.CanContinue(true, true, false, 0),
    "Visible dialogue with a pending line still advances normally");
Check(!DialogueAdvance.CanContinue(false, true, false, 0),
    "Stale visible dialogue without a pending line must not advance");
var fridge = State() with { Phase = "menu", Options = new(),
    Targets = new() { new TargetDescriptor("fridge-item", "查看可见物品", true) }, CanBack = true };
Check(dayTransition.Project(fridge, false) == fridge,
    "Opening a closeup without an accepted day change must retain its items and return action");
Check(!dayTransition.Begin(0, 0), "A refused sleep request must not arm the transition gate");
Check(dayTransition.Project(fridge, false) == fridge, "Refused sleep must not suppress the current view");
Check(dayTransition.Begin(0, 1), "An actual time-of-day change starts waiting for the native transition");
var sleeping = dayTransition.Project(fridge, false);
Check(sleeping.Phase == "transition" && sleeping.Targets.Count == 0 && sleeping.Options.Count == 0 &&
    sleeping.Places!.Count == 0 && !sleeping.CanBack && !sleeping.CanContinue,
    "An accepted sleep must not expose underlying room or closeup controls before native completion");
Check(dayTransition.Project(State(), false).Phase == "choice" && dayTransition.Waiting,
    "A choice during sleep remains available without falsely completing the transition");
Check(dayTransition.Project(fridge, false).Phase == "transition",
    "Closing an intermediate choice does not release underlying room controls early");
var inspected = State() with { Phase = "inspection", CanContinue = true, CanBack = true };
Check(dayTransition.Project(inspected, false) == inspected, "Visible inspection during sleep remains available");
var emptyView = State() with { Phase = "inspection", CanContinue = false, CanBack = true,
    Flow = new NativeFlow("end", can_auto_return: true) };
Check(dayTransition.Project(emptyView, false).Flow?.can_auto_return == false,
    "A stale automatic-return hint must not leave the room while sleep is still active");
Check(!dayTransition.Begin(1, 1) && dayTransition.Waiting, "A refused duplicate must not clear an active transition");
Check(dayTransition.Project(fridge, true) == fridge && !dayTransition.Waiting,
    "Native CanLeaveRooms completion releases the current actual view");
Check(dayTransition.Project(fridge, false) == fridge, "Later closeups do not re-arm a completed sleep");

string Encode(string op, string id = "request-1") => System.Text.Json.JsonSerializer.Serialize(new {
    protocol = 2, run_id = "test-run", request_id = id, op, args = new { }, action_id = "test-action",
});
var inventory = new VisibleInventory();
inventory.Sync(new() { new(1, 0), new(2, 0), new(3, 100) });
Check(inventory.NextKind == 0, "The visible inventory starts with an uninspected kind");
inventory.Remember(0, new InventoryHint("波伯黑啤", new() { new TextBlock("label", "???", true) }));
Check(inventory.NextKind == 100, "Identical visible items share one rendered inspection");
inventory.Remember(100, new InventoryHint("当前物品", new()));
Check(inventory.NextKind == null, "A completed catalog requires no extra inspection turn");
inventory.Sync(new() { new(2, 0), new(3, 100) });
Check(inventory.Items.Count == 2 && inventory.NextKind == 0, "Item removal refreshes both visible counts and effect hints");
inventory.Remember(0, new InventoryHint("波伯黑啤", new()));
inventory.Invalidate();
Check(inventory.NextKind == 0, "An item effect invalidates knowledge even before the view objects change");
inventory.Clear();
Check(inventory.Items.Count == 0 && inventory.NextKind == null, "Leaving the view does not expose stale inventory");
var parsed = NativeRequest.Parse(Encode("observe"), "test-run");
parsed.RequireArguments();
Check(parsed.op == "observe", "Strict wire parses valid request");
bool Invalid(Action action) { try { action(); return false; } catch { return true; } }
Check(Invalid(() => NativeRequest.Parse(Encode("observe"), "wrong-run")), "Wrong run cannot enter native queue");
Check(Invalid(() => NativeRequest.Parse(Encode("observe").Replace("\"op\":", "\"op\":\"observe\",\"op\":"), "test-run")),
    "Duplicate wire keys cannot enter native queue");
Check(Invalid(() => parsed.RequireArguments("observation_id")), "Missing action argument rejected");
var highlight = new ChoiceHighlight();
Check(!highlight.Active && !highlight.Due(0), "No highlight window is scheduled by default");
highlight.Begin(1000, 10);
Check(highlight.Active && !highlight.Due(10.9) && highlight.Due(11), "Choice highlight holds its full window before submit");
highlight.Clear();
Check(!highlight.Active, "Cleared highlight cannot submit later");
Check(Invalid(() => highlight.Begin(0, 0)) && Invalid(() => highlight.Begin(5001, 0)), "Highlight window is bounded");
string EncodeArgs(string op, object args) => System.Text.Json.JsonSerializer.Serialize(new {
    protocol = 2, run_id = "test-run", request_id = "args-request", op, args, action_id = "args-action",
});
var chooseRequest = NativeRequest.Parse(EncodeArgs("choose",
    new { observation_id = "obs-1", option_id = "option-1", highlight_ms = 900 }), "test-run");
Check(chooseRequest.HasArgument("highlight_ms") &&
    chooseRequest.IntArgument("highlight_ms", 0, 5000) == 900, "Controller highlight window crosses the native wire");
Check(Invalid(() => NativeRequest.Parse(EncodeArgs("choose",
    new { observation_id = "obs-1", option_id = "option-1", highlight_ms = 5001 }), "test-run").IntArgument("highlight_ms", 0, 5000)),
    "Out-of-range highlight window cannot reach the native submit path");

async Task<RequestEnvelope> Next(System.Collections.Concurrent.ConcurrentQueue<RequestEnvelope> queue) {
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    while (true) {
        if (queue.TryDequeue(out var item)) return item;
        await Task.Delay(5, deadline.Token);
    }
}
async Task WaitUntil(Func<bool> predicate) {
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    while (!predicate()) await Task.Delay(5, deadline.Token);
}
string pipeName = "ninah-v2-contract-" + Guid.NewGuid();
var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
await using (var endpoint = new PipeEndpoint(pipeName, "test-run", errors.Enqueue)) {
    endpoint.Start();
    async Task<System.IO.Pipes.NamedPipeClientStream> Connect(string op, string id) {
        var stream = new System.IO.Pipes.NamedPipeClientStream(".", pipeName, System.IO.Pipes.PipeDirection.InOut,
            System.IO.Pipes.PipeOptions.Asynchronous);
        await stream.ConnectAsync(3000);
        await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(Encode(op, id) + "\n"));
        await stream.FlushAsync();
        return stream;
    }
    using var actionClient = await Connect("choose", "action-request");
    var actionEnvelope = await Next(endpoint.Commands);
    using var stopClient = await Connect("stop", "stop-request");
    var stopEnvelope = await Next(endpoint.Controls);
    Check(actionEnvelope.Request.op == "choose" && stopEnvelope.Request.op == "stop",
        "Stop enters the independent control queue while an action awaits completion");
    Check(!actionEnvelope.Completion.Task.IsCompleted, "Action still pending while stop is handled");
    stopEnvelope.Completion.SetResult(new WireReply(2, "test-run", "stop-request",
        new NativeResult(true, "completed", reason: "INPUT_RELEASED"), enabledAgain, new()));
    using var reader = new StreamReader(stopClient, System.Text.Encoding.UTF8, false, 1024, true);
    var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3));
    Check(line != null && line.Contains("\"request_id\":\"stop-request\""), "Stop reply echoes request id");
    actionClient.Dispose();
    await WaitUntil(() => actionEnvelope.Abandoned);
    Check(actionEnvelope.Abandoned, "Disconnected queued action is marked abandoned before dispatch");
    for (int i = 0; i < 20; i++) {
        using var client = await Connect("observe", "read-" + i);
        var envelope = await Next(endpoint.Commands);
        envelope.Completion.SetResult(new WireReply(2, "test-run", envelope.Request.request_id,
            new NativeResult(true, "observed"), enabledAgain, new()));
        using var response = new StreamReader(client);
        Check(await response.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)) != null, "Pipe slot is reusable");
    }
    var burstClients = new List<System.IO.Pipes.NamedPipeClientStream>();
    var burstEnvelopes = new List<RequestEnvelope>();
    try {
        for (int i = 0; i < 6; i++) {
            burstClients.Add(await Connect("observe", "burst-" + i));
            burstEnvelopes.Add(await Next(endpoint.Commands));
        }
        Check(burstEnvelopes.Count == 6, "PipeEndpoint admits 6 concurrent active clients without blocking on the old 4-slot limit");
        foreach (var envelope in burstEnvelopes)
            envelope.Completion.SetResult(new WireReply(2, "test-run", envelope.Request.request_id,
                new NativeResult(true, "observed"), enabledAgain, new()));
        foreach (var client in burstClients) {
            using var response = new StreamReader(client);
            Check(await response.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)) != null, "Concurrent pipe slot delivers reply");
        }
    } finally {
        foreach (var client in burstClients) client.Dispose();
    }
    using var unfinished = await Connect("observe", "dispose-pending");
    var pending = await Next(endpoint.Commands);
    unfinished.Dispose();
    await WaitUntil(() => pending.Abandoned);
    for (int i = 0; i < 64; i++) {
        using var peer = new System.IO.Pipes.NamedPipeClientStream(".", pipeName, System.IO.Pipes.PipeDirection.InOut,
            System.IO.Pipes.PipeOptions.Asynchronous);
        await peer.ConnectAsync(3000);
    }
    using var statusClient = await Connect("status", "after-peer-disconnects");
    var statusEnvelope = await Next(endpoint.Controls);
    statusEnvelope.Completion.SetResult(new WireReply(2, "test-run", "after-peer-disconnects",
        new NativeResult(true, "observed"), enabledAgain, new()));
    using var statusReader = new StreamReader(statusClient);
    Check((await statusReader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3)))?.Contains("after-peer-disconnects") == true,
        "Peers closing during connection setup do not retire the status listener");
}
Check(errors.All(line => line.StartsWith("PIPE_CONNECTION_CLOSED:") || line.StartsWith("PIPE_ACCEPT_PEER_CLOSED:")),
    "Disconnect and disposal only report per-connection closures");
var captureSchedule = new CaptureSchedule(10, true);
Check(captureSchedule.Due(10) == 0, "Inspection starts with current rendered frame");
captureSchedule.Sampled(10);
Check(captureSchedule.Due(10.1) == null, "Inspection does not duplicate the same frame immediately");
Check(captureSchedule.Due(10.5) == 500, "Late frame records actual elapsed sample time");
captureSchedule.Sampled(10.5);
Check(captureSchedule.Due(10.5) == null, "Late frame cannot be reused to fill missed sample slots");
for (int i = 0; i < 6; i++) captureSchedule.Sampled(11 + i * .25);
Check(captureSchedule.Complete, "Inspection completes after eight distinct scheduled frames");
Check(CaptureSchedule.DeadlineSeconds(false, 1750) == 16 &&
    CaptureSchedule.DeadlineSeconds(true, 1750) == 14 &&
    CaptureSchedule.DeadlineSeconds(true, 10000) == 18,
    "Capture deadlines accommodate 4s frame throttling without hitting pipe timeout");
var still = new CaptureSchedule(0, false);
still.Sampled(0);
Check(still.Complete, "Ordinary observation captures one frame");
var longerInspection = new CaptureSchedule(0, true, 3500);
for (int i = 0; i < 16; i++) longerInspection.Sampled(i * .25);
Check(longerInspection.Complete && longerInspection.Samples == 16,
    "A configured longer visual cycle is sampled beyond the old 1.75 second window with at most sixteen distinct frames");
var retained = new InspectionFrames();
MediaReference EntryFrame(int index) => new("entry-" + index, "entry.png", "image/png", 1, new string('a', 64),
    1, 1, index * 250, "inspection-old", "inspection", 10000 + index * 260);
retained.Update("inspection-a");
retained.Remember("inspection-a", Enumerable.Range(0, 16).Select(EntryFrame).ToList());
retained.Update("inspection-a");
var lateFrames = retained.WithCurrent(EntryFrame(20) with { id = "fresh", observation_id = "inspection-new" });
Check(lateFrames.Count == 17 && lateFrames[0].id == "entry-0" && lateFrames[^1].id == "fresh",
    "A delayed request preserves the entire initial series and adds a fresh current frame");
Check(lateFrames[0].origin == "inspection_entry" && lateFrames[^1].origin == "current" &&
    lateFrames[^1].sample_ms == 5200 && lateFrames[^1].captured_ms == 15200,
    "Retained frames and latest frame keep distinct origins, original observations and real capture times");
retained.Remember("inspection-a", new() { EntryFrame(25) });
Check(retained.WithCurrent(EntryFrame(30))[0].id == "entry-0", "Repeated observation does not overwrite a one-shot entry series");
retained.Update(null);
retained.Remember("inspection-a", new() { EntryFrame(0) });
Check(!retained.Available("inspection-a"), "Leaving inspection invalidates entry frames and rejects a late old capture");
retained.Update("inspection-b");
Check(!retained.Available("inspection-b") && !retained.Available("inspection-a"), "A new inspection cannot retrieve another inspection's images");
string settingsRoot = Path.Combine(Path.GetTempPath(), "ninah-settings-" + Guid.NewGuid());
Directory.CreateDirectory(settingsRoot);
try {
    string launchPath = Path.Combine(settingsRoot, "launch.json");
    string game = Path.Combine(settingsRoot, "game");
    string saves = Path.Combine(settingsRoot, "isolated-saves");
    void WriteLaunch(string runId = "fixture", string start = "fresh_new_game", string? checkpoint = null, string? gamePath = null) {
        File.WriteAllText(launchPath, System.Text.Json.JsonSerializer.Serialize(new {
            run_id = runId, start_kind = start, checkpoint, game_directory = gamePath ?? game, persistent_data_directory = saves
        }));
    }
    WriteLaunch();
    var settings = RunSettings.Load(launchPath);
    Check(settings.RunId == "fixture" && settings.PipeName == "ninah-v2-fixture" &&
        settings.Directory == settingsRoot && settings.GameDirectory == game && settings.PersistentDataDirectory == saves,
        "Standalone launch binds the game, save location and pipe to the explicit session");
    WriteLaunch(runId: "invalid/id");
    Check(Invalid(() => RunSettings.Load(launchPath)), "Invalid run identifier is rejected");
    WriteLaunch(start: "load_game");
    Check(Invalid(() => RunSettings.Load(launchPath)), "Loading a save is rejected");
    WriteLaunch(checkpoint: "prior-run");
    Check(Invalid(() => RunSettings.Load(launchPath)), "Checkpoint launch is rejected");
    WriteLaunch(gamePath: "relative-game");
    Check(Invalid(() => RunSettings.Load(launchPath)), "Game path is independent of process cwd");
    WriteLaunch();
    File.WriteAllText(Path.Combine(settingsRoot, "ready.json"), "{}");
    Check(Invalid(() => RunSettings.Load(launchPath)), "An initialized run directory cannot be reused");
} finally { Directory.Delete(settingsRoot, true); }
var noHud = PlayerStateReading.Energy(0, 0, 0);
Check(noHud.status == "not_visible" && noHud.value == null, "Absent HUD is unknown rather than zero");
var partialHud = PlayerStateReading.Energy(3, 2, 1);
Check(partialHud.status == "unreadable" && partialHud.value == null && partialHud.max == null, "Partial HUD must not invent total or filled count");
var emptyHud = PlayerStateReading.Energy(3, 3, 0);
Check(emptyHud.status == "visible" && (int)emptyHud.value! == 0 && emptyHud.max == 3, "Fully visible empty HUD proves zero");
var playerState = PlayerStateReading.Build("厨房", emptyHud, new() {
    new("饮料", "visible", "当前冰箱界面", 2, "份", key: "fridge:fixture") }, new() {
    new("label", "地点：厨房", true), new("label", "可见精力：0 / 3", true),
    new("label", "已查看：饮料（可见 2 份）", true), new("label", "门已锁上", true),
    new("label", "尚未显示完整", false), new("dialogue", "今天早上6点28分发生了爆发", true) });
Check(playerState.location.status == "visible" && (string)playerState.location.value! == "厨房", "Observed room is projected");
Check(playerState.resources.Count == 2 && (int)playerState.resources[1].value! == 2, "Visible inventory count has explicit source");
Check(playerState.time.Count == 3 && playerState.time.All(row => row.value == null) &&
    playerState.time.All(row => row.name != "钟表时间"), "Time readings are not inferred from event dialogue and do not fabricate a clock");
Check(playerState.environment[0].status == "unreadable" && playerState.environment[0].value == null,
    "Incomplete visible label prevents a complete environment report");
Check(playerState.environment[1].status == "not_observed", "Visible labels do not imply complete visual environment observation");
Check(playerState.environment.Single(row => row.key == "audio-perception").status == "not_observed" &&
    playerState.environment.Single(row => row.key == "audio-perception").value == null,
    "Recorded audio must not be presented as if the text/image model had heard it");
var readableLabels = PlayerStateReading.Build("厨房", emptyHud, new(), new() {
    new("label", "地点：厨房", true), new("label", "可见精力：0 / 3", true),
    new("label", "已查看：饮料（可见 2 份）", true), new("label", "门已锁上", true),
    new("label", "请先解锁", true), new("dialogue", "今天早上6点28分发生了爆发", true) });
Check((string)readableLabels.environment[0].value! == "门已锁上\n请先解锁" && readableLabels.environment[0].key == "visible-labels",
    "Visible label group retains exact current text with stable identity, excluding resource duplicates and dialogue");
var absentLabels = PlayerStateReading.Build(null, noHud, new(), new());
Check(absentLabels.environment[0].status == "not_visible" && absentLabels.environment[0].value == null,
    "A completed scan with no visible labels is not a zero or invented environmental value");
var unknownJson = System.Text.Json.JsonSerializer.Serialize(noHud);
Check(!unknownJson.Contains("value") && !unknownJson.Contains("max") && !unknownJson.Contains("unit"), "Unknown fields omit values rather than serialize null or zero");
var stateGate = new StateLedger("player-state");
var stateBefore = stateGate.Capture(State() with { PlayerState = playerState });
var stateAfter = stateGate.Capture(State() with { PlayerState = playerState with { resources = new() {
    PlayerStateReading.Energy(3, 3, 1) } } });
Check(stateBefore.player_state == playerState && stateBefore.id != stateAfter.id, "Visible resource changes get a fresh observation identity");
Check((string)PlayerTimeReading.Period(0).value! == "白天" && (string)PlayerTimeReading.Period(1).value! == "夜晚",
    "Original Day/Night enum is decoded explicitly");
Check(PlayerTimeReading.Period(2).status == "unreadable" && PlayerTimeReading.Period(2).value == null,
    "Unknown native period never defaults to daytime");
Check((int)PlayerTimeReading.Day(0).value! == 0 && PlayerTimeReading.Day(null).value == null,
    "Game ordinal zero is real data, not a missing value");
var calendar31 = PlayerTimeReading.Calendar(true, "Календарь 0", "Календарь 0", 228, 292, "calendar:test");
Check(calendar31.status == "visible" && (string)calendar31.value! == "31日" && (int)PlayerTimeReading.Day(1).value! == 1,
    "Current rendered calendar day is independent of the game ordinal");
foreach (var page in new (string Name, string Day)[] {
    ("Календарь 1", "1日"), ("Календарь 2", "2日"), ("Календарь 3", "3日"), ("Календарь 4", "4日"),
    ("Календарь 5", "5日"), ("Календарь 6", "6日"), ("Календарь 7", "7日"), ("Календарь 8", "8日"),
    ("Календарь 9", "9日"), ("Календарь 10", "10日"), ("Календарь 11", "11日"), ("Календарь 12", "12日"),
    ("Календарь 13", "13日"), ("Календарь 14", "14日") }) {
    Check((string)PlayerTimeReading.Calendar(true, page.Name, page.Name, 228, 292, "calendar:test").value! == page.Day,
        "Explicit visually verified calendar mapping " + page.Name);
}
Check(PlayerTimeReading.Calendar(false, "Календарь 0", "Календарь 0", 228, 292, "calendar:test").status == "not_visible",
    "A closed calendar cannot expose a known page");
Check(PlayerTimeReading.Calendar(true, null, null, 0, 0, "calendar:test").status == "unreadable",
    "An opened but not drawable calendar has no date");
Check(PlayerTimeReading.Calendar(true, "Календарь 0", "Календарь 1", 228, 292, "calendar:test").value == null &&
    PlayerTimeReading.Calendar(true, "Календарь 99", "Календарь 99", 228, 292, "calendar:test").value == null &&
    PlayerTimeReading.Calendar(true, "Календарь 0", "Календарь 0", 200, 292, "calendar:test").value == null,
    "Mismatched, unknown, and unexpected-size textures never guess calendar days");
var heldCalendar = State() with { Phase = "inspection", Options = new(), Targets = new(), CanBack = true,
    Flow = new NativeFlow("calendar", can_auto_return: false), PlayerState = playerState with {
        time = new() { PlayerTimeReading.Period(1), PlayerTimeReading.Day(1), calendar31 } } };
var calendarLedger = new StateLedger("calendar-view");
var calendarFirst = calendarLedger.Capture(heldCalendar);
Check(calendarLedger.Capture(heldCalendar).id == calendarFirst.id && calendarFirst.can_back &&
    calendarFirst.flow?.can_auto_return == false, "Calendar observation stays available until an explicit back action");
var unstableTime = PlayerTimeReading.Unsettled(heldCalendar.PlayerState!.time);
Check(unstableTime.All(item => item.status == "not_observed" && item.value == null && item.max == null && item.unit == null),
    "Day/night transition exposes neither premature time values nor zeros");
var timeTransition = new DayTransitionGate();
timeTransition.Begin(1, 0);
var dreamChoice = heldCalendar with { Phase = "choice", Options = State().Options };
var dreamWaiting = timeTransition.Project(dreamChoice, false);
Check(dreamWaiting.Phase == "choice" && dreamWaiting.Options.Count == 1 &&
    dreamWaiting.PlayerState!.time.All(item => item.value == null), "Dream choices remain actionable without leaking early daytime or date");
var dayReady = timeTransition.Project(dreamChoice, true);
Check(dayReady.PlayerState!.time[0].value != null && !timeTransition.Waiting, "Stable original time returns only after transition readiness");
var perception = new PerceptionBuffer();
perception.Capture(new[] { new TextBlock("subtitle", "一闪而过的字幕", true) }, 10);
perception.Capture(new[] { new TextBlock("subtitle", "一闪而过的字幕", true) }, 20);
perception.Capture(Array.Empty<TextBlock>(), 30);
Check(perception.Snapshot().Count == 1 && perception.Snapshot()[0].observed_ms == 10,
    "A transient rendered subtitle survives disappearance without duplicate samples");
perception.Capture(new[] { new TextBlock("subtitle", "一闪而过的字幕", true) }, 40);
Check(perception.Snapshot().Count == 2, "A separately presented repeated line retains its own time");
perception.Capture(new[] { new TextBlock("dialogue", "同一句", true) }, 50, "passage-a");
perception.Capture(new[] { new TextBlock("dialogue", "同一句", true) }, 60, "passage-b");
Check(perception.Snapshot().TakeLast(2).Select(row => row.passage_id).SequenceEqual(new[] { "passage-a", "passage-b" }),
    "Rendered events preserve passage identity so duplicate text cannot merge separate encounters");
Check(!AccessPolicy.StructuredText("使用康普茶") && !AccessPolicy.Component("SaveInteractable") &&
    !AccessPolicy.MenuAction("图鉴") && AccessPolicy.MenuAction("确认食用"), "Excluded paths remain separated from real choices");
var specialWorld = dreamChoice with { Phase = "world", Options = new(), Targets = new(), Places = new() };
timeTransition.Begin(0, 1);
Check(timeTransition.Project(specialWorld, false, true).Phase == "world", "The presented special world stays actionable during sleep");
Check(timeTransition.Project(specialWorld, false, false).Phase == "transition", "The underlying old room is still suppressed");
Check(RadioSignal.Stability("abcdef?gh", "abcdef!gh", "abcdef#gh") < 1,
    "Varying punctuation at noisy positions cannot turn a partial signal into a perfect score");
Check(RadioSignal.Stability("完整广播内容。", "完整广播内容。", "完整广播内容。") == 1 &&
    RadioSignal.Stability("。。。。。。。", "。。。。。。。", "。。。。。。。。") == -1,
    "Real invariant punctuation is ignored, while punctuation-only or unequal samples prove no signal");
Check(!DirectInteractionPolicy.OriginalAvailable(false, 0, true, true, true, false) &&
    DirectInteractionPolicy.OriginalAvailable(true, 0, true, true, true, false) &&
    !DirectInteractionPolicy.OriginalAvailable(true, 1, true, true, true, false) &&
    !DirectInteractionPolicy.OriginalAvailable(true, 0, true, true, true, true),
    "Direct interaction keeps the original enabled/lock/condition gates without distance or facing");
Check(DirectInteractionPolicy.WindowBoarded(true, false, true, true, false, false), "An ordinary completed board restores movement");
Check(DirectInteractionPolicy.WindowBoarded(true, false, false, false, true, true), "The final board may enter a new visible ending without restoring movement");
Check(!DirectInteractionPolicy.WindowBoarded(true, false, true, false, true, false), "An unrelated transition does not confirm a board");
Check(!DirectInteractionPolicy.WindowBoarded(false, false, false, false, true, true), "A new video without original board acceptance is not confirmation");
Check(!DirectInteractionPolicy.WindowBoarded(true, true, true, true, false, true), "An already boarded window cannot be confirmed again");
Check(DirectInteractionPolicy.PhoneEntered(true, true, false) && !DirectInteractionPolicy.PhoneEntered(true, false, false) &&
    DirectInteractionPolicy.RadioEntered(true, true, false) && !DirectInteractionPolicy.RadioEntered(true, false, false),
    "Phone and radio require their own entered close-up or real dialogue");
Check(DirectInteractionPolicy.LocationChanged(0, 1, false) &&
    !DirectInteractionPolicy.LocationChanged(0, 1, true) && !DirectInteractionPolicy.LocationChanged(null, 1, false) &&
    !DirectInteractionPolicy.LocationChanged(1, 1, false), "Location completion needs a settled actual change, not a new world frame");
var hatchReadback = new DirectReadbackWindow(2323.4196);
Check(!hatchReadback.Expired(2327.428, false) && !hatchReadback.Expired(2335.450, true) &&
    !hatchReadback.Expired(2339.46, false) && !hatchReadback.Expired(2343.471, false),
    "The original hatch transition keeps the receipt open over slow frames until the destination becomes readable");
Check(new DirectReadbackWindow(100).Expired(112, false), "An interaction with no location progress retains its 12-second deadline");
Check(!hatchReadback.Expired(2351.4, true) && hatchReadback.Expired(2351.42, true),
    "A stuck location transition expires at 28 seconds even if it is still active");
var sceneReadback = new DirectReadbackWindow(100);
Check(!sceneReadback.Expired(112, false, true) && !sceneReadback.Expired(119.9, false, false) &&
    sceneReadback.Expired(120, false, false),
    "Non-hatch direct interaction with unsettled presentation extends its deadline to 20s");
var frameTiming = new FrameTimingTracker(reportCooldownSeconds: 5);
Check(!frameTiming.Observe(10, out _) && !frameTiming.Observe(10.016, out _) && frameTiming.SlowFrameCount == 0,
    "Normal 60fps frame intervals do not trigger slow-frame alerts");
Check(frameTiming.Observe(14.026, out double firstSlowDelta) && firstSlowDelta >= 4.0 &&
    frameTiming.SlowFrameCount == 1 && frameTiming.MaxDeltaSeconds >= 4.0,
    "A 4-second frame gap reports operator slow-frame diagnostics");
Check(!frameTiming.Observe(18.036, out _) && frameTiming.SlowFrameCount == 2,
    "Repeated slow frames inside cooldown increment SlowFrameCount without log spam");
Check(frameTiming.Observe(22.046, out _),
    "Slow frames after cooldown emit another diagnostic event");
Check(DirectInteractionPolicy.ProgressChanged(0, 1, 0, 0, null, null, false) &&
    DirectInteractionPolicy.ProgressChanged(0, 0, 0, 0, 2, 1, false) &&
    !DirectInteractionPolicy.ProgressChanged(0, 1, 0, 0, 2, 1, true) &&
    !DirectInteractionPolicy.ProgressChanged(0, 0, 0, 0, null, 0, false), "Digging completion waits for original progress or comparable visible energy after the action finishes");
Check(DecisionReadiness.AwaitingDialogue(true, false, false, false) &&
    !DecisionReadiness.AwaitingDialogue(false, false, false, false),
    "Only an active blank dialogue panel is a pending dialogue transition");
Check(!DecisionReadiness.AwaitingDialogue(true, true, false, false) &&
    !DecisionReadiness.AwaitingDialogue(true, false, true, false) &&
    !DecisionReadiness.AwaitingDialogue(true, false, false, true),
    "Visible text, choices and inspection content retain their own dialogue behavior");
Check(DecisionReadiness.ActionablePhase(true, false, false) == "transition" &&
    DecisionReadiness.ActionablePhase(true, true, true) == "transition" &&
    DecisionReadiness.ActionablePhase(false, false, true) == "transition",
    "A locked, animating or absent lookout is not a ready inspection decision");
Check(DecisionReadiness.ActionablePhase(true, false, true) == "inspection",
    "A settled original lookout stays available without automatically leaving it");
var visitorGate = new VisitorTransitionGate();
var quietLookout = State() with { Phase = "inspection", CanBack = true };
visitorGate.Announce(1, false);
Check(!visitorGate.Waiting, "A visitor announced outside the lookout does not block world decisions");
visitorGate.Announce(1, true);
var visitorWait = visitorGate.Project(quietLookout, 1, true);
Check(visitorWait.Phase == "transition" && !visitorWait.CanBack && visitorWait.Targets.Count == 0 && visitorWait.Options.Count == 0,
    "A scheduled visitor hides transient lookout actions without exposing identity");
for (int frame = 0; frame < 100; frame++) visitorGate.Project(quietLookout, 1, true);
Check(visitorGate.Waiting, "Elapsed stable frames do not release an outstanding original visitor event");
visitorGate.DialogueStarted(2);
Check(visitorGate.Project(quietLookout, 1, true).Phase == "transition", "Another room cannot release the pending entrance");
visitorGate.DialogueStarted(1);
Check(visitorGate.Project(quietLookout, 1, true).Phase == "transition", "A callback before visible dialogue does not release an empty frame");
var visitorChoice = quietLookout with { Phase = "choice" };
Check(visitorGate.Project(visitorChoice, 1, true) == visitorChoice && !visitorGate.Waiting, "Actual dialogue/choices after the native callback restore model decisions");
visitorGate.Announce(1, true);
Check(visitorGate.Project(quietLookout, null, false) == quietLookout && !visitorGate.Waiting, "Leaving the lookout clears an obsolete transition");
visitorGate.Announce(1, true); visitorGate.Clear();
Check(!visitorGate.Waiting, "A day change clears old pending visitor state");
Console.WriteLine($"PASS: {checks} native state/wire/readback/direct-interaction/pipe assertions; Unity and game were not loaded.");
