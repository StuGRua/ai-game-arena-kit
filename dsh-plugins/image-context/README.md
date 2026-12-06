# DSH 图像上下文插件

在指定 DSH 会话的每次模型请求之前，将已经随成功响应送达的旧图像替换为文字占位，保留原附件、日志和新一轮图像。响应因中断、错误或长度限制结束时，相关图像保留在上下文中。

宿主加载 [image-context.mjs](image-context.mjs)，为 `apply(ctx, { sessionId })` 提供目标会话 ID，并注入 `tokenMeter`。插件使用 `agent/pre-step` 和 DSH 会话的消息替换 API。自定义宿主也可调用 `offloadConsumedImages(session, tokenMeter)`，其中会话需提供 `surface.nodes`、`eventAt`、`deriveEventMessage` 和 `append`。

在本目录使用 Node.js 20 或更高版本运行 `node --test`，无需 DSH、图像文件或模型连接。
