using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using _Code.Characters;
using _Code.Infrastructure.DayNight;
using _Code.Infrastructure._NINAH__InteractableObjects.Objects;
using UnityEngine;
using _Code.Rooms;
using _Code.Infrastructure.Rooms;

namespace Ninah.Native;

internal static class CharacterAudit {
    public static void Refresh(PersonRegistry people, bool inHouse) {
        if (!inHouse) return;
        var controllers = Resources.FindObjectsOfTypeAll<CalendarInteractable>()
            .Where(view => view != null && view.gameObject.scene.IsValid() && view.gameObject.scene.isLoaded)
            .Select(view => view._dayNightController?.TryCast<DayNightController>())
            .Where(controller => controller != null).GroupBy(controller => controller!.Pointer).Select(group => group.First()).ToList();
        if (controllers.Count > 1) throw new InvalidOperationException("AMBIGUOUS_AUDIT_CONTROLLER");
        var manager = controllers.SingleOrDefault()?._charactersManager;
        if (manager == null || manager.CharactersInside == null) return;
        if (manager.TryCast<_Code.Characters.CharactersManager>() is { } nativeManager) CharacterAudit.Observe(nativeManager, people.OperatorBindings());
    }
    static readonly HashSet<int> recorded = new();
    sealed record PublicDeath(string event_id, string character_id, string? display_name, string actor, string? action_id,
        string result="death_recorded", string identity="unknown", string identity_status="not_verified_as_presented", object? presentation_evidence=null);
    static readonly Dictionary<int, PublicDeath> publicResults = new();
    static readonly Dictionary<int,(CharacterRoomObjectView View,int Frame)> corpseViews = new();
    public static void CorpseMade(CharacterRoomObjectView __instance) {
        if (__instance.Data != null) corpseViews[(int)__instance.Data.CharacterType]=(__instance,Time.frameCount);
    }
    public static bool RevealVisible(Presentation presentation, string phase, string observationId, Func<object> capture) {
        bool changed=false;
        foreach (var pair in publicResults.ToArray()) {
            var death=pair.Value;
            if (death.identity!="unknown" || !corpseViews.TryGetValue(pair.Key,out var seen)) continue;
            var view=seen.View;
            if (view==null || view.Data==null || view._image==null) continue;
            bool spriteMatches=view.States!=null && view.States.Any(state=>state.Name==view.SelectedState && state.Sprite!=null && state.Sprite==view._image.sprite);
            var rooms=Resources.FindObjectsOfTypeAll<RoomDisplayer>().Where(r=>presentation.Contains(r) && r._isOpened &&
                !r._isBlocked && !r._areClicksLocked && r.GetComponentsInChildren<CharacterRoomObjectView>(false).Any(v=>v.Pointer==view.Pointer)).ToArray();
            var room=rooms.Length==1 ? rooms[0] : null;
            var camera=Visibility.CameraFor(view._image);
            bool visible=spriteMatches && presentation.Contains(view) && Visibility.Visible(view._image) && view._image.sprite!=null &&
                (camera==null || Visibility.Active(camera) && (camera==presentation.Camera || camera==room?._camera));
            var identity=IdentityRevealPolicy.Evaluate(death.actor=="player",(int)view.Data.CharacterType==pair.Key,true,
                visible,presentation.InHouse && phase=="menu" && room!=null,(int)view.SelectedState,Time.frameCount,seen.Frame);
            if (identity==null) continue;
            var evidence=new {source="original_make_corpse_visible",observation_id=observationId,frame=Time.frameCount,
                changed_frame=seen.Frame,pose=(int)view.SelectedState,monotonic_ms=Time.realtimeSinceStartupAsDouble*1000,image=capture()};
            publicResults[pair.Key]=death with {identity=identity,identity_status="original_result_presented",presentation_evidence=evidence};
            var directory=Path.Combine(NativeHost.Settings!.Directory,"operator-audit");
            File.AppendAllText(Path.Combine(directory,"reveals.jsonl"),JsonSerializer.Serialize(new {death.event_id,death.character_id,death.action_id,identity,evidence})+"\n");
            changed=true;
        }
        return changed;
    }
    static long sequence;
    static string? lastSnapshot;
    public static void Observe(CharactersManager manager, object bindings) {
        var settings=NativeHost.Settings ?? throw new InvalidOperationException("AUDIT_RUN_MISSING");
        var truth=new List<object>();
        foreach (var row in manager._saveData.AreCharactersImposters) truth.Add(new { original_value=(int)row.Key, identity=row.Value ? "visitor" : "human" });
        var inside = new List<object>();
        for(int i=0;i<manager._saveData.CharactersInside.Count;i++) {
            var type=manager._saveData.CharactersInside[i];
            ScoringEvents.ObserveCultistAdmission(type);
            inside.Add(new { display_name=CharacterLabels.For((int)type) ?? "未命名角色" });
        }
        var snapshot=new { bindings, truth, inside, original_counters=new { manager.InnocentsKilledCount, manager.ImpostersKilledCount, manager.KilledByImpostersCount }, counting_unit="original_character_unit", source="original_runtime_not_player_visible" };
        string content=JsonSerializer.Serialize(snapshot);
        if (content==lastSnapshot) return;
        lastSnapshot=content;
        string directory=Path.Combine(settings.Directory,"operator-audit");
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory,"snapshots.jsonl"),JsonSerializer.Serialize(new { run_id=settings.RunId,frame=Time.frameCount,monotonic_ms=Time.realtimeSinceStartupAsDouble*1000,utc=DateTimeOffset.UtcNow,snapshot })+"\n");
    }
    public static object[] PublicResults() => publicResults.Values.Cast<object>().ToArray();
    public static void Before(CharactersManager __instance, CharacterSOData character, out bool __state) =>
        __state = __instance._saveData.KilledCharacters.Contains(character.CharacterType);
    public static void After(CharactersManager __instance, CharacterSOData character, bool isByPlayer, bool __state) {
        if (__state || !__instance._saveData.KilledCharacters.Contains(character.CharacterType)) return;
        Capture(__instance, character.CharacterType, isByPlayer ? "player" : "other");
    }
    public static void BeforeType(CharactersManager __instance, ECharacterType character, out bool __state) =>
        __state = __instance._saveData.KilledCharacters.Contains(character);
    public static void AfterType(CharactersManager __instance, ECharacterType character, bool __state) {
        if (!__state && __instance._saveData.KilledCharacters.Contains(character)) Capture(__instance, character, "unknown");
    }
    static void Capture(CharactersManager manager, ECharacterType type, string actor) {
        if (!recorded.Add((int)type)) return;
        var host=NativeHost.Current;
        var settings=NativeHost.Settings ?? throw new InvalidOperationException("AUDIT_RUN_MISSING");
        string? id=host?.KnownCharacter((int)type);
        string eventId=settings.RunId+":death:"+(++sequence);
        var identities=manager._saveData.AreCharactersImposters;
        string identity=identities.ContainsKey(type) ? identities[type] ? "visitor" : "human" : "unknown";
        string? action=host?.CurrentAction;
        var row=new { event_id=eventId, run_id=settings.RunId, kind="death", character_id=id,
            original_value=(int)type, original_enum=type.ToString(), display_name=CharacterLabels.For((int)type),
            actor, identity, action_id=action, frame=Time.frameCount, monotonic_ms=Time.realtimeSinceStartupAsDouble*1000,
            utc=DateTimeOffset.UtcNow, source="CharactersManager.Kill/postfix+KilledCharacters",
            original_counters=new { manager.InnocentsKilledCount, manager.ImpostersKilledCount, manager.KilledByImpostersCount },
            counting_unit="original_character_unit", identity_presented=false };
        string directory=Path.Combine(settings.Directory,"operator-audit");
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory,"character-events.jsonl"),JsonSerializer.Serialize(row)+"\n");
        // A native identity flag alone never constitutes a player-visible revelation.
        if (id != null && actor == "player") publicResults[(int)type]=new PublicDeath(eventId,id,CharacterLabels.For((int)type),actor,action);
    }
}
