using System;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UObject = UnityEngine.Object;

namespace Ninah.Native;

internal sealed class GpuFrameReadback : IDisposable {
    readonly RenderTexture target;
    readonly AsyncGPUReadbackRequest request;
    public int Width { get; }
    public int Height { get; }
    public bool Done => request.done;

    public GpuFrameReadback(int width, int height) {
        Width = width;
        Height = height;
        target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        try {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(target);
            request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, null);
        } catch {
            UObject.Destroy(target);
            throw;
        }
    }

    public unsafe byte[] EncodePng() {
        if (!request.done || request.hasError) throw new InvalidOperationException("GPU_READBACK_FAILED");
        var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        try {
            var pixels = request.GetData<byte>();
            var source = (byte*)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(pixels);
            int stride = checked(Width * 4);
            if (pixels.Length != checked(stride * Height)) throw new InvalidOperationException("GPU_READBACK_SIZE_MISMATCH");
            if (SystemInfo.graphicsUVStartsAtTop) {
                // Screen RT readback starts at the top on D3D; Texture2D CPU rows start at the bottom.
                var destination = (byte*)NativeArrayUnsafeUtility.GetUnsafePtr(texture.GetRawTextureData<byte>());
                for (int row = 0; row < Height; row++)
                    new ReadOnlySpan<byte>(source + row * stride, stride)
                        .CopyTo(new Span<byte>(destination + (Height - 1 - row) * stride, stride));
            } else {
                texture.LoadRawTextureData((IntPtr)source, pixels.Length);
            }
            return NativeImage.EncodePng(texture);
        } finally { UObject.Destroy(texture); }
    }

    public void Dispose() => UObject.Destroy(target);
}
