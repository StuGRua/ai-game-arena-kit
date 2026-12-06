using System.Collections.Generic;
using _Code.Characters;
using _Code.DialogSystem;

namespace Ninah.Native;

internal static class InspectionSubjects {
    static readonly Dictionary<int, CharacterSOData> shown = new();
    static readonly Dictionary<int, ECharacterSign> signs = new();
    public static void Show(DialogSignsView __instance, CharacterSOData character, ECharacterSign sign) {
        shown[__instance.GetInstanceID()] = character; signs[__instance.GetInstanceID()] = sign;
    }
    public static void Hide(DialogSignsView __instance) { shown.Remove(__instance.GetInstanceID()); signs.Remove(__instance.GetInstanceID()); }
    public static InspectionSubject Read(DialogSignsView? view, PersonRegistry people) {
        if (view == null || !shown.TryGetValue(view.GetInstanceID(), out var character) || character == null)
            throw new System.InvalidOperationException("INSPECTION_SUBJECT_UNBOUND");
        string sign = signs[view.GetInstanceID()].ToString();
        if (character.CharacterType == ECharacterType.Player) return new("player", sign: sign);
        var person = PersonIdentity.Observe(people, character);
        return person == null ? throw new System.InvalidOperationException("INSPECTION_SUBJECT_UNBOUND") : new("character", person, sign);
    }
}
