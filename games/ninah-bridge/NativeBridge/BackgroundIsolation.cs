using System;
using System.IO;
using System.Text.Json;
using UnityEngine;

namespace Ninah.Native;

public sealed class BackgroundIsolation : MonoBehaviour {
    public BackgroundIsolation(IntPtr pointer) : base(pointer) { }
    internal static float InitialVolume;
    IntPtr window;
    bool cloaked;
    bool moved;
    bool released;
    bool failed;
    RunSettings Run => NativeHost.Settings ?? throw new InvalidOperationException("RUN_SETTINGS_MISSING");

    void Write(string name, object value) {
        string file = Path.Combine(Run.Directory, name);
        string temporary = file + ".pending";
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            JsonSerializer.Serialize(stream, value);
        File.Move(temporary, file);
    }

    static string ReadCommand(string file) {
        // The controller hands command files over with an atomic rename; a virus scanner or
        // another reader can still hold the target briefly, so retry instead of failing the run.
        for (var attempt = 0; ; attempt++) {
            try {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            } catch (IOException) when (attempt < 20) {
                System.Threading.Thread.Sleep(10);
            }
        }
    }

    void RequireCommand(string name) {
        using var document = JsonDocument.Parse(ReadCommand(Path.Combine(Run.Directory, name)));
        var root = document.RootElement;
        if (root.GetProperty("pid").GetInt32() != Environment.ProcessId ||
            root.GetProperty("hwnd").GetInt64() != window.ToInt64() ||
            !Guid.TryParse(root.GetProperty("desktop_id").GetString(), out var desktop) || desktop != Run.BackgroundDesktopId)
            throw new InvalidOperationException("BACKGROUND_COMMAND_IDENTITY_MISMATCH");
    }

    public void Update() {
        if (failed || released) return;
        AudioListener.volume = 0f;
        try {
            if (!cloaked) {
                window = BackgroundWindow.Find();
                if (window == IntPtr.Zero) return;
                BackgroundWindow.SetCloak(window, true);
                Write("background-cloak.json", new { pid = Environment.ProcessId, hwnd = window.ToInt64(), cloaked = true });
                cloaked = true;
            }
            if (!moved && File.Exists(Path.Combine(Run.Directory, "background-register.json"))) {
                RequireCommand("background-register.json");
                BackgroundWindow.MoveToDesktop(window, Run.BackgroundDesktopId!.Value);
                Write("background-moved.json", new { pid = Environment.ProcessId, hwnd = window.ToInt64(),
                    desktop_id = Run.BackgroundDesktopId.ToString(), moved = true });
                moved = true;
            }
            if (moved && File.Exists(Path.Combine(Run.Directory, "background-enable.json"))) {
                RequireCommand("background-enable.json");
                BackgroundWindow.RequireDesktop(window, Run.BackgroundDesktopId!.Value);
                BackgroundWindow.SetCloak(window, false);
                AudioListener.volume = InitialVolume;
                Write("background-enabled.json", new { pid = Environment.ProcessId, hwnd = window.ToInt64(),
                    desktop_id = Run.BackgroundDesktopId.ToString(), enabled = true });
                released = true;
            }
        } catch (Exception error) {
            AudioListener.volume = 0f;
            failed = true;
            Write("background-error.json", new { pid = Environment.ProcessId, error = error.ToString() });
        }
    }
}
