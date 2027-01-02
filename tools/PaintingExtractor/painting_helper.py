#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Batch Spine and static-painting extractor used by AzurLaneL2DUnpacker.

Reads the original Azur Lane AssetBundles directly (no pre-exported textures or
meshes are needed) and reconstructs complete static skin illustrations.

Machine-readable lines consumed by the C# host:
  @@PAINT_PROGRESS@@\t<done>\t<total>\t<name>
  @@PAINT_ERROR@@\t<name>\t<message>
  @@PAINT_SUMMARY@@\t<total>\t<ok>\t<skipped>\t<failed>\t<faces_ok>\t<faces_failed>
"""

from __future__ import annotations

import argparse
import gc
import json
import math
import os
import tempfile
import re
import sys
import traceback
from pathlib import Path
from typing import Dict, List, Optional, Tuple


def emit(tag: str, *fields: object) -> None:
    values = []
    for value in fields:
        text = str(value)
        text = text.replace("\t", " ").replace("\r", " ").replace("\n", " ")
        values.append(text)
    print(tag + "\t" + "\t".join(values), flush=True)


def human(message: str) -> None:
    print("[Painting] " + message, flush=True)


def safe_component(value: str) -> str:
    cleaned = re.sub(r"[^0-9A-Za-z_\-]+", "_", value)
    return cleaned or "face"


def natural_key(value: str) -> Tuple[int, int, str]:
    lower = value.lower()
    if lower.isdigit():
        return (0, int(lower), lower)
    return (1, 0, lower)


def get_face_cabs(az, root: Path) -> List[str]:
    """Return the CAB names of paintingface bundles loaded for this prefab."""
    import UnityPy

    cabs: List[str] = []
    for relative in az.files:
        normalized = str(relative).replace("\\", "/")
        if not normalized.lower().startswith("paintingface/"):
            continue
        path = root / normalized
        try:
            environment = UnityPy.load(path.as_posix())
            for cab in environment.cabs:
                cab = str(cab).lower()
                if cab not in cabs:
                    cabs.append(cab)
        except Exception:
            continue
    return cabs


def fix_face_map(az, root: Path) -> None:
    """Work around azurpaint's face discovery on newer UnityPy builds.

    azurpaint 1.0.6 compares the Sprite's CAB name with the bundle file name,
    which fails on the current UnityPy.  The sprites are present in the loaded
    environment, so rebuild the expression -> path id map from their CABs.
    """
    if len(az.face_list):
        return

    cabs = set(get_face_cabs(az, root))
    if not cabs:
        return

    face: Dict[str, int] = {}
    try:
        objects = list(az.reader.environment.objects)
    except Exception:
        objects = []

    for obj in objects:
        try:
            if obj.type.name != "Sprite":
                continue
            if str(obj.assets_file.name).lower() not in cabs:
                continue
            name = obj.peek_name()
            if not name:
                continue
            face[name] = obj.path_id
        except Exception:
            continue

    if face:
        az.reader.face = {key: face[key] for key in sorted(face.keys(), key=natural_key)}


def asset_name(path: Path) -> str:
    return path.stem if path.suffix.lower() in {".ys", ".ab", ".bundle", ".unity3d"} else path.name


def is_asmr(name: str) -> bool:
    return bool(re.search(r"(?:^|_)asmr(?:[bmt]\d*)?(?:$|[_.-])", name, re.I))


def list_candidates(painting_dir: Path, names: Optional[List[str]], limit: Optional[int]) -> List[Path]:
    wanted = {asset_name(Path(name)).casefold().removesuffix("_tex") for name in names} if names else None
    candidates = []
    for entry in sorted(painting_dir.iterdir(), key=lambda p: p.name.casefold()):
        name = asset_name(entry).casefold()
        if is_asmr(name) or name.endswith("_tex") or entry.suffix.lower() in {".meta", ".manifest", ".ress", ".json", ".log", ".txt", ".png"}:
            continue
        if not entry.is_file() or entry.name.startswith(".") or (wanted is not None and name not in wanted):
            continue
        candidates.append(entry)
        if limit and len(candidates) >= limit:
            break
    return candidates


def complete_png(path: Path) -> bool:
    try:
        with path.open("rb") as source:
            if source.read(8) != b"\x89PNG\r\n\x1a\n":
                return False
            source.seek(-12, os.SEEK_END)
            return source.read() == b"\0\0\0\0IEND\xaeB\x60\x82"
    except OSError:
        return False


def save_png(image, path: Path) -> None:
    if image is None or image.getbbox() is None:
        raise ValueError("立绘为空，请检查贴图和依赖包")
    with tempfile.NamedTemporaryFile(dir=path.parent, suffix=".part", delete=False) as handle:
        temp = Path(handle.name)
    try:
        image.save(temp, format="PNG")
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)


def safe_file(name: str) -> str:
    name = name.replace("\\", "/").split("/")[-1]
    name = re.sub(r'[<>:"|?*\x00-\x1f]', "_", name).strip(" .")
    if not name or Path(name).is_reserved():
        raise ValueError("非法资源名称")
    return name


def spine_text(name: str, data: bytes) -> tuple[str, str] | None:
    """Use content for Unity TextAssets whose importer stripped the extension."""
    lower = name.casefold()
    if lower.endswith((".bytes", ".dat", ".txt")):
        name = Path(name).stem
        lower = name.casefold()
    if lower.endswith(".skel"):
        return name[:-5], ".skel"
    head = data[:8192].decode("utf-8-sig", errors="replace").lstrip()
    if lower.endswith(".atlas") or re.search(r"(?im)^.+\.png\s*\n(?:size|format|filter):", head):
        return re.sub(r"(?i)\.atlas$", "", name), ".atlas"
    if head.startswith("{") and '"bones"' in head:
        return re.sub(r"(?i)\.json$", "", name), ".json"
    if re.search(rb"\d\.\d+\.\d+", data[:100]) and b"\0" in data[:256]:
        return name, ".skel"
    return None


def spine_key(path: Path) -> str:
    return re.sub(r"(?i)(?:_skeletondata\.asset)?_res$", "", asset_name(path))


def spine_jobs(source: Path):
    """Group prefabs and resource bundles by directory, even with mixed extensions."""
    single = source.is_file()
    entries = source.parent.iterdir() if single else source.rglob("*")
    bundles = {}
    for path in sorted(entries):
        if not path.is_file() or path.name.startswith("."):
            continue
        if path.suffix.lower() in {".meta", ".manifest", ".json", ".png", ".txt", ".ress"}:
            continue
        bundles.setdefault((path.parent, asset_name(path).casefold()), path)

    for path in [source] if single else bundles.values():
        name = asset_name(path).casefold()
        key = spine_key(path).casefold()
        if is_asmr(key):
            continue
        if not single and (name.endswith(("_tex", "_atlas")) or
                           (key != name and (path.parent, key) in bundles)):
            continue
        deps = []
        for suffix in ("_tex", "_atlas", "_res", "_skeletondata.asset_res"):
            dep = bundles.get((path.parent, key + suffix))
            if dep is None and suffix == "_res" and key.endswith("_hx"):
                dep = bundles.get((path.parent, key[:-3] + suffix))
            if dep and dep != path:
                deps.append(dep)
        yield path, deps


def rect_transforms(env):
    """Resolve RectTransforms in the common parent's space, ignoring external references."""
    names, nodes, children = {}, {}, {}
    for obj in env.objects:
        kind = obj.type.name
        if kind not in ("GameObject", "RectTransform", "Transform"):
            continue
        tree = obj.read_typetree()
        key = (id(obj.assets_file), obj.path_id)
        if kind == "GameObject":
            names[key] = tree["m_Name"].strip()
        else:
            nodes[key] = tree
            parent = (key[0], tree["m_Father"]["m_PathID"])
            children.setdefault(parent, []).append(key)

    def name(key):
        return names.get((key[0], nodes[key]["m_GameObject"]["m_PathID"]), "")

    def axis(key, dim, parent=None):
        node = nodes[key]
        size = node.get("m_SizeDelta", {}).get(dim, 0)
        pivot = node.get("m_Pivot", {}).get(dim, .5)
        scale = node["m_LocalScale"][dim]
        if parent is None:
            return 0, size, scale, (pivot - .5) * size * scale
        center, length, factor, origin = parent
        if "m_AnchoredPosition" in node:
            low, high = node["m_AnchorMin"][dim], node["m_AnchorMax"][dim]
            size += (high - low) * length
            anchor = low + pivot * (high - low)
            origin = center + ((anchor - .5) * length + node["m_AnchoredPosition"][dim]) * factor
        else:
            origin += node["m_LocalPosition"][dim] * factor
        scale *= factor
        return origin + (.5 - pivot) * size * scale, size, scale, origin

    def rect(key, parent=None):
        return [axis(key, dim, parent[i] if parent else None) for i, dim in enumerate("xy")]

    return nodes, children, name, rect


