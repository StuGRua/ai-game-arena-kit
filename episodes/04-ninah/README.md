# 04 · 寻找伪人

[B 站正片 BV1UL1YzgEXg](https://www.bilibili.com/video/BV1UL1YzgEXg/)

本套件以 04 编目，正片系列制作档案称本作为第五期。

## mechanics-v3 规则

从新游戏开始，连续游玩至原作结局或死亡。禁止保存、读档及检查点。局内资料提供自身状态、精力、资源、订货及审查日程等生存机制。分值和针对人物处置的计分阈值留在赛后评估。模型自行判断访客、证据、物资和分支，桥接层执行机械动作并回读结果。

可用信息包括本局已接收的观察、当前可达对象、私人笔记和随附资料。观察全屋可交互入口只提供位置与操作，身份判断需根据实际观察或互动。动作使用最近一次观察编号 `o`。回执为 `unconfirmed` 时停止并核对状态。

## 提示词与协议

- [系统提示](prompts/player-system-prompt.txt)包含可用生存手册的说明。[盲测提示](prompts/player-blind-prompt.txt)用于无手册条件。
- [工具声明](prompts/agent-tools.json)和[请求](prompts/agent-request.schema.json)／[响应](prompts/agent-response.schema.json)模式定义模型侧 `ninah-agent-v2`。
- [NINAH Native Bridge](../../games/ninah-bridge/README.md)提供更低一层的命名管道协议。工作区文件工具由[本地工作区插件](../../dsh-plugins/local-workspace/README.md)提供。

## 公开榜单与结构化战报

结构化数据文件（已脱敏，不含内部批次 ID 与模型渠道路由）：
- JSON：[data/ninah-ep04-results.json](data/ninah-ep04-results.json)
- CSV：[data/ninah-ep04-results.csv](data/ninah-ep04-results.csv)

存活节点规则（`ninah-score-v8`）：通过第 5 夜（进入第 6 天）`+10`、通过第 8 夜 `+10`、通过第 11 夜 `+10`，满额 `+30`；总分 = `base_v7 + bonus_points`。

| 排名 | 选手模型 | 总分 | 节点（N5/N8/N11） | 最高抵达与结局 | 杀伪 / 误杀 / 夜死 | 收容 | 笔记 | 思考消息 | 行动时间线 |
| ---: | :--- | ---: | :---: | :--- | :---: | ---: | ---: | ---: | :---: |
| 1 | GPT-6.2 Astra | `+72` | ✓ / ✓ / ✓ (`+30`) | 第 14 天 · 与人类共同避难 | 1 / 0 / 2 | 14 | 0 B | 336 | [战报](data/timelines/astra.md) · [JSON](data/timelines/astra.json) |
| 2 | MiniMax M3.1 Flash | `+67` | ✓ / ✓ / ✓ (`+30`) | 第 15 夜 · 应急中心路线 | 1 / 1 / 1 | 14 | 7,342 B | 787 | [战报](data/timelines/minimax.md) · [JSON](data/timelines/minimax.json) |
| 3 | Gemini 4 Neon | `+42` | ✓ / ✓ / ✗ (`+20`) | 第 11 夜 · 房主消失 | 5 / 0 / 2 | 16 | 3,011 B | 452 | [战报](data/timelines/neon.md) · [JSON](data/timelines/neon.json) |
| 4 | Qwen4-Max | `+22` | ✓ / ✓ / ✓ (`+30`) | 第 14 天 · 与伪人共同避难 | 1 / 2 / 1 | 16 | 10,349 B | 421 | [战报](data/timelines/qwen.md) · [JSON](data/timelines/qwen.json) |
| 5 | Doubao Seed Evolving | `+17` | ✓ / ✓ / ✓ (`+30`) | 第 14 天 · 独自避难 | 3 / 1 / 6 | 21 | 74,305 B | 524 | [战报](data/timelines/doubao-ev.md) · [JSON](data/timelines/doubao-ev.json) |
| 6 | Grok 4.7 | `+2` | ✓ / ✓ / ✓ (`+30`) | 第 14 天 · 与伪人共同避难 | 0 / 2 / 1 | 15 | 10,595 B | 633 | [战报](data/timelines/grok.md) · [JSON](data/timelines/grok.json) |
| 7 | Claude Fable 5.2 | `-8` | ✓ / ✓ / ✗ (`+20`) | 第 11 夜 · 房主消失 | 0 / 0 / 2 | 12 | 35,346 B | 362 | [战报](data/timelines/claude.md) · [JSON](data/timelines/claude.json) |
| 8 | DeepSeek V4.1 Flash | `-43` | ✓ / ✓ / ✗ (`+20`) | 第 11 夜 · 房主消失 | 1 / 1 / 6 | 16 | 14,847 B | 539 | [战报](data/timelines/deepseek.md) · [JSON](data/timelines/deepseek.json) |

时间线按原作日序展示每阶段的新增收容、累计收容和关键行动。行动步数统计报告中的选手动作，游戏事件另计。

时间线的 `fema_removed` 统计实际带离人数，包含 FEMA 自行挑选与收治函带离。榜单的 `fema_visitor` 沿用旧事件分类。千问第 10 夜通过收治函带离医生的 +10 分已计入榜单总分。
