using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using Yarn.Unity;
using UnityEngine.InputSystem;
using _Code.Player;
using _Code.Infrastructure;
using _Code.Infrastructure.ActionableObjects;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using _Code.Infrastructure._NINAH__Endings.View;
using _Code.Infrastructure.CloseUps;
using _Code.Infrastructure.CloseUps.Views;
using _Code.Infrastructure.Consumables;
using _Code.Infrastructure.DayNight;
using UObject = UnityEngine.Object;

namespace Ninah.Native;

public sealed class NativeHost : MonoBehaviour {
    public NativeHost(IntPtr pointer) : base(pointer) { }
    internal static RunSettings? Settings;
    internal static NativeHost? Current;
    readonly GameViews views = new();
    readonly NativeInput input = new();
    readonly ConnectionLifecycle connection = new();
    readonly List<RequestEnvelope> stops = new();
    StateLedger ledger = null!;
    PipeEndpoint endpoint = null!;
    ViewState? view;
    PendingAction? pending;
    PendingCapture? capture;
    PendingFrame? frameReadback;
    readonly InspectionFrames inspectionFrames = new();
    string? inspectionKey;
    int imageSequence;
    long visibleRevision;
    long radioLine;
    string? visibleFingerprint;
    readonly DayTransitionGate dayTransition = new();
    readonly PerceptionBuffer perception = new();
    double nextPerception;
    DayNightController? changingDay;
    readonly EndingCompletion endingCompletion = new();
    EndingView? endingView;
    Il2CppSystem.Action? endingHandler;
    uint nativeMainThread;
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    BridgeDiagnostics? diagnostics;
    bool failed;
    long? observationUtc;
    object? failure;
    bool readyPublished;
    double nextLeaseCheck;
    readonly FrameTimingTracker frameTiming = new();
    AActionableObjectView? stoppingTransition;
    RunSettings Run => Settings ?? throw new InvalidOperationException("RUN_SETTINGS_MISSING");

    sealed class PendingCapture {
        public RequestEnvelope Envelope = null!;
        public NativeResult Result = null!;
        public CaptureSchedule Schedule = null!;
        public bool Inspection;
        public bool IncludeInspectionEntry;
        public string? InspectionKey;
        public double Deadline;
        public List<MediaReference> Media = new();
    }
    sealed record PendingFrame(PendingCapture Owner, GpuFrameReadback Readback, Observation Source,
        long CapturedAt, int SampleMs);
    sealed class PendingAction {
        public RequestEnvelope Envelope = null!;
        public ActionReadback Readback = null!;
        public ViewBinding? Binding;
        public InputHandling? Input;
        public Camera? Camera;
        public Vector3 Position;
        public Quaternion Rotation;
        public Quaternion LastRotation;
        public float TurnDegrees;
        public float TurnTravelled;
        public string? PresentationEpoch;
        public bool UsesInput;
        public bool Sent;
        public int StartedFrame;
        public bool InputReported;
        public bool ReleaseReported;
        public AActionableObjectView? SemanticActor;
        public bool Leaving;
        public long LastRevision;
        public double LastChangeAt;
        public EndingView? SkippingIntro;
        public AActionableObjectView? Destination;
        public ACloseUpView? ClosingView;
        public bool? ItemEffect;
        public Component? OptionHighlight;
        public readonly ChoiceHighlight Highlight = new();
        public PhoneDial? Phone;
        public RadioTuner? Radio;
        public DreamPassage? Sequence;
        public InteractionEffect? DirectEffect;
        public TriggerInteraction? TriggerEffect;
        public DirectReadbackWindow? DirectReadback;
    }

