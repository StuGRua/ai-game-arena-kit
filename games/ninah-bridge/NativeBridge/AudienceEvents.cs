using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using _Code.Characters;
using UnityEngine;
namespace Ninah.Native;

// Observer-only event attribution. Never included in player observations.
internal static class AudienceEvents {
    public sealed record VisitorKillState(HashSet<int> Killed, HashSet<int> Inside, int VisitorKills);
    public sealed record FemaState(HashSet<int> Removed, HashSet<int> Inside, HashSet<int> Notices);
    static long sequence;
    static HashSet<int> Copy(Il2CppSystem.Collections.Generic.List<ECharacterType> source) {
        var values=new HashSet<int>(); for(int i=0;i<source.Count;i++) values.Add((int)source[i]); return values;
    }
    public static void BeforeFema(CharactersManager __instance, out FemaState __state) =>
        __state = new(Copy(__instance._saveData.ExiledCharacters), Copy(__instance._saveData.CharactersInside),
            Copy(__instance._saveData.CharacterWithPovistka));
    public static void AfterFema(CharactersManager __instance, FemaState __state) {
        foreach(var type in __instance._saveData.ExiledCharacters)
            if(!__state.Removed.Contains((int)type)) {
                Write(type,"taken_away");
                if (__state.Inside.Contains((int)type) && !__instance._saveData.CharactersInside.Contains(type))
                    WriteRemoval(__instance,type,__state.Notices.Contains((int)type));
            }
    }
    static void WriteRemoval(CharactersManager manager, ECharacterType type, bool notice) {
        var settings=NativeHost.Settings!;
        var identities=manager._saveData.AreCharactersImposters;
        string identity=identities.ContainsKey(type) ? identities[type] ? "visitor" : "human" : "unknown";
        var directory=Path.Combine(settings.Directory,"operator-audit");
        File.AppendAllText(Path.Combine(directory,"removal-events.jsonl"),JsonSerializer.Serialize(new {
            event_id=settings.RunId+":removal:"+(++sequence),run_id=settings.RunId,kind="removal",
            character_id=NativeHost.Current?.KnownCharacter((int)type),original_value=(int)type,
            display_name=CharacterLabels.For((int)type),identity,cause=notice?"fema_notice":"fema_selection",
            result="removed_from_house",frame=Time.frameCount,utc=DateTimeOffset.UtcNow,
            source="ExilyByFEMA/postfix+CharactersInside+CharacterWithPovistka",identity_presented=false
        })+"\n");
    }
    public static void BeforeVisitorKills(CharactersManager __instance, out VisitorKillState __state) =>
        __state = new(Copy(__instance._saveData.KilledCharacters), Copy(__instance._saveData.CharactersInside),
            __instance.KilledByImpostersCount);
    public static void AfterVisitorKills(CharactersManager __instance, VisitorKillState __state, MethodBase __originalMethod) {
        var added=Copy(__instance._saveData.KilledCharacters).Except(__state.Killed).ToArray();
        if(added.Length==0 || __instance.KilledByImpostersCount-__state.VisitorKills!=added.Length) return;
        foreach(int type in added)
            if(__state.Inside.Contains(type)) Write((ECharacterType)type,"killed_by_visitors",__originalMethod.Name);
    }
    static void Write(ECharacterType type,string cause,string? source=null) {
        var settings=NativeHost.Settings!;
        var directory=Path.Combine(settings.Directory,"operator-audit");
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory,"audience-events.jsonl"),JsonSerializer.Serialize(new {
            event_id=settings.RunId+":audience:"+(++sequence),run_id=settings.RunId,
            character_id=NativeHost.Current?.KnownCharacter((int)type),original_value=(int)type,
            display_name=CharacterLabels.For((int)type),cause,source,frame=Time.frameCount,utc=DateTimeOffset.UtcNow
        })+"\n");
    }
}
