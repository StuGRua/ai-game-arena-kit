using System;
using _Code.DialogSystem;
using _Code.Utils.UI.ImageAnimating;
using UnityEngine;
using UnityEngine.UI;

namespace Ninah.Native;

internal static class InspectionSampling {
    public static string? Key(FakeDialogRunner? runner, long generation) {
        var signs = runner?._dialogSignsView;
        if (signs?.AllContainers == null) return null;
        foreach (var container in signs.AllContainers)
            if (container != null && Visible(container.Content, container))
                return runner!.GetInstanceID() + ":" + container.GetInstanceID() + ":" + generation;
        return null;
    }
    public static bool Visible(Graphic? content, Component container) {
        if (Visibility.Visible(content)) return true;
        if (content != null || container.TryCast<DialogSignViewAnimatedContent>() == null) return false;
        foreach (var animation in container.GetComponentsInChildren<AnimatedImage>(false))
            if (Visibility.Visible(animation.Image)) return true;
        return false;
    }

    public static int WindowMs(FakeDialogRunner? runner) {
        double seconds = 1.75;
        var signs = runner?._dialogSignsView;
        if (signs?.AllContainers == null) return 1750;
        foreach (var container in signs.AllContainers) {
            if (container == null || !Visible(container.Content, container)) continue;
            var moving = container.TryCast<DialogSignElementViewMovingContent>();
            if (moving != null) seconds = Math.Max(seconds, moving.BeforeDelay + moving.Duration);
            var eye = container.TryCast<DialogSignElementViewEye>();
            // Sampling can start partway through a random eye move; two maximum spans include a complete move.
            if (eye?._eyeData != null) seconds = Math.Max(seconds, 2 * eye._eyeData.MaxMoveDuration);
            foreach (var animation in container.GetComponentsInChildren<AnimatedImage>(false)) {
                if (!Visibility.Visible(animation.Image) || animation._animationData == null) continue;
                // The original renderer fixes a single frame, and nonpositive rates have no timed frame delay.
                if (animation._animationData.Frames.Length <= 1 || animation._animationData.FramesPerSecond <= 0) continue;
                seconds = Math.Max(seconds, animation._animationData.Duration);
            }
        }
        if (!double.IsFinite(seconds) || seconds > 10) throw new InvalidOperationException("INSPECTION_CAPTURE_WINDOW_UNSUPPORTED");
        return (int)Math.Ceiling(seconds * 1000);
    }
}
