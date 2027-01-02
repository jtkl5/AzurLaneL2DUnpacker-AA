# 碧蓝立绘工坊（AzurLaneL2DUnpacker-AA）

![平台 Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D4)
![运行环境 .NET Framework 4.8](https://img.shields.io/badge/Runtime-.NET%20Framework%204.8-512BD4)
[![许可证 GPL-3.0-only](https://img.shields.io/badge/License-GPL--3.0--only-2563EB)](LICENSE)
[![Latest Release](https://img.shields.io/badge/Download-Latest%20Release-168558)](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)

Windows 端的《碧蓝航线》皮肤查找、解包与预览工具，支持 Live2D、Spine 4.3 动态立绘与静态立绘。

> **[Releases 下载](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)**
>
> 下载 `AzurLaneL2DUnpacker-AA-Release.zip`，解压到可写目录后运行 `1.0.4.exe`。游戏资源需自行准备。

## 界面预览

![主界面与折叠筛选栏](docs/images/main-window.png)

![Live2D 预览窗口](docs/images/preview-window.png)

*预览截图中的游戏角色立绘版权归原权利人所有，源码仓库不包含任何游戏素材。*

## 功能一览

### 资源查找与皮肤库
- 扫描本地 `AssetBundles` 目录或通过 ADB 读取 MuMu 模拟器中的皮肤资源，支持查看与复制 ADB 日志。
- 按舰种、阵营、主题、双形态、触点数据筛选，按资源名或商店档期排序。
- 支持碧蓝航线 WIKI 角色属性搜索，空格组合关键词，`#标签` 精确匹配完整标签（例如 `#米白色`）。
- 支持卡片视图与列表视图、收藏、多选「同时预览」、清单确认批量删除。
- 皮肤库自动缓存本地预览卡片，支持离线浏览。

### 皮肤解包
- 支持解包静态立绘（可选表情差分与面部贴片）、Live2D、Spine 4.3 动态立绘。
- 支持拖入本地文件、目录、ZIP 或 APK 手动解包。
- 自动配对双形态皮肤（Live2D + 动态立绘 / 双动态立绘），单次勾选同时解包，支持检索缺失的另一形态。

### 预览与互动
- **Live2D**：按游戏配置自动关联触点与互动规则，支持多阶段点击、双轴拖动、限时连击、长按松手与参数联动；顶栏切换双形态；支持 60 / 90 / 120 FPS 与跟随显示器帧率、视线跟随、重播入场、原版背景与动态壁纸导出。
- **Spine 4.3 动态立绘**：支持常态与 EX 态互动（点击与滑动触发）、骨骼触点、换装/表情切换、姿态保存与顶栏一键「重置姿态」。
- **静态立绘**：支持点击触点、表情快选、语音台词联动表情、呼吸与点击抖动、EX / 常态变体切换、原版背景与本地背景目录匹配。
- **触点编辑**：三种预览均支持「编辑触点」与「移动触点」，可调整触点位置、自定义绑定并一键恢复默认。
- **语音与全屏**：读取本地游戏语音包播放台词与语音，支持按角色切换誓约前后；按 `F11` 进入沉浸全屏，按 `H` 切换港区界面显示。加载画面包含原创帕秋莉像素动画。

### 画面增强与离线 AI 超分
- **实时画面增强**：Live2D 与 Spine 内置自然、轻度锐化与 Anime4K 三档画面选项。
- **内置离线 AI 超分**：
  - 静态立绘「AI 超分」与 Live2D「画面」菜单内置 **Real-CUGAN Pro 2×**，直接可用。
  - 在「设置」中勾选启用 **Real-ESRGAN Anime 6B** 后，静态立绘与 Live2D 均可选用 **2×** 与 **4×** 档位。
  - 所有 AI 超分产物仅写入独立缓存目录，支持与原图切换对比和一键清除，不修改原文件。
- **以图搜角色（实验性）**：在「设置」开启后，可在皮肤库「工具」中通过本地图片查找相似角色候选（需按[说明](tools/CharacterSearch/README.md)单独准备环境与模型）。

## 快速开始

**系统要求**：Windows 10（1903+）或 Windows 11 64 位，[.NET Framework 4.8+](https://learn.microsoft.com/zh-cn/dotnet/framework/install/versions-and-dependencies)。动态预览需要支持 OpenGL 的显卡驱动，离线 AI 超分需要支持 Vulkan 的显卡驱动。

完整发行包无需另装 Python 或 .NET 8；若解包工具提示缺少 `MSVCP140.dll`，请安装 [Visual C++ x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist?view=msvc-170)。

1. 前往 [Releases](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest) 下载 `AzurLaneL2DUnpacker-AA-Release.zip`，解压到普通可写目录（不要放在 `C:\Program Files`）。
2. 双击 `1.0.4.exe`。首次启动会自动从 `tools\PreviewRuntime\Live2DCubismCore.zip` 释放 64 位 Live2D 核心 DLL。完整发行包已随附 Spine 4.3 运行时、皮肤索引、中文名/互动/语音表、WIKI 标签与精简 AI 超分引擎。
3. 设置输出目录，点「自动查找皮肤」选择 MuMu 实例或本地 `AssetBundles` 目录，勾选皮肤后点「解包所选」，完成后在皮肤库双击卡片预览。
4. 从旧版升级时，解压到新目录并将输出目录指向原有 `Output` 即可。

## 常用快捷键

| 按键 / 操作 | 动态预览（Live2D / Spine） | 静态立绘预览 |
| --- | --- | --- |
| 滚轮 | 以鼠标位置为中心缩放 | 以鼠标位置为中心缩放 |
| 左键拖动 | 非触点区域平移画面 | 非触点区域平移画面 |
| 左键双击 | — | 适应窗口（非编辑模式） |
| `空格` | 播放 / 暂停 | — |
| `Ctrl+F` | 搜索动作，`Enter` 试播 | — |
| `Home` | 适应窗口 | 适应窗口 |
| `F11` | 进入 / 退出沉浸全屏 | 进入 / 退出沉浸全屏 |
| `H` | 沉浸全屏下显示 / 隐藏港区界面 | — |
| `Esc` | 收起动作列表 / 退出全屏 / 关闭窗口 | 退出全屏 / 关闭窗口 |

## 常见问题

**如何更新互动规则、名称或语音表？**
Live2D 预览中打开「语音与互动 → 规则关联 → 更新并重新关联」。刷新中文名或语音表时，先将 `data\` 下[对应旧 JSON](data/README.md) 移出备份，再点击主界面「工具 → 补齐中文名与语音互动表…」。

**MuMu 模拟器连不上？**
确认模拟器已开启 ADB 调试并进入桌面，点「查看 ADB 日志」核对实例、端口与授权状态。

**提示缺少 `Live2DCubismCore.dll`？**
检查解压目录是否可写，以及 `tools\PreviewRuntime\Live2DCubismCore.zip` 是否完整或被拦截；恢复压缩包后重启程序。

**AI 超分缓存存在哪里？**
静态立绘缓存在 `CardCache\painting_ai\`，Live2D 缓存在模型目录旁的 `textures_ai\`。详细说明见[离线 AI 超分说明](tools/AiUpscale/README.md)。

## 从源码构建

需要 Windows x64、.NET Framework 4.8 与 Windows PowerShell 5.1（直接调用系统 `csc.exe /langversion:5` 编译）。在源码根目录依次运行：

```powershell
.\scripts\setup-tools.ps1
.\scripts\fetch-data.ps1
.\build.ps1 -OpenSource
```

| 组件 | 说明 |
| --- | --- |
| AssetStudioModCLI / Python 3.12 / vgmstream | `setup-tools.ps1` 安装解包、立绘合成与语音解码工具（加 `-Download` 免交互）。 |
| Real-CUGAN / Real-ESRGAN | `setup-tools.ps1` 下载固定官方版本，校验 SHA-256 后提取所需模型、运行库与上游许可。 |
| `Live2DCubismCore.dll` | 从 [Cubism SDK for Native](https://www.live2d.com/en/sdk/download/native/) 获取 Windows x64 版放入 `tools\PreviewRuntime\`。 |
| `spine-csharp.dll` | 按[第三方组件声明](docs/THIRD_PARTY_NOTICES.md)准备 Spine 4.3 通用 C# 库，编译前放入 `tools\PreviewRuntime\`。 |
| 本地数据表 | `fetch-data.ps1` 生成缺失的名称、互动、语音表与皮肤索引；离线可用 `-LocalCN`，WIKI 标签加 `-IncludeWikiTags`，详见[数据准备说明](data/README.md)。 |

两个脚本均支持 `-CheckOnly` 检查。仅编译测试可直接运行 `.\build.ps1 -OpenSource`。

<details>
<summary>构建与打包参数（维护者）</summary>

- `build.ps1`：`-OpenSource` 缺少 Spine 时自动定义 `NO_SPINE`；`-NoSpine` 强制禁用 Spine；`-TestOutput <路径>` 输出到指定文件。默认输出 `1.0.4.exe`。
- `fetch-data.ps1`：`-IncludeWikiTags` 获取 WIKI 标签；`-Revision <commit>` 指定国服数据源提交。
- `package-release.ps1`：默认导出洁净源码至 `dist/source-clean/`（不含二进制与模型权重）；`-ReleaseBundle` 打包可运行发行版至 `dist/`，加 `-IncludeLocalData` 附带十一张本地衍生表，加 `-IncludeWikiTags` 附带 WIKI 标签。

</details>

## 许可与声明

- **程序代码与通用 UI**：[GNU GPL-3.0-only](LICENSE)，附第 7 条运行库链接例外（允许与用户自备的 `Live2DCubismCore.dll`、`spine-csharp.dll` 编译、链接、组合和运行，不授予两库再分发权；源码仓库与开源构建均不捆绑两库）。
- **加载动画与东方二创（方案 B）**：`src/Assets/patchouli-loading.png` 中的帕秋莉像素动画与 `src/LoadingArt.cs` 中的「少女祈祷中...」为独立非商用东方 Project 同人作品，原作及角色权利归上海爱丽丝幻乐团（ZUN）所有，遵循[东方二次创作指南](https://touhou-project.news/guideline/)，不在 GPL 与商业再许可范围内。
- **第三方组件与数据**：运行库、工具、Anime4K、Real-CUGAN（MIT）、Real-ESRGAN（BSD-3-Clause + MIT）及 Python 依赖许可详见[第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md)。角色属性标签来自[碧蓝航线 WIKI](https://wiki.biligame.com/blhx/首页)及编者，一般内容适用 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/deed.zh)（游戏素材及另有声明内容除外）。
- **免责声明**：本项目由爱好者独立开发，与游戏官方、Live2D、Esoteric Software 及上海爱丽丝幻乐团无隶属关系。游戏素材及商标归各权利人所有，请勿二次分发游戏资源。

[详细使用说明](使用说明.txt) · [第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md) · [离线 AI 超分说明](tools/AiUpscale/README.md) · [数据准备说明](data/README.md) · [许可证全文](LICENSE)
