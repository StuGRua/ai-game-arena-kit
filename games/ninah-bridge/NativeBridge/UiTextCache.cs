using System.Collections.Generic;
namespace Ninah.Native;

// Store the original resolved text, not Unity assets that scene unloading can invalidate.
internal sealed class UiTextCache {
    public static bool IsScreenLabel(string key) => key is
        "fullscreen_settings_ExclusiveFullScreen" or "fullscreen_settings_FullScreenWindow" or
        "fullscreen_settings_MaximizedWindow" or "fullscreen_settings_Windowed";
    readonly Dictionary<(string Locale,string Key),string> entries=new();
    public void Remember(string locale,string key,string text) => entries[(locale,key)]=text;
    public bool TryGet(string locale,string key,out string text) => entries.TryGetValue((locale,key),out text!);
}
