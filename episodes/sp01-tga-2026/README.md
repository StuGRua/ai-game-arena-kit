# SP01 · TGA 2026 十二席十项预测

[B 站上集 BV1PEkkzJEuh](https://www.bilibili.com/video/BV1PEkkzJEuh/) · [Bilibili Toy 预测页](https://www.bilibili.com/toy/tga-2026-ballot/index.html)

十二席于北京时间 2026-12-02 03:03 封票。按官方年度游戏获奖者在该席预测中的第 1 至第 6 位，依次给 5、4、3、2、1、0 分。九项分类奖每中一项得 2 分。总分上限 23 分，同分并列。个人心选、把握度、GTA VI 五格看板只供解读。

[GOTY 单题](prompts/prompt.zh.md) · [九分类奖单题](prompts/categories.zh.md) · [十项合卷](prompts/final-all10.zh.md) · [候选名单](prompts/nominees.json) · [封票汇总](verification/2026-12-02-终极十项封票.md)

## 独立复算

从 [The Game Awards 官方奖项页](https://thegameawards.com/categories)核对获奖者。创建 UTF-8 的 `official-results.json`，顶层为一个对象，包含[候选名单](prompts/nominees.json)中的全部 10 个 `id`。每个值填写该奖项实际得主在名单中的完整名称，例如年度游戏使用键 `game-of-the-year`，每项仅填一个得主。

在 `verification/` 下使用 Node.js 20 或更高版本运行：

```text
node test-score-final10.mjs
node score-final10.mjs score final10-20261202-manifest.json official-results.json
```

[公开清单](verification/final10-20261202-manifest.json)内嵌 12 张计分票，可离线复算。输出的 `runValid: null` 表示复算使用公开票面，原会话未在此复核。清单内的 SHA-256 对应原冻结输入和原答卷，供持有原文件时对照。独立检查自己的 Markdown 答卷可运行 `node score-final10.mjs validate answer.md`。另可用含 `seats` 的清单指定每席的 `seat` 和相对 `file`，校验自己保存的答卷或 JSONL 日志后计分。
