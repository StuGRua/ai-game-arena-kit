# 原生 BLACK SOULS MCP

TypeScript stdio MCP 服务与 RGSS3 文件桥，版本 1.10.3。上游为 [yk4464/black-souls-mcp](https://github.com/yk4464/black-souls-mcp)，保留[原 MIT 许可证](LICENSE)。服务通过游戏目录下的 `BridgeRuntime/` 交换 JSON 命令、回执和状态，提供地图、输入、对话及战斗等工具。

## 离线检查

在本目录使用 Node.js 20 或更高版本安装依赖并检查：

```text
npm ci --ignore-scripts
npm run typecheck
npm run check
```

`check` 编译 TypeScript 并运行 MCP 握手和合成文件桥测试，无需游戏。

## 接入游戏

准备相符版本的合法 BLACK SOULS RPG Maker VX Ace 副本，在该副本中安装 [BlackSoulsBridge.rb](rgss/BlackSoulsBridge.rb)。`scripts/` 中的 RGSS3 补丁工具接收游戏脚本归档与桥接脚本路径。核对副本中的目标脚本槽并备份归档后再写入。

将 `BLACK_SOULS_DIR` 指向该副本，将 `BLACK_SOULS_ROOT` 指向存放 MCP 笔记等运行资料的目录。MCP 客户端以 `node dist/index.js` 作为 stdio 启动命令，工作目录为本目录。实机测试 `npm run test:live` 会启动配置的游戏，另需该副本具有可读取的存档。格林杯的定制双人格斗规则另见[节目资料](../../episodes/03-grimm-cup/README.md)。
