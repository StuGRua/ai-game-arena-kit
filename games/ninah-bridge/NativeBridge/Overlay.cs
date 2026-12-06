using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.InputSystem;
using UObject = UnityEngine.Object;

namespace Ninah.Native;

internal sealed class Overlay {
    readonly string directory;
    readonly List<string> pages = new();
    Texture2D? panel;
    Material? material;
    int index = -1;
    bool collapsed;
    public bool HasPanel => panel != null;
    public Overlay(string directory) { this.directory = directory; }
    public void Add(NativeRequest request) {
        request.RequireArguments("relative_path", "sha256");
        string relative = request.TextArgument("relative_path");
        if (Path.IsPathRooted(relative)) throw new InvalidOperationException("ABSOLUTE_OVERLAY_PATH");
        string root = Path.GetFullPath(Path.Combine(directory, "overlay")) + Path.DirectorySeparatorChar;
        string file = Path.GetFullPath(Path.Combine(directory, relative));
        if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.GetExtension(file) != ".png")
            throw new InvalidOperationException("OVERLAY_OUTSIDE_RUN");
        var bytes = File.ReadAllBytes(file);
        if (bytes.Length > 512 * 1024 ||
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != request.TextArgument("sha256"))
            throw new InvalidOperationException("OVERLAY_DIGEST_OR_SIZE_MISMATCH");
        if (pages.Contains(file)) throw new InvalidOperationException("OVERLAY_ALREADY_REGISTERED");
        bool following = index == pages.Count - 1;
        pages.Add(file);
        if (following) Select(pages.Count - 1);
    }
    public void Control(NativeRequest request) {
        request.RequireArguments("collapsed", "offset");
        collapsed = request.args.GetProperty("collapsed").GetBoolean();
        int offset = request.args.GetProperty("offset").GetInt32();
        if (offset < -1 || offset > 1) throw new InvalidOperationException("INVALID_HISTORY_OFFSET");
        Select(index + offset);
    }
    public void Keys() {
        var keys = Keyboard.current;
        if (keys == null) return;
        if (keys.f8Key.wasPressedThisFrame) collapsed = !collapsed;
        if (keys.f9Key.wasPressedThisFrame) Select(index - 1);
        if (keys.f10Key.wasPressedThisFrame) Select(index + 1);
    }
    void Select(int next) {
        if (next < 0 || next >= pages.Count || next == index) return;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        try {
            if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(pages[next])) || texture.width > 640 || texture.height > 800)
                throw new InvalidOperationException("OVERLAY_IMAGE_INVALID");
        } catch { UObject.Destroy(texture); throw; }
        if (panel != null) UObject.Destroy(panel);
        panel = texture;
        index = next;
    }
    public void Draw() {
        if (panel == null) return;
        if (material == null) {
            material = new Material(Shader.Find("UI/Default")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetInt("_ZWrite", 0); material.SetInt("_ZTest", 8); material.SetInt("_Cull", 0);
        }
        material.mainTexture = panel;
        material.SetPass(0);
        float scale = Math.Min(1, Math.Min(Screen.width / 1280f, Screen.height / 720f));
        float w = panel.width * scale, h = (collapsed ? 48 : panel.height) * scale;
        float x = Screen.width - w - 12, y = 12, bottom = collapsed ? 1 - 48f / panel.height : 0;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        GL.Begin(GL.QUADS);
        GL.Color(Color.white);
        GL.TexCoord2(0, 1); GL.Vertex3(x, y, 0);
        GL.TexCoord2(1, 1); GL.Vertex3(x + w, y, 0);
        GL.TexCoord2(1, bottom); GL.Vertex3(x + w, y + h, 0);
        GL.TexCoord2(0, bottom); GL.Vertex3(x, y + h, 0);
        GL.End(); GL.PopMatrix();
    }
    public void Dispose() {
        if (panel != null) UObject.Destroy(panel);
        if (material != null) UObject.Destroy(material);
    }
}