    public void Start() {
        Current = this;
        nativeMainThread = GetCurrentThreadId();
        diagnostics = new BridgeDiagnostics(Run.Directory);
        // Direct semantic actions may never press a key, but original HUD/ending views query Gamepad.current.
        input.Audit = Record;
        input.Initialize();
        ledger = new StateLedger(Run.RunId);
        endpoint = new PipeEndpoint(Run.PipeName, Run.RunId, Log);
        endpoint.Start();
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        StartCoroutine(Frames().WrapToIl2Cpp());
    }
    public void EndingStarted(EndingView movie, bool unlock, string ending) {
        try {
        if (endingView != null && endingHandler != null) endingView.remove_Ended(endingHandler);
        endingView=movie;
        endingCompletion.Begin(unlock);
        endingHandler=Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() => {
            try {
            endingCompletion.End(movie != null && movie._isSkipping);
            string auditDirectory=Path.Combine(Settings!.Directory,"operator-audit");
            Directory.CreateDirectory(auditDirectory);
            File.AppendAllText(Path.Combine(auditDirectory,"scoring-endings.jsonl"),JsonSerializer.Serialize(new {
                run_id=Settings.RunId,ending,live_ending=unlock,ended=true,skipped=movie!=null && movie._isSkipping,
                frame=Time.frameCount,utc=DateTimeOffset.UtcNow})+"\n");
            Record(new {type="native.ending_ended_event",lifecycle=endingCompletion.Snapshot});
            diagnostics?.Stage("ending.ended_event");
            } catch (Exception) { diagnostics?.Stage("ending.event_capture_failed"); }
        }));
        movie.add_Ended(endingHandler);
        Record(new {type="native.ending_playback_started",live_ending=unlock});
        } catch (Exception) { diagnostics?.Stage("ending.hook_failed"); }
    }
    void PublishReady() {
        string temporary = Path.Combine(Run.Directory, "ready.pending.json");
        using (var ready = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) {
            JsonSerializer.Serialize(ready, new {
                protocol = 2, run_id = Run.RunId, pipe = Run.PipeName, pid = Environment.ProcessId,
                company = Application.companyName, product = Application.productName,
                version = Application.version, unity = Application.unityVersion, persistent = Application.persistentDataPath,
                capabilities = new[] { "semantic_places", "visible_dialogue", "inspection_frames", "automatic_flow", "recoverable_connection_v1" },
                process_start_ticks = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks.ToString(),
                input_devices = input.Devices(),
            });
        }
        File.Move(temporary, Path.Combine(Run.Directory, "ready.json"));
        readyPublished = true;
    }
    void Log(string message) => File.AppendAllText(Path.Combine(Run.Directory, "native.log"), message + Environment.NewLine);
    public string? KnownCharacter(int key) => views.KnownCharacter(key);
    public string? CurrentAction => pending?.Envelope.Request.action_id;
    string? lastCharacterBindings;
    void RecordCharacterBindings() {
        string value=JsonSerializer.Serialize(views.OperatorCharacterBindings());
        if (value==lastCharacterBindings) return;
        lastCharacterBindings=value;
        string directory=Path.Combine(Run.Directory,"operator-audit");
        System.IO.Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory,"character-bindings.jsonl"), JsonSerializer.Serialize(new {run_id=Run.RunId,frame=Time.frameCount,time=Time.realtimeSinceStartupAsDouble,bindings=views.OperatorCharacterBindings()})+"\n");
    }
    void Record(object row) => File.AppendAllText(Path.Combine(Run.Directory, "native-events.jsonl"),
        JsonSerializer.Serialize(new { frame = Time.frameCount, time = Time.realtimeSinceStartupAsDouble, data = row }) + "\n");
    public void NextDialogue() { views.DialogueGeneration++; }
    public void VisitorSoon(_Code.Rooms.EntranceRoom room) {
        var peephole = view?.ActiveActionable?.TryCast<_Code.ActionObjects.LookAtObject.PeepholeTrigger>();
        views.VisitorTransitions.Announce(room.Pointer.ToInt64(),
            peephole?.IsLooking == true && peephole._room?.Pointer == room.Pointer);
        Record(new { type = "native.visitor_transition_scheduled", waiting = views.VisitorTransitions.Waiting });
    }
    public void VisitorDialogueStarted(_Code.Rooms.EntranceRoom room) {
        views.VisitorTransitions.DialogueStarted(room.Pointer.ToInt64());
        Record(new { type = "native.visitor_transition_dialogue_started" });
    }
    public void VisitorDayChanged() => views.VisitorTransitions.Clear();
    public void RadioLine() { radioLine++; views.CloseUps.RadioLineGeneration = radioLine;
        Record(new { type = "operator.radio_line_presented", generation = radioLine }); }
    public void RadioFinished(_Code.Infrastructure.CloseUps.Views.Radio.RadioCloseUpView owner, bool found) {
        if (views.CloseUps.ListeningRadio == owner) views.CloseUps.RadioPlaybackFinished = true;
        Record(new { type = "operator.original_radio_finished", wave_found = found });
    }
    public void PhoneKey(_Code.Infrastructure.CloseUps.Views.Phone.EPhoneKey key) {
        Record(new { type = "operator.phone_key_accepted", action_id = pending?.Envelope.Request.action_id, key = (int)key });
    }
    public void RefreshFridge(FridgeCloseUpView fridge) {
        try { views.CloseUps.RefreshHover(fridge); }
        catch (Exception error) { Fault(error); }
    }
    public void FridgeUsed(FridgeCloseUpView fridge, EConsumable item, bool accepted, bool killedBefore) {
        if (pending?.Binding?.Kind != "fridge_use" || pending.Binding.Fridge != fridge || pending.Binding.FridgeItem?.ItemType != item) return;
        accepted = FridgeInteraction.Effect(fridge, pending.Binding.FridgeItem, item, accepted, killedBefore);
        pending.ItemEffect = accepted;
        views.CloseUps.InvalidateCatalog();
        if (accepted) pending.Readback.Accepted();
        Record(new { type = "native.item_effect", action_id = pending.Envelope.Request.action_id, accepted });
    }
    public void DayTransitionChanged(DayNightController controller, int before) {
        int after = (int)controller.CurrentTimeOfDay;
        bool changed = dayTransition.Begin(before, after);
        if (changed) changingDay = controller;
        Record(new { type = "operator.day_transition", changed, before, after });
    }
    public void OperatorDayEvent(string source, int day, string timeOfDay) {
        Record(new { type = "operator.day_boundary", source, day, time_of_day = timeOfDay,
            observation_id = ledger.Current?.id, proves_first_day_complete = false });
    }
    public void Selected(OptionView selected) {
        if (pending?.Binding?.Option == selected && selected.hasSubmittedOptionSelection) {
            pending.Readback.Accepted();
            Record(new { type = "native.option_submitted", action_id = pending.Envelope.Request.action_id });
        }
    }
    public void InputUpdated(InputHandling source) {
        if (pending == null || !pending.UsesInput || pending.Input != source) return;
        try {
            bool accepted = pending.Envelope.Request.op switch {
                "move" => source.MoveInput.sqrMagnitude > .0001f,
                "look" => source.LookInput.sqrMagnitude > .0001f,
                "interact" => source.InteractTriggered,
                "back" => source.UIExitTriggered || source.UIExitReleased,
                _ => false,
            };
            if (accepted) pending.Readback.Accepted();
        } catch (Exception error) { Fault(error); }
    }
    public void Update() {
        if (endpoint == null) return;
        diagnostics?.Stage("update.input");
        try {
            if (endpoint.Completion.IsFaulted) throw new InvalidOperationException("PIPE_LISTENER_FAILED", endpoint.Completion.Exception);
            if (endingView != null) endingCompletion.Observe(endingView._isShowing, endingView._isSkipping);
            input.Tick();
            double updateNow = Time.realtimeSinceStartupAsDouble;
            if (frameTiming.Observe(updateNow, out double frameDelta)) {
                Record(new { type = "operator.slow_frame", frame_delta_seconds = Math.Round(frameDelta, 3),
                    max_frame_delta_seconds = Math.Round(frameTiming.MaxDeltaSeconds, 3),
                    slow_frame_count = frameTiming.SlowFrameCount, phase = ledger.Current?.phase,
                    pending_action = pending?.Envelope.Request.action_id, capture_pending = capture != null });
                PublishHealth();
            }
            if (pending?.UsesInput == true && pending.Input != null) {
                InputUpdated(pending.Input);
                if (!pending.InputReported && Time.frameCount > pending.StartedFrame ||
                    !pending.ReleaseReported && input.Released) {
                    pending.InputReported = true;
                    pending.ReleaseReported |= input.Released;
                    RecordInputState(pending);
                }
            }
            diagnostics?.Stage("update.controls");
            while (endpoint.Controls.TryDequeue(out var control)) {
                if (control.Abandoned) continue;
                try {
                    if (control.Request.op == "attach") {
                        control.Request.RequireArguments("controller_id", "pid", "expected_generation");
                        if (failed || pending != null || capture != null || stops.Count > 0 || input.Active)
                            throw new InvalidOperationException("NATIVE_NOT_QUIESCENT");
                        if (ledger.Stopped) throw new InvalidOperationException("RUN_PERMANENTLY_STOPPED");
                        if (ledger.UnresolvedAction != null) throw new InvalidOperationException("ACTION_RECONCILIATION_REQUIRED");
                        int pid = control.Request.IntArgument("pid", 1, int.MaxValue);
                        long start = System.Diagnostics.Process.GetProcessById(pid).StartTime.ToUniversalTime().Ticks;
                        connection.Attach(control.Request.TextArgument("controller_id"), pid, start,
                            control.Request.args.GetProperty("expected_generation").GetInt64(),
                            Time.realtimeSinceStartupAsDouble, ProcessAlive);
                        ledger.Resume();
                        views.CloseUps.Resume();
                        Record(new { type = "native.connection_attached", connection = connection.Snapshot() });
                        Reply(control, new NativeResult(true, "completed", reason: "CONNECTION_ATTACHED"), false);
                    } else if (control.Request.op == "heartbeat") {
                        control.Request.RequireArguments();
                        connection.Heartbeat(control.Request.controller_id, control.Request.connection_generation, Time.realtimeSinceStartupAsDouble);
                        Reply(control, new NativeResult(true, "observed", reason: "LEASE_RENEWED"), false);
                    } else if (control.Request.op == "receipt") {
                        control.Request.RequireArguments("action_id");
                        Reply(control, new NativeResult(true, "observed", reason: "ACTION_RECEIPT"), false);
                    } else if (control.Request.op == "suspend") {
                        control.Request.RequireArguments("reason");
                        connection.Require(control.Request.controller_id, control.Request.connection_generation);
                        SuspendNative(control.Request.TextArgument("reason"), true);
                        stops.Add(control);
                    } else if (control.Request.op == "stop") {
                        control.Request.RequireArguments();
                        connection.RequireStop(control.Request.controller_id, control.Request.connection_generation);
                        connection.Stop();
                        ledger.Stop();
                        views.CloseUps.Stop();
                        input.Release();
                        CancelCapture("CAPTURE_STOPPED");
                        if (pending != null) {
                            stoppingTransition = pending.SemanticActor;
                            Finish(new NativeResult(false, "unknown", pending.Envelope.Request.action_id, "STOPPED_IN_FLIGHT"), false);
                        }
                        stops.Add(control);
                        Record(new { type = "native.stop_requested", control.Request.request_id });
                    } else if (control.Request.op is "overlay" or "overlay_control") {
                        Reply(control, new NativeResult(false, "rejected", reason: "IN_GAME_OVERLAY_DISABLED"), false);
                    } else {
                        control.Request.RequireArguments();
                        Reply(control, ledger.Current == null
                            ? new NativeResult(false, "rejected", reason: "NO_OBSERVATION_YET")
                            : new NativeResult(true, "observed", reason: ledger.Stopped ? "RUN_STOPPED" :
                                ledger.UnresolvedAction != null ? "ACTION_RECONCILIATION_REQUIRED" : connection.State == "running" ? "RUN_RUNNING" : "RUN_SUSPENDED"), false);
                    }
                } catch (Exception error) { Reply(control, new NativeResult(false, "rejected", reason: error.Message), false); }
                PublishHealth();
            }
            if (Time.realtimeSinceStartupAsDouble >= nextLeaseCheck) {
                nextLeaseCheck = Time.realtimeSinceStartupAsDouble + 1;
                if (connection.Expire(Time.realtimeSinceStartupAsDouble, ProcessAlive)) {
                    SuspendNative("CONTROLLER_DISCONNECTED", false);
                    PublishHealth();
                }
            }
            if (stops.Count > 0 && input.Released &&
                (stoppingTransition == null || !Visibility.Active(stoppingTransition) || !stoppingTransition._isAnimating)) {
                foreach (var control in stops) if (!control.Abandoned) Reply(control,
                    new NativeResult(true, "completed", reason: "INPUT_RELEASED"), false);
                stops.Clear();
                stoppingTransition = null;
            }
            if (pending?.Envelope.Abandoned == true) {
                input.Release();
                Finish(new NativeResult(false, "unknown", pending.Envelope.Request.action_id, "CALLER_DISCONNECTED"), false);
            }
        } catch (Exception error) { Fault(error); }
    }
    IEnumerator Frames() {
        while (true) {
            yield return new WaitForEndOfFrame();
            try { EndFrame(); }
            catch (Exception error) { Fault(error); }
        }
    }
    void EndFrame() {
        diagnostics?.Stage(failed ? "fault" : "frame.read_views");
        if (frameReadback is { } finished && finished.Owner != capture && finished.Readback.Done) {
            finished.Readback.Dispose();
            frameReadback = null;
        }
        if (failed) {
            while (endpoint.Commands.TryDequeue(out var refused)) if (!refused.Abandoned)
                Reply(refused, new NativeResult(false, "rejected", refused.Request.action_id, "RUN_STOPPED"), false);
            return;
        }
        if (pending == null && capture == null && endpoint.Commands.IsEmpty && ledger.Current != null &&
            Time.realtimeSinceStartupAsDouble < nextPerception) return;
        nextPerception = Time.realtimeSinceStartupAsDouble + .1;
        views.Presentation.Refresh();
        input.Route(views.Presentation.Input);
        view = views.Read();
        if (changingDay != null) {
            view = view with { Description = dayTransition.Project(view.Description, changingDay.CanLeaveRooms, views.Presentation.Special) };
            if (!dayTransition.Waiting) {
                changingDay = null;
                Record(new { type = "operator.day_transition_ready" });
            }
        }
        if (pending?.Radio is not { Complete: false }) perception.Capture(views.RenderedTexts, Time.realtimeSinceStartupAsDouble * 1000,
            view.Description.Flow?.passage_id ?? "");
        var previousObservation = ledger.Current;
        var observation = ledger.Capture(view.Description);
        if (CharacterAudit.RevealVisible(views.Presentation,observation.phase,observation.id,()=>{
            var media=Snapshot(0);
            return new {media.sha256,media.relative_path,delivery="audit_capture_not_model_image"};
        })) { view=views.Read(); observation=ledger.Capture(view.Description); }
        if (previousObservation != null && pending == null && previousObservation.id != observation.id)
            Record(new { type = "native.idle_observation_changed", before = previousObservation.id, after = observation.id,
                before_phase = previousObservation.phase, after_phase = observation.phase, input_active = input.Active });
        observationUtc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        PublishHealth();
        diagnostics?.Stage("frame.readback");
        inspectionKey = observation.phase == "inspection" ? InspectionSampling.Key(view.Runner, views.DialogueGeneration) : null;
        inspectionFrames.Update(inspectionKey);
        string fingerprint = StateLedger.Hash(JsonSerializer.Serialize(new { observation.revision, observation.texts }));
        if (fingerprint != visibleFingerprint) { visibleFingerprint = fingerprint; visibleRevision++; }
        if (!readyPublished) PublishReady();
        if (capture != null) { CaptureFrame(); return; }
        if (pending != null && Time.frameCount > pending.StartedFrame) {
            if (pending.DirectReadback != null) {
                ConfirmDirectInteraction(pending);
                return;
            }
            if (pending.TurnDegrees > 0 && pending.Camera != null && input.Active) {
                var rotation = pending.Camera.transform.rotation;
                pending.TurnTravelled += Quaternion.Angle(pending.LastRotation, rotation);
                pending.LastRotation = rotation;
                if (pending.TurnTravelled >= pending.TurnDegrees || view.Description.Phase != "world") input.Release();
            }
            if (pending.Phone != null) {
                if (view.CloseUp != pending.Phone.Owner && !pending.Phone.CallSubmitted) {
                    Finish(new NativeResult(false, "unknown", pending.Envelope.Request.action_id, "PHONE_VIEW_INTERRUPTED"), false);
                    return;
                }
                pending.Phone.Tick(Time.realtimeSinceStartupAsDouble);
                if (pending.Phone.Complete) pending.Readback.Accepted();
            }
            if (pending.Radio != null) {
                if (view.CloseUp != pending.Radio.Owner && pending.Radio.Owner.IsEntered) {
                    Finish(new NativeResult(false, "unknown", pending.Envelope.Request.action_id, "RADIO_VIEW_INTERRUPTED"), false);
                    return;
                }
                pending.Radio.Tick();
                if (pending.Radio.Complete) pending.Readback.Accepted();
            }
            if (pending.Sequence != null) {
                pending.Sequence.Tick(views.Presentation, view.Description.Phase, input);
                views.AutomaticProgress = pending.Sequence.Progress;
                if (pending.Sequence.Complete) pending.Readback.Accepted();
            }
            if (pending.LastRevision != visibleRevision) {
                pending.LastRevision = visibleRevision;
                pending.LastChangeAt = Time.realtimeSinceStartupAsDouble;
            }
            if (pending.SkippingIntro != null && !pending.SkippingIntro._isShowing) pending.Readback.Accepted();
            if (pending.ClosingView != null && !pending.ClosingView.IsEntered && !pending.ClosingView._isChangingState)
                pending.Readback.Accepted();
            if (pending.Binding?.Kind == "fridge_inspect" &&
                views.CloseUps.TooltipReady(pending.Binding.Fridge!, pending.Binding.FridgeItem!)) pending.Readback.Accepted();
            if (pending.Binding?.Kind == "room_narrative" && view.Runner != null)
                pending.Readback.Accepted();
            if (pending.OptionHighlight != null && pending.Highlight.Due(Time.realtimeSinceStartupAsDouble)) {
                if (pending.Binding?.Available() != true) throw new InvalidOperationException("TARGET_NO_LONGER_AVAILABLE");
                var highlighted = pending.OptionHighlight;
                pending.OptionHighlight = null;
                pending.Highlight.Clear();
                ClearHighlight(highlighted);
                pending.Sent = true;
                // A stalled frame can consume the readback window while the option is only highlighted.
                pending.Readback.BeginReadback(Time.realtimeSinceStartupAsDouble);
                pending.Binding!.Submit!();
                if (pending.Binding.UiButton != null) pending.Readback.Accepted();
                Record(new { type = "native.option_submitted", action_id = pending.Envelope.Request.action_id,
                    after_highlight = true, requested_highlight_ms = pending.Envelope.Request.HasArgument("highlight_ms")
                        ? pending.Envelope.Request.IntArgument("highlight_ms", 0, 5000) : 0 });
            }
            if (pending.Destination != null && pending.SemanticActor != null &&
                !pending.SemanticActor.IsLooking && !pending.SemanticActor._isAnimating && observation.phase == "world") {
                if (pending.Binding?.Available() != true) throw new InvalidOperationException("DESTINATION_BECAME_UNAVAILABLE");
                pending.SemanticActor = pending.Destination;
                pending.Destination = null;
                pending.Leaving = false;
                pending.Binding.Submit!();
                Record(new { type = "native.navigation_entering", action_id = pending.Envelope.Request.action_id });
            }
            if (pending.SemanticActor != null && !pending.SemanticActor._isAnimating &&
                (pending.Leaving ? !pending.SemanticActor.IsLooking && observation.phase == "world"
                    : pending.SemanticActor.IsLooking && observation.phase is "menu" or "dialogue" or "choice" or "inspection")) {
                pending.Readback.Accepted();
            }
            bool motion = pending.PresentationEpoch != null && pending.PresentationEpoch != views.Presentation.Epoch ||
                pending.Camera != null && (pending.Envelope.Request.op == "move"
                ? Vector3.Distance(pending.Camera.transform.position, pending.Position) > .001f
                : Quaternion.Angle(pending.Camera.transform.rotation, pending.Rotation) > .01f);
            // Item effects animate HUD slots in sequence; the first changed slot is not the final resource state.
            double settleSeconds = pending.ItemEffect == true ? 1 : .2;
            bool stable = Time.realtimeSinceStartupAsDouble - pending.LastChangeAt >= settleSeconds;
            if (pending.Phone?.Complete == true || pending.Radio?.Complete == true) stable = true;
            if (pending.Sequence != null) stable &= pending.Sequence.Complete;
            if (pending.ItemEffect == true && view.CloseUp != null && view.CloseUp == pending.Binding?.Fridge)
                stable &= pending.Binding!.Fridge!._canUseItems && !views.CloseUps.Inspecting;
            bool transitionInProgress = observation.phase == "transition" || !views.Presentation.Settled ||
                pending.SemanticActor != null && pending.SemanticActor._isAnimating ||
                pending.ClosingView != null && pending.ClosingView._isChangingState ||
                pending.Destination != null;
            var result = pending.ItemEffect == false && stable
                ? new NativeResult(false, "rejected", pending.Envelope.Request.action_id, "ORIGINAL_GAME_REFUSED_ITEM")
                : pending.Readback.Poll(visibleRevision, (!pending.UsesInput || input.Released) && stable,
                    motion, Time.realtimeSinceStartupAsDouble, pending.Envelope.Abandoned, pending.ItemEffect == true, transitionInProgress);
            if (result != null) Finish(result, result.ok);
        }
        if (pending != null || capture != null || stops.Count > 0) return;
        if (endpoint.Commands.TryDequeue(out var next) && !next.Abandoned) Dispatch(next);
    }
    void Dispatch(RequestEnvelope envelope) {
        var request = envelope.Request;
        diagnostics?.Stage("dispatch." + request.op);
        Record(new { type = "native.request", request });
        try {
            if (request.op == "observe") {
                if (request.args.TryGetProperty("include_image", out var image)) request.RequireArguments("include_image");
                else request.RequireArguments();
                bool includeImage = image.ValueKind != JsonValueKind.Undefined && image.GetBoolean();
                Reply(envelope, new NativeResult(true, "observed"), includeImage || ledger.Current?.phase == "inspection");
                return;
            }
            connection.Require(request.controller_id, request.connection_generation);
            if (request.action_id == null) throw new InvalidOperationException("ACTION_ID_REQUIRED");
            string? token = null;
            switch (request.op) {
                case "continue": request.RequireArguments("observation_id"); break;
                case "skip_intro": request.RequireArguments("observation_id"); break;
                case "sequence": request.RequireArguments("observation_id"); break;
                case "back": request.RequireArguments("observation_id"); break;
                case "choose":
                    if (request.args.TryGetProperty("highlight_ms", out _)) request.RequireArguments("observation_id", "option_id", "highlight_ms");
                    else request.RequireArguments("observation_id", "option_id");
                    token = request.TextArgument("option_id"); break;
                case "go_to": request.RequireArguments("observation_id", "place_id"); token = request.TextArgument("place_id"); break;
                case "interact": request.RequireArguments("observation_id", "target_id"); token = request.TextArgument("target_id"); break;
                case "move":
                    if (request.HasArgument("pace")) request.RequireArguments("observation_id", "forward", "right", "milliseconds", "pace");
                    else request.RequireArguments("observation_id", "forward", "right", "milliseconds");
                    break;
                case "look":
                    if (request.HasArgument("degrees")) request.RequireArguments("observation_id", "horizontal", "vertical", "milliseconds", "degrees");
                    else request.RequireArguments("observation_id", "horizontal", "vertical", "milliseconds");
                    break;
                case "dial": request.RequireArguments("observation_id", "target_id", "number"); token = request.TextArgument("target_id"); break;
                default: throw new InvalidOperationException("UNKNOWN_OPERATION");
            }
            var previous = ledger.Admit(request.action_id, StateLedger.Hash(request.op + ":" + request.args.GetRawText()),
                request.TextArgument("observation_id"), token, out var key);
            if (previous != null) { Reply(envelope, previous, false); return; }
            pending = new PendingAction { Envelope = envelope,
                Readback = new ActionReadback(request.action_id, request.op, visibleRevision, Time.realtimeSinceStartupAsDouble,
                    request.op is "sequence" or "skip_intro" || key != null && view!.Bindings.TryGetValue(key, out var timedBinding) && timedBinding.Kind == "radio_listen" ? 30 : 8),
                Binding = key != null && view!.Bindings.TryGetValue(key, out var binding) ? binding : null,
                Input = view!.Input, StartedFrame = Time.frameCount };
            if (envelope.Abandoned) { Finish(new NativeResult(false, "rejected", request.action_id, "CALLER_DISCONNECTED"), false); return; }
            Invoke(pending);
        } catch (Exception error) {
            if (pending?.Envelope == envelope) {
                input.Release();
                Finish(new NativeResult(false, pending.Sent ? "unknown" : "rejected", request.action_id,
                    pending.Sent ? "NATIVE_DISPATCH_FAILED" : error.Message), false);
            } else Reply(envelope, new NativeResult(false, "rejected", request.action_id, error.Message), false);
            Log(error.ToString());
        }
    }
    void Invoke(PendingAction action) {
        var request = action.Envelope.Request;
        if (action.Binding != null && !action.Binding.Available()) throw new InvalidOperationException("TARGET_NO_LONGER_AVAILABLE");
        if (action.Binding?.Kind != "fridge_inspect") views.CloseUps.ClearHover();
        switch (request.op) {
            case "sequence":
                if (ledger.Current!.flow?.can_play_sequence != true) throw new InvalidOperationException("AUTOMATIC_SEQUENCE_UNAVAILABLE");
                action.Sequence = new DreamPassage(views.Presentation);
                action.UsesInput = true; action.Sent = true;
                action.Sequence.Tick(views.Presentation, view!.Description.Phase, input);
                break;
            case "dial":
                if (action.Binding?.Phone == null) throw new InvalidOperationException("PHONE_NOT_READY");
                action.Phone = new PhoneDial(action.Binding.Phone, request.TextArgument("number"));
                action.Phone.Tick(Time.realtimeSinceStartupAsDouble);
                action.Sent = true;
                break;
            case "skip_intro":
                if (view!.IntroMovie == null || ledger.Current!.flow?.can_skip_intro != true)
                    throw new InvalidOperationException("INTRO_SKIP_UNAVAILABLE");
                action.SkippingIntro = view.IntroMovie;
                BeginButton(action, "UI/SkipVideo", (int)Math.Ceiling(EndingView.SkipDuration * 1000) + 250);
                break;
            case "go_to":
                if (action.Binding?.Kind != "place" || action.Binding.Actionable == null)
                    throw new InvalidOperationException("PLACE_UNAVAILABLE");
                if (ledger.Current!.phase != "world") {
                    if (ledger.Current.phase != "menu" || !ledger.Current.can_back || view!.ActiveActionable == null)
                        throw new InvalidOperationException("LEAVE_CURRENT_VIEW_FIRST");
                    action.Destination = action.Binding.Actionable;
                    action.SemanticActor = view.ActiveActionable;
                    action.Leaving = true;
                    action.Sent = true;
                    action.SemanticActor.TryLeave();
                    break;
                }
                action.SemanticActor = action.Binding.Actionable;
                action.Sent = true;
                action.Binding.Submit!();
                break;
            case "choose":
                if (action.Binding?.Kind != "option") throw new InvalidOperationException("OPTION_TOKEN_REQUIRED");
                int highlightMs = action.Envelope.Request.HasArgument("highlight_ms")
                    ? action.Envelope.Request.IntArgument("highlight_ms", 0, 5000) : 0;
                var highlight = (Component?)action.Binding.Option ?? action.Binding.UiButton;
                if (highlightMs > 0 && highlight != null) {
                    Highlight(highlight);
                    action.OptionHighlight = highlight;
                    action.Highlight.Begin(highlightMs, Time.realtimeSinceStartupAsDouble);
                    var events = EventSystem.current;
                    Record(new { type = "native.option_highlight", action_id = request.action_id, highlight_ms = highlightMs,
                        selected = events != null && events.currentSelectedGameObject == highlight.gameObject });
                } else {
                    action.Sent = true;
                    action.Binding.Submit!();
                    if (action.Binding.UiButton != null) action.Readback.Accepted();
                }
                break;
            case "interact":
                if (action.Binding == null || action.Binding.Kind == "option") throw new InvalidOperationException("INTERACTION_TOKEN_REQUIRED");
                if (action.Binding.Kind == "fridge_inspect") {
                    action.Sent = true;
                    views.CloseUps.Inspect(action.Binding.Fridge!, action.Binding.FridgeItem!);
                } else if (action.Binding.Kind == "phone_number") {
                    action.Phone = new PhoneDial(action.Binding.Phone!, action.Binding.VisiblePhoneNumber!);
                    action.Phone.Tick(Time.realtimeSinceStartupAsDouble); action.Sent = true;
                } else if (action.Binding.Kind == "fridge_use") {
                    action.Sent = true;
                    action.Binding.Submit!();
                } else if (action.Binding.Kind == "radio_listen") {
                    action.Radio = new RadioTuner(action.Binding.Radio!, () => radioLine);
                    views.CloseUps.ListeningRadio = action.Binding.Radio;
                    views.CloseUps.RadioPlaybackFinished = false;
                    views.CloseUps.RadioTuningStarted = true;
                    action.Sent = true;
                    action.Radio.Tick();
                } else if (action.Binding.Kind == "world_trigger") {
                    action.TriggerEffect = new TriggerInteraction(action.Binding, views.Presentation);
                    action.DirectReadback = new DirectReadbackWindow(Time.realtimeSinceStartupAsDouble);
                    action.Sent = true;
                    action.TriggerEffect.Submit();
                } else if (action.Binding.Kind == "world_view") {
                    action.SemanticActor = action.Binding.Actionable;
                    action.Sent = true;
                    action.Binding.Submit!();
                } else if (action.Binding.Kind == "world_input") BeginButton(action, "World/Interact", 1500);
                else if (action.Binding.Kind == "world_direct") {
                    var item = action.Binding.Interactable ?? throw new InvalidOperationException("DIRECT_TARGET_MISSING");
                    if (view?.Description.Phase != "world")
                        throw new InvalidOperationException("DIRECT_INTERACTION_UNAVAILABLE");
                    action.DirectEffect = new InteractionEffect(item, views.Presentation, view);
                    // The selection itself is the interaction: no turn, walk, aim or collision
                    // probe. The original component performs its own business checks.
                    action.DirectReadback = new DirectReadbackWindow(Time.realtimeSinceStartupAsDouble);
                    action.Sent = true;
                    try { item.Interact(); }
                    catch (Exception error) {
                        Finish(new NativeResult(false, "unknown", action.Envelope.Request.action_id,
                            "WORLD_INTERACTION_FAILED"), false);
                        Log(error.ToString());
                        return;
                    }
                    Record(new { type = "native.direct_submitted", action_id = action.Envelope.Request.action_id });
                } else {
                    action.Sent = true;
                    action.Binding.Submit!();
                    if (action.Binding.Kind != "room_narrative") action.Readback.Accepted();
                }
                break;
            case "continue":
                if (!ledger.Current!.can_continue || view!.Runner == null) throw new InvalidOperationException("CONTINUE_UNAVAILABLE");
                action.Sent = true;
                view.Runner.SkipLine();
                action.Readback.Accepted();
                break;
            case "back":
                if (!ledger.Current!.can_back) throw new InvalidOperationException("BACK_UNAVAILABLE");
                if (view!.BackAction != null) {
                    action.Sent = true; view.BackAction(); action.Readback.Accepted();
                } else if (ledger.Current.phase == "inspection" && ledger.Current.can_continue && view!.Runner != null) {
                    action.Sent = true;
                    view.Runner.SkipLine();
                    action.Readback.Accepted();
                } else if (view!.Calendar != null) {
                    action.Sent = true;
                    view.Calendar.Close();
                    action.Readback.Accepted();
                } else if (view.CloseUp != null) {
                    if (!CloseUpViews.CanLeave(view.CloseUp)) throw new InvalidOperationException("BACK_UNAVAILABLE");
                    action.ClosingView = view.CloseUp;
                    action.Sent = true;
                    view.CloseUp.Hide();
                } else if (view!.ActiveActionable != null) {
                    if (!view.ActiveActionable.CanLeave || view.ActiveActionable._isAnimating) throw new InvalidOperationException("BACK_UNAVAILABLE");
                    action.SemanticActor = view.ActiveActionable;
                    action.Leaving = true;
                    action.Sent = true;
                    action.SemanticActor.TryLeave();
                } else BeginButton(action, "UI/Exit", 150);
                break;
            case "move":
            case "look":
                if (ledger.Current!.phase != "world" || action.Input == null) throw new InvalidOperationException("WORLD_INPUT_UNAVAILABLE");
                string x = request.op == "move" ? "right" : "horizontal";
                string y = request.op == "move" ? "forward" : "vertical";
                var axis = new Vector2(request.args.GetProperty(x).GetSingle(), request.args.GetProperty(y).GetSingle());
                int duration = request.args.GetProperty("milliseconds").GetInt32();
                if (!float.IsFinite(axis.x) || !float.IsFinite(axis.y) || axis.sqrMagnitude > 1.000001f ||
                    duration < 50 || duration > (request.HasArgument("degrees") ? 5000 : 2000)) throw new InvalidOperationException("INVALID_WORLD_INPUT");
                action.Camera = views.Presentation.Camera ?? throw new InvalidOperationException("PLAYER_CAMERA_UNAVAILABLE");
                action.Position = action.Camera.transform.position;
                action.Rotation = action.Camera.transform.rotation;
                action.PresentationEpoch = views.Presentation.Epoch;
                action.LastRotation = action.Rotation;
                action.TurnDegrees = request.HasArgument("degrees") ? request.IntArgument("degrees", 1, 180) : 0;
                string pace = request.HasArgument("pace") ? request.TextArgument("pace") : "walk";
                if (pace is not ("walk" or "run" or "crouch")) throw new InvalidOperationException("INVALID_PACE");
                uint stance = 0;
                if (request.op == "move") {
                    var players = Resources.FindObjectsOfTypeAll<PlayerController>().Where(player => views.Presentation.Contains(player) &&
                        player._inputHandler == action.Input).ToList();
                    if (players.Count != 1) throw new InvalidOperationException("CURRENT_PLAYER_UNAVAILABLE");
                    bool wantCrouch = pace == "crouch", crouched = players[0]._character.IsCrouched();
                    if (wantCrouch && !crouched && !players[0]._character.canEverCrouch) throw new InvalidOperationException("ORIGINAL_CROUCH_UNAVAILABLE");
                    if (pace == "run" && !players[0]._character.IsRunningAvailable) throw new InvalidOperationException("ORIGINAL_RUN_UNAVAILABLE");
                    if (wantCrouch != crouched) {
                        if (!wantCrouch && !players[0]._character.CanUnCrouch()) throw new InvalidOperationException("ORIGINAL_STANCE_BLOCKED");
                        stance = 1u << (int)UnityEngine.InputSystem.LowLevel.GamepadButton.RightStick;
                    }
                }
                action.UsesInput = true;
                action.Sent = true;
                input.Begin(action.Input, request.op == "move" ? axis : Vector2.zero,
                    request.op == "look" ? axis : Vector2.zero,
                    stance,
                    duration, pace == "run" ? 1 : 0);
                break;
        }
        Record(new { type = "native.dispatched", request.action_id, request.op, awaits_visible_readback = true });
    }
    void ConfirmDirectInteraction(PendingAction action) {
        double now = Time.realtimeSinceStartupAsDouble;
        string id = action.Envelope.Request.action_id!;
        if (action.TriggerEffect?.Confirm(views.Presentation) == true || action.DirectEffect?.Confirm(views.Presentation, view) == true) {
            if (action.TriggerEffect != null) {
                view = views.Read();
                ledger.Capture(view.Description);
            }
            Record(new { type = "native.direct_confirmed", action_id = id, effect_confirmed = true });
            Finish(new NativeResult(true, "completed", id, "VISIBLE_RESPONSE_OBSERVED"), false);
            return;
        }
        bool presentationTransition = !views.Presentation.Settled || ledger.Current?.phase == "transition";
        if (action.DirectReadback!.Expired(now, action.DirectEffect?.LocationTransitionInProgress == true, presentationTransition))
            Finish(new NativeResult(false, "unknown", id, "READBACK_NOT_CONFIRMED"), false);
    }
    static void Highlight(Component option) {
        var events = EventSystem.current ?? throw new InvalidOperationException("EVENT_SYSTEM_MISSING");
        var target = option.gameObject;
        ExecuteEvents.Execute(target, new PointerEventData(events), ExecuteEvents.pointerEnterHandler);
        events.SetSelectedGameObject(target);
    }
    static void ClearHighlight(Component option) {
        var events = EventSystem.current;
        if (events == null) return;
        var target = option.gameObject;
        ExecuteEvents.Execute(target, new PointerEventData(events), ExecuteEvents.pointerExitHandler);
        if (events.currentSelectedGameObject == target) events.SetSelectedGameObject(null);
    }
    void BeginButton(PendingAction action, string path, int milliseconds) {
        if (action.Input == null) throw new InvalidOperationException("PLAYER_INPUT_UNAVAILABLE");
        action.UsesInput = true;
        action.Sent = true;
        input.BeginButton(action.Input, path, milliseconds);
    }
    void Finish(NativeResult result, bool image) {
        var action = pending ?? throw new InvalidOperationException("NO_PENDING_ACTION");
        action.Phone?.Release();
        action.Radio?.Release();
        if (action.Sequence != null) {
            views.AutomaticProgress = null;
            Record(new { type = "operator.original_corridor_sequence_finished", action_id = action.Envelope.Request.action_id,
                completed = action.Sequence.Complete });
        }
        if (action.Radio != null) Record(new { type = "operator.radio_search_finished", action_id = action.Envelope.Request.action_id,
            completed = action.Radio.Complete, visible_stability = action.Radio.VisibleStability });
        if (action.OptionHighlight != null) {
            try { ClearHighlight(action.OptionHighlight); } catch { }
            action.OptionHighlight = null;
            action.Highlight.Clear();
        }
        if (action.UsesInput) RecordInputState(action);
        if (input.Active) input.Release();
        ledger.Finish(result);
        pending = null;
        Record(new { type = "native.action_result", result });
        if (!action.Envelope.Abandoned) Reply(action.Envelope, result, image &&
            (ledger.Current?.phase == "inspection" || action.Envelope.Request.op is "go_to" or "back"));
    }
    void RecordInputState(PendingAction action) {
        var source = action.Input!;
        if (!Visibility.Active(source)) { Record(new { type = "operator.input_state", action_id = action.Envelope.Request.action_id,
            device = input.State(), original_input_unloaded = true }); return; }
        var move = source.MoveInput;
        var look = source.LookInput;
        Record(new { type = "operator.input_state", action_id = action.Envelope.Request.action_id,
            device = input.State(), scheme = source._playerInput.currentControlScheme,
            current_device = source.CurrentDevice.ToString(), original_crouch_pressed = source.CrouchPressed,
            original_crouch_held = source.CrouchTriggered, original_run_held = source.RunTriggered,
            map = source._playerInput.currentActionMap?.name, in_ui = source._inUiCounter,
            world_move_enabled = source._playerInputActions.m_World_Move.enabled,
            world_look_enabled = source._playerInputActions.m_World_Look.enabled,
            original_move = new[] { move.x, move.y }, original_look = new[] { look.x, look.y },
            camera_rotation = action.Camera != null ? new[] { action.Camera.transform.eulerAngles.x,
                action.Camera.transform.eulerAngles.y, action.Camera.transform.eulerAngles.z } : null });
    }
    void Reply(RequestEnvelope envelope, NativeResult result, bool image) {
        if (image) {
            if (capture != null) throw new InvalidOperationException("CAPTURE_ALREADY_PENDING");
            bool inspection = view?.Calendar == null && ledger.Current?.phase == "inspection" && ledger.Current.flow?.can_auto_return != true;
            bool reuseEntry = inspection && inspectionFrames.Available(inspectionKey);
            bool sampleEntry = inspection && !reuseEntry;
            int windowMs = sampleEntry ? InspectionSampling.WindowMs(view?.Runner) : 1750;
            double now = Time.realtimeSinceStartupAsDouble;
            capture = new PendingCapture { Envelope = envelope, Result = result, Inspection = inspection,
                IncludeInspectionEntry = reuseEntry, InspectionKey = inspectionKey,
                Deadline = now + CaptureSchedule.DeadlineSeconds(sampleEntry, windowMs),
                Schedule = new CaptureSchedule(now, sampleEntry, windowMs) };
            Record(new { type = "operator.capture_window", inspection, window_ms = sampleEntry ? windowMs : 0 });
            CaptureFrame();
            return;
        }
        SendReply(envelope, result, new());
    }
    void SendReply(RequestEnvelope envelope, NativeResult result, List<MediaReference> media, string? imageError = null) {
        bool isControl = envelope.Request.op is "status" or "attach" or "heartbeat" or "suspend" or "receipt" or "stop";
        if (!isControl && !failed) {
            Record(new { type = "operator.room_inputs", rooms = views.OperatorRoomInputs() });
            Record(new { type = "operator.closeups", views = views.CloseUps.Diagnostics() });
            Record(new { type = "operator.presentation", presentation = views.Presentation.Diagnostics() });
            Record(new { type = "operator.world_inputs", world = views.OperatorWorldInputs() });
        }
        var reply = new WireReply(2, Run.RunId, envelope.Request.request_id, result,
            ledger.Current is { } latest ? latest with { recent_events = perception.Snapshot() } : null, media,
            isControl ? new { connection = connection.Snapshot(), unresolved_action = ledger.UnresolvedAction,
                in_flight = ledger.InFlight, input_active = input.Active,
                 receipt = envelope.Request.op == "receipt" ? ledger.Receipt(envelope.Request.TextArgument("action_id")) : null } : null,
             imageError);
        RecordCharacterBindings();
        if (!isControl && ledger.Current is { } scoreObservation)
            ScoringEvents.Write("observation_location",new {observation_id=scoreObservation.id,
                location=views.Presentation.Location.ToString(),image_count=media.Count});
        Record(new { type = "native.reply", reply });
        envelope.Completion.TrySetResult(reply);
    }
    void CaptureFrame() {
        var job = capture!;
        if (job.Envelope.Abandoned && job.Result.execution == "observed") { CancelCapture("CALLER_DISCONNECTED"); return; }
        if (job.Envelope.Abandoned) { SuspendNative("CALLER_DISCONNECTED", false); return; }
        bool ended = job.Inspection && (ledger.Current?.phase != "inspection" || job.InspectionKey != inspectionKey);
        double now = Time.realtimeSinceStartupAsDouble;
        try {
            if (frameReadback is { } frame) {
                if (frame.Owner != job) { FailCapture(job, "NATIVE_CAPTURE_BUSY"); return; }
                if (!frame.Readback.Done) {
                    diagnostics?.Stage("capture.await_gpu");
                    if (now >= job.Deadline) CompleteCapture(job, ended, timedOut: true);
                    return;
                }
                frameReadback = null;
                using (frame.Readback) {
                    diagnostics?.Stage("capture.encode");
                    var bytes = frame.Readback.EncodePng();
                    job.Media.Add(SaveSnapshot(bytes, frame.Readback.Width, frame.Readback.Height,
                        frame.Source, frame.CapturedAt, frame.SampleMs));
                }
            }
            if (!ended && !job.Schedule.Complete) {
                if (now >= job.Deadline) { CompleteCapture(job, ended, timedOut: true); return; }
                if (job.Schedule.Due(now) is int milliseconds) {
                    diagnostics?.Stage("capture.enqueue");
                    var readback = new GpuFrameReadback(Screen.width, Screen.height);
                    frameReadback = new PendingFrame(job, readback, ledger.Current!, (long)Math.Round(now * 1000), milliseconds);
                    job.Schedule.Sampled(now);
                }
                return;
            }
        } catch (Exception error) {
            FailCapture(job, "NATIVE_CAPTURE_FAILED", error);
            return;
        }
        CompleteCapture(job, ended);
    }
    void CompleteCapture(PendingCapture job, bool ended, bool timedOut = false) {
        if (job.Media.Count == 0) {
            FailCapture(job, timedOut ? "NATIVE_CAPTURE_TIMEOUT" : "NATIVE_CAPTURE_VIEW_CHANGED");
            return;
        }
        if (timedOut) Record(new { type = "operator.capture_partial", request_id = job.Envelope.Request.request_id,
            captured_frames = job.Media.Count });
        capture = null;
        if (!ended && !job.IncludeInspectionEntry) inspectionFrames.Remember(job.InspectionKey, job.Media);
        var media = !ended && job.IncludeInspectionEntry ? inspectionFrames.WithCurrent(job.Media[0]) : job.Media;
        SendReply(job.Envelope, job.Result, media);
    }
    void FailCapture(PendingCapture job, string reason, Exception? error = null) {
        capture = null;
        Record(new { type = "native.capture_failed", request_id = job.Envelope.Request.request_id, reason, error = error?.Message });
        if (!job.Envelope.Abandoned) SendReply(job.Envelope, job.Result, new(), reason);
    }
    void CancelCapture(string reason) {
        if (capture == null) return;
        var job = capture;
        capture = null;
        Record(new { type = "native.capture_interrupted", action_result = job.Result, reason });
        if (!job.Envelope.Abandoned) SendReply(job.Envelope,
            new NativeResult(false, "unknown", job.Envelope.Request.action_id, reason), job.Media);
    }
    MediaReference Snapshot(int milliseconds) {
        long capturedAt = (long)Math.Round(Time.realtimeSinceStartupAsDouble * 1000);
        var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        try {
            texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            texture.Apply();
            var bytes = NativeImage.EncodePng(texture);
            return SaveSnapshot(bytes, texture.width, texture.height, ledger.Current!, capturedAt, milliseconds);
        } finally { UObject.Destroy(texture); }
    }
    MediaReference SaveSnapshot(byte[] bytes, int width, int height, Observation source, long capturedAt, int sampleMs) {
        diagnostics?.Stage("capture.save");
        string name = "observation-" + (++imageSequence).ToString("D6") + ".png";
        File.WriteAllBytes(Path.Combine(Run.Directory, name), bytes);
        return new MediaReference("image-" + imageSequence, name, "image/png", bytes.Length,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant(),
            width, height, sampleMs, source.id, source.phase, capturedAt, character_id: source.inspection_subject?.character_id,
            inspection_subject: source.inspection_subject);
    }
    void PublishHealth() {
        diagnostics?.Publish(new {pid=Environment.ProcessId,native_main_thread_id=nativeMainThread,frame=Time.frameCount,observation_id=ledger.Current?.id,
            phase=ledger.Current?.phase,flow=ledger.Current?.flow,connection=connection.Snapshot(),
            unresolved_action=ledger.UnresolvedAction,in_flight=ledger.InFlight,input_active=input.Active,
            pending_action=pending?.Envelope.Request.action_id,capture_pending=capture!=null,input_devices=input.Devices(),
            commands=endpoint.Commands.Count,controls=endpoint.Controls.Count,ending=endingCompletion.Snapshot,cached_ui_hits=StartupLocalization.CachedUiHits,
            last_frame_delta_seconds=Math.Round(frameTiming.LastDeltaSeconds,3),max_frame_delta_seconds=Math.Round(frameTiming.MaxDeltaSeconds,3),
            slow_frame_count=frameTiming.SlowFrameCount,failed,failure,observation_utc_ms=observationUtc});
    }
    void Fault(Exception error) {
        if (failed) return;
        failed = true;
        failure=new {type=error.GetType().FullName,message=error.Message,action_id=pending?.Envelope.Request.action_id};
        ledger.Stop();
        connection.Stop();
        input.Release();
        views.CloseUps.Stop();
        Log("HOST_STOPPED:" + error);
        CancelCapture("NATIVE_CAPTURE_FAILED");
        if (pending != null) Finish(new NativeResult(false, "unknown", pending.Envelope.Request.action_id, "NATIVE_HOST_FAILED"), false);
        PublishHealth();
        diagnostics?.Stage("fault");
        diagnostics?.Flush();
    }
    static bool ProcessAlive(int pid, long ticks) {
        try { using var process = System.Diagnostics.Process.GetProcessById(pid);
            return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == ticks;
        } catch (ArgumentException) { return false; }
    }
    void SuspendNative(string reason, bool releaseOwner) {
        connection.Suspend(reason, releaseOwner);
        ledger.Suspend();
        input.Release();
        views.CloseUps.Stop();
        CancelCapture(reason);
        if (pending != null) Finish(new NativeResult(false, pending.Sent ? "unknown" : "rejected",
            pending.Envelope.Request.action_id, reason), false);
        Record(new { type = "native.suspended", reason, connection = connection.Snapshot(), unresolved_action = ledger.UnresolvedAction });
    }
    public void OnDestroy() {
        diagnostics?.Dispose();
        if (Current == this) Current = null;
        input.Dispose();
        if (ledger != null) ledger.Stop();
        if (endpoint != null) _ = endpoint.DisposeAsync().AsTask().ContinueWith(task => {
            if (task.IsFaulted) File.AppendAllText(Path.Combine(Run.Directory, "native.log"), task.Exception + "\n");
        });
    }
}
