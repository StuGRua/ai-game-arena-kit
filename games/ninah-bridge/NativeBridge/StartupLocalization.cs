using System;
using System.IO;
using System.Text.Json;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using _Code.Utils.Extensions;
using UnityEngine;
using _Code.Infrastructure.Settings.Language;

namespace Ninah.Native;

internal sealed class StartupLocalization {
    static readonly UiTextCache uiText = new();
    public static int CachedUiHits { get; private set; }
    static string? CacheLocale(string key, string table, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object> args) =>
        UiTextCache.IsScreenLabel(key) && table == LocalizationExtension.UI_TABLE && (args == null || args.Length == 0)
            ? LocalizationSettings.SelectedLocale?.Identifier.Code : null;
    public static bool ReadCachedUi(string key, string table,
        Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object> args, ref string __result) {
        var locale = CacheLocale(key,table,args);
        if (locale == null || !uiText.TryGet(locale,key,out var text)) return true;
        __result=text; CachedUiHits++; return false;
    }
    public static void RememberUi(string key, string table,
        Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object> args, string __result) {
        var locale=CacheLocale(key,table,args);
        if (locale != null && !string.IsNullOrEmpty(__result)) uiText.Remember(locale,key,__result);
    }
    bool started;
    bool ready;
    AsyncOperationHandle<StringTable> ui = null!;
    AsyncOperationHandle<StringTable> dialogue = null!;

    public bool Tick() {
        if (ready) {
            if (LocalizationSettings.SelectedLocale.Identifier.Code != "zh") ConfigureLanguage();
            return true;
        }
        if (!LocalizationSettings.InitializationOperation.IsDone) return false;
        if (!started) {
            var locale = LocalizationSettings.AvailableLocales.GetLocale(new UnityEngine.Localization.LocaleIdentifier("zh"))
                ?? throw new InvalidOperationException("CHINESE_LOCALE_MISSING");
            LocalizationSettings.SelectedLocale = locale;
            ui = LocalizationSettings.StringDatabase.GetTableAsync(LocalizationExtension.UI_TABLE, locale);
            dialogue = LocalizationSettings.StringDatabase.GetTableAsync(LocalizationExtension.DIALOGS_TABLE, locale);
            // Retain the preloaded tables across scene changes. Later synchronous database
            // queries can still wait on other unloading bundles.
            Addressables.ResourceManager.Acquire(ui);
            Addressables.ResourceManager.Acquire(dialogue);
            started = true;
        }
        if (!ui.IsDone || !dialogue.IsDone) return false;
        if (ui.Status != AsyncOperationStatus.Succeeded || dialogue.Status != AsyncOperationStatus.Succeeded)
            throw new InvalidOperationException("CHINESE_LOCALIZATION_PRELOAD_FAILED");
        if (!ConfigureLanguage()) return false;
        ready = true;
        File.WriteAllText(Path.Combine(NativeHost.Settings!.Directory, "localization-ready.json"),
            JsonSerializer.Serialize(new { locale = "zh", ui_table = LocalizationExtension.UI_TABLE,
                dialogue_table = LocalizationExtension.DIALOGS_TABLE, asynchronous_preload = true, retained_for_session = true }));
        return true;
    }
    static bool ConfigureLanguage() {
        var locale = LocalizationSettings.AvailableLocales.GetLocale(new UnityEngine.Localization.LocaleIdentifier("zh"));
        LocalizationSettings.SelectedLocale = locale;
        bool configured = false;
        foreach (var settings in Resources.FindObjectsOfTypeAll<ATextSettingsInstance>()) {
            if (!settings.gameObject.scene.IsValid() || settings.TextSettings == null) continue;
            settings.TextSettings.SelectLanguage(locale);
            settings.CallLanguageChanged();
            configured = true;
        }
        return configured;
    }
}