def painting_meta(az, trim, target, stem):
    nodes, children, name, rect = rect_transforms(az.reader.environment)
    root = next(k for k in nodes if not nodes[k]["m_Father"]["m_PathID"]
                and name(k).lower() == az.gameobject.name.lower())
    frame = rect(root)
    # Root scale and pivot position the painting on the game screen. The
    # exported texture is in unscaled root coordinates, with Y pointing down.
    rw, rh = [v[1] for v in frame]
    frame = [(0, length, 1, 0) for length in (rw, rh)]
    ox, oy = az.gameobject.global_offset.as_size()
    width, height = trim[2] - trim[0], trim[3] - trim[1]
    meta = dict(SchemaVersion=1, Width=width, Height=height, DefaultFace="0",
                Hotspots=[], Faces=[], HasDrag=False)
    parts = {"1": ("TouchSpecial", "特殊触摸"), "2": ("TouchBody", "普通触摸"),
             "3": ("TouchHead", "摸头"), "drag": ("Drag", "切换形态")}
    parts.update({"11": parts["1"], "33": parts["3"]})

    def walk(parent, frame):
        for child in children.get(parent, []):
            current = rect(child, frame)
            key = name(child).lower()
            walk(child, current)
            if key not in ("face", "face_sub", "drag") and not (
                    name(parent).lower() == "touch" and key in parts):
                continue
            x, y = current
            w, h = abs(x[1]*x[2]), abs(y[1]*y[2])
            left = ox + rw/2 + x[0] - w/2 - trim[0]
            top = oy + rh/2 - y[0] - h/2 - trim[1]
            l, t = max(0, round(left)), max(0, round(top))
            r, b = min(width, round(left+w)), min(height, round(top+h))
            if r <= l or b <= t:
                continue
            pixels = dict(X=l, Y=t, Width=r-l, Height=b-t)
            norm = dict(X=l/width, Y=t/height, Width=(r-l)/width, Height=(b-t)/height)
            if key.startswith("face"):
                meta["FaceRect" if key == "face" else "FaceSubRect"] = dict(**pixels, Normalized=norm)
            else:
                ident, title = parts[key]
                meta["Hotspots"].append(dict(Id=ident, Name=title, Pixels=pixels, **norm))
                meta["HasDrag"] |= key == "drag"

    walk(root, frame)
    face = meta.get("FaceRect")
    if face and az.face_list:
        from PIL import Image
        folder = target / (stem + "_faces")
        folder.mkdir(exist_ok=True)

        def sprite(key, area):
            obj = az.reader.get_object_by_path_id(path_id=az.face[key])
            return obj.image.convert("RGBA").resize((area["Width"], area["Height"]), Image.Resampling.LANCZOS)

        for key in az.face_list:
            if key.endswith("_sub"):
                continue
            try:
                with sprite(key, face) as patch:
                    if key + "_sub" in az.face:
                        sub = meta.get("FaceSubRect", face)
                        with sprite(key + "_sub", sub) as overlay:
                            patch.alpha_composite(overlay, (sub["X"]-face["X"], sub["Y"]-face["Y"]))
                    save_png(patch, folder / (safe_component(key) + ".png"))
                meta["Faces"].append(safe_component(key))
            except Exception as exc:
                human("Face patch %s: %s" % (key, exc))
    with tempfile.NamedTemporaryFile(dir=target, delete=False) as stream:
        temp = Path(stream.name)
    try:
        temp.write_text(json.dumps(meta, ensure_ascii=False), encoding="utf-8")
        os.replace(temp, target / (stem + ".painting-meta.json"))
    finally:
        temp.unlink(missing_ok=True)


