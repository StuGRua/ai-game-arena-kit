using System;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using Yarn.Unity;
using _Code.Player;
using _Code.Infrastructure.DayNight;
using _Code.Infrastructure.CloseUps.Views;
using _Code.Infrastructure.Consumables;
using _Code.Infrastructure;
using _Code.Infrastructure.CloseUps.Views.Radio;
using _Code.Infrastructure.CloseUps.Views.Phone;
using _Scripts.Raycast;

namespace Ninah.Native;

[BepInPlugin("ninah.native.bridge", "NINAH Native Bridge", "0.3.0")]
public sealed class Plugin : BasePlugin {
    public override void Load() {
        var settings = RunSettings.Load(Environment.GetEnvironmentVariable("NINAH_NATIVE_LAUNCH")
            ?? throw new InvalidOperationException("MISSING_NATIVE_LAUNCH"));
        if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Paths.GameRootPath)),
            settings.GameDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("GAME_DIRECTORY_MISMATCH");
        if (Application.version != "1.3.19" || Application.unityVersion != "6000.3.10f1")
            throw new InvalidOperationException("GAME_VERSION_MISMATCH");
        if (File.Exists(Path.Combine(Paths.PluginPath, "ArenaBridge.dll")))
            throw new InvalidOperationException("LEGACY_BRIDGE_CONFLICT");
        if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Application.persistentDataPath)),
            settings.PersistentDataDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SAVE_ISOLATION_MISMATCH");
        using (var gameBinary=File.OpenRead(Path.Combine(Paths.GameRootPath,"GameAssembly.dll")))
        using (var gameHash=SHA256.Create())
            if (Convert.ToHexString(gameHash.ComputeHash(gameBinary)).ToLowerInvariant() != "de2c120d90e757916d74c298f264040df0cda1ddaa8c412e438aeee72eb4dc3f")
                throw new InvalidOperationException("RESULT_PRESENTATION_BINARY_MISMATCH");
        var harmony = new Harmony("ninah.native.bridge");
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingMushroom), "FindApple"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.Apple)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingMushroom), "WatchClock"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.Clock)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingBaby), "FindBaby"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.Baby)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingCultists), "BeginCultists"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.Cult)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingCultists), "SaveCultists"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.CultSaved)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure.Endings.Gameplay.GameplayEndingFema), "TriggerInner"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.FemaRecruitment)));
        harmony.Patch(AccessTools.Method(typeof(SteamAchievements), "Unlock"),
            postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.Achievement)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Rooms.CharacterRoomObjectView), "MakeCorpse"),
            postfix:new HarmonyMethod(typeof(CharacterAudit),nameof(CharacterAudit.CorpseMade)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Characters.CharactersManager), "Kill", new[] {typeof(_Code.Characters.CharacterSOData),typeof(bool)}),
            prefix:new HarmonyMethod(typeof(CharacterAudit),nameof(CharacterAudit.Before)),postfix:new HarmonyMethod(typeof(CharacterAudit),nameof(CharacterAudit.After)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Characters.CharactersManager), "Kill", new[] {typeof(_Code.Characters.ECharacterType)}),
            prefix:new HarmonyMethod(typeof(CharacterAudit),nameof(CharacterAudit.BeforeType)),postfix:new HarmonyMethod(typeof(CharacterAudit),nameof(CharacterAudit.AfterType)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Characters.CharactersManager), "ExilyByFEMA"),
            prefix:new HarmonyMethod(typeof(AudienceEvents),nameof(AudienceEvents.BeforeFema)),
            postfix:new HarmonyMethod(typeof(AudienceEvents),nameof(AudienceEvents.AfterFema)));
        foreach (string method in new[] { "KillRandom", "KillEveryone" })
            harmony.Patch(AccessTools.Method(typeof(_Code.Characters.CharactersManager), method),
                prefix:new HarmonyMethod(typeof(AudienceEvents),nameof(AudienceEvents.BeforeVisitorKills)),
                postfix:new HarmonyMethod(typeof(AudienceEvents),nameof(AudienceEvents.AfterVisitorKills)));
        foreach (string method in new[] { "LetCharacterIn", "RefuseOldLetInNew" })
            harmony.Patch(AccessTools.Method(typeof(_Code.DialogSystem.Commands.DialogCommandsInstance), method),
                prefix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.BeforeAdmission)),
                postfix:new HarmonyMethod(typeof(ScoringEvents),nameof(ScoringEvents.AfterAdmission)));
        harmony.Patch(AccessTools.Method(typeof(_Code.Utils.Extensions.LocalizationExtension), "GetLocalization",
            new[] {typeof(string),typeof(string),typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>)}),
            prefix:new HarmonyMethod(typeof(StartupLocalization), nameof(StartupLocalization.ReadCachedUi)),
            postfix:new HarmonyMethod(typeof(StartupLocalization), nameof(StartupLocalization.RememberUi)));
        harmony.Patch(AccessTools.Method(typeof(SaveInteractable), "Interact"),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(NoArenaSave)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(SaveInteractable), "HardConditions"),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(SaveUnavailable)));
        harmony.Patch(AccessTools.Method(typeof(RaycastSource), "Update"),
            prefix: new HarmonyMethod(typeof(WorldPointing), nameof(WorldPointing.Begin)),
            finalizer: new HarmonyMethod(typeof(WorldPointing), nameof(WorldPointing.Finish)));
        harmony.Patch(AccessTools.Method(typeof(Camera), "ScreenPointToRay", new[] { typeof(Vector3) }),
            prefix: new HarmonyMethod(typeof(WorldPointing), nameof(WorldPointing.Center)));
        Patch(harmony, typeof(LineView), "RunLine", nameof(NextDialogue));
        Patch(harmony, typeof(LineView), "DialogueComplete", nameof(NextDialogue));
        harmony.Patch(AccessTools.Method(typeof(_Code.DialogSystem.DialogSignsView), "ShowSign"),
            postfix: new HarmonyMethod(typeof(InspectionSubjects), nameof(InspectionSubjects.Show)));
        harmony.Patch(AccessTools.Method(typeof(_Code.DialogSystem.DialogSignsView), "StopShowingSign"),
            postfix: new HarmonyMethod(typeof(InspectionSubjects), nameof(InspectionSubjects.Hide)));
        Patch(harmony, typeof(OptionsListView), "RunOptions", nameof(NextDialogue));
        Patch(harmony, typeof(OptionsListView), "DialogueComplete", nameof(NextDialogue));
        Patch(harmony, typeof(OptionView), "InvokeOptionSelected", nameof(Selected));
        Patch(harmony, typeof(InputHandling), "Update", nameof(InputUpdated));
        Patch(harmony, typeof(_Code.Rooms.EntranceRoom), "CharacerWillCumSoon", nameof(VisitorSoon));
        Patch(harmony, typeof(_Code.Rooms.EntranceRoom), "OnDialogStarted", nameof(VisitorDialogueStarted));
        Patch(harmony, typeof(_Code.Rooms.EntranceRoom), "OnDayChanged", nameof(VisitorDayChanged));
        harmony.Patch(AccessTools.Method(typeof(DayNightController), "Change"),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(DayChanging)),
            postfix: new HarmonyMethod(typeof(Plugin), nameof(DayChanged)));
        Patch(harmony, typeof(FridgeCloseUpView), "Update", nameof(FridgeUpdated));
        harmony.Patch(AccessTools.Method(typeof(FridgeCloseUpView), "OnItemUsed"),
            prefix: new HarmonyMethod(typeof(Plugin), nameof(FridgeUsing)),
            postfix: new HarmonyMethod(typeof(Plugin), nameof(FridgeUsed)));
        Patch(harmony, typeof(RadioCloseUpView), "OnMessageLineFinished", nameof(RadioLine));
        Patch(harmony, typeof(RadioCloseUpView), "OnMessageFinished", nameof(RadioFinished));
        Patch(harmony, typeof(PhoneCloseUpView), "OnPhoneButtonPressed", nameof(PhoneKey));
        foreach (string method in new[] { "InitNewDay", "InitNewNight", "OnIntroSkipped", "OnSaveDataLoad" })
            Patch(harmony, typeof(DayNightController), method, nameof(DayBoundary));
        harmony.Patch(AccessTools.Method(typeof(_Code.Infrastructure._NINAH__Endings.View.EndingView), "ShowEnding"),
            prefix:new HarmonyMethod(typeof(Plugin), nameof(EndingStarted)));
        NativeHost.Settings = settings;
        if (settings.BackgroundDesktopId != null) {
            BackgroundIsolation.InitialVolume = AudioListener.volume;
            AudioListener.volume = 0f;
            AddComponent<BackgroundIsolation>();
        }
        AddComponent<NativeHost>();
        Log.LogInfo("Native protocol 2 bridge loaded for isolated run " + settings.RunId);
    }
    static void Patch(Harmony harmony, Type type, string name, string postfix) =>
        harmony.Patch(AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name),
            postfix: new HarmonyMethod(typeof(Plugin), postfix));
    public static void EndingStarted(_Code.Infrastructure._NINAH__Endings.View.EndingView __instance,
        _Code.Infrastructure.Endings.View.EndingViewSOData data, bool isUnlock) =>
        NativeHost.Current?.EndingStarted(__instance,isUnlock,data.EndingType.ToString());
    public static bool NoArenaSave() => false;
    public static bool SaveUnavailable(out bool __result) { __result = false; return false; }
    public static void NextDialogue() { NativeHost.Current?.NextDialogue(); }
    public static void RadioLine() { NativeHost.Current?.RadioLine(); }
    public static void RadioFinished(RadioCloseUpView __instance, bool isWaveFound) { NativeHost.Current?.RadioFinished(__instance, isWaveFound); }
    public static void PhoneKey(EPhoneKey key) { NativeHost.Current?.PhoneKey(key); }
    public static void Selected(OptionView __instance) { NativeHost.Current?.Selected(__instance); }
    public static void InputUpdated(InputHandling __instance) { NativeHost.Current?.InputUpdated(__instance); }
    public static void VisitorSoon(_Code.Rooms.EntranceRoom __instance) => NativeHost.Current?.VisitorSoon(__instance);
    public static void VisitorDialogueStarted(_Code.Rooms.EntranceRoom __instance) => NativeHost.Current?.VisitorDialogueStarted(__instance);
    public static void VisitorDayChanged() => NativeHost.Current?.VisitorDayChanged();
    public static void DayChanging(DayNightController __instance, out int __state) {
        __state = (int)__instance.CurrentTimeOfDay;
    }
    public static void DayChanged(DayNightController __instance, int __state) {
        NativeHost.Current?.DayTransitionChanged(__instance, __state);
    }
    public static void FridgeUpdated(FridgeCloseUpView __instance) { NativeHost.Current?.RefreshFridge(__instance); }
    public static void FridgeUsing(FridgeCloseUpView __instance, EConsumable objectType, out bool __state) =>
        __state = FridgeInteraction.KilledBefore(__instance, objectType);
    public static void FridgeUsed(FridgeCloseUpView __instance, EConsumable objectType, bool __result, bool __state) {
        NativeHost.Current?.FridgeUsed(__instance, objectType, __result, __state);
    }
    public static void DayBoundary(DayNightController __instance, System.Reflection.MethodBase __originalMethod) {
        NativeHost.Current?.OperatorDayEvent(__originalMethod.Name, __instance.Day, __instance.CurrentTimeOfDay.ToString());
    }
}
