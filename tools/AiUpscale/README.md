# Live2D 离线 AI 贴图（AA 版实验性功能）

默认关闭。正常预览和内置 Anime4K 不需要外部引擎。程序不会自动下载、安装或在启动时运行引擎。

1. 在设置勾选“使用 Live2D 离线 AI 贴图”。只读已有缓存时，无须指定程序。
2. 如要生成，请从 [官方发布页](https://github.com/nihui/waifu2x-ncnn-vulkan/releases) 下载 Windows 命令行版，完整解压，在设置选择同目录带有 models-cunet 的 waifu2x-ncnn-vulkan.exe。本机验证版本为 20250915。
3. 保存并重新打开 Live2D 预览。在“画面”选择生成倍率，确认引擎路径。完整 AA 版使用已有的 PaintingRuntime 和 Pillow 处理 PNG。生成时可取消，已有贴图不会覆盖。请选择信任的引擎和模型。
4. 选择“细节增强”查看。禁用实验功能后，重新打开预览即可只用内置增强。清除路径仅解除关联。

## 手工调用（可选）

在 AA 根目录使用 PowerShell，按实际位置修改路径。先用 --dry-run 检查，确认后去掉这个参数。使用自己的 Python 时需安装 Pillow。

```powershell
.\tools\PaintingRuntime\python.exe -B -X utf8 .\tools\AiUpscale\make_textures_ai.py --model "D:\Skins\example\example.model3.json" --engine "D:\Tools\waifu2x-ncnn-vulkan.exe" --scale 2 --dry-run
```

- 倍率可选 2 或 4。默认自动选择设备，--gpu -1 指定 CPU。命令行专用参数 --overwrite 可替换同倍率缓存，界面不使用此参数。
- --work-dir 指定临时目录。脚本会在独立临时目录中用英文相对文件名传递图片。
- 输出边长默认上限为 16384。界面还会检查显卡上限。缓存经临时文件写完后再改名。

## 输出与程序读取

- 输出到 `<模型目录>\textures_ai\<N>x\<原文件名>.png`，原始 `textures\` 一个字节都不改。
- 开启实验功能时，细节增强按倍率从高到低尝试，每张贴图独立选择：例如主图可用 4×、另一张只有 2× 时，两者都会使用。目标尺寸超过 `GL_MAX_TEXTURE_SIZE`、文件缺失或解码失败时，继续尝试下一档。
- 加载到 AI 贴图时，细节增强按自然路径渲染（不再叠加 Anime4K Restore），避免高倍率下过锐和色带；没有 AI 缓存、回退到内置 2× 贴图时保留原有的 Anime4K Restore 增强。
- 想回到较低倍率或内置效果，只需改名或删除缓存目录：删 `textures_ai\4x` 会回退到 `2x`（如果存在），再删 `2x` 会用内置 Anime4K 2× S。也可以随时运行脚本重新生成。
- `textures_ai` 是个人运行数据，不属于发行包，也不属于解包结果；移走后会回退，不会自动运行外部引擎。

## 为什么要拆开 RGB 和 alpha

实测这个 `waifu2x-ncnn-vulkan` 版本直接吃 RGBA 时，输出的 alpha 全部为 0，RGB 也与只输入 RGB 的结果明显不同（平均差约 135/255）。因此本脚本：

1. 只把直通 RGB 存成纯 RGB PNG 喂给引擎；
2. 引擎输出 2×/4× RGB；
3. 用 Pillow 的 Lanczos 单独放大原始 alpha；
4. 合并成直通 RGBA，再以压缩 PNG 保存。

**不要直接让引擎处理 RGBA 图集，也不要把它的 RGBA 输出当作成品。**

## 本机实测成本（仅供参考）

- RTX 3060 Laptop（引擎 `-g 1`）、CUnet、降噪 0：4096×4096 → 16384×16384 的 4× RGB 引擎步骤约 24–27 秒；加上 alpha 放大与 PNG 保存，单张约 40–53 秒。
- 2048×2048 → 8192×8192 的 4× 一张约 13 秒（含合成保存）。
- 2× 的 4096 → 8192 单张约 16–19 秒；2048 → 4096 单张约 5 秒。
- 程序加载：两张 16384² RGBA 的 4× 缓存首次约 13–16 秒；纹理占用按 RGBA8 加完整 mipmap 估算约 2.7 GiB，16384² + 8192² 约 1.7 GiB。实际显存与帧时间随显卡和其他进程变化。
- 用真实 4× 缓存的 16× 眼部 ROI 对比：高频指标 Laplacian RMS 26.25，内置 Anime4K S 2× 为 15.48，旧超清（未超分贴图）为 13.39。数值只说明这一个取景，不代表所有模型和视角。
