using System;
using System.Collections.Generic;
using System.Linq;

namespace Ninah.Native;

public sealed record InventoryViewItem(int Id, int Kind);
public sealed record InventoryHint(string Name, List<TextBlock> Texts);

public sealed class VisibleInventory {
    List<InventoryViewItem> items = new();
    readonly Dictionary<int, InventoryHint> hints = new();
    public IReadOnlyList<InventoryViewItem> Items => items;
    public int? NextKind => items.Select(item => (int?)item.Kind).FirstOrDefault(kind => !hints.ContainsKey(kind!.Value));
    public void Sync(List<InventoryViewItem> visible) {
        if (visible.Select(item => item.Id).Distinct().Count() != visible.Count) throw new InvalidOperationException("DUPLICATE_VISIBLE_ITEM");
        if (items.SequenceEqual(visible)) return;
        items = visible; hints.Clear();
    }
    public void Remember(int kind, InventoryHint hint) {
        if (!items.Any(item => item.Kind == kind) || string.IsNullOrWhiteSpace(hint.Name))
            throw new InvalidOperationException("VISIBLE_ITEM_HINT_MISMATCH");
        hints[kind] = hint;
    }
    public InventoryHint Hint(int kind) => hints[kind];
    public void Invalidate() => hints.Clear();
    public void Clear() { items.Clear(); hints.Clear(); }
}