def extract_spine_hotspots(env, primary_key):
    nodes, children, name, rect = rect_transforms(env)
    graphics = {}
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        try:
            tree = obj.read_typetree()
        except Exception:
            # Some bundles omit MonoBehaviour type trees.
            continue
        if isinstance(tree, dict) and "skeletonDataAsset" in tree:
            owner = tree.get("m_GameObject") or {}
            if owner.get("m_PathID") and not owner.get("m_FileID"):
                graphics[id(obj.assets_file), owner["m_PathID"]] = tree

    def number(value, default):
        try:
            value = float(value)
        except (TypeError, ValueError):
            return default
        return value if math.isfinite(value) else default

    primary = primary_key.casefold()
    for root, siblings in children.items():
        if root not in nodes or name(root).casefold().startswith("lihui_"):
            continue
        hit = next((k for k in siblings if name(k).lower() == "hitarea"), None)
        if hit is None:
            continue
        frame = rect(root)
        # Resolve nested graphics in the same frame as hitArea. Particle
        # containers and their descendants never define the skeleton origin.
        pending, seen = [(root, frame)], set()
        ref, graphic, best = frame, {}, ()
        while pending:
            key, box = pending.pop()
            label = name(key).casefold()
            if key in seen or key == hit or label.startswith("lihui_"):
                continue
            seen.add(key)
            component = graphics.get((key[0], nodes[key]["m_GameObject"]["m_PathID"]))
            if component is not None or label == primary:
                rank = (component is not None, label == primary,
                        not re.search(r"[bt]\d*$", label), key != root)
                if rank > best:
                    ref, graphic, best = box, component or {}, rank
            pending.extend((child, rect(child, box)) for child in children.get(key, []))

        # SkeletonGraphic applies the layout scale to both the mesh and
        # pivot offset, but referenceScale only to the mesh.
        layout = number(graphic.get("layoutScale"), 1) or 1
        scale = number(graphic.get("referenceScale"), 1) or 1
        if graphic.get("layoutScaleMode") == 0:
            layout = scale = 1
        offset = graphic.get("pivotOffset")
        if not isinstance(offset, dict):
            offset = {}
        axes = [(a[3] + a[2] * layout * number(offset.get(dim), 0), a[2] * layout * scale)
                for dim, a in zip("xy", ref)]
        if not all(factor for _, factor in axes):
            continue
        pending, seen, spots = [(hit, frame)], set(), []
        while pending:
            key, parent = pending.pop()
            if key in seen:
                continue
            seen.add(key)
            box = rect(key, parent)
            pending.extend((child, box) for child in children.get(key, []))
            label = name(key)
            if label.lower() in ("", "range", "no", "hitarea", "mask"):
                continue
            x, y = [(a[0] - origin) / factor for a, (origin, factor) in zip(box, axes)]
            w, h = [abs(a[1] * a[2] / factor) for a, (_, factor) in zip(box, axes)]
            if w > 1 and h > 1 and all(map(math.isfinite, (x, y, w, h))):
                spots.append(dict(Name=label, X=x-w/2, Y=y-h/2, Width=w, Height=h))
        if spots:
            return dict(SchemaVersion=2, Hotspots=sorted(spots, key=lambda row: row["Name"]))
    return None


