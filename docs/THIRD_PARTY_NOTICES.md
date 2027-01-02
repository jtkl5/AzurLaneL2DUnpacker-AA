# AA 版第三方组件声明

本说明区分源码中实际包含的作品、本地安装的工具与用户自备的运行库。项目代码适用 [GPL-3.0 与第 7 条附加许可](../LICENSE)。链接例外仅涉及项目权利人授权的代码，不代替任何第三方许可。源码快照不含预编译运行库、工具包、游戏文件或社区数据。

## Live2D Cubism SDK Core

`Live2DCubismCore.dll` 为 Live2D Inc. 的专有 SDK Core。请阅读 [Live2D Proprietary Software License Agreement](https://www.live2d.com/eula/live2d-proprietary-software-license-agreement_en.html) 和[官方 Cubism SDK for Native 下载页](https://www.live2d.com/en/sdk/download/native/)列出的适用条款，自行取得 Windows x64 版本，放入 `tools/PreviewRuntime/`。Live2D 预览通过原生接口调用，`-OpenSource` 编译不需要、也不嵌入该 DLL。发布应用前请另行核对 SDK 发布许可。

## Spine Runtimes 4.3

Copyright (c) 2013-2026, Esoteric Software LLC

AA 的动态立绘预览采用 [Esoteric Software 的 Spine 4.3 C# 运行时](https://github.com/EsotericSoftware/spine-runtimes/tree/a58210a5f2e4230ddf3a4286b3161d23ba773af0/spine-csharp)。2026-12-29 在 .NET Framework 4.8 系列上以 Roslyn 5.0 编译通用版本，未启用 Unity 或 MonoGame。DLL 的 SHA-256 为 212BCBC91296728437F3ED16BD4A052C618A6485D0F891125D0296BFBC68EA3E。

请自行依照 [Spine Runtimes 许可](https://esotericsoftware.com/spine-runtimes-license)取得或构建上述通用 C# 库，将 `spine-csharp.dll` 放入 `tools/PreviewRuntime/` 后重新编译。源码仓库和 `-OpenSource` 可执行文件均不捆绑该 DLL。默认本地构建会内嵌它。外部文件存在时优先使用，缺失时才尝试内嵌资源。

集成者须满足下方 (a) 至 (c) 项。除非集成方已取得编辑器许可并符合[编辑器许可第 2 节](https://esotericsoftware.com/spine-editor-license)，每位适用用户须持有自己的 Spine Editor 许可。产品不得替代编辑器创作或编辑骨骼、动画。以任何形式再分发产品时保留许可及版权声明。请以[对应提交的原文](https://github.com/EsotericSoftware/spine-runtimes/blob/a58210a5f2e4230ddf3a4286b3161d23ba773af0/LICENSE)为准。

### 上游仓库根目录的 LICENSE 原文

~~~text
Spine Runtimes License Agreement
Last updated November 14, 2026. Replaces all prior versions.

Copyright (c) 2013-2026, Esoteric Software LLC

You may integrate the Spine Runtimes into software or otherwise create
derivative works of the Spine Runtimes (collectively, "Products"), provided
that:
  (a) each user of the Products obtains their own Spine Editor license, unless
  you have licensed the Spine Editor and comply with Section 2 of the Spine
  Editor License Agreement (https://esotericsoftware.com/spine-editor-license);
  (b) Products made available to others do not substitute for the Spine Editor
  in creating or editing skeletons or animations for the Spine Runtimes; and
  (c) redistribution of the Products in any form includes this license and
  copyright notice.
A user is any person or entity that uses a Product other than to integrate
or evaluate the Spine Runtimes.

THE SPINE RUNTIMES ARE PROVIDED BY ESOTERIC SOFTWARE LLC "AS IS" AND ANY
EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL ESOTERIC SOFTWARE LLC BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES,
BUSINESS INTERRUPTION, OR LOSS OF USE, DATA, OR PROFITS) HOWEVER CAUSED AND
ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THE
SPINE RUNTIMES, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

~~~

## 东方 Project 二次创作素材分离声明（方案 B）

本项目的开源软件许可仅适用于项目源代码和原创通用 UI 组件。`src/Assets/patchouli-loading.png` 中的帕秋莉·诺蕾姬（Patchouli Knowledge）像素动画与 `src/LoadingArt.cs` 中的「少女祈祷中...」彩蛋文案均为本项目原创的非商用东方 Project 二次创作。原作、角色设定及相关知识产权归上海爱丽丝幻乐团（Team Shanghai Alice，ZUN）所有。二次创作遵循[《东方 Project 二次创作指南》](https://touhou-project.news/guideline/)，无官方授权或背书之意。

上述同人内容不在项目开源许可的商业授权或再许可范围内。绘制入口与素材集中于 `src/LoadingArt.cs` 和 `src/Assets/`，可独立移除或替换。字形本身的许可另见下节。

替换时可沿用 256×32 的八帧精灵表，改用原创图像和通用加载提示。完全移除时，在主程序和 RenderProbe 的构建脚本中去掉 `Loading.Patchouli.png` 资源项，移除对应图片，替换 `DrawPatchouli`、`DrawPrayerTextCentered` 的绘制内容以及相关字形、文案和说明。保留通用绘制接口即可。该分离不限制 GPL 代码本身的商业使用。

预览加载时，帕秋莉 v13 覆盖整个客户区，首帧就绪后用 240 ms 交叉淡化。皮肤扫描和以图搜角色的空页将 2× 点阵文案置于 8pt 弱色状态文字上方，两者整体居中。前景卡片的蓝白骨架、斜向扫光及 180 ms 立绘淡入由程序绘制，无额外图像资源。栏、控件、菜单与抽屉入口的缓出代码属于通用 UI，后续抽屉内部与港区 HUD 也沿用此动效规范。

## BoutiqueBitmap9x9（精品点阵体 9×9）点阵字形声明

`src/LoadingArt.cs` 内嵌「少」「女」「祈」「祷」「中」五个 9×9 字形，取自 [BoutiqueBitmap9x9 1.93](https://github.com/scott0107000/BoutiqueBitmap9x9)。版权所有 © 2020–2022《字言字語》Cen-cyun, Liu / Luke Liu。

按本项目收到的 1.93 版字形许可说明，该字体为自由软件，允许任何人不受限制地使用、复制、修改和分发，用途可为商业或非商业，且不提供任何担保。上游仓库当前的[授权说明](https://github.com/scott0107000/BoutiqueBitmap9x9#授權)列出 SIL Open Font License 1.1。对外分发前请核对所用版本随附的许可并保留相应声明。本项目不捆绑完整字体文件。

## Anime4K 着色器

Copyright (c) 2019-2021 bloc97，MIT License。[Anime4K 上游仓库](https://github.com/bloc97/Anime4K)。项目对采样、分阶段入口和透明度处理做了适配。两个文件均保留完整 MIT 授权、版权和免责条款，源码与内嵌资源分发时均须保留。

| 项目文件与上游 | 文件头记录的上游 SHA-256 | 本项目适配版 SHA-256 |
|---|---|---|
| [AnimeRestore.glsl](../src/AnimeRestore.glsl) · [Restore CNN S](https://github.com/bloc97/Anime4K/blob/master/glsl/Restore/Anime4K_Restore_CNN_S.glsl) | `97C24DC370AB300C108BFAA09DB7F175AEFF343674842C299CF3940A3D330427` | `0B8397A8A340CE6C373CD805A928F6BC78EEF9496D328B37253BD3531DC445AC` |
| [AnimeUpscale.glsl](../src/AnimeUpscale.glsl) · [Upscale CNN x2 S](https://github.com/bloc97/Anime4K/blob/master/glsl/Upscale/Anime4K_Upscale_CNN_x2_S.glsl) | `4C53EC2E287908F7EE7BCB266B0170421626D663576468B7D7DAFC62962649A4` | `D48C4A88167518398528C333045B72BF1D317602F25CC3224840A2BDA6E5DBB8` |

## AssetStudioModCLI

本地安装 [AssetStudioMod v0.19.0 的 .NET Framework CLI](https://github.com/aelurum/AssetStudioMod/releases/tag/v0.19.0)。
[MIT License](https://github.com/aelurum/AssetStudioMod/blob/v0.19.0/LICENSE)，Copyright (c) 2016 Radu、2016–2022 Perfare、2021–2025 aelurum。安装器保留 `tools/AssetStudioModCLI/LICENSE`。该版本使用 [SixLabors.ImageSharp 2.1.3](https://www.nuget.org/packages/SixLabors.ImageSharp/2.1.3)（[Apache-2.0](https://www.apache.org/licenses/LICENSE-2.0)）。独立依赖如 ImageSharp.Drawing、Fonts、Mono.Cecil、Newtonsoft.Json、K4os.Compression.LZ4、ZstdSharp、纹理解码器及 .NET 支持库各按自身许可使用。

本项目不使用原生 FMOD 音频与 FBX 导出。`scripts/setup-tools.ps1` 在新安装的暂存副本中去掉 `fmod.dll`、`AssetStudioFBXNative.dll` 与 `win-x86`，不再分发这些组件。整个工具目录都不进入开源快照。

## vgmstream 与音频依赖

[vgmstream r2168](https://github.com/vgmstream/vgmstream/tree/r2168) 的 Windows x64 CLI 由独立进程解码本地语音。Adam Gashlin、Fastelbja、Ronny Elfert、bnnm 等贡献者的 ISC 风格宽松许可及历史版权见 [COPYING](https://github.com/vgmstream/vgmstream/blob/r2168/COPYING)。本地安装保留 `COPYING`，并从[同版本依赖许可](https://github.com/vgmstream/vgmstream/tree/r2168/ext_libs/licenses)汇集 `THIRD_PARTY.txt`，包括 CELT、Ogg、Vorbis、Opus、Speex 等的许可。两份文件均应随对应的本地组件保留。

- FFmpeg 9.0.2 的 `avcodec`、`avformat`、`avutil`、`swresample` 动态库按 LGPL 2.1+ 构建使用。参见 [FFmpeg 许可和构建条件](https://ffmpeg.org/legal.html)、[官方源码](https://ffmpeg.org/download.html)与[发行源包](https://ffmpeg.org/releases/)。
- `libmpg123-0.dll`（mpg123 1.33.7）适用 LGPL 2.1+。参见 [mpg123 源码](https://www.mpg123.de/download/)和 [LGPL 2.1](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html)。

本源码快照与开源构建均不携带这些二进制。若另行分发，请核实实际编译开关和版本，保留许可、版权及修改说明，按适用条款提供匹配的完整对应源码、补丁及构建脚本，保留用户替换库和为调试修改而逆向工程的权利。上游链接方便定位源码，不能单独证明某个二进制包已履行全部义务。

## Python 嵌入环境与依赖

[CPython 3.12.10 Windows embeddable package](https://www.python.org/downloads/release/python-31210/) 归 Python Software Foundation 及贡献者，适用 [PSF License 和随附历史许可](https://docs.python.org/3.12/license.html)。保留 `LICENSE.txt` 和各包的许可文件。安装使用 pip、setuptools（MIT），版本清单见 [requirements.txt](../tools/PaintingExtractor/requirements.txt)。

| Python 组件 | 许可 | 用途 |
|---|---|---|
| [UnityPy](https://pypi.org/project/UnityPy/)、[azurpaint](https://pypi.org/project/azurpaint/)、[tpk_ar](https://pypi.org/project/tpk-ar/) | MIT | Unity 资源读取、立绘合成与类型树 |
| [Pillow](https://pypi.org/project/Pillow/) | MIT-CMU | 图像与缩略图 |
| [astc-encoder-py](https://pypi.org/project/astc-encoder-py/)、[etcpak](https://pypi.org/project/etcpak/)、[texture2ddecoder](https://pypi.org/project/texture2ddecoder/) | MIT（封装包） | 纹理编解码 |
| [lz4](https://pypi.org/project/lz4/)、[fsspec](https://pypi.org/project/fsspec/) | BSD-3-Clause | 解压与文件访问 |
| [brotli](https://pypi.org/project/Brotli/)、[attrs](https://pypi.org/project/attrs/) | MIT | 解压与数据结构 |
| [archspec](https://pypi.org/project/archspec/) | Apache-2.0 或 MIT | 处理器特性检测 |

清单针对贴图路径固定 UnityPy 1.25.4，覆盖 azurpaint 1.0.6 声明的 1.25.0 依赖。安装时使用 `--no-deps` 并逐项安装所需依赖，跳过 UnityPy 音频后端 fmod_toolkit、pyfmodex 和专有 `fmod.dll`。脚本在目标副本中移除 `UnityPy/export/__init__.py` 对 AudioClipConverter 的预加载，避免贴图读取依赖音频组件。`tools/Voice/extract_voice.py` 使用 Python 标准库调用 vgmstream。此环境不支持 UnityPy 的 FMOD 音频导出。

## Real-CUGAN（realcugan-ncnn-vulkan）

[nihui 的 NCNN Vulkan 实现](https://github.com/nihui/realcugan-ncnn-vulkan/releases/tag/20220728)使用 [bilibili 的 Real-CUGAN](https://github.com/bilibili/ailab/tree/main/Real-CUGAN)。发行包采用 20220728 Windows 版，随包 MIT License 原文署名为 Copyright (c) 2019 nihui。除引擎和发布版运行库外，仅保留新一代 `models-pro` 的 2× 和 `models-se` 的 4× conservative 与 no-denoise 权重及参数，供静态立绘和 Live2D 离线 AI 超分使用。许可全文见发行包 tools/AiUpscale/realcugan/LICENSE。Git 源码快照不含引擎二进制或模型。

## Real-ESRGAN Anime 6B（realesrgan-ncnn-vulkan）

[Real-ESRGAN 项目与模型](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0)采用 BSD-3-Clause License，Copyright (c) 2021, Xintao Wang。[ncnn-vulkan 封装](https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan)采用 MIT License，随附原文分别署名 Copyright (c) 2021 Xintao Wang 和 Copyright (c) 2019 nihui。

发行包采用 v0.2.5.0 / 20220424 Windows 版，只保留 realesrgan-x4plus-anime 模型及参数。在 tools/AiUpscale/realesrgan/ 中完整附带 LICENSE 和 LICENSE-ncnn-vulkan。两套引擎均保留发布版 vcomp140.dll，排除不可再分发的调试库 vcomp140d.dll。Git 源码快照不含引擎二进制或权重。

## 外部可选工具与社区数据

- [waifu2x-ncnn-vulkan](https://github.com/nihui/waifu2x-ncnn-vulkan)（[MIT](https://github.com/nihui/waifu2x-ncnn-vulkan/blob/master/LICENSE)）由用户另行下载。其模型、Vulkan 组件和生成的 AI 贴图不随源码分发。以图搜角色另需用户自行准备 NumPy、ONNX Runtime、Pillow 和获准使用的模型，见[独立环境说明](../tools/CharacterSearch/README.md)。
- 本地数据转换参照 AzurLaneTools 的 [AzurLaneLuaScripts](https://github.com/AzurLaneTools/AzurLaneLuaScripts) 和 [AzurLaneData](https://github.com/AzurLaneTools/AzurLaneData)。旧版名称映射参考 [AzurLanePaintingLocalization](https://github.com/OSSSY152/AzurLanePaintingLocalization)。游戏资源、数据表和衍生文件归各权利人，不纳入 GPL 授权或源码快照。
- [碧蓝航线 WIKI](https://wiki.biligame.com/blhx/首页)及各角色页编者提供角色属性。首页注明一般内容适用 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/deed.zh)，另有说明的页面和归游戏权利人所有的素材除外。用户通过 `scripts/fetch-data.ps1 -IncludeWikiTags` 调用 [fetch_wiki_tags.py](../tools/WikiTags/fetch_wiki_tags.py) 按需抓取、清理字段并建立本地映射。请保留原页、作者与修订信息，标明改动，仅限非商业使用并按相同方式共享。快照与 `wiki-tags.json` 不随项目分发。
