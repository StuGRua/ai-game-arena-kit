using System.Collections.Generic;

namespace Ninah.Native;

// Owned by one game session. Original character keys stay private; views and seats are not identity keys.
public sealed class PersonRegistry {
    readonly Dictionary<int, string> encountered = new();
    public string? Label(string id) { foreach (var item in encountered) if (item.Value == id) return CharacterLabels.For(item.Key); return null; }
    public object[] OperatorBindings() { var rows = new List<object>(); foreach (var item in encountered) rows.Add(new { character_id=item.Value, original_value=item.Key, display_name=CharacterLabels.For(item.Key) }); return rows.ToArray(); }
    public string? Known(int characterKey) => encountered.TryGetValue(characterKey, out var id) ? id : null;
    public string Encounter(int characterKey) {
        if (!encountered.TryGetValue(characterKey, out var id)) {
            id = "character_" + (encountered.Count + 1).ToString("D3");
            encountered.Add(characterKey, id);
        }
        return id;
    }
}
