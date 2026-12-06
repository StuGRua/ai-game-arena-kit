using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using _Code.Characters;
using _Code.Infrastructure.Endings.Gameplay;
using _Code.Rooms;
using UnityEngine;

namespace Ninah.Native;

internal static class ScoringEvents {
    static long sequence;
    static readonly HashSet<int> observedCultists = new();
    internal static void Write(string kind, object detail) {
        var settings=NativeHost.Settings!;
        string dir=Path.Combine(settings.Directory,"operator-audit");
        Directory.CreateDirectory(dir);
        File.AppendAllText(Path.Combine(dir,"scoring-native.jsonl"),JsonSerializer.Serialize(new {
            event_id=settings.RunId+":scoring:"+(++sequence),run_id=settings.RunId,kind,detail,
            action_id=NativeHost.Current?.CurrentAction,frame=Time.frameCount,utc=DateTimeOffset.UtcNow})+"\n");
    }
    static System.Collections.Generic.HashSet<int> Residents() {
        var inside = _Code.DialogSystem.Commands.DialogCommandsInstance._instance._charactersManager.CharactersInside;
        var ids = new System.Collections.Generic.HashSet<int>();
        int count = inside.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<_Code.Characters.ECharacterType>>().Count;
        for (int i = 0; i < count; i++) ids.Add((int)inside[i]);
        return ids;
    }
    public static void BeforeAdmission(out System.Collections.Generic.HashSet<int> __state) => __state = Residents();
    public static void AfterAdmission(System.Collections.Generic.HashSet<int> __state) {
        var added = Residents();
        added.ExceptWith(__state);
        foreach (int id in added)
            Write("guest_admitted", new { original_value=id, display_name=CharacterLabels.For(id) });
    }
    internal static void ObserveCultistAdmission(ECharacterType type) {
        if (type is not (ECharacterType.CultistOne or ECharacterType.CultistTwo or ECharacterType.CultistThree)) return;
        int id = (int)type;
        if (observedCultists.Add(id))
            Write("guest_admitted", new { original_value=id, display_name=CharacterLabels.For(id) });
    }
    public static void Apple(GameplayEndingMushroom __instance) {
        if(__instance._saveData.HasFoundMushroomApple && __instance._saveData.HasEatenMushroom)
            Write("mushroom_apple",new { completed=true });
    }
    public static void Clock(GameplayEndingMushroom __instance) {
        if(__instance._saveData.HasWatchedMushroomClock) Write("mushroom_clock",new { completed=true });
    }
    public static void Baby(GameplayEndingBaby __instance, ERoom room) {
        var s=__instance._saveData;
        Write("baby_found",new {room=room.ToString(),bedroom=s.HasFoundBedroomBaby,office=s.HasFoundOfficeBaby,bathroom=s.HasFoundBathroomBaby});
    }
    public static void Cult(GameplayEndingCultists __instance) {
        if(__instance._saveData.HasBegunCultists) Write("cult_begun",new {completed=true});
    }
    public static void CultSaved(GameplayEndingCultists __instance) {
        if(__instance._saveData.SavedCultists) Write("cult_saved",new {completed=true});
    }
    public static void FemaRecruitment() => Write("fema_recruitment",new {completed=true});
    public static void Achievement(string id) => Write("achievement_triggered",new {id});
}
