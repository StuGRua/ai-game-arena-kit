# 03 · 类魂格林杯

[B 站正片 BV1Nssv6gEHD](https://www.bilibili.com/video/BV1Nssv6gEHD/)

八位选手分两组单循环。小组赛每场固定两局并换边，场胜、场平、场负分别积 3、1、0 分。每组前两名晋级，半决赛与决赛先赢三小局。淘汰赛平局重开，小组赛平局占一局。技术中断按赛制处理。

每小局双方各自暗交 0 至 5 件装备禁单，公开并集后暗选八槽配装。原生 ATB 决定行动窗口，等待输入期间冻结游戏逻辑。同窗双方锁定动作组后逐动作交替，单方就绪可执行整组。第 100 窗结算后仍无胜负则记自然平局。

| 材料 | 用途 |
| --- | --- |
| [玩家核心提示](prompts/player-core.txt) | 信息边界、配装锁定、动作提交和回执 |
| [玩家规则](prompts/player-rules.txt) | 游戏资源、战斗与工具限制 |
| [邀请杯规则](prompts/cup-player-rules.md) | 分组、同分、禁用、换边和赛段信息 |
| [ATB 规则与清单](prompts/ATB规则与清单.md) | 正式杯参数与早期 ATB 原型说明 |
| [构筑池](data/pool.json) · [决策目录](data/decision-catalog.json) | 准入装备、道具、技能与选招资料 |

[BLACK SOULS MCP](../../games/blacksouls-mcp/README.md) 提供通用 RGSS3 游戏接入。格林杯决斗脚本依赖专用挑战存档和脚本装载配置，公开资料可用于读规则、查构筑与核对选招信息。
