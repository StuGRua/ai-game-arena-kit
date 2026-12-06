# DSH 本地工作区

在 Node.js 中提供虚拟路径文件工具。`/work` 可读写，`/reference` 与 `/observations` 只读。访问前检查路径与真实父目录。使用本机 Node.js 和 ripgrep，无需 Docker、WSL 或 shell 执行器。

## 使用

将 [provider.mjs](provider.mjs) 加载到提供 DSH 文件系统与子进程服务的宿主。插件的 `apply(ctx, config)` 需要以下配置，均由宿主提供：

| 字段 | 用途 |
| --- | --- |
| `runtime` | DSH 安装目录，含 `node_modules/@deepseek-ai/` |
| `host_root` | 虚拟工作区对应的本地目录 |
| `directory` | 独立的运行记录目录 |
| `run_id` | 本次运行标识 |
| `segment_id` | 可选，会话段标识，默认 `0000` |
| `rg_path` | 可信 ripgrep 程序的绝对路径。Windows DSH 内置版本可省略此字段 |

子进程提供程序只运行宿主指定的 ripgrep，搜索目标经路径检查，参数限于检索选项。宿主应仅开放文件读写、检索和工作区图片工具。此模块限制 DSH 经过该提供程序的调用，文件目录和宿主配置应由可信使用方控制。

可直接从 [local-workspace.mjs](local-workspace.mjs) 导入 `LocalWorkspace`，传入 `{ directory, workspaceRoot, runId }`，调用 `start()` 后用 `fs(op, args)` 操作虚拟路径，结束时调用 `close()`。

在本目录使用 Node.js 20 或更高版本运行 `node --test`。测试只用本地临时文件，无需 DSH 或 ripgrep。
