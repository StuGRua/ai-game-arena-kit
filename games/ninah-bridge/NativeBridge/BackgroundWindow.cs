using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Ninah.Native;

[ComImport, Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")]
internal class BackgroundDesktopManager { }
[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
internal interface IBackgroundDesktopManager {
    bool IsWindowOnCurrentVirtualDesktop(IntPtr window);
    Guid GetWindowDesktopId(IntPtr window);
    void MoveWindowToDesktop(IntPtr window, ref Guid desktop);
}

internal static class BackgroundWindow {
    delegate bool EnumWindow(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindow callback, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static IntPtr Find() {
        var found = new List<IntPtr>();
        EnumWindows((window, _) => {
            GetWindowThreadProcessId(window, out var pid);
            var name = new StringBuilder(128);
            GetClassName(window, name, name.Capacity);
            if (pid == Environment.ProcessId && name.ToString() == "UnityWndClass") found.Add(window);
            return true;
        }, IntPtr.Zero);
        if (found.Count > 1) throw new InvalidOperationException("BACKGROUND_WINDOW_NOT_UNIQUE");
        return found.Count == 1 ? found[0] : IntPtr.Zero;
    }

    public static void SetCloak(IntPtr window, bool enabled) {
        int value = enabled ? 1 : 0;
        int result = DwmSetWindowAttribute(window, 13, ref value, sizeof(int));
        if (result != 0) Marshal.ThrowExceptionForHR(result);
    }

    public static void RequireDesktop(IntPtr window, Guid desktop) {
        var manager = (IBackgroundDesktopManager)new BackgroundDesktopManager();
        if (manager.GetWindowDesktopId(window) != desktop || manager.IsWindowOnCurrentVirtualDesktop(window))
            throw new InvalidOperationException("BACKGROUND_DESKTOP_NOT_CONFIRMED");
    }

    public static void MoveToDesktop(IntPtr window, Guid desktop) {
        var manager = (IBackgroundDesktopManager)new BackgroundDesktopManager();
        manager.MoveWindowToDesktop(window, ref desktop);
        RequireDesktop(window, desktop);
    }
}
