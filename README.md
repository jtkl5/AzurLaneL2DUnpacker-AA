# 碧蓝立绘工坊（AzurLaneL2DUnpacker-AA）

![平台 Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D4)
![运行环境 .NET Framework 4.8](https://img.shields.io/badge/Runtime-.NET%20Framework%204.8-512BD4)
[![许可证 GPL-3.0-only](https://img.shields.io/badge/License-GPL--3.0--only-2563EB)](LICENSE)
[![Latest Release](https://img.shields.io/badge/Download-Latest%20Release-168558)](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)

碧蓝立绘工坊可以从本地游戏文件或 MuMu 模拟器中查找、解包《碧蓝航线》皮肤。你可以在皮肤库里并排比较换装，切换双形态，也可以打开 Live2D 预览，探索触摸动作并试听角色语音。

> **[Releases 下载可运行版](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)**
>
> 选择 `AzurLaneL2DUnpacker-AA-Release.zip`，完整解压后双击 `1.0.0.exe`。完整发行包附带精简的 Real-CUGAN 和 Real-ESRGAN，离线 AI 超分无需另装引擎。游戏资源需自行准备。

## 界面预览

![主界面与折叠筛选栏](docs/images/main-window.png)

![Live2D 预览窗口](docs/images/preview-window.png)

*注：预览截图中的游戏角色立绘版权归原权利人所有，本源码仓库不包含任何游戏素材。*

## 核心功能

- **自动查找与模拟器连接**　自动扫描本地目录或已连接的 MuMu 模拟器，支持一键复制 ADB 诊断日志。展开顶部「筛选」可按舰种、阵营、主题组合查找，收起后保留条件。还可按商店档期排序，或在「全部类型」中只看双形态。
- **全类型皮肤解包**　支持静态立绘（可选表情差分）、Live2D 和 Spine 4.3 动态立绘，自动配对双形态。直接勾选多张卡片，点「同时预览」并排比较。批量删除前可核对清单，程序会跳过无法安全处理的项目。
- **按官方规则预览**　Live2D 支持多阶段点击、互动分支与双形态切换。Spine 4.3 按官方动作状态机处理 EX 态点击和滑动，支持姿态记忆、重置与稳定的骨骼锚点。静态立绘可切换表情和 EX 变体，播放呼吸、抖动效果并加载原版背景。互动、台词与誓约语音取决于本地资源和规则。
- **编辑触点**　三种预览都能进入「编辑触点」并选择「移动触点」。编辑时拖动触点不会触发角色互动。
  - 按 `F11` 进入 1:1 实机港区风格的沉浸全屏，按 `H` 隐藏或显示港区界面。加载时可见原创帕秋莉像素动画。
- **离线 AI 超分与画面增强**　Live2D 和 Spine 内置 Anime4K。静态立绘「AI 超分」和 Live2D「画面」均可直接使用 Real-CUGAN Pro 2×（`models-pro`）或 4×（`models-se`），无需开启实验功能。生成过程只写缓存，保留原 PNG 和原贴图。切换原图与缓存时保留取景、触点和表情。输出最长边默认限制为 10240 像素。
- **角色属性检索与可选实验功能**　支持碧蓝航线 WIKI 角色属性搜索。输入 `#标签` 可精确匹配，例如 `#米白色`。在「设置」的实验性功能中可启用 Real-ESRGAN Anime 6B（静态立绘和 Live2D）、Waifu2x（Live2D）或以图搜角色。

## 快速开始（普通用户）

**运行环境**　64 位 Windows 10（1903 及以上）或 Windows 11，使用系统自带的 [.NET Framework 4.8 或更高版本](https://learn.microsoft.com/zh-cn/dotnet/framework/install/versions-and-dependencies)。动态预览需要支持 OpenGL 的显卡驱动。

完整可运行版**无需额外安装 Python 或 .NET 8**，通常也无需另装 VC++ 运行库。若解包组件提示缺少 `MSVCP140.dll`，请安装微软提供的 [Visual C++ x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist?view=msvc-170)。

1. **下载并解压。** 前往 [Releases](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest) 下载 `AzurLaneL2DUnpacker-AA-Release.zip`，完整解压到**普通可写目录**，避开通常需要管理员权限的 `C:\Program Files`。
2. **双击 `1.0.0.exe`。** 首次启动若缺少 Live2D 核心，程序会从 `tools\PreviewRuntime\Live2DCubismCore.zip` 提取 64 位 DLL，保留原压缩包。完整版已内嵌 Spine 4.3 运行时和皮肤分类索引，并随附中文名、互动规则、语音表与 WIKI 标签。语音音频来自本地游戏文件。
3. **选择皮肤。** 设置输出目录，点击「自动查找皮肤」，选择 MuMu 实例或本地 `AssetBundles` 目录，勾选皮肤后点击「解包所选」。也可把资源包直接拖入主窗口手动解包。完成后在皮肤库中双击卡片即可预览。

## 常用快捷键与常见问题

| 动态预览快捷键 | 操作 |
| --- | --- |
| 滚轮 | 以鼠标所在位置为中心缩放 |
| 左键拖动 | 在非触点区域平移画面 |
| `空格` | 播放或暂停当前动作 |
| `Ctrl+F` | 搜索动作，按 `Enter` 试播 |
| `Home` | 恢复适应窗口的取景 |
| `F11` | 进入或退出沉浸全屏 |
| `H` | 在沉浸全屏中显示或隐藏港区界面 |
| `Esc` | 收起动作列表、退出沉浸全屏，或在普通窗口中关闭预览 |

**游戏出新皮肤后如何更新互动规则或名称表？**

在 Live2D 预览中打开「语音与互动 → 规则关联」，点「更新并重新关联」。要刷新中文名或语音表，先将 `data\` 下[对应的旧 JSON](data/README.md) 移到目录外备份，再点「工具 → 补齐中文名与语音互动表…」。下载成功后关闭下载窗口即可生效，无需重启。工具只补缺表，默认使用固定版本的国服数据。若该版本尚未收录新皮肤，需等待数据更新或用脚本指定更新的提交。

**MuMu 模拟器连接失败怎么办？**

确认模拟器已开启 ADB 调试并进入桌面。点击「查看 ADB 日志」，核对实例、端口、授权状态和原始报错。可点「复制日志」辅助排查，分享前请隐去设备标识和个人路径。

**启动提示缺少 `Live2DCubismCore.dll`？**

确认解压目录可写，再检查 `tools\PreviewRuntime\Live2DCubismCore.zip` 是否漏解压或被安全软件隔离。从可信的完整发行包恢复压缩包后重启。自动提取会保留已有 DLL。若首选 ZIP 缺失，程序还会在该目录和程序根目录查找 `CubismSdkForNative-*.zip` 等 Cubism 压缩包。

**哪些 AI 功能需要额外准备？**

内置离线 AI 超分需要支持 Vulkan 的显卡驱动。推荐先用 Real-CUGAN Pro 2×。开启「Live2D 细节增强」即可优先加载离线贴图。启用 Real-ESRGAN 后也可从 Live2D「画面」菜单生成贴图。Waifu2x 需另备引擎和模型，以图搜角色需准备独立运行环境、ONNX 模型和本地索引。详见[离线 AI 贴图说明](tools/AiUpscale/README.md)与[以图搜角色说明](tools/CharacterSearch/README.md)。常规预览和内置 Anime4K 无需这些组件。

## 从源码构建（开发者）

准备 Windows x64、.NET Framework 4.8 和 Windows PowerShell 5.1。构建脚本使用系统自带的 C# 5 编译器。请在独立、可写的源码目录中操作，默认输出为项目根目录下的 `1.0.0.exe`。

如需完整预览，先按下表准备有权使用的运行库。在含 `build.ps1` 的目录打开 Windows PowerShell，依次运行以下命令。

```powershell
.\scripts\setup-tools.ps1
.\scripts\fetch-data.ps1
.\build.ps1 -OpenSource
```

| 组件 | 准备方式与用途 |
| --- | --- |
| Real-CUGAN / Real-ESRGAN | 运行 `scripts\setup-tools.ps1` 下载固定版本，校验 SHA-256 后仅安装所需模型、程序、发布版运行库及许可。 |
| AssetStudioModCLI / Python 3.12 / vgmstream | 第一步交互安装解包工具、嵌入式 Python 及立绘合成依赖、语音解码工具。加 `-Download` 可免交互安装缺失组件，保留已有目录。 |
| `Live2DCubismCore.dll` | 从 [Cubism SDK for Native](https://www.live2d.com/en/sdk/download/native/) 取得 Windows x64 版，放入 `tools\PreviewRuntime\`。仅在 Live2D 预览时加载。 |
| `spine-csharp.dll` | 按[运行时许可与版本说明](docs/THIRD_PARTY_NOTICES.md)准备 Spine 4.3 通用版，编译前放入 `tools\PreviewRuntime\`。开源构建只引用它，运行时仍须保留。 |
| 本地数据表 | 第二步补齐缺失的名称、互动、语音表与皮肤索引。离线可用 `-LocalCN` 指定同版 CN 目录。WIKI 标签需单独选择，详见[数据准备说明](data/README.md)。 |

两个准备脚本都支持 `-CheckOnly` 只读检查。仅验证编译时可直接运行 `.\build.ps1 -OpenSource`。缺少皮肤索引时会嵌入空索引，仍可浏览本地文件。补齐索引后需重新编译，才能使用舰种筛选和双形态配对。

<details>
<summary>构建选项与打包脚本说明（维护者向）</summary>

- **构建选项**　`-OpenSource` 在缺少 Spine 时自动定义 `NO_SPINE`，补入 DLL 后需重编。即使已有 DLL，也可用 `-OpenSource -NoSpine` 禁用 Spine 预览。用 `-TestOutput` 指定已有目录中的独立输出文件，避免覆盖现有程序。
- **本地构建**　不加 `-OpenSource` 时需要两种运行库和皮肤索引，默认内嵌 Spine。运行时优先加载外部 Spine DLL，缺失时再用内嵌版本。请只使用可信且获授权的库。
- **更新数据**　`.\scripts\fetch-data.ps1 -IncludeWikiTags` 额外获取 WIKI 标签。`-Revision` 可指定国服数据源的完整提交哈希。脚本保留已有表，手动运行后重启程序。皮肤索引变更需要重编。
- **导出源码**　`.\scripts\package-release.ps1` 按白名单导出 `dist/source-clean/`，Git 洁净源码不含可执行二进制文件或模型权重，通过检查后在旁边生成 `source-clean-SHA256SUMS.txt`。
- **打包可运行版**　`.\scripts\package-release.ps1 -ReleaseBundle` 使用本地工具、两种预览库和皮肤索引，在 `dist/` 生成 `release-bundle/`、`AzurLaneL2DUnpacker-AA-Release.zip` 和 SHA-256 清单。先运行工具安装脚本，确保两套精简引擎均已就绪。默认不带外部数据表。加 `-IncludeLocalData` 打包十一张本地衍生表（含 `spine-catalog.json` 和 `expression-catalog.json`），加 `-IncludeWikiTags` 打包 WIKI 标签。分发前须分别核对工具、运行库、数据及素材的授权。

</details>

## 开源许可与声明

- **程序代码与通用 UI**　原创代码与通用 UI 采用 [GNU GPL-3.0-only](LICENSE)，附第 7 条运行库链接例外。例外允许与用户自备的 `Live2DCubismCore.dll`、`spine-csharp.dll` 编译、链接、组合和运行，仅适用于权利人授予该例外的代码。两库各自适用上游许可，例外不授予两库的再分发权。源码仓库和开源构建均不捆绑两库。
- **加载动画与东方二创独立说明**　`src/Assets/patchouli-loading.png` 中的原创帕秋莉像素动画与 `src/LoadingArt.cs` 中的「少女祈祷中...」彩蛋属于独立的非商用东方 Project 同人作品。原作及角色权利归上海爱丽丝幻乐团（ZUN）所有。两项作品遵循[东方二次创作指南](https://touhou-project.news/guideline/)，不在 GPL 授权及商业再许可范围内。商业分发前请独立移除、替换或另行取得授权。该分离不限制 GPL 代码本身的商业使用。
- **第三方组件与数据致谢**　运行库、工具、着色器及字形等许可详见[第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md)。角色属性标签来自[碧蓝航线 WIKI](https://wiki.biligame.com/blhx/首页)及各页编者。一般内容适用 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/deed.zh)，游戏素材及另有声明的内容除外。使用相关内容时请保留署名与修订来源，标明改动，遵守非商业性与相同方式共享要求。
- **免责声明**　本项目由爱好者独立开发，与游戏官方、Live2D、Esoteric Software 及上海爱丽丝幻乐团无隶属关系，未获其背书。游戏素材及商标归各权利人所有。请仅处理有权使用的本地文件，切勿二次分发游戏资源。

[详细使用说明](使用说明.txt) · [第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md) · [数据准备说明](data/README.md) · [许可证全文](LICENSE)
