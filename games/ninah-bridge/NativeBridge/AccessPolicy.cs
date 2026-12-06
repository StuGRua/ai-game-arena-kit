using System;

namespace Ninah.Native;

public static class AccessPolicy {
    public static bool StructuredText(string text) =>
        !text.Contains("康普茶", StringComparison.OrdinalIgnoreCase) &&
        !text.Contains("Kombucha", StringComparison.OrdinalIgnoreCase) &&
        !text.Contains("чайный гриб", StringComparison.OrdinalIgnoreCase);
    public static bool Component(string name) => !name.Contains("Save", StringComparison.Ordinal) &&
        !name.Contains("Kombucha", StringComparison.Ordinal) && !name.Contains("Gacha", StringComparison.Ordinal) &&
        !name.Contains("Debug", StringComparison.Ordinal);
    public static bool MenuAction(string text) => StructuredText(text) &&
        !System.Text.RegularExpressions.Regex.IsMatch(text.Trim(),
            @"^(保存|存档|读档|加载游戏|继续游戏|图鉴|收藏|设置|新游戏|重新开始|退出游戏|退出到主菜单|Save|Load|Continue|New Game|Settings|Collection|Quit|Restart)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    public static bool RestrictedPopup(string title) => System.Text.RegularExpressions.Regex.IsMatch(title,
        "退出游戏|主菜单|存档|读档|保存|重新开始|新游戏|\\b(save|load|quit|restart)\\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}
