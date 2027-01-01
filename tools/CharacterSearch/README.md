# 以图搜角色（AA 实验组件）

## 用户入口

设置 → 实验性功能 · 以图搜角色 → 确定，然后打开皮肤库 → 工具 → 以图搜角色（实验）。默认关闭。没有组件时菜单会说明缺少的部分，普通搜索和解包仍可使用。

选择单人图片、拖入文件或粘贴位图（Ctrl+V）。文件使用 PNG、JPEG 或 BMP，最大 32 MiB，边长 8 至 16000 像素，最多 2400 万像素。可以先拖框再查，点「使用整图」取消选区。查询时再点一次按钮可取消。

最多列出五个相似角色。每行展示最多三张参考图、索引中的参考图总数和当前库中匹配的条目数。没有解包的角色只供对照。点「查看」临时筛选，点 × 或按 Ctrl+F 返回普通搜索。角色名和图像不会写进搜索历史、Wiki 或设置。查询进程只从内存接收图片，默认离线，每次查询结束退出。

跨换装和裁剪图容易误判，建议人工对照。前五名也可能全部错误。

## 自备组件

公开源码只包含通用代码、依赖清单和说明。以下相对路径从 AA 根目录开始，所有程序和模型请选用可信来源。应用不会自动安装或下载。

1. 在 `tools/CharacterSearch/runtime/` 准备独立的 Windows x64 CPython，入口为 `runtime/python.exe`。本机验证使用完整 Python 3.12.14，含标准库、DLLs 和独立 site-packages。保持该目录与 PaintingRuntime 分离。不要把虚拟环境启动器单独复制过来。
2. 在该解释器中手动安装 `tools/CharacterSearch/requirements.txt` 的依赖。已有离线 wheel 时可用下方命令。依赖安装只用于本地实验。
3. 将 [Xenova/clip-vit-base-patch32 的量化视觉分支](https://huggingface.co/Xenova/clip-vit-base-patch32/blob/6b7c523703ae26e39be4b03774966f8571c7f523/onnx/vision_model_quantized.onnx) 保存为 `CharacterSearch/model.onnx`。文件 SHA-256 必须等于 `search.py` 中的 `MODEL`。本轮实验记录的模型仓库与 ONNX Runtime 均标注 MIT，公开分发前仍须逐项复核许可。
4. 准备下述本地参考目录并构建索引。成功后再勾选设置。

```powershell
$python = '.\tools\CharacterSearch\runtime\python.exe'
& $python -m pip install --no-index --find-links 'D:\wheels' -r .\tools\CharacterSearch\requirements.txt
& $python -I -B -X utf8 .\tools\CharacterSearch\search.py --build 'D:\my-reference-cards'
```

## 参考目录格式

请按以下结构准备 UTF-8 JSON 和有权使用的单人图片。程序只读取明确列出的图片。此版本没有自动生成角色映射的安装向导。

`roles.json` 示例（虚构角色）

```json
{"group:1":{"roleName":"示例甲","assetKeys":["sample","sample_2"]},"group:2":{"roleName":"示例乙","assetKeys":["demo"]}}
```

`cards.json` 示例

```json
[
  {"roleId":"group:1","assetKey":"sample","image":"cards/sample.png"},
  {"roleId":"group:2","assetKey":"demo","image":"cards/demo.png"}
]
```

使用稳定的角色 ID，重名角色分开。每个资源键只属于一个角色，双形态两侧都列入 assetKeys。每个参考资源键最多一张图，可提供 imageSha256 字段校验文件。没有对应参考图的角色不参与检索。

构建会生成新的 `CharacterSearch/index-<随机标识>/`，验证清单、角色键、向量、缩略图等之后才原子替换 `current.txt`。中断或失败后原索引仍可使用。旧批次留在本机，需要清理时先关闭程序并核对 current.txt，只清理不再使用的批次。

## 维护与复测

- C# 5 入口在 `src/UI.cs`、`src/Gallery.cs`。临时筛选、独立进程和通信在 `src/ImageSearch.cs`，窗口、选区和取消在 `src/ImageSearchForm.cs`。
- `search.py` 从标准输入读取一张 PNG，向标准输出写单个 JSON 对象。成功返回 uncertain 和 results。每个候选包含 name、keys、count、images，images 是 Base64 JPEG 数组。失败返回 error，取值为 image、model、index、memory。正常输出不能夹带日志，超时为 30 秒。
- 替换模型时修改 Encoder、MODEL 与 POLICY，并重建全量索引。更换汇总方法时同时改 rank。现用 512 维归一化向量，按每个角色前三张相似度均值排序，平分按角色 ID 排序。阈值未针对全量库重新校准。请用新的独立留出集评估，优先补充真实截图和难区分角色。保留低分或差距过小时的「无法确定」提示。
- 公开源码仅包含通用代码、依赖清单和说明。请勿发布本地模型、参考图、索引、查询截图、用户设置或解包结果。
