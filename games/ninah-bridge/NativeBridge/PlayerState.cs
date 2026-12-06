using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Ninah.Native;

public sealed record PlayerStateItem(string name, string status, string source,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? value = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? max = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? key = null);
public sealed record PlayerState(PlayerStateItem location, List<PlayerStateItem> resources,
    List<PlayerStateItem> time, List<PlayerStateItem> environment);

public static class PlayerStateReading {
    public static PlayerStateItem Energy(int slots, int visibleBorders, int filled) =>
        visibleBorders == 0
            ? new("精力", "not_visible", "屏幕HUD", key: "energy")
            : visibleBorders != slots
                ? new("精力", "unreadable", "屏幕HUD", key: "energy")
                : new("精力", "visible", "屏幕HUD", filled, "格", visibleBorders, "energy");

    public static PlayerState Build(string? location, PlayerStateItem energy,
        List<PlayerStateItem> inventory, List<TextBlock> labels, List<PlayerStateItem>? time = null) {
        var visibleLabels = labels.Where(row => row.kind == "label" &&
            !row.text.StartsWith("地点：") && !row.text.StartsWith("可见精力：") && !row.text.StartsWith("已查看："))
            .GroupBy(row => row.text).Select(group => group.First()).ToList();
        string labelStatus = visibleLabels.Count == 0 ? "not_visible" :
            visibleLabels.All(row => row.complete) ? "visible" : "unreadable";
        var environment = new List<PlayerStateItem> {
            new("界面提示", labelStatus, "当前界面文字",
                labelStatus == "visible" ? string.Join("\n", visibleLabels.Select(row => row.text)) : null,
                key: "visible-labels"),
            new("画面环境", "not_observed", "当前画面", key: "visual-environment"),
            new("声音", "not_observed", "本轮图文模型通道没有音频输入", key: "audio-perception") };
        return new(
            new("地点", location == null ? "not_observed" : "visible", "当前房间", location, key: "location"),
            new List<PlayerStateItem> { energy }.Concat(inventory).ToList(),
            time ?? PlayerTimeReading.Unknown(),
            environment);
    }
}
