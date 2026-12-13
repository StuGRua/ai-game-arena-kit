"""《当 AI 成为玩家》v13 的 60 fps 立绘驱动。"""

import argparse
import math
from pathlib import Path

import moderngl
import numpy as np
from PIL import Image
from scipy.io import wavfile
from scipy.ndimage import gaussian_filter1d

SHADERS = Path(__file__).resolve().parents[1] / "shaders"
FPS = 60
TILT = {"smile": -0.053, "serious": -0.014, "wink": 0.077, "surprised": -0.04}


def mouth_envelope(wav, speech=None):
    """取 48 kHz PCM16 首声道。speech 可传入有台词的 [起帧, 终帧) 区间。"""
    rate, samples = wavfile.read(wav)
    if rate != 48000 or samples.dtype != np.int16 or not samples.size:
        raise ValueError("请提供非空的 48 kHz、16 位 PCM WAV")
    if samples.ndim == 2:
        samples = samples[:, 0]
    step = rate // FPS
    padded = np.pad(samples, (0, -len(samples) % step))
    frames = padded.astype(np.float32).reshape(-1, step)
    rms = np.sqrt(np.mean(frames**2, axis=1))
    opening = np.clip((rms - 235) / 3100, 0, 1)
    if speech is not None:
        active = np.zeros_like(opening)
        for start, end in speech:
            if not 0 <= start <= end <= len(active):
                raise ValueError("台词区间超出音频帧范围")
            active[start:end] = 1
        opening *= active
    return gaussian_filter1d(opening, 1.22)


def grid():
    """每格共用四个顶点，沿右上到左下的对角线拆成两片。"""
    y, x = np.mgrid[:121, :109]
    uv = np.stack((x / 108, y / 120), axis=-1).astype("f4")
    corners = (y[:-1, :-1] * 109 + x[:-1, :-1]).reshape(-1, 1)
    indices = (corners + [0, 1, 109, 109, 1, 110]).astype("u4")
    return uv, indices


class Portrait:
    def __init__(self, ctx, assets, *, blinks=(), cues=()):
        self.blinks = tuple(blinks)
        self.cues = tuple(cues)
        self.program = ctx.program(
            vertex_shader=(SHADERS / "portrait.vert").read_text("utf-8"),
            fragment_shader=(SHADERS / "portrait.frag").read_text("utf-8"),
        )
        self.textures = {}
        for name in ("neutral", "speaking", *TILT):
            path = Path(assets) / f"astra_arena_{name}.png"
            with Image.open(path) as image:
                if image.size != (864, 1152) or image.mode != "RGBA":
                    raise ValueError(f"{path.name} 需要 864×1152 RGBA PNG")
                tex = ctx.texture(image.size, 4, image.tobytes())
            tex.repeat_x = tex.repeat_y = False
            tex.build_mipmaps()
            self.textures[name] = tex
        for unit, sampler in enumerate(("rest", "talk", "smiling", "reaction")):
            self.program[sampler].value = unit
        uv, indices = grid()
        self.mesh = ctx.vertex_array(
            self.program,
            [(ctx.buffer(uv.tobytes()), "2f", "coord")],
            ctx.buffer(indices.tobytes()),
        )

    def draw(self, frame, *, avatar=(960, 540, 864, 1), mouth=0, gaze=0, scan=-2):
        """绘制到当前帧缓冲，并返回片中三个参数表的读数。"""
        t = frame / FPS
        blink = max(
            (math.exp(-(((frame - center) / 3.25) ** 2)) for center in self.blinks),
            default=0.0,
        )
        mood, weight = "smile", 0.0
        for start, end, name in self.cues:
            if start <= frame < end:
                mood = name
                u = min(1.0, (frame - start) / 9, (end - frame) / 9)
                weight = u * u * (3 - 2 * u)
                break
        if mood in ("smile", "wink"):
            blink *= 1 - weight
        yaw = 0.14 * math.sin(t * 1.66) + 0.092 * gaze
        nod = 0.075 * math.sin(t * 2.4)
        for unit, name in enumerate(("neutral", "speaking", "smile", mood)):
            self.textures[name].use(unit)
        self.program["tilt"].value = 0.022 * math.sin(t * 2.2) + weight * TILT[mood]
        self.program["avatar"].value = avatar
        self.program["pose"].value = (t, yaw, nod, gaze)
        self.program["express"].value = (mouth, blink, weight)
        self.program["scan"].value = scan
        self.mesh.render()
        return {
            "ParamEyeL": 1 - max(blink, weight if mood == "wink" else 0),
            "ParamAngleX": math.degrees(yaw),
            "ParamMouthOpenY": float(mouth) * (1 - weight * 0.21),
        }


def main():
    parser = argparse.ArgumentParser(description="输出一帧透明立绘和参数读数")
    parser.add_argument("assets", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--frame", type=int, default=0)
    parser.add_argument("--wav", type=Path)
    parser.add_argument("--scan", type=float, default=-2)
    args = parser.parse_args()
    if args.frame < 0:
        parser.error("帧号从 0 开始")
    mouth = 0.0
    if args.wav:
        openings = mouth_envelope(args.wav)
        if args.frame >= len(openings):
            parser.error("帧号超出 WAV 范围")
        mouth = float(openings[args.frame])

    ctx = moderngl.create_standalone_context(require=430)
    target = ctx.simple_framebuffer((1920, 1080), components=4)
    target.use()
    target.clear(0, 0, 0, 0)
    host = Portrait(ctx, args.assets, blinks=(103, 238), cues=[(32, 84, "wink")])
    print(host.draw(args.frame, mouth=mouth, scan=args.scan))
    # 原片以读回的第一行为画面顶边，PNG 也按此方向写入。
    image = Image.frombytes("RGBA", target.size, target.read(components=4))
    image.save(args.output, format="PNG")


if __name__ == "__main__":
    main()
