# 特别篇 · GPT-6.3 Astra Live2D 驱动与 3D 舞台着色器

《当 AI 成为玩家》宣传片 v13 中，Astra 的转头、呼吸和发梢摆动来自一张带深度的网格。六张对齐的立绘共用这张网格，眼睛、嘴和面部表情各自在局部混合。控制权切换镜头里的插头、键盘和发光核心由另一套着色器独立绘制。

[体验 B 站官方档案馆 Toy](https://www.bilibili.com/toy/ai-game-arena/index.html) · [获取美术素材](https://github.com/StuGRua/ai-game-arena-assets) · [返回套件首页](../../README.md)

## 单帧预览

使用 Python 3.12 和支持 OpenGL 4.3 的显卡及驱动。在本目录运行以下命令。将素材目录放在代码仓库外，示例假设两个仓库同级。

```powershell
python -m pip install moderngl numpy scipy pillow
$assets = "../../../ai-game-arena-assets/astra-live2d-v1"
python driver/portrait_driver.py $assets wink.png --frame 60 --scan 0.54
```

输出为 1920×1080 透明 PNG，终端同时打印三个参数。第 0 帧是自然表情，第 60 帧单眼眨眼，第 103 帧双眼闭合。加上 `--wav voice.wav` 可采样自己的 48 kHz、16 位 PCM 干声，音频须覆盖所选帧。省略 `--scan` 可关闭扫描。

素材目录应包含以下六张 **864×1152 RGBA PNG**。保留透明边和统一原点，逐张裁切会使眼睛和嘴错位。

| 文件名 | 用途 |
| --- | --- |
| `astra_arena_neutral.png` | 基础颜色和轮廓 Alpha |
| `astra_arena_speaking.png` | 局部张嘴 |
| `astra_arena_smile.png` | 微笑表情，同时提供闭眼区域 |
| `astra_arena_wink.png` | 单眼眨眼 |
| `astra_arena_serious.png` | 严肃 |
| `astra_arena_surprised.png` | 惊讶 |

## 逐帧驱动

[Python 驱动](driver/portrait_driver.py) 只需初始化一次。以下代码在已有 ModernGL 上下文 `ctx` 中运行，`assets` 是上述 PNG 目录。每帧绑定并清空目标帧缓冲后调用 `draw`，帧号从 0 开始，时间基准为 60 fps。

```python
from driver.portrait_driver import Portrait, mouth_envelope

host = Portrait(ctx, assets, blinks=[103, 238],
                cues=[(32, 84, "wink"), (120, 180, "serious")])
opening = mouth_envelope("voice.wav")
frame = 60
params = host.draw(frame, avatar=(960, 540, 864, 1),
                   gaze=0.4, mouth=float(opening[frame]), scan=0.54)
```

- `avatar` 依次为锚点横坐标、纵坐标、立绘宽度和不透明度。逻辑画布为 1920×1080，沿用原片的读回方向，第一行对应画面顶边。直接显示到 OpenGL 窗口时需在最终合成时上下翻转。
- `gaze` 取 −1 到 1，向左为负，向右为正。`scan` 从 −0.27 扫到 1.42，设为 −2 关闭。驱动使用纹理单元 0–3，输出直通 Alpha，叠到不透明背景时使用 `SRC_ALPHA, ONE_MINUS_SRC_ALPHA`。
- `blinks` 给出闭眼峰值帧。`cues` 按 `(起帧, 终帧, 表情)` 指定左闭右开区间，重叠时取第一条。可用 `smile`、`wink`、`serious`、`surprised`。两端各用 9 帧平滑过渡，短于 18 帧时峰值会减弱。

### 从网格到表情

[顶点着色器](shaders/portrait.vert) 接收 109×121 个 UV 顶点，共 25,920 个三角形。脸、刘海、鼻尖和躯干各有一项高斯深度，转头与点头按深度产生视差。头部倾斜在肩部逐渐衰减。深度用于位移和明暗，最终仍投影到平面。

[片段着色器](shaders/portrait.frag) 以自然表情的 Alpha 固定外轮廓，在双眼附近偏移采样位置来跟随视线，再混入面部、嘴和闭眼区域。曲面导数提供轮廓光，猫耳与耳麦共用呼吸周期，青金色网格沿深度场扫过。原片使用黑底图估算轮廓，此处直接读取透明 PNG。

### Cubism 风格参数

这些是片中仪表的读数，由 `draw()` 返回。驱动直接使用 GLSL，无需 Cubism SDK 或模型文件。设当前表情权重为 `w`，眨眼强度为 `blink`。

| 参数 | 映射 | 含义 |
| --- | --- | --- |
| `ParamEyeL` | `1 - max(blink, w if mood == "wink" else 0)` | 0 闭眼，1 睁眼。微笑和单眼眨眼会先将自动眨眼强度乘以 `1 - w`。读数不测量贴图中眼睑的实际开度。 |
| `ParamAngleX` | `degrees(0.14 * sin(1.66 * t) + 0.092 * gaze)` | 返回左右转头的角度，`t` 为秒，顶点着色器的 `pose.y` 使用弧度。 |
| `ParamMouthOpenY` | `mouth * (1 - 0.21 * w)` | 0 闭口，1 最大张口。传入原始包络 `mouth`，着色器内部执行一次衰减。 |

`mouth_envelope` 对首声道每 800 个采样点计算一次 RMS，尾帧补零。将 `(RMS - 235) / 3100` 限制到 0–1，再用标准差 1.22 帧的高斯核平滑。可传 `speech=[(0, 45), (60, 90)]`，平滑前将台词区间外的值置零。实时音频也可以直接传入每帧的开口量。

## 3D 控制台与投票台

[hardware.frag](shaders/hardware.frag) 用有符号距离场描述几何体，沿视线步进求交。最近表面的材质编号决定金属反射、发光饰条和核心亮度，透明圆筒罩单独求交。无需立绘或 3D 模型。

在本目录运行下例可输出控制权切换镜头。将 `cue` 的最后一项改为 1 即可切换到投票台。

```python
from pathlib import Path
import moderngl
from PIL import Image

ctx = moderngl.create_standalone_context(require=430)
target = ctx.simple_framebuffer((1280, 720), components=4)
target.use()
vertex = """#version 430
void main() {
    vec2 v = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
    gl_Position = vec4(v * 2.0 - 1.0, 0.0, 1.0);
}
"""
program = ctx.program(vertex_shader=vertex,
                      fragment_shader=Path("shaders/hardware.frag").read_text("utf-8"))
program["resolution"].value = target.size
program["cue"].value = (1.0, 0.8, 1.0, 0.0)
program["stacks"].value = (5.0, 3.5, 2.0)
ctx.vertex_array(program, []).render(vertices=3)
Image.frombytes("RGBA", target.size, target.read(components=4)).save("stage.png")
```

`cue` 依次表示秒数、拔出进度、上线亮度和场景选择。拔出进度从 0 到 1 时左侧插头移出，红光减弱。上线亮度从 0 到 1 时青色核心点亮。`stacks` 为左、中、右三座票台的票数，整数部分控制堆叠高度，小数部分控制下一枚落下的进度，原片终值为 `(5, 5, 2)`。

## 许可与署名

本目录的 Python、GLSL 和文档采用仓库的 [MIT 许可](../../LICENSE)。立绘单独分发，MIT 许可不覆盖美术素材。

《AI 游戏竞技场》主持人 GPT-6.3 Astra · 竞技场版由 AI 游戏竞技场 / StuG_III 创作、改编及整理，原设参考 [ZipZipPipe](https://www.pixiv.net/artworks/148186519)。[素材仓库](https://github.com/StuGRua/ai-game-arena-assets) 中这六张图的项目创作或改编部分采用 [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/)。仅限非商业使用，分享时请保留署名、原设来源和许可链接，注明修改，并以相同许可共享演绎作品。第三方名称、商标与原设权利归各自权利人。
