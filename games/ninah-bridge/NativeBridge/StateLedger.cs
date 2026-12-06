using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ninah.Native;

public sealed record TextBlock(string kind, string text, bool complete);
public sealed record InspectionSubject(string kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? character_id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? sign = null);
public sealed record VisibleTarget(string id, string text, bool enabled, float[]? bounds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? character_id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NativeAction? native_action = null);
public sealed record NativeAction(string tool, object args);
public sealed record NativeFlow(string passage_id, bool can_skip_intro = false, bool can_auto_return = false,
    string? stage = null, string? progress = null, bool can_auto_tune_radio = false, bool can_play_sequence = false);
public sealed record Observation(string id, long revision, string phase, List<TextBlock> texts,
    List<VisibleTarget> options, List<VisibleTarget> targets, bool can_continue, bool can_back, List<VisibleTarget> places,
    NativeFlow? flow = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PlayerState? player_state = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<PerceivedText>? recent_events = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? character_id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InspectionSubject? inspection_subject = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? agent_context = null);
public sealed record NativeResult(bool ok, string execution, string? action_id = null, string? reason = null);
public sealed record TargetDescriptor(string Key, string Text, bool Enabled, float[]? Bounds = null, string? PersonId = null, NativeAction? NativeAction = null);
public sealed record StateDescription(string Epoch, string Phase, List<TextBlock> Texts,
    List<TargetDescriptor> Options, List<TargetDescriptor> Targets, bool CanContinue, bool CanBack,
    List<TargetDescriptor>? Places = null, NativeFlow? Flow = null, PlayerState? PlayerState = null, string? PersonId = null,
    InspectionSubject? InspectionSubject = null, object? AgentContext = null);

public sealed class StateLedger {
    readonly string runId;
    string? fingerprint;
    long revision;
    readonly Dictionary<string, string> tokens = new();
    readonly Dictionary<string, (string Signature, NativeResult? Result)> actions = new();
    public Observation? Current { get; private set; }
    public bool Stopped { get; private set; }
    public bool Suspended { get; private set; }
    public string? UnresolvedAction { get; private set; }
    public string? InFlight { get; private set; }
    public StateLedger(string runId) { this.runId = runId; }

    public Observation Capture(StateDescription state) {
        object SemanticTargets(List<TargetDescriptor> items) =>
            items.ConvertAll(item => new { item.Key, item.Text, item.Enabled, item.PersonId, item.NativeAction });
        string next = Hash(JsonSerializer.Serialize(new {
            state.Epoch, state.Phase, Texts = state.Texts.FindAll(text => text.kind != "subtitle"), state.CanContinue, state.CanBack,
            Options = SemanticTargets(state.Options), Targets = SemanticTargets(state.Targets),
            Places = SemanticTargets(state.Places ?? new()),
            state.Flow, state.PlayerState, state.PersonId, state.InspectionSubject, state.AgentContext,
        }));
        if (next != fingerprint) { fingerprint = next; revision++; }
        tokens.Clear();
        List<VisibleTarget> Bind(List<TargetDescriptor> source, string prefix) {
            var result = new List<VisibleTarget>();
            for (int i = 0; i < source.Count; i++) {
                var item = source[i];
                string token = prefix + "-" + revision + "-" + i;
                if (item.Enabled) tokens.Add(token, item.Key);
                result.Add(new VisibleTarget(token, item.Text, item.Enabled, item.Bounds, item.PersonId, item.NativeAction));
            }
            return result;
        }
        Current = new Observation(runId + ":" + revision, revision, state.Phase, state.Texts,
            Bind(state.Options, "o"), Bind(state.Targets, "t"), state.CanContinue, state.CanBack, Bind(state.Places ?? new(), "p"), state.Flow, state.PlayerState, character_id: state.PersonId, inspection_subject: state.InspectionSubject, agent_context: state.AgentContext);
        return Current;
    }

    public NativeResult? Admit(string actionId, string signature, string observationId, string? targetToken,
        out string? bindingKey) {
        bindingKey = null;
        if (actions.TryGetValue(actionId, out var old)) {
            if (old.Signature != signature) return new NativeResult(false, "rejected", actionId, "ACTION_ID_REUSED");
            return old.Result ?? new NativeResult(false, "rejected", actionId, "ACTION_IN_FLIGHT");
        }
        NativeResult Reject(string reason) {
            var rejected = new NativeResult(false, "rejected", actionId, reason);
            actions.Add(actionId, (signature, rejected));
            return rejected;
        }
        if (Stopped) return Reject("RUN_STOPPED");
        if (Suspended) return Reject("RUN_SUSPENDED");
        if (InFlight != null) return Reject("ACTION_IN_FLIGHT");
        if (Current == null || Current.id != observationId) return Reject("STALE_OBSERVATION");
        if (targetToken != null && !tokens.TryGetValue(targetToken, out bindingKey)) return Reject("TARGET_UNAVAILABLE");
        actions.Add(actionId, (signature, null));
        InFlight = actionId;
        return null;
    }

    public void Finish(NativeResult result) {
        if (result.action_id == null || result.action_id != InFlight || !actions.TryGetValue(result.action_id, out var old)) {
            throw new InvalidOperationException("ACTION_RECEIPT_MISMATCH");
        }
        actions[result.action_id] = (old.Signature, result);
        InFlight = null;
        if (result.execution == "unknown") { Suspended = true; UnresolvedAction = result.action_id; }
    }
    public void Stop() { Stopped = true; }
    public void Suspend() { Suspended = true; }
    public void Resume() {
        if (Stopped) throw new InvalidOperationException("RUN_PERMANENTLY_STOPPED");
        if (InFlight != null || UnresolvedAction != null) throw new InvalidOperationException("ACTION_RECONCILIATION_REQUIRED");
        Suspended = false;
        fingerprint = null; tokens.Clear(); Current = null;
    }
    public object Receipt(string id) {
        if (!actions.TryGetValue(id, out var row)) return new { action_id = id, state = "not_dispatched" };
        return new { action_id = id, signature = row.Signature,
            state = row.Result?.execution ?? "in_flight", result = row.Result };
    }
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
