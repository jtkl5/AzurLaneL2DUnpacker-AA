"""Offline super-resolution of straight-alpha paintings and expression patches."""
import argparse
import math
import os
from pathlib import Path
import sys
import tempfile
import threading

from PIL import Image

# The embedded PaintingRuntime isolates sys.path from the script directory.
sys.path.insert(0, str(Path(__file__).resolve().parent))
from make_textures_ai import realcugan_models, run_engine


def parse_args():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("input", "output", "engine", "faces-dir", "faces-out"):
        parser.add_argument("--" + name, type=Path, required=not name.startswith("faces"))
    parser.add_argument("--engine-type", choices=("realcugan", "realesrgan"), required=True)
    parser.add_argument("--scale", type=int, choices=(2, 4))
    parser.add_argument("--noise", type=int, choices=range(-1, 4), default=-1)
    parser.add_argument("--max-size", type=int, default=10240)
    parser.add_argument("--gpu", type=int)
    parser.add_argument("--jobs", default="1:2:2")
    parser.add_argument("--interactive", action="store_true")
    parser.add_argument("--overwrite", action="store_true")
    args = parser.parse_args()
    if bool(args.faces_dir) != bool(args.faces_out):
        parser.error("请同时指定表情输入与输出目录")
    args.engine = args.engine.resolve(strict=True)
    args.scale = args.scale or (4 if args.engine_type == "realesrgan" else 2)
    args.native = 4 if args.engine_type == "realesrgan" else args.scale
    if args.engine_type == "realcugan":
        args.model_dir = realcugan_models(args.engine, args.native, args.noise)
        print(f"模型目录：{args.model_dir}")
        return args
    model = args.engine.parent / "models" / "realesrgan-x4plus-anime"
    for ext in (".param", ".bin"):
        if not model.with_suffix(ext).is_file():
            parser.error(f"缺少模型 {model.name}{ext}，请检查引擎、倍率与降噪档位")
    return args


def infer(tile, work, args, stop):
    src, dst = work / "in_rgb.png", work / "out_rgb.png"
    dst.unlink(missing_ok=True)
    tile.convert("RGB").save(src, compress_level=1)
    cmd = [str(args.engine), "-i", src.name, "-o", dst.name, "-s", str(args.native)]
    if args.engine_type == "realcugan":
        # Disable cross-tile sync-gap to prevent color drift/blackening on transparent-margin cutouts.
        cmd += ["-n", str(args.noise), "-c", "0", "-m", str(args.model_dir)]
    else:
        cmd += ["-n", "realesrgan-x4plus-anime", "-m", str(args.engine.parent / "models")]
    cmd += ["-j", args.jobs, "-t", "0", "-f", "png"]
    if args.gpu is not None:
        cmd += ["-g", str(args.gpu)]
    if stop.is_set():
        raise KeyboardInterrupt
    result = run_engine(cmd, stop, work)
    if result.returncode or not dst.is_file():
        raise RuntimeError(f"引擎退出码 {result.returncode}，请检查模型、Vulkan 驱动与显存。{result.stdout[-400:]}")
    with Image.open(dst) as im:
        if im.size != tuple(x * args.native for x in tile.size):
            raise ValueError("引擎输出尺寸异常")
        return im.convert("RGB")


def render(source, size, args, stop, work, label):
    w, h = source.size
    tw, th = size
    # Keep a 32-source-pixel halo even at the native output limit.
    n = args.native
    count = math.ceil(max(w, h) / (12288 // n - 64))
    nx, ny = min(w, count), min(h, count)
    canvas = Image.new("RGB", size)
    for j in range(ny):
        for i in range(nx):
            if stop.is_set():
                raise KeyboardInterrupt
            print(f"进度 {label}：{tw}×{th} 分块 {j*nx+i+1}/{nx*ny}", flush=True)
            x0, x1 = i*tw//nx, (i+1)*tw//nx
            y0, y1 = j*th//ny, (j+1)*th//ny
            left, top = max(0, i*w//nx-32), max(0, j*h//ny-32)
            right, bottom = min(w, (i+1)*w//nx+32), min(h, (j+1)*h//ny+32)
            # A floating box maps every output pixel to the same global sampling
            # grid. Lanczos can read through the boundary into the discarded halo.
            box = ((x0*w/tw-left)*n, (y0*h/th-top)*n,
                   (x1*w/tw-left)*n, (y1*h/th-top)*n)
            with infer(source.crop((left, top, right, bottom)), work, args, stop) as rgb:
                if stop.is_set():
                    raise KeyboardInterrupt
                if nx == ny == 1 and rgb.size == size:
                    canvas.paste(rgb)
                else:
                    canvas.paste(rgb.resize((x1-x0, y1-y0), Image.Resampling.LANCZOS, box), (x0, y0))
    canvas.putalpha(source.getchannel("A").resize(size, Image.Resampling.LANCZOS))
    return canvas


def main():
    args = parse_args()
    stop = threading.Event()
    if args.interactive:
        def listen():
            try:
                while os.read(0, 1):
                    pass
            finally:
                stop.set()
        threading.Thread(target=listen, daemon=True).start()
    with Image.open(args.input) as im:
        w, h = im.size
    if args.max_size < max(w, h):
        raise ValueError("最长边上限小于原图，请提高 --max-size")
    ratio = min(args.scale, args.max_size / max(w, h))
    tw, th = round(w*ratio), round(h*ratio)
    jobs = [(args.input, args.output, "主立绘")]
    if args.faces_dir:
        faces = sorted(p for p in args.faces_dir.iterdir() if p.suffix.lower() == ".png")
        jobs += [(p, args.faces_out / p.name, f"表情 {i}/{len(faces)}")
                 for i, p in enumerate(faces, 1)]
    inputs = {p.resolve() for p, _, _ in jobs}
    outputs = {p.resolve() for _, p, _ in jobs}
    if inputs & outputs or len(outputs) != len(jobs):
        raise ValueError("输出不可覆盖原图、原表情或其他输出")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=args.output.parent) as folder:
        # Publish the main PNG last so a cancelled run cannot advertise a partial cache.
        pending = []
        try:
            for src, dst, label in jobs:
                if stop.is_set():
                    raise KeyboardInterrupt
                with Image.open(src) as opened:
                    size = round(opened.width*tw/w), round(opened.height*th/h)
                    if dst.exists() and not args.overwrite:
                        with Image.open(dst) as cached:
                            if cached.mode != "RGBA" or cached.size != size:
                                raise ValueError("已有缓存异常，请清除缓存后重试")
                            cached.verify()
                        continue
                    with opened.convert("RGBA") as rgba:
                        result = render(rgba, size, args, stop, Path(folder), label)
                with result:
                    if stop.is_set():
                        raise KeyboardInterrupt
                    dst.parent.mkdir(parents=True, exist_ok=True)
                    with tempfile.NamedTemporaryFile(dir=dst.parent, suffix=".tmp", delete=False) as f:
                        pending.append((Path(f.name), dst))
                    print(f"进度 {label}：正在保存", flush=True)
                    result.save(f.name, "PNG", compress_level=3)
            for tmp, dst in reversed(pending):
                if stop.is_set():
                    raise KeyboardInterrupt
                if args.overwrite or not dst.exists():
                    os.replace(tmp, dst)
        finally:
            for tmp, _ in pending:
                tmp.unlink(missing_ok=True)
    print("进度 AI 超分缓存已就绪", flush=True)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        sys.exit("已取消生成")
    except Exception as exc:
        sys.exit(f"AI 超分生成失败：{exc}")
