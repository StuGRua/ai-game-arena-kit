# NINAH Native Bridge

Windows 下的 BepInEx IL2CPP 插件。插件通过本地命名管道接收 JSON 请求，Unity 主线程读取可见状态、调用原生交互并回读效果。协议和动作回执可离线验证。

## 构建与启动

使用自备的合法《寻找伪人》1.3.19（Unity 6000.3.10f1）隔离副本。安装匹配的 BepInEx IL2CPP，并用该游戏生成 `BepInEx/interop/`。编译目标为 .NET 6，使用装有 .NET 6 目标包的 .NET SDK。在本目录运行：

```powershell
$gameDirectory = Read-Host '安装了 BepInEx 的游戏副本绝对路径'
dotnet build NativeBridge/NativeBridge.csproj -p:NINAH_GAME_DIR="$gameDirectory"
```

`$(NINAH_GAME_DIR)` 也可通过同名环境变量设置。构建时读取游戏副本下的 `BepInEx/core/` 与 `BepInEx/interop/`。把生成的 `Ninah.NativeBridge.dll` 放进该副本的 `BepInEx/plugins/`，并在独立 Windows 用户或其他能隔离 Unity 存档的环境启动。插件启动时核对 Unity 版本、原生游戏二进制指纹与明确指定的存档目录。不要与旧 `ArenaBridge.dll` 同时加载。

在独立、可写的运行目录创建 `launch.json`，按实际环境填写：

| 字段 | 值 |
| --- | --- |
| `run_id` | 1–100 个 ASCII 字母、数字或连字符 |
| `start_kind` | `fresh_new_game` |
| `game_directory` | 当前游戏副本绝对路径 |
| `persistent_data_directory` | 当前隔离环境的 Unity `Application.persistentDataPath` 绝对路径 |

将 `NINAH_NATIVE_LAUNCH` 设为这个文件的绝对路径，从能继承该环境变量的环境启动游戏并手工选择新游戏。每局使用新的运行目录，`ready.json` 会记录桥已就绪。桥禁用游戏内的手动存档交互，游戏启动与存档隔离由使用方管理。

## 命名管道协议

管道名为 `ninah-v2-<run_id>`，在 Windows 上连接 `\\.\pipe\ninah-v2-<run_id>`。仅允许同一系统用户连接。每条连接传入一行 UTF-8 JSON（以 LF 结束，最多 65536 字节），保持连接直到收到一行应答。示例为 `demo` 局的只读查询：

```json
{"protocol":2,"run_id":"demo","request_id":"observe-1","op":"observe","args":{}}
```

- [Wire.cs](NativeBridge/Wire.cs) 定义请求和回执。响应包含 `result`、`observation` 和 `media`。图片通过运行目录下的相对路径引用。
- [PipeEndpoint.cs](NativeBridge/PipeEndpoint.cs) 将请求送入队列。[NativeHost.cs](NativeBridge/NativeHost.cs) 驱动主线程动作，将交互、输入、可见状态与回读串起来。
- 调用方先以 `attach` 注册控制器，再以 `heartbeat` 续租。执行动作时带上 `controller_id`、`connection_generation`、唯一的 `action_id` 和最近的 `observation_id`。状态机校验当前动作，并提供 `receipt` 查询。遇到结果未确认时先核对回执和当前状态。
- [节目工具模式](../../episodes/04-ninah/prompts/)是面向模型的另一层接口。应用需自行将 `game_*` 工具映射到桥的原生操作，并控制模型可读文件。运行目录的 `operator-audit/` 供维护者查看，含原生审计事件与可能剧透的状态。

## 离线测试

使用 .NET 8 SDK 或兼容 SDK，在本目录运行：

```text
dotnet run --project tests/NativeContracts
dotnet run --project tests/RoomEntryFixture
```

测试仅链接无游戏依赖的源码和夹具，覆盖请求与回执、动作状态及房间入口。赛后评分表、私有渠道配置和原运行文件不随桥分发。桥内的评分事件只记录原生事件，不计算分值。

[NativeImage.cs](NativeBridge/NativeImage.cs) 中的 Unity 6 图像 ABI 处理基于 atomichunter691 的 NINH-VR-Mod，沿用其 [MIT 许可证](LICENSE.NINH-VR-Mod)。
