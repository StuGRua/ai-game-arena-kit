# DSH 本地路径守卫工作区（`local-workspace`）

[← 返回技术套件总览](../../README.md)

纯 Node.js 实现的进程内虚拟工作区插件，让大模型安全地读写个人笔记、检索只读资料和查看工作区图片——**无需 Docker Desktop、无需 WSL、不开放 `bash` 执行器**。

## 解决什么问题？

在长程游戏实测（如 04 期《寻找伪人》）中，我们需要让 AI 自己记笔记、翻参考资料，同时必须严格防止模型读到宿主目录或篡改只读文件。本插件在 Node 进程内完成了虚拟路径映射与安全拦截：

- **分区权限清晰**：`/work` 可读写（存放玩家笔记），`/reference` 与 `/observations` 强制只读。
- **防路径逃逸**：每次读写与搜索前均校验路径规范化与 `realpath` 真实父目录，拦截 `..` 穿越、Windows 盘符/UNC 路径、以及指向宿主外部的 `symlink` / `junction`。
- **安全检索**：通过受控 `ripgrep` 参数白名单执行检索，禁止跟随符号链接，并在输出中剥离宿主机真实盘符路径。

## 快速接入

### 1. 作为 DSH 插件加载（`provider.mjs`）

将 [provider.mjs](provider.mjs) 加载到提供 DSH 文件系统与子进程服务的宿主中，`apply(ctx, config)` 接收以下配置：

| 字段 | 必填 | 用途 |
| :--- | :-: | :--- |
| `runtime` | 是 | DSH 安装目录（包含 `node_modules/@deepseek-ai/`） |
| `host_root` | 是 | 虚拟工作区对应的本地根目录 |
| `directory` | 是 | 独立的运行记录目录 |
| `run_id` | 是 | 本次运行标识 |
| `segment_id` | 否 | 会话段标识，默认 `0000` |
| `rg_path` | 否 | 可信 `ripgrep` 可执行文件绝对路径（Windows DSH 内置版本可省略） |

### 2. 直接在 Node.js 中调用（`local-workspace.mjs`）

```js
import { LocalWorkspace } from './local-workspace.mjs'

const ws = new LocalWorkspace({ directory, workspaceRoot, runId })
await ws.start()
const content = await ws.fs('read', { path: '/work/notes.md' })
await ws.close()
```

## 离线测试

无需安装 DSH 或 `ripgrep`，在当前目录运行（需要 Node.js 20+）：

```powershell
node --test workspace.test.mjs
```

覆盖 6 项核心用例：工具白名单校验、读写编辑 Schema、越界/盘符/只读写入拦截、junction/symlink 逃逸拦截、虚拟根重定向拒绝、以及 `rg` 参数与路径剥离校验。
