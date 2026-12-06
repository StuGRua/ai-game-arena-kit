using System;
using System.Collections.Generic;
using System.Linq;

namespace Ninah.Native;

public sealed class InspectionFrames {
    string? key;
    List<MediaReference>? entry;
    public void Update(string? currentKey) {
        if (key == currentKey) return;
        key = currentKey;
        entry = null;
    }
    public void Remember(string? capturedKey, List<MediaReference> frames) {
        if (key == null || capturedKey != key || entry != null || frames.Count == 0) return;
        if (frames.Count > 16 || frames.Any(frame => frame.captured_ms == null))
            throw new InvalidOperationException("INVALID_INSPECTION_ENTRY_FRAMES");
        long first = frames[0].captured_ms!.Value;
        entry = frames.Select(frame => frame with { origin = "inspection_entry",
            sample_ms = checked((int)(frame.captured_ms!.Value - first)) }).ToList();
    }
    public bool Available(string? currentKey) => key != null && key == currentKey && entry != null;
    public List<MediaReference> WithCurrent(MediaReference current) {
        if (entry == null || current.captured_ms == null || current.captured_ms < entry[^1].captured_ms)
            throw new InvalidOperationException("INSPECTION_FRAME_TIME_MISMATCH");
        var result = new List<MediaReference>(entry);
        result.Add(current with { origin = "current", sample_ms = checked((int)(current.captured_ms.Value - entry[0].captured_ms!.Value)) });
        return result;
    }
}
