using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ninah.Native;

public sealed record RunSettings(string RunId, string PipeName, string Directory, string GameDirectory, string PersistentDataDirectory) {
    public Guid? BackgroundDesktopId { get; init; }

    public static RunSettings Load(string launchFile) {
        string file = Path.GetFullPath(launchFile);
        using var launch = JsonDocument.Parse(File.ReadAllText(file));
        var root = launch.RootElement;
        string runId = root.GetProperty("run_id").GetString() ?? "";
        if (!Regex.IsMatch(runId, @"\A[a-zA-Z0-9-]{1,100}\z"))
            throw new InvalidOperationException("INVALID_RUN_ID");
        if (root.GetProperty("start_kind").GetString() != "fresh_new_game" ||
            (root.TryGetProperty("checkpoint", out var checkpoint) && checkpoint.ValueKind != JsonValueKind.Null))
            throw new InvalidOperationException("GAME_SAVING_DISABLED");
        string directory = Path.GetDirectoryName(file)!;
        if (File.Exists(Path.Combine(directory, "ready.json")))
            throw new InvalidOperationException("RUN_ALREADY_STARTED");

        string ReadDirectory(string key) {
            string? value = root.GetProperty(key).GetString();
            if (value == null || !Path.IsPathFullyQualified(value))
                throw new InvalidOperationException("ABSOLUTE_DIRECTORY_REQUIRED:" + key);
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        }

        Guid? backgroundDesktop = null;
        if (root.TryGetProperty("background_isolation", out var background)) {
            if (background.ValueKind != JsonValueKind.Object ||
                !Guid.TryParse(background.GetProperty("desktop_id").GetString(), out var desktop) || desktop == Guid.Empty)
                throw new InvalidOperationException("INVALID_BACKGROUND_DESKTOP");
            backgroundDesktop = desktop;
        }
        return new RunSettings(runId, "ninah-v2-" + runId, directory, ReadDirectory("game_directory"),
            ReadDirectory("persistent_data_directory")) { BackgroundDesktopId = backgroundDesktop };
    }
}
