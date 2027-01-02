#!/usr/bin/env python3
"""Build optional Ultra textures_ai caches for this previewer.

The selected ncnn-vulkan engine is only used on straight RGB.  Its
RGBA output is not usable: alpha becomes zero and RGB may be corrupted.  The
script therefore feeds an RGB-only PNG, enlarges the original alpha with
Lanczos, merges RGB + alpha, and writes RGBA PNGs beside the model without
touching the original textures.

Requires Python 3 with Pillow and Real-CUGAN, Waifu2x or Real-ESRGAN.
AA uses its painting runtime for Pillow. Real-ESRGAN uses the packaged anime model.
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import threading
from pathlib import Path

try:
    from PIL import Image
except ImportError:
    sys.exit("缺少 Pillow。请先安装 Python 3 和 Pillow（pip install pillow）。")


def resolve_model(value: str) -> tuple[Path, Path | None]:
    path = Path(value).expanduser().resolve()
    if path.is_file():
        if not path.name.lower().endswith(".model3.json"):
            raise SystemExit(f"不是 Live2D 的 .model3.json 文件：{path}")
        return path.parent, path
    if not path.is_dir():
        raise SystemExit(f"找不到模型目录：{path}")
    models = sorted(path.glob("*.model3.json"))
    if len(models) == 1:
        return path, models[0]
    if len(models) > 1:
        names = ", ".join(item.name for item in models)
        raise SystemExit(f"目录中有多个模型，请指定其中一个：{names}")
    return path, None


def read_texture_refs(model_dir: Path, model_file: Path | None) -> list[str]:
    if model_file is not None:
        try:
            data = json.loads(model_file.read_text(encoding="utf-8-sig"))
            references = data.get("FileReferences", {}).get("Textures", [])
            refs = [str(item) for item in references if isinstance(item, str)]
            if refs:
                return refs
        except (OSError, ValueError) as exc:
            print(f"警告：读取 {model_file.name} 失败（{exc}），改为扫描 textures 目录。")
    folder = model_dir / "textures"
    if not folder.is_dir():
        raise SystemExit(f"模型旁没有 textures 目录：{folder}")
    return [str(item.relative_to(model_dir)) for item in sorted(folder.glob("*.png"))]


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="使用 Real-CUGAN、Waifu2x 或 Real-ESRGAN 生成 Live2D 模型旁的可删除 textures_ai 缓存。"
    )
    parser.add_argument("--model", required=True, help="模型目录，或其中的 .model3.json")
    parser.add_argument("--engine", required=True, help="本地引擎完整路径")
    parser.add_argument("--engine-type", choices=("auto", "waifu2x", "realcugan", "realesrgan"), default="auto")
    parser.add_argument("--scale", type=int, choices=(2, 4), default=4, help="超分倍率（默认 4）")
    parser.add_argument("--noise", type=int, choices=(-1, 0, 1, 2, 3), help="降噪档（Real-CUGAN 默认 -1，Waifu2x 默认 0）")
    parser.add_argument("--model-name", default="models-cunet",
                        help="引擎模型目录名（默认 models-cunet；也可用 models-upconv_7_anime_style_art_rgb）")
    parser.add_argument("--gpu", help="Vulkan 显卡编号；默认自动，-1 为 CPU")
    parser.add_argument("--interactive", action="store_true", help="预览窗口专用，stdin 关闭时取消")
    parser.add_argument("--jobs", default="2:2:2", help="引擎 load:proc:save 线程（默认 2:2:2）")
    parser.add_argument("--max-size", type=int, default=16384,
                        help="程序显卡可接受的最大贴图边长（默认 16384；更大则跳过该贴图）")
    parser.add_argument("--work-dir", help="引擎临时文件目录；默认使用系统临时目录")
    parser.add_argument("--overwrite", action="store_true", help="替换已经存在的同倍率缓存")
    parser.add_argument("--keep-temp", action="store_true", help="保留引擎的临时 RGB 输入输出")
    parser.add_argument("--dry-run", action="store_true", help="只打印计划，不运行引擎")
    return parser.parse_args()


def realcugan_models(engine: Path, scale: int, noise: int) -> Path:
    variant = {-1: "conservative", 0: "no-denoise"}.get(noise, f"denoise{noise}x")
    stem = f"up{scale}x-{variant}"
    for folder in (("models-pro", "models-se") if scale == 2 else ("models-se",)):
        directory = engine.parent / folder
        if all((directory / f"{stem}.{ext}").is_file() for ext in ("bin", "param")):
            return directory
    raise SystemExit(f"缺少完整模型 {stem}，请检查倍率与降噪档位")


def run_engine(command, cancelled, work):
    # Pass only ASCII basenames to the native image loader, even under a Unicode TEMP.
    with subprocess.Popen(command, cwd=work, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace") as proc:
        while True:
            if cancelled.is_set():
                proc.terminate()
                proc.communicate()
                raise KeyboardInterrupt
            try:
                output, _ = proc.communicate(timeout=0.3)
                return subprocess.CompletedProcess(command, proc.returncode, output)
            except subprocess.TimeoutExpired:
                continue


def main() -> int:
    args = parse_args()
    Image.MAX_IMAGE_PIXELS = None  # locally generated 16384x16384 PNGs

    model_dir, model_file = resolve_model(args.model)
    engine = Path(args.engine).expanduser().resolve()
    if not engine.is_file():
        raise SystemExit(f"找不到引擎：{engine}")
    anime = args.engine_type == "realesrgan" or (
        args.engine_type == "auto" and engine.name.lower() == "realesrgan-ncnn-vulkan.exe")
    model_path = engine.parent / ("models" if anime else args.model_name)
    cugan = args.engine_type == "realcugan" or (
        args.engine_type == "auto" and engine.name.lower() == "realcugan-ncnn-vulkan.exe")
    if args.noise is None:
        args.noise = -1 if cugan else 0
    if cugan:
        model_path = realcugan_models(engine, args.scale, args.noise)
    if anime and not all((model_path / ("realesrgan-x4plus-anime." + ext)).is_file()
                         for ext in ("bin", "param")):
        raise SystemExit("缺少 realesrgan-x4plus-anime 模型")
    if not model_path.is_dir():
        raise SystemExit(f"引擎旁找不到模型目录：{model_path}")

    cancelled = threading.Event()
    if args.interactive:
        if model_file is None or args.overwrite or args.keep_temp:
            raise SystemExit("预览只支持指定 Live2D 模型并保留已有贴图。")

        def watch_parent():
            try:
                os.read(0, 1)
            finally:
                cancelled.set()

        threading.Thread(target=watch_parent, daemon=True).start()

    refs = read_texture_refs(model_dir, model_file)
    if not refs:
        raise SystemExit("模型没有列出任何贴图。")

    textures = []
    seen_names: set[str] = set()
    for ref in refs:
        relative = Path(ref)
        if relative.is_absolute():
            raise SystemExit(f"贴图路径不能是绝对路径：{ref}")
        source = (model_dir / relative).resolve()
        if args.interactive and (source.parent.parent != model_dir or source.suffix.lower() != ".png"
                                 or source.parent.name.lower() == "textures_ai"):
            raise SystemExit(f"仅支持模型子目录中的 PNG 贴图：{ref}")
        if not source.is_file():
            raise SystemExit(f"找不到模型列出的贴图：{source}")
        if source.name in seen_names:
            raise SystemExit(f"不同目录出现同名贴图，程序缓存无法区分：{source.name}")
        seen_names.add(source.name)
        textures.append(source)

    out_dir = model_dir / "textures_ai" / f"{args.scale}x"
    if any((out_dir / source.name).resolve() in textures for source in textures):
        raise SystemExit("缓存不可覆盖原贴图。")
    if args.interactive and out_dir.resolve() != out_dir:
        raise SystemExit("缓存路径不能重定向到其他目录。")
    print(f"模型：{model_file.name if model_file else model_dir.name}")
    print(f"引擎：{engine}")
    print(f"模型目录：{model_path}")
    print(f"输出：{out_dir}")
    print(f"贴图：{len(textures)} 张，倍率 {args.scale}×")

    if args.dry_run:
        for source in textures:
            with Image.open(source) as image:
                width, height = image.size
            target = out_dir / source.name
            limit = "超过上限" if width * args.scale > args.max_size or height * args.scale > args.max_size else "可生成"
            print(f"  {source.name}: {width}x{height} -> {width * args.scale}x{height * args.scale}（{limit}）")
        return 0

    out_dir.mkdir(parents=True, exist_ok=True)
    work_parent = Path(args.work_dir).expanduser().resolve() if args.work_dir else Path(tempfile.gettempdir())
    work_parent.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="azurlane-ai-", dir=str(work_parent)))
    done = skipped = available = 0
    failures: list[str] = []
    try:
        for index, source in enumerate(textures):
            if cancelled.is_set():
                raise KeyboardInterrupt
            target = out_dir / source.name
            with Image.open(source) as opened:
                width, height = opened.size
            out_width, out_height = width * args.scale, height * args.scale
            original = None
            try:
                if out_width > args.max_size or out_height > args.max_size:
                    print(f"跳过 {source.name}：{out_width}x{out_height} 超过上限 {args.max_size}")
                    skipped += 1
                    continue
                if target.exists() and not args.overwrite:
                    if args.interactive:
                        if target.resolve() != target:
                            raise ValueError("缓存文件不能是链接")
                        with Image.open(target) as cached:
                            if cached.size != (out_width, out_height) or cached.mode != "RGBA":
                                raise ValueError("已有缓存尺寸或格式异常，请移走后重试")
                            cached.verify()
                    available += 1
                    print(f"跳过 {source.name}：已有缓存")
                    skipped += 1
                    continue

                with Image.open(source) as opened:
                    original = opened.convert("RGBA")
                started = time.time()
                engine_in = work / f"texture_{index:02d}_rgb.png"
                engine_out = work / f"texture_{index:02d}_{args.scale}x_rgb.png"
                original.convert("RGB").save(engine_in)
                command = [
                    str(engine), "-i", engine_in.name, "-o", engine_out.name,
                    "-n", "realesrgan-x4plus-anime" if anime else str(args.noise),
                    "-s", "4" if anime else str(args.scale),
                    "-m", str(model_path), "-j", args.jobs, "-t", "0",
                ]
                if cugan:
                    # Default sync-gap produced black or tinted RGB on 4096px atlases.
                    command.extend(["-c", "0"])
                if anime or cugan:
                    command.extend(["-f", "png"])
                if args.gpu is not None:
                    command.extend(["-g", str(args.gpu)])
                print(f"超分 {source.name}：{width}x{height} -> {out_width}x{out_height} …", flush=True)
                result = run_engine(command, cancelled, work)
                if result.returncode != 0 or not engine_out.is_file():
                    tail = "\n".join(result.stdout.splitlines()[-12:])
                    raise RuntimeError(f"引擎退出码 {result.returncode}\n{tail}")

                with Image.open(engine_out) as produced:
                    rgb = produced.convert("RGB")
                if anime and args.scale == 2:
                    if rgb.size != (width*4, height*4):
                        raise RuntimeError(f"Anime 6B 原生输出尺寸异常：{rgb.size}")
                    rgb = rgb.resize((out_width, out_height), Image.Resampling.LANCZOS)
                if rgb.size != (out_width, out_height):
                    raise RuntimeError(f"引擎输出尺寸异常：{rgb.size}，期望 {(out_width, out_height)}")
                alpha = original.getchannel("A").resize((out_width, out_height), Image.Resampling.LANCZOS)
                rgba = Image.merge("RGBA", (*rgb.split(), alpha))
                if cancelled.is_set():
                    raise KeyboardInterrupt
                with tempfile.NamedTemporaryFile(dir=out_dir, suffix=".tmp", delete=False) as temp:
                    temporary = Path(temp.name)
                try:
                    rgba.save(temporary, format="PNG", compress_level=6)
                    if cancelled.is_set():
                        raise KeyboardInterrupt
                    if args.overwrite:
                        os.replace(temporary, target)
                    else:
                        # On Windows rename fails if a second preview finished first.
                        os.rename(temporary, target)
                finally:
                    temporary.unlink(missing_ok=True)
                    rgba.close()
                    alpha.close()
                    rgb.close()
                done += 1
                print(f"  完成 {target.name}，{target.stat().st_size / 1024 / 1024:.1f} MB，"
                      f"{time.time() - started:.1f} 秒", flush=True)
                if not args.keep_temp:
                    engine_in.unlink(missing_ok=True)
                    engine_out.unlink(missing_ok=True)
            except Exception as exc:
                failures.append(f"{source.name}: {exc}")
                print(f"  失败 {source.name}：{exc}", flush=True)
            finally:
                if original is not None:
                    original.close()
    finally:
        if args.keep_temp:
            print(f"临时文件保留在：{work}")
        else:
            shutil.rmtree(work, ignore_errors=True)

    print(f"\n完成 {done}，跳过 {skipped}，失败 {len(failures)}。缓存目录：{out_dir}")
    if failures:
        for item in failures:
            print("失败：" + item)
        return 1
    if args.interactive and not (done or available):
        raise SystemExit("所选倍率超过贴图尺寸上限，请降低倍率。")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except KeyboardInterrupt:
        raise SystemExit("已取消；已完整写出的缓存可以继续使用，写了一半的 .tmp 文件会被程序忽略。")
