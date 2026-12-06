# DSH 多模态图像上下文插件（`image-context`）

[← 返回技术套件总览](../../README.md)

面向多模态长程 Agent 的轻量上下文治理插件：在每次模型请求前，自动将**已经随成功响应消费过的历史游戏截图**降级为轻量文本占位，避免多轮视觉游玩导致上下文 token 迅速爆炸。

## 核心机制

- **精准卸载，不丢当前帧**：只替换早于最近一次成功响应的历史图像，新采集的猫眼画面、体检特写和当前观察帧完整保留。
- **失败回合安全回退**：如果上一轮请求因网络中断、报错或触及 `max_tokens` 未正常完成，相关图像不会被卸载，确保重试时模型依然看得到画面。
- **原位替换，无损日志**：仅在会话送给模型的消息视图中原位替换像素载荷，原始附件与磁盘观测日志不受影响。

## 快速接入

### 1. 作为 DSH 插件加载

宿主加载 [image-context.mjs](image-context.mjs)，调用 `apply(ctx, { sessionId })` 并注入 `tokenMeter`。插件挂载于 `agent/pre-step` 钩子，仅作用于指定的 `sessionId`，不影响其他并发会话。

### 2. 自定义宿主直接调用

```js
import { offloadConsumedImages } from './image-context.mjs'

// session 需提供 surface.nodes、eventAt、deriveEventMessage 与 append
offloadConsumedImages(session, tokenMeter)
```

## 离线测试

无需 DSH、真实图片文件或模型连接，在当前目录运行（需要 Node.js 20+）：

```powershell
node --test image-context.test.mjs
```

覆盖 5 项核心用例：仅卸载成功响应前的旧图、失败/中断/超长回合保护、首图与完整体检批次滞后卸载、原位占位替换无损日志、以及多会话隔离。
