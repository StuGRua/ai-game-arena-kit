using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ninah.Native;

public sealed record MediaReference(string id, string relative_path, string mime, long bytes, string sha256,
    int width, int height, int sample_ms = 0, string? observation_id = null, string? phase = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? captured_ms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? origin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? character_id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InspectionSubject? inspection_subject = null);
public sealed record WireReply(int protocol, string run_id, string request_id, NativeResult result,
    Observation? observation, List<MediaReference> media,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? control = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? image_error = null);

public sealed record NativeRequest(int protocol, string run_id, string request_id, string op,
    JsonElement args, string? action_id, string? controller_id = null, long? connection_generation = null) {
    public static NativeRequest Parse(string json, string runId) {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("REQUEST_OBJECT_REQUIRED");
        var allowed = new HashSet<string> { "protocol", "run_id", "request_id", "op", "args", "action_id", "controller_id", "connection_generation" };
        foreach (var property in root.EnumerateObject()) {
            if (!allowed.Remove(property.Name)) throw new InvalidOperationException("UNKNOWN_OR_DUPLICATE_REQUEST_FIELD");
        }
        if (root.GetProperty("protocol").GetInt32() != 2 || root.GetProperty("run_id").GetString() != runId) {
            throw new InvalidOperationException("PROTOCOL_OR_RUN_MISMATCH");
        }
        string Text(string key) {
            var value = root.GetProperty(key).GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 256) throw new InvalidOperationException("INVALID_" + key);
            return value!;
        }
        var args = root.GetProperty("args");
        if (args.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("ARGUMENT_OBJECT_REQUIRED");
        string? controller = root.TryGetProperty("controller_id", out _) ? Text("controller_id") : null;
        long? generation = root.TryGetProperty("connection_generation", out var gen) ? gen.GetInt64() : null;
        if ((controller == null) != (generation == null) || generation < 0)
            throw new InvalidOperationException("INVALID_CONTROLLER_BINDING");
        return new NativeRequest(2, runId, Text("request_id"), Text("op"), args.Clone(),
            root.TryGetProperty("action_id", out _) ? Text("action_id") : null, controller, generation);
    }
    public void RequireArguments(params string[] keys) {
        var remaining = new HashSet<string>(keys);
        foreach (var property in args.EnumerateObject()) {
            if (!remaining.Remove(property.Name)) throw new InvalidOperationException("UNKNOWN_OR_DUPLICATE_ARGUMENT");
        }
        if (remaining.Count != 0) throw new InvalidOperationException("MISSING_ARGUMENT");
    }
    public string TextArgument(string name) {
        var text = args.GetProperty(name).GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 256) throw new InvalidOperationException("INVALID_" + name);
        return text!;
    }
    public bool HasArgument(string name) => args.TryGetProperty(name, out _);
    public int IntArgument(string name, int minimum, int maximum) {
        var value = args.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number < minimum || number > maximum)
            throw new InvalidOperationException("INVALID_" + name);
        return number;
    }
}
