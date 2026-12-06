using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Controls;
using _Code.Player;

namespace Ninah.Native;

internal sealed class NativeInput {
    InputDevice? device;
    NativeInputIsolation? isolation;
    public Action<object>? Audit { get; set; }
    InputHandling? routed;
    readonly Dictionary<int, InputHandling> worldMaps = new();
    double releaseAt;
    int releasedFrame = -1;
    public bool Active { get; private set; }
    public void Initialize() {
        if (device == null) {
            device = InputSystem.AddDevice("Gamepad", "NINAH Native Bridge");
            isolation = new NativeInputIsolation(device, Audit);
        }
        device.MakeCurrent();
    }
    public void Route(InputHandling? current) {
        if (routed != current) {
            if (Active) Release();
            if (routed?._playerInputActions?.m_World is { } previous && previous.enabled) {
                worldMaps[routed.GetInstanceID()] = routed;
                previous.Disable();
            }
            routed = current;
            if (current != null && worldMaps.Remove(current.GetInstanceID()) && current._inUiCounter == 0)
                current._playerInputActions.m_World.Enable();
        }
        // InputHandling reads its generated action asset, not PlayerInput's cloned asset.
        foreach (var blocked in worldMaps.Values) if (blocked != null) blocked._playerInputActions.m_World.Disable();
    }
    public bool Released {
        get {
            if (Active || releasedFrame < 0 || Time.frameCount <= releasedFrame) return false;
            var pad = device?.TryCast<Gamepad>();
            return pad == null || (pad.leftStick.ReadValue().sqrMagnitude == 0 && pad.rightStick.ReadValue().sqrMagnitude == 0 &&
                !pad.buttonSouth.isPressed && !pad.buttonNorth.isPressed && !pad.buttonEast.isPressed && !pad.buttonWest.isPressed &&
                !pad.leftShoulder.isPressed && !pad.rightShoulder.isPressed && !pad.startButton.isPressed && !pad.selectButton.isPressed &&
                !pad.rightStickButton.isPressed && !pad.rightTrigger.isPressed);
        }
    }
    void Pair(InputHandling input) {
        Route(input);
        if (input._playerInput == null || !input._playerInput.enabled) throw new InvalidOperationException("PLAYER_INPUT_UNAVAILABLE");
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Initialize();
        if (!device!.enabled) InputSystem.EnableDevice(device);
        input._playerInput.neverAutoSwitchControlSchemes = true;
        input._playerInput.SwitchCurrentControlScheme("Gaypad", new Il2CppReferenceArray<InputDevice>(new[] { device }));
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
    }
    public void BeginButton(InputHandling input, string actionPath, int milliseconds) {
        Pair(input);
        var action = input._playerInput.actions.FindAction(actionPath, true);
        if (action == null || !action.enabled) throw new InvalidOperationException("NATIVE_ACTION_DISABLED");
        uint buttons = 0;
        int matched = 0;
        foreach (var control in action.controls) {
            if (control.device != device || control.TryCast<ButtonControl>() == null) continue;
            int bit = control.name switch {
                "buttonSouth" => (int)GamepadButton.South, "buttonNorth" => (int)GamepadButton.North,
                "buttonEast" => (int)GamepadButton.East, "buttonWest" => (int)GamepadButton.West,
                "leftShoulder" => (int)GamepadButton.LeftShoulder, "rightShoulder" => (int)GamepadButton.RightShoulder,
                "start" => (int)GamepadButton.Start, "select" => (int)GamepadButton.Select,
                "rightStickPress" => (int)GamepadButton.RightStick,
                _ => -1,
            };
            if (bit < 0) throw new InvalidOperationException("UNSUPPORTED_NATIVE_BUTTON_BINDING");
            buttons = 1u << bit;
            matched++;
        }
        if (matched != 1) throw new InvalidOperationException("AMBIGUOUS_NATIVE_BUTTON_BINDING");
        Begin(input, Vector2.zero, Vector2.zero, buttons, milliseconds);
    }
    public void Begin(InputHandling input, Vector2 move, Vector2 look, uint buttons, int milliseconds, float run = 0) {
        if (Active) throw new InvalidOperationException("INPUT_ALREADY_ACTIVE");
        if (milliseconds < 50 || milliseconds > 10000 || move.sqrMagnitude > 1.000001f || look.sqrMagnitude > 1.000001f) {
            throw new ArgumentOutOfRangeException(nameof(milliseconds));
        }
        Pair(input);
        Send(move, look, buttons, run);
        Active = true; releaseAt = Time.realtimeSinceStartupAsDouble + milliseconds / 1000d;
        releasedFrame = -1;
    }
    public void Tick() {
        if (Active && Time.realtimeSinceStartupAsDouble >= releaseAt) Release();
    }
    public object State() {
        var pad = device?.TryCast<Gamepad>();
        var move = pad?.leftStick.ReadValue() ?? Vector2.zero;
        var look = pad?.rightStick.ReadValue() ?? Vector2.zero;
        return new { active = Active, released = Released, enabled = device?.enabled,
            crouch_button = pad?.rightStickButton.isPressed, run_axis = pad?.rightTrigger.ReadValue(),
            move = new[] { move.x, move.y }, look = new[] { look.x, look.y } };
    }
    public object Devices() {
        var rows = new List<object>();
        foreach (var other in InputSystem.devices)
            rows.Add(new { id = other.deviceId, layout = other.layout.ToString(), enabled = other.enabled,
                owned = other.deviceId == device?.deviceId });
        return rows;
    }
    public void Release() {
        if (device != null) Send(Vector2.zero, Vector2.zero, 0);
        Active = false; releasedFrame = Time.frameCount;
    }
    public void Dispose() {
        Release();
        isolation?.Dispose(); isolation = null;
        if (device != null) { InputSystem.RemoveDevice(device); device = null; }
    }
    [StructLayout(LayoutKind.Explicit, Size = 52)]
    struct StateEvent {
        [FieldOffset(0)] public int type;
        [FieldOffset(4)] public ushort size;
        [FieldOffset(6)] public ushort device;
        [FieldOffset(8)] public double time;
        [FieldOffset(16)] public int id;
        [FieldOffset(20)] public int format;
        [FieldOffset(24)] public uint buttons;
        [FieldOffset(28)] public Vector2 move;
        [FieldOffset(36)] public Vector2 look;
        [FieldOffset(44)] public float leftTrigger;
        [FieldOffset(48)] public float rightTrigger;
    }
    unsafe void Send(Vector2 move, Vector2 look, uint buttons, float run = 0) {
        if (device == null) throw new InvalidOperationException("INPUT_DEVICE_MISSING");
        var state = new StateEvent {
            type = ('S' << 24) | ('T' << 16) | ('A' << 8) | 'T',
            format = ('G' << 24) | ('P' << 16) | ('A' << 8) | 'D',
            size = 52, device = (ushort)device.deviceId, time = InputState.currentTime,
            buttons = buttons, move = move, look = look, rightTrigger = run,
        };
        InputSystem.QueueEvent(new InputEventPtr((InputEvent*)&state));
    }
}
