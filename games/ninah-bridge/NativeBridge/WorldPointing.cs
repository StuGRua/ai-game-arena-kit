using System;
using UnityEngine;
using _Scripts.Raycast;

namespace Ninah.Native;

internal static class WorldPointing {
    [ThreadStatic] static Camera? activeCamera;

    public static void Begin(RaycastSource __instance, out Camera? __state) {
        __state = activeCamera;
        activeCamera = NativeHost.Settings?.BackgroundDesktopId != null ? __instance._camera : null;
    }

    public static Exception? Finish(Exception? __exception, Camera? __state) {
        activeCamera = __state;
        return __exception;
    }

    public static void Center(Camera __instance, ref Vector3 __0) {
        if (activeCamera == null || activeCamera != __instance) return;
        // Center only the original world raycast; other camera calls retain their supplied screen position.
        var center = __instance.pixelRect.center;
        __0 = new Vector3(center.x, center.y, 0);
    }
}
