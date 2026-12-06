using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ninah.Native;

internal static class Visibility {
    public static bool Active(Component? component) =>
        component != null && component.gameObject.activeInHierarchy && component.gameObject.scene.IsValid() &&
        (component.TryCast<Behaviour>() is not { } behavior || behavior.isActiveAndEnabled);

    public static Camera? CameraFor(Component component) {
        var canvas = component.GetComponentInParent<Canvas>();
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
        return canvas.worldCamera;
    }

    public static bool Visible(Graphic? graphic) {
        if (!Active(graphic) || !graphic!.enabled || graphic.canvasRenderer.cull ||
            graphic.color.a <= .01f || graphic.canvasRenderer.GetAlpha() <= .01f) return false;
        foreach (var canvas in graphic.GetComponentsInParent<Canvas>(false)) if (!canvas.enabled) return false;
        foreach (var group in graphic.GetComponentsInParent<CanvasGroup>(false)) {
            if (group.alpha <= .01f) return false;
            if (group.ignoreParentGroups) break;
        }
        return Clip(graphic).width > 0 && Clip(graphic).height > 0;
    }

    public static Rect ScreenRect(RectTransform transform, Camera? camera) {
        var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        transform.GetWorldCorners(corners);
        float x1 = float.PositiveInfinity, y1 = float.PositiveInfinity, x2 = float.NegativeInfinity, y2 = float.NegativeInfinity;
        foreach (var corner in corners) {
            var point = RectTransformUtility.WorldToScreenPoint(camera, corner);
            x1 = Math.Min(x1, point.x); y1 = Math.Min(y1, point.y);
            x2 = Math.Max(x2, point.x); y2 = Math.Max(y2, point.y);
        }
        return Rect.MinMaxRect(x1, y1, x2, y2);
    }

    static Rect Intersect(Rect a, Rect b) {
        float x1 = Math.Max(a.xMin, b.xMin), y1 = Math.Max(a.yMin, b.yMin);
        float x2 = Math.Min(a.xMax, b.xMax), y2 = Math.Min(a.yMax, b.yMax);
        return x2 > x1 && y2 > y1 ? Rect.MinMaxRect(x1, y1, x2, y2) : new Rect();
    }
    public static Rect Clip(Graphic graphic) {
        var result = Intersect(ScreenRect(graphic.rectTransform, CameraFor(graphic)), new Rect(0, 0, Screen.width, Screen.height));
        foreach (var mask in graphic.GetComponentsInParent<RectMask2D>(false)) {
            if (mask.enabled) result = Intersect(result, ScreenRect(mask.rectTransform, CameraFor(mask)));
        }
        return result;
    }
    public static float[] Bounds(Graphic graphic) {
        var rect = Clip(graphic);
        return new[] { rect.xMin / Screen.width, 1 - rect.yMax / Screen.height, rect.width / Screen.width, rect.height / Screen.height };
    }
    public static TextBlock? Text(TMP_Text? text, string kind) {
        if (text == null || !Visible(text)) return null;
        var info = text.textInfo;
        if (info == null || info.characterCount == 0 || info.characterInfo == null) return null;
        int end = Math.Min(info.characterCount, text.maxVisibleCharacters);
        int start = Math.Max(0, text.firstVisibleCharacter);
        var result = new StringBuilder();
        bool omitted = start > 0 || end < info.characterCount;
        // Overflow text can render outside its own RectTransform. Only the screen
        // and actual ancestor masks clip glyphs; the text layout box is not a mask.
        var clip = new Rect(0, 0, Screen.width, Screen.height);
        foreach (var mask in text.GetComponentsInParent<RectMask2D>(false))
            if (mask.enabled) clip = Intersect(clip, ScreenRect(mask.rectTransform, CameraFor(mask)));
        var camera = CameraFor(text);
        for (int i = start; i < end; i++) {
            var character = info.characterInfo[i];
            if (character.lineNumber >= text.maxVisibleLines ||
                text.overflowMode == TextOverflowModes.Page && character.pageNumber + 1 != text.pageToDisplay) {
                omitted = true; continue;
            }
            if (!char.IsWhiteSpace(character.character)) {
                if (!character.isVisible || character.color.a == 0) { omitted = true; continue; }
                var bottom = RectTransformUtility.WorldToScreenPoint(camera, text.transform.TransformPoint(character.bottomLeft));
                var top = RectTransformUtility.WorldToScreenPoint(camera, text.transform.TransformPoint(character.topRight));
                if (bottom.x < clip.xMin || bottom.y < clip.yMin || top.x > clip.xMax || top.y > clip.yMax) {
                    omitted = true; continue;
                }
            }
            result.Append(character.character);
        }
        string rendered = result.ToString();
        return string.IsNullOrWhiteSpace(rendered) ? null : new TextBlock(kind, rendered, !omitted);
    }
}
