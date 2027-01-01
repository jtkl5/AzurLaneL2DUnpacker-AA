# 本地数据

源码仅保留本说明。游戏表、台词、衍生索引和 WIKI 快照涉及原作与编者权利，均不纳入 Git 或干净源码包。程序不附带皮肤、模型、语音或游戏客户端。

## 准备方式

在项目根目录用 Windows PowerShell 运行。先通过 `.\scripts\setup-tools.ps1` 准备 Python，也可为数据脚本指定 `-Python` 和本机 Python 3.12 可执行文件的完整路径。

```powershell
.\scripts\fetch-data.ps1 -CheckOnly
.\scripts\fetch-data.ps1
.\build.ps1 -OpenSource
```

默认从 [AzurLaneLuaScripts 的固定 CN 快照](https://github.com/AzurLaneTools/AzurLaneLuaScripts/tree/a815b9ff6b714d11167ebccb52ff0c3d69c365f0/CN) 读取七张表。可用 `-Revision` 指定其他完整提交号。脚本只解析字面量，不执行 Lua。已有同名文件会保留。需整套更新时，先在独立源码目录生成并核对，再自行备份和替换。

**离线方式**　从有权使用的游戏文件中导出同版、可解析的 Lua 文本，按以下布局整理后运行 `.\scripts\fetch-data.ps1 -LocalCN .\CN`。此参数指向 CN 目录，不接受原始 APK 或编译后的 Lua 字节码。

- `sharecfgdata/` 下放 `ship_skin_template.lua`、`ship_data_statistics.lua`、`shop_template.lua`、`ship_skin_words.lua`。
- `sharecfg/` 下放 `ship_l2d.lua`、`ship_l2d_tips.lua`、`ship_skin_words_extra.lua`。

## 文件用途

| 文件 | 用途 |
|---|---|
| `skin-catalog.json` | 舰种、阵营、主题、商店档期、双形态配对与触点提示。编译时嵌入，变更后重编 |
| `names.json`、`live-catalog.json` | 资源名称和 Live2D 关联规则。生成的名称取自皮肤表，不含旧版人工别名 |
| `ship_skin_words`、`ship_skin_words.json` | 自备原始台词表或 JSON。程序优先读取 JSON，也可在本地导入已有台词表 |
| `voice-map.json`、`voice-map-extra.json`、`voice-lines-extra.json`、`oath-lines.json` | 语音包映射、补充映射与台词、誓约台词。首次生成时主表包含全量记录，补充表为空对象。实际音频另由本地游戏提供 |
| `interaction-actions.json`、`interaction-states.json` | 旧版附加互动配置，需自备，生成器不重建这些文件 |
| `wiki-tags.json` | 可选的 WIKI 角色检索标签 |

联网获取标签需显式运行 `.\scripts\fetch-data.ps1 -IncludeWikiTags`。来自[碧蓝航线 WIKI](https://wiki.biligame.com/blhx/首页)及各页编者，通常适用 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/deed.zh)，游戏素材与单独声明的内容除外。请保留署名和修订来源，遵守非商业性和相同方式共享要求。缓存仅用于本地复核，详见[标签工具说明](../tools/WikiTags/README.md)。
