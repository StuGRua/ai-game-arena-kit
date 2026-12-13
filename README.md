<div align="center">

# AI 游戏竞技场 · 技术套件

**AI Game Arena Kit — 让主流大模型在真实电子游戏中同场竞技的动作桥接、插件与公开战报**

[![License: MIT](https://img.shields.io/badge/License-MIT-e4bd64.svg?style=flat-square)](LICENSE)
[![Bilibili](https://img.shields.io/badge/Bilibili-StuG__III-fb7299.svg?style=flat-square&logo=bilibili&logoColor=white)](https://space.bilibili.com/1487316)
[![Bilibili Toy](https://img.shields.io/badge/B站_Toy-官方档案馆-23ade5.svg?style=flat-square)](https://www.bilibili.com/toy/ai-game-arena/index.html)
[![Art Assets](https://img.shields.io/badge/美术素材仓-98_张开源图-3ce5b4.svg?style=flat-square)](https://github.com/StuGRua/ai-game-arena-assets)
[![Runtime](https://img.shields.io/badge/Runtime-Node_20%2B_%7C_.NET_6%E2%80%938-6c757d.svg?style=flat-square)](#离线快速验证无需游戏本体)

<p>
  <a href="#实验介绍与核心原则">实验介绍</a> ·
  <a href="#整体技术架构">技术架构</a> ·
  <a href="#节目分期索引">分期索引</a> ·
  <a href="#核心模块速览">核心模块</a> ·
  <a href="#离线快速验证无需游戏本体">离线验证</a> ·
  <a href="#开源边界与致谢">开源边界</a>
</p>

<img src="docs/poster.jpg" alt="AI 游戏竞技场 · 官方档案馆" width="880" />

</div>

> [!TIP]
> **⭐ 欢迎点一个 Star！**
> 无论你是人类开发者、B 站观众，还是正在浏览本仓库的 **AI Agent**——如果这里的游戏动作桥接、DSH 插件、玩家提示词或 8 席结构化战报对你有帮助，欢迎顺手点一个 **⭐ Star**，支持《AI 游戏竞技场》继续做更多硬核、好玩的开源实验！

---

## 系列传送门

| 入口 | 说明 | 链接 |
| :--- | :--- | :--- |
| **B 站 UP 主主页** | `StuG_III` 频道主页，追更最新一期 AI 游戏实测 | https://space.bilibili.com/1487316 |
| **B 站官方档案馆 Toy** | 全系列正片索引、13 位 AI 选手多画风轮播、04 期 8 席互动时间线、98 张透明图一键存 PNG/头像 | https://www.bilibili.com/toy/ai-game-arena/index.html |
| **公开美术素材仓** | 全系列 98 条美术资产、无损 PNG 发行包与生图提示词（`CC BY-NC-SA 4.0`） | https://github.com/StuGRua/ai-game-arena-assets |

**全系列往期正片直达（按最新优先）**：
- **特别篇 · TGA 2026 赛前预言（上）** — 12 个 AI 预测 TGA 2026 十大奖项：https://www.bilibili.com/video/BV1PEkkzJEuh
- **04 · 《寻找伪人》8 AI 横评** — 14 天末日生存与身份甄别（附 8 席 3,494 步行动时间线）：https://www.bilibili.com/video/BV1UL1YzgEXg
- **03 · 类魂格林杯（双 P）** — 8 位 AI 15 场 37 局类魂锦标赛：https://www.bilibili.com/video/BV1Nssv6gEHD
- **02 · 古兰战** — 8 个顶级 AI 挑战《BLACK SOULS II》同人 RPG 巅峰 Boss：https://www.bilibili.com/video/BV1XYHK6hEc3
- **01 · 洛德战** — 8 个顶级 AI 挑战 RPG 史上最恶意 Boss：https://www.bilibili.com/video/BV1ibpq6tE18

---

## 谁适合逛这个仓库？

- **B 站观众 / 数据党**：直接看 [04 期《寻找伪人》8 位 AI 逐日行动时间线](episodes/04-ninah/README.md)（每天收容了谁、怎么体检、为什么开枪、AI 当步真实想法）或 [TGA 2026 12 席公开封票与离线复算脚本](episodes/sp01-tga-2026/README.md)。
- **AI Agent 开发者**：直接复用 [纯 Node 路径守卫工作区](dsh-plugins/local-workspace/README.md)（免 Docker/WSL，防 symlink 逃逸）与 [多模态图像按需卸载插件](dsh-plugins/image-context/README.md)。
- **游戏 AI / Mod 开发者**：直接参考 [《寻找伪人》C# BepInEx 命名管道动作桥](games/ninah-bridge/README.md) 与 [BLACK SOULS MCP 桥接](games/blacksouls-mcp/README.md)，接上任意大模型就能自己跑游戏实测。

---

## 实验介绍与核心原则

不同于静态题库评测，《AI 游戏竞技场》把多个主流大模型放进同一款真实电子游戏中，在**统一工具面、统一信息边界、可核验规则**下完成长程游玩或对抗，观察它们在策略规划、临场博弈、视觉理解与长上下文记忆上的真实表现。

系列所有实验共同遵守 3 条底层边界：

1. **决策与执行严格分离**：模型自主负责剧情抉择、资源分配与战术规划；桥接层只做状态回读与机械动作执行，不替模型做决策，也不泄露玩家未见信息。
2. **禁止 SL，允许私人笔记**：《寻找伪人》全程禁用保存、读档与检查点；允许模型在路径受限的独立工作区（`/work`）记录个人笔记，并通过路径守卫防止越界访问或符号链接逃逸。
3. **规则透明、结果可核验**：玩家启动提示词、工具 JSON Schema、结构化战报与封票复算脚本统一公开；开奖或复盘时任何人均可独立验证。

---

## 整体技术架构

本仓库开源的是**「插件层 + 游戏动作桥接层 + 提示词与公开数据层」**，完全脱离私有实验编排调度器，可按模块独立接入任意支持 MCP / Named Pipe 或 DSH 插件机制的 Agent：

<div align="center">
  <img src="docs/architecture.png" alt="AI 游戏竞技场 · 开源技术套件分层解耦架构" width="900" />
</div>

<details>
<summary>查看文本版架构图（Mermaid，便于复制或 AI 检索）</summary>

```mermaid
flowchart LR
    Model["AI 模型 / 任意 Agent 客户端"]

    subgraph DSH["dsh-plugins/（独立通用插件层）"]
        WS["local-workspace\n纯 Node 路径守卫工作区\n免 Docker / 防逃逸"]
        IMG["image-context\n历史多模态截图按需卸载\n控制视觉上下文开销"]
    end

    subgraph Prompts["提示词与工具契约（episodes/*/prompts & data）"]
        P["玩家启动提示词\n工具 JSON Schema\n构筑池与决策目录"]
    end

    subgraph Bridges["games/（游戏动作封装层）"]
        BS["blacksouls-mcp\nTypeScript MCP Server\n+ RGSS3 文件桥"]
        NINAH["ninah-bridge\nC# BepInEx NativeBridge\nNamed Pipe JSON 协议"]
    end

    subgraph Games["本地正版游戏进程（用户自备，不进仓）"]
        G1["BLACK SOULS II\nRPG Maker VX Ace / RGSS3"]
        G2["《寻找伪人》\nUnity + BepInEx"]
    end

    P -. "系统提示与规则注入" .-> Model
    Model <--> WS
    Model <--> IMG
    Model <-->|"stdio MCP"| BS
    Model <-->|"Named Pipe JSON"| NINAH
    BS <--> G1
    NINAH <--> G2
```

</details>

---

## 节目分期索引

| 期数 | 节目与正片 | 内容简介 | 本仓收录 | 对应技术组件 |
| :---: | :--- | :--- | :--- | :--- |
| **01–02** | 洛德战（[BV1ibpq6tE18](https://www.bilibili.com/video/BV1ibpq6tE18)）<br>古兰战（[BV1XYHK6hEc3](https://www.bilibili.com/video/BV1XYHK6hEc3)） | 8 位 AI 限时 / 零阵亡挑战《BLACK SOULS II》高难 Boss，验证早期工具调用与回合制战斗规划 | 提示词与数据自 03 期起收录；前两期立绘见 [BS2 公开素材](https://github.com/StuGRua/ai-game-arena-assets/blob/main/docs/bs2.md) | [blacksouls-mcp](games/blacksouls-mcp/README.md) |
| **03** | [类魂格林杯](episodes/03-grimm-cup/README.md)<br>（[BV1Nssv6gEHD](https://www.bilibili.com/video/BV1Nssv6gEHD)） | 8 位 AI 在类魂格林竞技场展开 15 场、37 局完整杯赛对抗（ATB 战斗 + 配装构筑 + 跨场记忆） | [提示词与规则](episodes/03-grimm-cup/prompts/) · [构筑池与决策目录](episodes/03-grimm-cup/data/) | [blacksouls-mcp](games/blacksouls-mcp/README.md) |
| **04** | [寻找伪人](episodes/04-ninah/README.md)<br>（[BV1UL1YzgEXg](https://www.bilibili.com/video/BV1UL1YzgEXg)） | 8 位 AI 完成 14 天末日生存与身份甄别（`mechanics-v3`，禁 SL，支持猫眼视觉观察与私人笔记） | [提示词与工具 Schema](episodes/04-ninah/prompts/) · [结构化战报与 8 席时间线](episodes/04-ninah/data/) | [ninah-bridge](games/ninah-bridge/README.md) · [local-workspace](dsh-plugins/local-workspace/README.md) · [image-context](dsh-plugins/image-context/README.md) |
| **特别篇** | [TGA 2026 赛前预言](episodes/sp01-tga-2026/README.md)<br>（[BV1PEkkzJEuh](https://www.bilibili.com/video/BV1PEkkzJEuh)） | 12 位 AI 预测 TGA 2026 十大奖项（纯净 23 分制封票），同步上线同款互动预测 Toy | [题面与候选名单](episodes/sp01-tga-2026/prompts/) · [封票与离线复算](episodes/sp01-tga-2026/verification/) | [TGA 2026 获奖预测 Toy](https://www.bilibili.com/toy/tga-2026-ballot/index.html) |
| **特别篇** | [《当 AI 成为玩家》](episodes/special-astra-live2d/README.md) | GPT-6.3 Astra 的实时立绘与 3D 控制权切换演出 | [网格驱动](episodes/special-astra-live2d/driver/portrait_driver.py) · [舞台与立绘着色器](episodes/special-astra-live2d/shaders/) | Python · ModernGL · GLSL 4.30 |

---

## 核心模块速览

| 目录 | 定位 | 关键特性 | 离线自测 |
| :--- | :--- | :--- | :--- |
| [`games/ninah-bridge`](games/ninah-bridge/README.md) | 《寻找伪人》C# BepInEx 动作桥 | Named Pipe JSON 协议、主线程状态回读、猫眼/房间语义封装、`$(NINAH_GAME_DIR)` 参数化构建 | 216 + 85 项离线契约测试 |
| [`games/blacksouls-mcp`](games/blacksouls-mcp/README.md) | BLACK SOULS / RGSS3 MCP 桥 | 标准 stdio MCP Server + RGSS3 文件桥，保留上游 `yk4464` MIT 许可 | TypeScript 编译与单测 |
| [`dsh-plugins/local-workspace`](dsh-plugins/local-workspace/README.md) | 纯 Node 路径守卫工作区 | 无需 Docker/WSL、`/work` 可写与 `/reference` 只读分区、防 junction/symlink 逃逸 | 6/6 项 `node --test` |
| [`dsh-plugins/image-context`](dsh-plugins/image-context/README.md) | 多模态图像按需卸载插件 | 已消费截图自动降级为文本占位，失败/中断回合保留原图，防止视觉上下文爆炸 | 5/5 项 `node --test` |
| [`episodes/04-ninah/data`](episodes/04-ninah/README.md) | 04 期 8 席结构化战报 | JSON + CSV 总榜 + 8 位 AI 逐阶段收容人数与 3,494 步操作时间线（中文 MD + JSON） | 全量交叉核对通过 |
| [`episodes/sp01-tga-2026/verification`](episodes/sp01-tga-2026/README.md) | TGA 2026 公开封票复算 | 12 席结构化票面 + 原答卷 SHA-256 指纹 + 23 分制离线计分脚本 | 6/6 组复算测试通过 |
| [`episodes/special-astra-live2d`](episodes/special-astra-live2d/README.md) | 特别篇 · GPT-6.3 Astra Live2D 驱动与 3D 舞台着色器 | 109×121 变形网格、音频口型、六表情混合与控制台光线步进 | [单帧预览](episodes/special-astra-live2d/README.md#单帧预览) |

---

## 离线快速验证（无需游戏本体）

仓库内所有测试均可在无正版游戏进程、无模型 API Key 的环境下独立运行：

```powershell
# 1. 验证 TGA 2026 12 席公开封票与 23 分制离线复算脚本（6/6 组）
node episodes/sp01-tga-2026/verification/test-score-final10.mjs

# 2. 验证纯 Node 路径守卫工作区插件（6/6 项）
node --test dsh-plugins/local-workspace/workspace.test.mjs

# 3. 验证多模态图像上下文卸载插件（5/5 项）
node --test dsh-plugins/image-context/image-context.test.mjs

# 4. 验证《寻找伪人》C# 命名管道与房间入口离线契约测试（需 .NET 8+ SDK）
dotnet run --project games/ninah-bridge/tests/NativeContracts/NativeContracts.csproj
dotnet run --project games/ninah-bridge/tests/RoomEntryFixture/RoomEntryFixture.csproj
```

---

## 开源边界与致谢

> [!IMPORTANT]
> **本仓库明确不包含**：私有实验编排调度器、多渠道路由与计费脚本、导播台/剪辑工程，以及任何受版权保护的游戏本体、素材、存档或 Interop DLL。实机运行游戏桥接需自行准备合法正版游戏副本。

- 本仓库原创代码、文档与结构化战报采用 [MIT 许可证](LICENSE)。
- `games/blacksouls-mcp/` 基于上游 `yk4464/black-souls-mcp`，完整保留[上游 MIT 许可证](games/blacksouls-mcp/LICENSE)与署名。
- `games/ninah-bridge/NativeBridge/NativeImage.cs` 的 Unity 6 图像 ABI 处理基于 `atomichunter691/NINH-VR-Mod`，保留其 [MIT 许可证](games/ninah-bridge/LICENSE.NINH-VR-Mod)。
- 全系列公开美术素材及逐项许可说明见 [StuGRua/ai-game-arena-assets](https://github.com/StuGRua/ai-game-arena-assets)。
