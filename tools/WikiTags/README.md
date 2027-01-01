# AA 版角色属性索引

数据来自[碧蓝航线WIKI](https://wiki.biligame.com/blhx/首页)的舰娘图鉴及各页编者。2026-12-28 核对了[robots 规则](https://wiki.biligame.com/robots.txt)和[站点许可信息](https://wiki.biligame.com/blhx/api.php?action=query&meta=siteinfo&siprop=rightsinfo&format=json)。规则未排除本次使用的 api.php。站点声明游戏素材权利归相应权利人，rightsinfo 未提供再分发许可。仅本地个人使用，快照、标签 JSON、诊断、夹具与测试结果均不打包。角色归属从 AzurLaneTools/AzurLaneLuaScripts 的 CN 游戏表生成。

在项目根目录用 PowerShell 执行。只依赖 Python 标准库。应用读取本地文件，不会联网更新标签。

```powershell
$python = '.\tools\PaintingRuntime\python.exe'
$tool = '.\tools\WikiTags\fetch_wiki_tags.py'
$cn = '.\scratch\independent\cn'
& $python -B -X utf8 $tool --cn $cn --page 海风 --out scratch/wiki-tags/sample.json
& $python -B -X utf8 $tool --cn $cn --delay 3
& $python -B -X utf8 $tool --cn $cn --offline
```

- 第一条只生成样例。第二条使用缓存并补抓缺页。第三条完全离线重建。要更新已有快照，在第二条后加 `--refresh`。指定 CN 目录时，sharecfgdata 下应包含同一版本的 ship_data_statistics.lua 和 ship_skin_template.lua。脚本按角色组和资源名核对归属，缺表时保留已有索引。
- 舰娘、方案舰娘、META舰娘和联动舰娘四个分类分别按 API 续页，另保留已经核对图鉴的七个未分类联动页，主命名空间每批至多 20 页。串行请求，间隔至少 1 秒，异常指数退避。遇到限流时等待后再次执行第二条。未取齐时保留已有索引。原文与版本在 scratch/wiki-tags/cache/pages，诊断在 scratch/wiki-tags/wiki-tags.report.json。
- 仅从舰娘图鉴读取发色、瞳色、萌点、性格、身份、关键词、持有物和特性标签。仅萌点和特性标签按顿号拆开。同项保留首次出现顺序。剥离可确定的链接、黑幕、粗体、斜体和无参数的成对行内样式标记，复杂标记留空。每次生成均从原字段核对完整值。
- 优先按 skins.painting → group → ships.name 与页面名和图鉴名称逐字核对。重名或写法不同的 17 组另核对阵营、舰种和名称，见 ROLE_PAGES。归属不唯一时留空。表外资源保留原有的名称、括号别名与语音组校验。finder_names 仅供普通名称检索，游戏名不进入标签。
- 运行后重启 AA。程序仅读取 data/wiki-tags.json。皮肤库和自动查找共用标签搜索。文件缺失时仍可按资源名和类型搜索。
