# 静态立绘与 Live2D 离线 AI 超分

完整发行包包含 PaintingRuntime、Pillow、Real-CUGAN 和 Real-ESRGAN Anime 6B。源码用户在项目根目录运行 `scripts\setup-tools.ps1` 安装依赖。生成需要 Vulkan 驱动、可用显存和磁盘空间，首次生成可能耗时数分钟。程序不会在打开预览时自动下载或推理。

## 静态立绘

在顶栏「AI 超分」中选择 Real-CUGAN Pro 2×（推荐）或 4×。在「设置」勾选 Real-ESRGAN Anime 6B 后可选择实验档，路径留空自动使用内置引擎。切换原图、已有缓存或清除当前缓存均不修改原图。缓存位于 `CardCache/painting_ai/<文件名_哈希>/`，按原图路径、大小和修改时间区分。可用环境变量 `AZURLANE_PAINTING_AI_CACHE` 指定缓存根目录。

以下 PowerShell 示例从项目根目录运行，按实际情况替换输入文件。没有表情目录时省略两个表情参数。

```powershell
$python = '.\tools\PaintingRuntime\python.exe'
$ai = '.\tools\AiUpscale'
& $python -B -X utf8 "$ai\upscale_painting.py" --input ".\art.png" --output ".\cache\art.png" --engine-type realcugan --engine "$ai\realcugan\realcugan-ncnn-vulkan.exe" --scale 2 --noise -1 --faces-dir ".\art_faces" --faces-out ".\cache\art_faces"
& $python -B -X utf8 "$ai\upscale_painting.py" --input ".\art.png" --output ".\cache\anime.png" --engine-type realesrgan --engine "$ai\realesrgan\realesrgan-ncnn-vulkan.exe" --scale 4 --max-size 10240
```

- 静态立绘与 Live2D 共用 Real-CUGAN。2× 优先选用新一代 `models-pro`，缺少对应模型时兼容旧版 `models-se`。4× 使用 `models-se`。静态立绘默认 2×，精简版提供保守模式（`--noise -1`）与无降噪（`0`）。其余降噪档需自行准备匹配的模型。Anime 6B 原生 4×，选择 2× 时用 Lanczos 精缩。
- 默认最长边 10240，按比例限制输出，表情使用主图的实际横纵比例。若上限小于原图，脚本会要求提高上限。原生输出接近或超过 12288 像素时按网格推理，各块向外扩展 32 个输入像素，按全图坐标重采样并去除重叠。
- 默认自动选择显卡，可用 `--gpu` 指定编号，`--jobs` 默认 `1:2:2`。`--overwrite` 可替换缓存。`--interactive` 供预览使用，关闭标准输入会终止引擎并清理临时文件。

## Live2D 离线 AI 贴图

在「画面」选择 Real-CUGAN Pro 2× 或 Real-CUGAN 4× 并确认，无需开启实验功能。开启「Live2D 细节增强」即可使用，已开启时生成完成后立即重载。其他引擎需在设置启用 Real-ESRGAN 或「使用 Live2D 离线 AI 贴图」。后者可只读取已有缓存，也可从 [Waifu2x 发布页](https://github.com/nihui/waifu2x-ncnn-vulkan/releases) 下载 Windows 版，完整解压并选择带有 `models-cunet` 的程序。只选择可信引擎。保存后重新打开预览，在「画面」选择倍率并确认。

```powershell
& $python -B -X utf8 "$ai\make_textures_ai.py" --model ".\model" --engine-type realcugan --engine "$ai\realcugan\realcugan-ncnn-vulkan.exe" --scale 2 --noise -1 --dry-run
```

去掉 `--dry-run` 执行。也可用 `--engine-type waifu2x` 指定外部引擎，默认 `auto` 按程序名识别。支持 2× 和 4×。超过 `--max-size`（默认 16384）或预览显卡上限的贴图会跳过。4× 图集可能占用数 GB 内存和显存。

静态立绘与 Live2D 调用 Real-CUGAN 时均关闭跨块同步（`-c 0`），避免大图集或大面积透明留白立绘出现黑图或偏色。三种引擎共用模型旁的 `textures_ai/<倍率>x/`，界面跳过同名已有文件。切换引擎重做前请移走对应缓存。每张贴图优先加载最高可用倍率，缺失或损坏时逐级回退至内置 Anime4K。AI 贴图不叠加 Restore。原始 `textures/` 保持不变。

## 为什么单独处理 Alpha

引擎处理 RGBA 时可能损坏颜色和透明度。两个脚本都仅把直通 RGB 写为临时 PNG，使用英文文件名调用引擎。Pillow 将原始 Alpha 独立用 Lanczos 缩放到精确目标尺寸，再合成直通 RGBA。写完临时文件后才发布 PNG。缓存是可删除的本地数据，不随包分发。许可见[第三方声明](../../docs/THIRD_PARTY_NOTICES.md)。