def save_spine_meta(env, target, stem, skip_existing):
    try:
        path = target / (safe_file(stem) + ".spine-meta.json")
        if skip_existing and path.is_file():
            try:
                existing = json.loads(path.read_text(encoding="utf-8-sig"))
                version = existing.get("SchemaVersion") if isinstance(existing, dict) else None
                if isinstance(version, int) and version >= 2:
                    return False
            except (ValueError, RecursionError):
                pass
        meta = extract_spine_hotspots(env, stem)
        if not meta:
            return False
        target.mkdir(parents=True, exist_ok=True)
        with tempfile.NamedTemporaryFile(dir=target, delete=False) as stream:
            temp = Path(stream.name)
        try:
            temp.write_text(json.dumps(meta, ensure_ascii=False), encoding="utf-8")
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)
        return True
    except Exception as exc:
        print("Spine hitArea:", exc, file=sys.stderr)
        return False


def export_spine(source: Path, target: Path, skip_existing: bool, dependencies) -> bool:
    import UnityPy

    env = UnityPy.load(source.as_posix())
    for dep in dependencies:
        env.load_file(dep.as_posix())

    texts = {}
    textures = {}
    skeletons = {}
    atlases = {}
    for obj in env.objects:
        if obj.type.name == "Texture2D":
            name = safe_file(obj.peek_name())
            filename = name if name.lower().endswith(".png") else name + ".png"
            key = filename.casefold()
            if key in textures and textures[key].path_id != obj.path_id:
                raise ValueError("同一包内出现重名贴图 " + filename)
            textures[key] = obj
        elif obj.type.name == "TextAsset":
            asset = obj.parse_as_object()
            data = asset.m_Script
            if isinstance(data, str):
                data = data.encode("utf-8", "surrogateescape")
            spec = spine_text(safe_file(asset.m_Name), data)
            if spec is None or not data:
                continue
            base, extension = spec
            filename = safe_file(base + extension)
            if extension == ".atlas":
                pages = re.findall(r"(?im)^[ \t]*([^\r\n]+?\.png)[ \t]*\r?$", data.decode("utf-8-sig"))
                if not pages:
                    raise ValueError("图集中没有找到 PNG 贴图引用 " + filename)
                for page in pages:
                    if page != safe_file(page):
                        raise ValueError("图集贴图名称无效 " + page)
                atlases[base.casefold()] = (filename, pages)
            else:
                skeletons.setdefault(base.casefold(), []).append(filename)
            if filename in texts and texts[filename] != data:
                raise ValueError("同一包内出现重名骨架或图集 " + filename)
            texts[filename] = data

    stem = spine_key(source)
    if len(skeletons) == 1:
        stem = re.sub(r"(?i)\.(?:skel|json)(?:\.dat)?$", "", next(iter(skeletons.values()))[0])
    elif not skeletons:
        # Prefab-only downloads still carry usable interaction geometry.
        for obj in env.objects:
            if obj.type.name == "GameObject":
                label = obj.peek_name() or ""
                if label.casefold() == stem.casefold():
                    stem = label
                    break
    changed = save_spine_meta(env, target, stem, skip_existing)
    if not skeletons:
        raise ValueError("包内未找到 Spine 骨架，请检查同目录的 " + spine_key(source) + "_res 资源包")
    if not atlases:
        raise ValueError("缺少 Spine 图集描述 .atlas")

    key = spine_key(source).casefold()
    # Shared resource bundles can hold a regular and an _hx variant or several layers.
    regular = key.removesuffix("_hx")
    if key == asset_name(source).casefold() and skeletons.keys() == {regular, regular + "_hx"}:
        skeletons = {key: skeletons[key]}
    for base, filenames in skeletons.items():
        atlas = atlases.get(base)
        if atlas is None and len(atlases) == 1:
            atlas = next(iter(atlases.values()))
        if atlas is None:
            raise ValueError("找不到骨架对应的图集 " + base)
        atlas_name, pages = atlas
        model_texts = {name: texts[name] for name in [atlas_name, *filenames]}
        folder = target if len(skeletons) == 1 else target / safe_file(base)
        if save_spine(folder, model_texts, pages, textures, skip_existing):
            changed = True
    return changed


