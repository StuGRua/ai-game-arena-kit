using System;
using UnityEngine.InputSystem;

namespace Ninah.Native;

internal sealed class NativeInputIsolation : IDisposable {
    readonly InputDevice owned;
    readonly Action<object>? audit;
    readonly Il2CppSystem.Action<InputDevice, InputDeviceChange> changed;
    public NativeInputIsolation(InputDevice owned, Action<object>? audit) {
        this.owned = owned;
        this.audit = audit;
        changed = Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action<InputDevice, InputDeviceChange>>(
            new Action<InputDevice, InputDeviceChange>((other, change) => {
                if (change is InputDeviceChange.Added or InputDeviceChange.Reconnected or InputDeviceChange.Enabled)
                    Isolate(other);
            })) ?? throw new InvalidOperationException("INPUT_ISOLATION_CALLBACK_UNAVAILABLE");
        InputSystem.add_onDeviceChange(changed);
        foreach (var other in InputSystem.devices) Isolate(other);
    }
    void Isolate(InputDevice other) {
        // A Windows virtual desktop only hides the window. IgnoreFocus still admits hardware input.
        // This affects this Unity process, not the operator's desktop or other applications.
        if (other.deviceId == owned.deviceId || !other.enabled) return;
        InputSystem.DisableDevice(other, false);
        owned.MakeCurrent();
        audit?.Invoke(new { type = "native.input_device_isolated", device_id = other.deviceId, layout = other.layout.ToString() });
    }
    public void Dispose() => InputSystem.remove_onDeviceChange(changed);
}
