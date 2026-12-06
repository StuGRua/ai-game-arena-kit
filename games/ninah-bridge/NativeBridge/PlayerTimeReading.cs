using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Ninah.Native;

public static class PlayerTimeReading {
    sealed class Page {
        public string spriteName { get; set; } = "";
        public string textureName { get; set; } = "";
        public int width { get; set; }
        public int height { get; set; }
        public int displayDay { get; set; }
    }
    sealed class Manifest { public List<Page> pages { get; set; } = new(); }
    static readonly List<Page> pages = Load();
    static List<Page> Load() {
        using var source = typeof(PlayerTimeReading).Assembly.GetManifestResourceStream("Ninah.CalendarPages")
            ?? throw new InvalidOperationException("CALENDAR_PAGE_MANIFEST_MISSING");
        return JsonSerializer.Deserialize<Manifest>(source)?.pages
            ?? throw new InvalidOperationException("CALENDAR_PAGE_MANIFEST_INVALID");
    }
    public static List<PlayerStateItem> Unsettled(IEnumerable<PlayerStateItem> time) => time.Select(item =>
        new PlayerStateItem(item.name, "not_observed", item.source, key: item.key)).ToList();
    public static List<PlayerStateItem> Unknown() => new() {
        Period(null), Day(null), new("日历日期", "not_observed", "当前日历页", key: "calendar") };
    public static PlayerStateItem Period(int? period) => period == null
        ? new("昼夜", "not_observed", "原作昼夜状态", key: "day-period")
        : period is 0 or 1
            ? new("昼夜", "visible", "原作昼夜状态", period == 0 ? "白天" : "夜晚", key: "day-period")
            : new("昼夜", "unreadable", "原作昼夜状态", key: "day-period");
    public static PlayerStateItem Day(int? day) => day == null
        ? new("游戏日序", "not_observed", "原作日序", key: "game-day")
        : new("游戏日序", "visible", "原作日序", day.Value, key: "game-day");
    public static PlayerStateItem Calendar(bool opened, string? spriteName, string? textureName,
        int width, int height, string key) {
        if (!opened) return new("日历日期", "not_visible", "当前日历页", key: key);
        var matching = pages.Where(page => page.spriteName == spriteName && page.textureName == textureName &&
            page.width == width && page.height == height).ToList();
        return matching.Count == 1
            ? new("日历日期", "visible", "当前日历页", matching[0].displayDay + "日", key: key)
            : new("日历日期", "unreadable", "当前日历页", key: key);
    }
}