def save_spine(target: Path, texts: dict, pages: list, textures: dict, skip_existing: bool) -> bool:
    atlas_pages = {page.casefold(): page for page in pages}
    missing = atlas_pages.keys() - textures.keys()
    if len(missing) == 1 and len(textures) == len(atlas_pages) == 1:
        textures = {next(iter(missing)): next(iter(textures.values()))}
    elif missing:
        raise ValueError("图集缺少贴图 " + ", ".join(sorted(missing)))

    target.mkdir(parents=True, exist_ok=True)
    changed = False
    for key, name in atlas_pages.items():
        path = target / name
        if skip_existing and complete_png(path):
            continue
        save_png(textures[key].parse_as_object().image, path)
        changed = True

    # Commit the skeleton last, so an interrupted run can be resumed.
    for filename in sorted(texts, key=lambda key: not key.endswith(".atlas")):
        path = target / filename
        if skip_existing and path.is_file() and path.stat().st_size:
            if path.read_bytes() != texts[filename]:
                raise ValueError("已有文件与资源内容不同，请勾选覆盖已有 " + filename)
            continue
        with tempfile.NamedTemporaryFile(dir=target, suffix=".part", delete=False) as handle:
            temp = Path(handle.name)
            handle.write(texts[filename])
        try:
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)
        changed = True
    return changed


