# 碧蓝立绘工坊（AzurLaneL2DUnpacker-AA）

面向 Windows x64 的《碧蓝航线》本地皮肤解包与预览工具。你可以从自己的游戏资源中挑选皮肤，解包后在同一个蓝白界面里整理立绘、比较形态和试听语音。

- **查找与筛选**　自动查找皮肤，支持本地文件和 MuMu 模拟器。连接异常时可查看 ADB 诊断日志。顶部「筛选」一键展开或折叠，保留当前选择。
- **皮肤库**　直接勾选卡片，点「同时预览」并排比较。支持批量删除和缺失资源检查。
- **预览**　支持静态立绘、Live2D、Spine 4.3 与双形态切换。左键拖动平移，滚轮缩放。按 F11 进入 1:1 实机港区风格的沉浸全屏，按 H 切换港区界面。加载时显示原创帕秋莉像素动画。

## 使用可运行包

将整个发行包解压到可写目录，双击 `1.0.0.exe`。Spine 已内嵌。启动时若缺少 `tools\PreviewRuntime\Live2DCubismCore.dll`，程序会优先从该目录的 `Live2DCubismCore.zip` 提取 Windows x64 DLL，再依次查找该目录和程序目录中的 `CubismSdkForNative-*.zip` 等含 Cubism 的压缩包。已有 DLL 不覆盖，原 ZIP 会保留，删除 DLL 后可重启恢复。只放入来源可信且有权使用的压缩包。

GitHub Release 完整可运行包已在 `data\*.json` 中备好舰船与皮肤中文名、Live2D 互动规则、语音映射与台词、WIKI 角色标签，解压后即可离线使用。皮肤分类索引已内嵌。

源码构建或自定义更新时，可通过「工具 → 补齐中文名与语音互动表…」补齐缺表，关闭下载窗口后生效。也可在程序根目录运行 `.\scripts\fetch-data.ps1` 后重启。已有表会保留。

标签来自碧蓝航线 WIKI 各页编者，一般内容适用 CC BY-NC-SA 3.0，游戏素材及另有声明的内容除外。

## 从源码开始

需要 64 位 Windows、.NET Framework 4.8 和 Windows PowerShell 5.1。将源码放在可写目录，在含 `build.ps1` 的项目根目录运行。编译使用系统自带的 C# 5 编译器。

**只想先编译**，直接运行 `.\build.ps1 -OpenSource`。没有工具、预览库或游戏表也能编译。空索引下仍可浏览本地文件，按舰种等筛选和双形态配对需要补表后重编。默认输出 `1.0.0.exe`，已有安装请使用独立目录。

**准备解包和完整预览**，先按下表准备有权使用的预览库，再执行以下三步。

```powershell
.\scripts\setup-tools.ps1
.\scripts\fetch-data.ps1
.\build.ps1 -OpenSource
```

| 功能 | 需要准备的文件或操作 |
|---|---|
| 解包、立绘合成、语音解码 | 第一步交互安装 AssetStudioModCLI、Python 3.12 嵌入版及依赖、vgmstream。可用 `-Download` 免交互安装缺少的目录。保留已有组件目录 |
| Live2D | 自行从 [Cubism SDK for Native](https://www.live2d.com/en/sdk/download/native/) 取得 Windows x64 的 `tools\PreviewRuntime\Live2DCubismCore.dll`。仅预览时加载 |
| Spine 4.3 | 按[运行时许可和版本说明](docs/THIRD_PARTY_NOTICES.md)准备通用版 `tools\PreviewRuntime\spine-csharp.dll`。开源构建只引用它，运行时仍需此文件 |
| 名称、双形态、互动和语音表 | 第二步只补齐缺失的表。离线可用 `-LocalCN` 指定同一版本的 CN 目录。WIKI 标签需显式加 `-IncludeWikiTags`，见[数据说明](data/README.md) |

两个准备脚本都支持 `-CheckOnly`，只读报告文件状态。解包需要自备游戏文件。若启动时提示缺少组件，请检查 `tools` 和 `data` 是否与程序同级。

## 构建与发布

- `-OpenSource` 缺少 Spine 时自动定义 `NO_SPINE`。后补 DLL 需重编。即使已备好 DLL 也可用 `-OpenSource -NoSpine` 禁用 Spine 预览。
- 不加开源开关的本地开发构建要求两种运行库和皮肤索引，默认内嵌 Spine。加载时优先使用外部 DLL，缺失时才使用内嵌资源。只使用可信来源的库。
- 验证构建可用 `-TestOutput` 指定现有目录下的独立文件。`.\scripts\package-release.ps1` 按白名单导出 `dist/source-clean/`，通过检查后生成相邻的 `source-clean-SHA256SUMS.txt`。仅发布审核过的快照。
- `.\scripts\package-release.ps1 -ReleaseBundle` 使用完整的本地工具、两种预览库和皮肤索引，在 `dist/` 生成 `release-bundle/`、`AzurLaneL2DUnpacker-AA-Release.zip` 和 SHA-256 清单。默认不带外部数据表。加 `-IncludeLocalData` 打包九张本地衍生表，加 `-IncludeWikiTags` 打包 WIKI 标签。分发前请另行核对运行库、工具与数据的授权。

## 许可与权利

原创程序代码和通用 UI 采用 [GNU GPL-3.0-only，附第 7 条链接例外](LICENSE)。例外允许与用户自备的 Live2D Core、Spine Runtimes 编译、链接、组合和运行。两个库各自适用上游许可，源码与开源构建均不捆绑它们。

**方案 B** 将帕秋莉动画和「少女祈祷中...」文案作为独立的非商用东方 Project 同人作品，遵循[上海爱丽丝幻乐团指南](https://touhou-project.news/guideline/)。GPL 对程序的商业授权不涵盖这些素材。商业分发前请移除、替换或另行取得授权。着色器和字形另有许可。

本项目由爱好者独立开发，与游戏官方、Live2D、Esoteric Software 和上海爱丽丝幻乐团无隶属关系，未获其背书。游戏素材及商标归各权利人所有。请仅处理有权使用的文件，勿随项目分发游戏资源。

[使用说明](使用说明.txt) · [第三方组件、许可与素材分离](docs/THIRD_PARTY_NOTICES.md) · [许可证全文](LICENSE)
