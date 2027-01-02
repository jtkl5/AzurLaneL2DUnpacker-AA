# 碧蓝立绘工坊（AzurLaneL2DUnpacker-AA）

![平台 Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D4)
![运行环境 .NET Framework 4.8](https://img.shields.io/badge/Runtime-.NET%20Framework%204.8-512BD4)
[![许可证 GPL-3.0-only](https://img.shields.io/badge/License-GPL--3.0--only-2563EB)](LICENSE)
[![Latest Release](https://img.shields.io/badge/Download-Latest%20Release-168558)](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)

**碧蓝立绘工坊**是一款面向 Windows x64 的《碧蓝航线》皮肤查找、解包与鉴赏工具。支持从本地游戏目录或已连接的 MuMu 模拟器扫描资源，一键解包 **Live2D**、**Spine 4.3 动态立绘**与**静态立绘（含表情差分）**，并在内置窗口中按官方规则体验触摸互动、语音台词、双形态切换、原版背景与离线 **AI 超分**。

> **[前往 Releases 下载可运行版](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest)**
>
> 下载 `AzurLaneL2DUnpacker-AA-Release.zip`，完整解压到普通可写目录后双击 `1.0.4.exe` 即可运行。完整发行包已内置 Spine 4.3 运行时、十一张衍生数据表、WIKI 角色标签，以及精简合规的 Real-CUGAN / Real-ESRGAN 引擎，离线 AI 超分开箱即用。游戏资源需自行准备。

## 界面预览

![主界面与折叠筛选栏](docs/images/main-window.png)

![Live2D 预览窗口](docs/images/preview-window.png)

*注：预览截图中的游戏角色立绘版权归原权利人所有，本源码仓库不包含任何游戏素材。*

---

## 核心功能详解

### 1. 自动查找、模拟器直连与多维筛选
- **多来源自动扫描**：支持扫描本地 `AssetBundles` 目录，或通过 ADB 自动连接已开启调试的 MuMu 模拟器；连接异常时可在「查看 ADB 日志」中核对实例、端口、授权状态并一键复制诊断日志。
- **折叠筛选栏与档期排序**：展开顶部「筛选」可按**舰种、阵营、主题、双形态、触点数据**组合过滤，收起后保留当前条件；支持按**商店档期**从新到旧排序（含返场）。
- **碧蓝 WIKI 角色属性搜索**：覆盖普通舰船、方案舰、META 与联动角色，支持空格多条件组合（如 `黑紫 折扇`、`米白色 过膝袜`），输入 `#标签` 可精确匹配完整标签（如 `#米白色`）。
- **离线卡片库与安全管理**：已解包皮肤自动生成本地预览卡片缓存（`CardCache`），断开模拟器后仍可浏览；支持多选「同时预览」并排比较，批量删除前会逐项核对清单并跳过包含不明文件的目录。

### 2. 全类型皮肤解包与双形态配对
- **三种立绘全覆盖**：支持解包静态立绘（可选导出完整表情差分或轻量面部贴片）、Live2D 与 Spine 4.3 动态立绘；也可将资源包直接拖入主窗口手动解包。
- **双形态自动配对**：自动将同一皮肤的「Live2D + 动态立绘」或「双动态立绘」合并展示，勾选一次即可同时解包两套资源；仅解包单侧时支持检索「缺另一形态」并定位补全来源。
- **元数据自动提取**：解包静态立绘与 Spine 时自动从 Unity Prefab 提取官方触点区域、默认表情与面部贴片坐标（`.painting-meta.json` / `.spine-meta.json`），供交互预览直接使用。

### 3. 三模式官方规则交互预览

| 预览模式 | 核心交互与展示能力 |
| --- | --- |
| **Live2D** | 按国服 `ship_l2d` 配置自动关联互动规则，支持**多阶段点击、双轴拖动、限时连击、长按松手、参数联动与状态记录**；顶栏一键切换双形态；支持 60 / 90 / 120 FPS / 跟随显示器帧率档位、视线跟随、重播入场、加载原版背景与动态壁纸导出。 |
| **Spine 4.3 动态立绘** | 按官方动作状态机处理常态与 EX 态互动，支持**点击与滑动双触发进入 EX 待机**、`skin_change` / `multiple_face` / `action_enable` 规则、**稳定骨骼锚点**（避免触点在动画中跳闪）；自动持久化当前姿态（`data\spine-state.json`）并支持顶栏一键「重置姿态」。 |
| **静态立绘** | 完整支持 **Prefab 触点点击、表情快选、台词联动表情自动切换与定时恢复、呼吸与点击抖动、EX / 常态变体切换**，以及加载游戏原版背景或按编号匹配本地背景目录。 |

- **三模式统一触点编辑**：Live2D、Spine 与静态立绘均可在右侧抽屉切换至「触点编辑」，点击「移动触点」后直接点选或拖拽调整位置；**进入编辑模式后不会触发角色互动**，修改自动保存并支持一键恢复默认。
- **语音、台词与誓约切换**：按本地游戏语音包解码试听并与互动动作同步，支持在「语音与互动 → 语音」中按角色切换誓约前后语音。
- **沉浸全屏与加载动画**：按 `F11` 进入 1:1 实机港区风格的沉浸全屏，按 `H` 显示或隐藏港区界面；加载时可见原创帕秋莉像素动画。

### 4. 画面增强与离线 AI 超分（不修改原图）

离线 AI 超分本质上是通过神经网络对已有立绘或贴图进行放大重建，**不改变原始解包文件**，所有产物均写入独立缓存目录，可随时对比或清除。

| 预览模式 | 内置默认能力（无需配置） | 设置 → 实验性功能（可选） |
| --- | --- | --- |
| **静态立绘** | 顶栏「**AI 超分**」内置 **`Real-CUGAN Pro 2×`**（`models-pro`）与 `4×`（`models-se`），同步超分表情贴片；原图与缓存瞬时切换且保持取景、缩放与触点位置不变 | 开启 **Real-ESRGAN Anime 6B** 后在「AI 超分」菜单可选用（线稿更锐利，适合偏糊立绘） |
| **Live2D** | 内置自然抗锯齿、轻度锐化与 **Anime4K** 实时增强；「画面」菜单直接内置 **`Real-CUGAN Pro 2× / 4×` 离线 AI 贴图**（开启「Live2D 细节增强」后优先加载，支持热重载） | 可选 **Real-ESRGAN Anime 6B** 或外部 **Waifu2x** 生成 `textures_ai` 缓存 |
| **Spine 动态立绘** | 内置自然抗锯齿、轻度锐化与 **Anime4K** 实时三档切换 | — |

- **画质与稳定性保护**：
  - **RGB / Alpha 严格分离**：仅将纯 RGB 送入 `ncnn-vulkan` 引擎，原始 Alpha 通道由 Pillow `Lanczos` 独立放大后无损回合并原子写盘，杜绝透明边缘黑圈或透明度丢失；
  - **大图集 / 透明留白防偏色**：调用 Real-CUGAN 时统一关闭跨块同步（`-c 0`），避免 4096×4096 Live2D 图集或大面积透明留白立绘出现黑块与偏色；
  - **显存与尺寸安全上限**：静态立绘默认限制最长边 10240 像素；当原图原生 4× 超过 12288 像素时自动按 32 像素重叠网格分块推理并按全局坐标无缝拼接。

### 5. 其他可选实验功能
- **Real-ESRGAN Anime 6B**：在「设置 → 实验性功能」中勾选启用，路径留空自动使用发行包内置精简引擎，也可手动指定本地目录。
- **Waifu2x（Live2D）**：需用户自行下载官方 Windows 版 `waifu2x-ncnn-vulkan` 并在设置中指定路径。
- **以图搜角色**：在「设置」勾选开启后于皮肤库「工具」中使用，纯本地检索相似角色候选；需按[独立环境说明](tools/CharacterSearch/README.md)准备运行环境、ONNX 模型与本地索引。

---

## 快速开始（普通用户）

**运行环境**：64 位 Windows 10（1903 及以上）或 Windows 11，依赖系统自带的 [.NET Framework 4.8 或更高版本](https://learn.microsoft.com/zh-cn/dotnet/framework/install/versions-and-dependencies)。动态预览需要支持 OpenGL 的显卡驱动；内置离线 AI 超分需要支持 Vulkan 的显卡驱动。

完整可运行版**无需额外安装 Python 或 .NET 8**，通常也无需另装 VC++ 运行库。若解包组件提示缺少 `MSVCP140.dll`，请安装微软提供的 [Visual C++ x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist?view=msvc-170)。

1. **下载并解压**：前往 [Releases](https://github.com/jtkl5/AzurLaneL2DUnpacker-AA/releases/latest) 下载 `AzurLaneL2DUnpacker-AA-Release.zip`，完整解压到**普通可写目录**（避开需要管理员权限的 `C:\Program Files`）。
2. **双击 `1.0.4.exe`**：首次启动若缺少 Live2D 核心，程序会自动从 `tools\PreviewRuntime\Live2DCubismCore.zip` 提取 64 位 DLL 并保留原压缩包。完整版已内嵌 Spine 4.3 运行时和皮肤分类索引，并随附十一张中文名/互动/语音衍生表与 WIKI 角色标签；实际语音音频来自本地游戏文件。
3. **查找并解包皮肤**：设置输出目录，点击「自动查找皮肤」，选择 MuMu 实例或本地 `AssetBundles` 目录，勾选皮肤后点击「解包所选」。完成后在皮肤库双击卡片即可预览。
4. **从旧版升级**：建议将新版完整解压到新目录，启动后把输出目录指向旧版的 `Output` 即可直接读取已有解包结果，无需重新解包。

---

## 常用快捷键速查

| 快捷键 / 操作 | 动态预览（Live2D / Spine） | 静态立绘预览 |
| --- | --- | --- |
| 滚轮 | 以鼠标所在位置为中心缩放 | 以鼠标所在位置为中心缩放 |
| 左键拖动 | 在非触点区域平移画面 | 在非触点区域平移画面 |
| 左键双击 | — | 恢复适应窗口取景（非编辑模式） |
| `空格` | 播放或暂停当前动作 | — |
| `Ctrl+F` | 打开动作列表搜索，按 `Enter` 试播 | — |
| `Home` | 恢复适应窗口取景 | 恢复适应窗口取景 |
| `F11` | 进入或退出沉浸全屏 | 进入或退出沉浸全屏 |
| `H` | 在沉浸全屏中显示或隐藏港区界面 | — |
| `Esc` | 收起动作列表、退出沉浸全屏或关闭窗口 | 退出沉浸全屏或关闭窗口 |

---

## 常见问题（FAQ）

**1. 游戏更新新皮肤后，如何刷新互动规则、名称或语音表？**
在 Live2D 预览中打开「语音与互动 → 规则关联」，点击「更新并重新关联」。如需刷新中文名或语音表，请先将 `data\` 下[对应的旧 JSON](data/README.md) 移出备份，再在主界面点击「工具 → 补齐中文名与语音互动表…」，下载完成后关闭下载窗口即可生效。工具只补缺失表，默认读取固定提交的国服配置；如新皮肤尚未收录，可等待数据源更新或通过脚本指定更新提交号。

**2. MuMu 模拟器连接失败怎么办？**
确认模拟器已开启 ADB 调试并完全进入桌面。点击「查看 ADB 日志」，核对实例、端口、授权状态和原始报错；可点击「复制日志」辅助排查，分享前请隐去设备标识和个人路径。

**3. 启动提示缺少 `Live2DCubismCore.dll`？**
确认解压目录可写，并检查 `tools\PreviewRuntime\Live2DCubismCore.zip` 是否漏解压或被安全软件隔离。从可信的完整发行包恢复该压缩包后重启即可自动提取（已有 DLL 不会被覆盖）。若首选 ZIP 缺失，程序还会查找同目录和根目录下的 `CubismSdkForNative-*.zip` 等 Cubism 压缩包。

**4. 使用 AI 超分会修改我解包好的原图吗？占多大空间？**
**不会。** 静态立绘的 AI 超分缓存保存在 `CardCache\painting_ai\`，Live2D 的 AI 贴图缓存保存在模型旁的 `textures_ai\<倍率>x\`，原始 PNG 与原始 `textures\` 一个字节都不会改动。推荐优先使用 **Real-CUGAN Pro 2×**（速度快、画风最贴近原画）；Live2D 4× 会把 4096 图集扩至 16384，显存和磁盘占用均较高，请按需使用。详细参数见[离线 AI 超分说明](tools/AiUpscale/README.md)。

**5. 为什么默认关闭 Real-ESRGAN Anime 6B、Waifu2x 与以图搜角色？**
Real-ESRGAN Anime 6B 的推理风格偏向锐利平涂且对大图集耗时明显高于 Real-CUGAN Pro 2×，放在「设置 → 实验性功能」供有偏好的用户按需开启；Waifu2x 需另备外部引擎，以图搜角色需另备独立 Python / ONNX 环境与索引，详见[离线 AI 超分说明](tools/AiUpscale/README.md)与[以图搜角色说明](tools/CharacterSearch/README.md)。

---

## 从源码构建（开发者）

准备 Windows x64、.NET Framework 4.8 和 Windows PowerShell 5.1。构建脚本直接调用系统自带的 C# 5 编译器（`csc.exe /langversion:5`），无需安装 Visual Studio。请在独立、可写的源码目录中操作，默认输出项目根目录下的 `1.0.4.exe`。

```powershell
.\scripts\setup-tools.ps1
.\scripts\fetch-data.ps1
.\build.ps1 -OpenSource
```

| 组件 | 准备方式与用途 |
| --- | --- |
| AssetStudioModCLI / Python 3.12 / vgmstream | 第一步交互安装解包 CLI、嵌入式 Python（含立绘合成与 Pillow 依赖）和语音解码工具；加 `-Download` 可免交互安装缺件并保留已有目录。 |
| Real-CUGAN / Real-ESRGAN | 同由 `scripts\setup-tools.ps1` 拉取固定官方版本，校验 SHA-256 后仅精简提取所需权重（Real-CUGAN `models-pro` 2× + `models-se` 4×；Real-ESRGAN `realesrgan-x4plus-anime`）、发布版运行库及上游许可，排除调试库 `vcomp140d.dll`。 |
| `Live2DCubismCore.dll` | 从 [Cubism SDK for Native](https://www.live2d.com/en/sdk/download/native/) 取得 Windows x64 版放入 `tools\PreviewRuntime\`，仅在 Live2D 预览时加载。 |
| `spine-csharp.dll` | 按[第三方组件声明](docs/THIRD_PARTY_NOTICES.md)准备 Spine 4.3 通用 C# 库，编译前放入 `tools\PreviewRuntime\`；`-OpenSource` 构建只引用不嵌入，运行时须保留。 |
| 本地数据表 | 第二步补齐缺失的名称、互动、语音表与皮肤索引；离线可用 `-LocalCN` 指定同版 CN Lua 目录。WIKI 标签需显式加 `-IncludeWikiTags`，详见[数据准备说明](data/README.md)。 |

两个准备脚本均支持 `-CheckOnly` 只读检查。仅验证编译时可直接运行 `.\build.ps1 -OpenSource`；缺少皮肤索引时会嵌入空索引，补齐索引后重新编译即可启用完整分类筛选和双形态配对。

<details>
<summary>构建选项与打包脚本说明（维护者向）</summary>

- **构建选项**：`-OpenSource` 在缺少 Spine DLL 时自动定义 `NO_SPINE`；即使已有 DLL 也可加 `-OpenSource -NoSpine` 禁用 Spine 预览。使用 `-TestOutput <路径>` 可输出独立测试程序，避免覆盖现有 `1.0.4.exe`。
- **本地完整构建**：不加 `-OpenSource` 时需备齐两种预览运行库和皮肤索引，默认将 `spine-csharp.dll` 内嵌进程序（运行时优先加载外部 DLL，缺失时回退内嵌版本）。
- **更新数据**：`.\scripts\fetch-data.ps1 -IncludeWikiTags` 额外抓取 WIKI 标签；`-Revision` 可指定国服配置完整提交哈希。脚本保留已有表，更新后重启程序生效，皮肤索引变更需重编。
- **导出洁净源码**：`.\scripts\package-release.ps1` 按白名单导出 `dist/source-clean/` 及 `source-clean-SHA256SUMS.txt`；Git 洁净源码保证 0 二进制、0 模型权重、0 个人路径。
- **打包可运行发行版**：`.\scripts\package-release.ps1 -ReleaseBundle` 使用本地工具、精简 AI 引擎、两种预览库和皮肤索引在 `dist/` 生成 `release-bundle/`、`AzurLaneL2DUnpacker-AA-Release.zip` 与 SHA-256 清单（显式禁止 `fmod*`、`AssetStudioFBXNative.dll`、`vcomp140d.dll` 等文件）。默认不含外部数据表；加 `-IncludeLocalData` 打包十一张本地衍生表（含 `spine-catalog.json` 与 `expression-catalog.json`），加 `-IncludeWikiTags` 打包 WIKI 标签。对外分发前须核对各组件与数据授权。

</details>

---

## 开源许可与声明

- **程序代码与通用 UI**：原创代码与通用 UI 采用 [GNU GPL-3.0-only](LICENSE)，附第 7 条运行库链接例外。例外允许与用户自备的 `Live2DCubismCore.dll`、`spine-csharp.dll` 编译、链接、组合和运行，仅适用于权利人授予该例外的代码。两库各自适用上游许可，例外不授予两库的再分发权；源码仓库和开源构建均不捆绑两库。
- **加载动画与东方二创独立说明（方案 B）**：`src/Assets/patchouli-loading.png` 中的原创帕秋莉像素动画与 `src/LoadingArt.cs` 中的「少女祈祷中...」彩蛋属于独立的非商用东方 Project 同人作品，原作及角色权利归上海爱丽丝幻乐团（ZUN）所有。两项作品遵循[东方二次创作指南](https://touhou-project.news/guideline/)，不在 GPL 授权及商业再许可范围内；商业分发前请独立移除、替换或另行取得授权。该分离不限制 GPL 代码本身的商业使用。
- **第三方组件与数据致谢**：运行库、解包工具、Anime4K 着色器、Real-CUGAN（MIT）、Real-ESRGAN（BSD-3-Clause + MIT）、字形与 Python 依赖等完整许可详见[第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md)。角色属性标签来自[碧蓝航线 WIKI](https://wiki.biligame.com/blhx/首页)及各页编者，一般内容适用 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/deed.zh)（游戏素材及另有声明的内容除外）；使用时请保留署名与修订来源、标明改动并遵守非商业与相同方式共享条款。
- **免责声明**：本项目由爱好者独立开发，与游戏官方、Live2D、Esoteric Software 及上海爱丽丝幻乐团无隶属关系，未获其背书。游戏素材及商标归各权利人所有，请仅处理有权使用的本地文件，切勿二次分发游戏资源。

[详细使用说明](使用说明.txt) · [第三方组件与许可声明](docs/THIRD_PARTY_NOTICES.md) · [离线 AI 超分说明](tools/AiUpscale/README.md) · [数据准备说明](data/README.md) · [许可证全文](LICENSE)
