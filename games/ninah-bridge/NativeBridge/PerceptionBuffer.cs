using System;
using System.Collections.Generic;
using System.Linq;

namespace Ninah.Native;

public sealed record PerceivedText(long id, string kind, string text, double observed_ms, string source, string passage_id);
public sealed class PerceptionBuffer {
    readonly Queue<PerceivedText> events = new();
    HashSet<string> previous = new();
    long sequence;
    public void Capture(IEnumerable<TextBlock> texts, double milliseconds, string passage = "") {
        var current = new HashSet<string>();
        foreach (var item in texts.Where(item => item.complete)) {
            string key = passage + ":" + item.kind + ":" + item.text;
            if (!current.Add(key) || previous.Contains(key)) continue;
            events.Enqueue(new PerceivedText(++sequence, item.kind, item.text, milliseconds, "实际渲染文字", passage));
            while (events.Count > 64) events.Dequeue();
        }
        previous = current;
    }
    public List<PerceivedText> Snapshot() => events.ToList();
}