def run_spine(source: Path, output: Path, skip_existing: bool) -> int:
    files = list(spine_jobs(source))
    ok = skipped = failed = 0
    for index, (path, dependencies) in enumerate(files, 1):
        emit("@@PAINT_PROGRESS@@", index, len(files), path.name)
        try:
            relative = path.relative_to(source).parent if source.is_dir() else Path()
            target = output / relative / safe_file(spine_key(path))
            if export_spine(path, target, skip_existing, dependencies):
                ok += 1
            else:
                skipped += 1
        except Exception as exc:
            failed += 1
            emit("@@PAINT_ERROR@@", path.name, str(exc))
        finally:
            if index % 4 == 0:
                gc.collect()
    emit("@@PAINT_SUMMARY@@", len(files), ok, skipped, failed, 0, 0)
    return 0


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Reconstruct Azur Lane static paintings from AssetBundles")
    parser.add_argument("--root", required=True, help="AssetBundles root (contains painting/)")
    parser.add_argument("--spine", help="Spine bundle or directory")
    parser.add_argument("--painting", help="painting directory; defaults to <root>/painting")
    parser.add_argument("--output", required=True, help="output directory")
    parser.add_argument("--faces", action="store_true", help="also extract expression variants")
    parser.add_argument("--names", help="comma-separated prefab file names; default is all")
    parser.add_argument("--limit", type=int, default=0, help="stop after this many candidates (debug)")
    parser.add_argument("--skip-existing", action="store_true", help="do not overwrite existing PNGs")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    root = Path(args.root).expanduser().resolve()
    painting_dir = Path(args.painting).expanduser().resolve() if args.painting else (root / "painting")
    output_dir = Path(args.output).expanduser().resolve()

    if not root.is_dir():
        human("AssetBundles root does not exist: %s" % root)
        return 2
    if not args.spine and not painting_dir.is_dir():
        human("painting directory does not exist: %s" % painting_dir)
        return 2

    try:
        output_dir.mkdir(parents=True, exist_ok=True)
    except Exception as exc:
        human("cannot create output directory: %s" % exc)
        return 2

    import warnings
    import UnityPy
    from UnityPy.exceptions import UnityVersionFallbackWarning

    warnings.filterwarnings("ignore", category=UnityVersionFallbackWarning)
    # Some UnityFS headers say 0.0.0. Embedded serialized files still use their own version.
    UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.62f3"
    if args.spine:
        return run_spine(Path(args.spine).resolve(), output_dir, args.skip_existing)

    names = args.names.split(",") if args.names else None
    limit = args.limit if args.limit and args.limit > 0 else None

    try:
        candidates = list_candidates(painting_dir, names, limit)
    except Exception as exc:
        human(str(exc))
        return 2

    total = len(candidates)
    if total == 0:
        human("no painting prefabs found in %s" % painting_dir)
        emit("@@PAINT_SUMMARY@@", 0, 0, 0, 0, 0, 0)
        return 0

    try:
        from azurpaint import Azurpaint
        from azurpaint.exception import PrefabNotFound
    except Exception as exc:
        human("cannot import azurpaint: %s" % exc)
        return 2

    human("找到 %d 个立绘候选包" % total)

    ok = 0
    skipped = 0
    failed = 0
    faces_ok = 0
    faces_failed = 0
    failures: List[str] = []
    ignored = 0
    wanted_single = bool(names)

    for index, candidate in enumerate(candidates, start=1):
        display_name = asset_name(candidate)
        emit("@@PAINT_PROGRESS@@", index, total, display_name)

        base_path = output_dir / (display_name + ".png")

        # A fast path for re-runs that only need the default illustration.
        if (args.skip_existing and not args.faces and complete_png(base_path) and
                base_path.with_suffix(".painting-meta.json").exists()):
            skipped += 1
            continue

        try:
            relative = candidate.relative_to(root).as_posix()
        except Exception:
            relative = "%s/%s" % (painting_dir.name, candidate.name)

        az = None
        try:
            az = Azurpaint(root, relative)
            az.load_dependencies(force_face_load=True)
            # A .ys prefab can reference a face bundle without the extension.
            if not any(f.lower().startswith("paintingface/") for f in az.files):
                for filename in (display_name, display_name + ".ys"):
                    face = root / "paintingface" / filename
                    if face.is_file():
                        az.reader.load(face, is_face=True)
                        break
            fix_face_map(az, root)
            wrote_any = False
            with az.create(trim=False, downscale=False) as canvas:
                trim = canvas.getbbox()
                if not (args.skip_existing and complete_png(base_path)):
                    with canvas.crop(trim) as image:
                        save_png(image, base_path)
                    wrote_any = True
            try:
                painting_meta(az, trim, output_dir, display_name)
            except Exception as exc:
                human("Painting metadata %s: %s" % (display_name, exc))

            if args.faces:
                for expression in list(az.face_list):
                    if expression == "0":
                        continue
                    face_path = output_dir / (
                        "%s_face_%s.png" % (display_name, safe_component(expression))
                    )
                    if args.skip_existing and complete_png(face_path):
                        continue
                    try:
                        if not az.change_face(expression):
                            raise RuntimeError("expression not found: %s" % expression)
                        with az.create(trim=True, downscale=False) as face_image:
                            save_png(face_image, face_path)
                        faces_ok += 1
                        wrote_any = True
                    except Exception as exc:
                        faces_failed += 1
                        message = "%s: %s" % (type(exc).__name__, exc)
                        emit("@@PAINT_ERROR@@", display_name + " face " + expression, message)
                        failures.append(
                            "%s face %s\n%s" % (display_name, expression, traceback.format_exc())
                        )

            if wrote_any:
                ok += 1
            else:
                skipped += 1
        except PrefabNotFound:
            if wanted_single or not candidate.stat().st_size:
                failed += 1
                emit("@@PAINT_ERROR@@", display_name, "无法读取立绘预制体")
                failures.append(display_name + "\n" + traceback.format_exc())
            else:
                ignored += 1
        except Exception as exc:
            failed += 1
            message = "%s: %s" % (type(exc).__name__, exc)
            emit("@@PAINT_ERROR@@", display_name, message)
            failures.append("%s\n%s" % (display_name, traceback.format_exc()))
        finally:
            del az
            if index % 5 == 0:
                gc.collect()

    if ignored:
        human("跳过 %d 个非立绘依赖包" % ignored)
    emit("@@PAINT_SUMMARY@@", total - ignored, ok, skipped, failed, faces_ok, faces_failed)

    try:
        error_log = output_dir / "painting-errors.log"
        if failures:
            error_log.write_text(
                "Azur Lane static painting extraction errors\n\n" + "\n\n".join(failures) + "\n",
                encoding="utf-8",
                errors="replace",
            )
        elif error_log.exists():
            try:
                error_log.unlink()
            except Exception:
                pass
    except Exception:
        pass

    return 0


if __name__ == "__main__":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except Exception:
        traceback.print_exc()
        sys.exit(2)
