"""Read one skin portrait per stdin line. No files or exported assets are created."""
import base64
import contextlib
import gc
import io
from pathlib import Path
import re
import subprocess
import sys

import UnityPy
from PIL import Image

UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.62f3"
MAX_ICON = 2 * 1024 * 1024
EXTENSIONS = ("", ".ys", ".ab", ".bundle", ".unity3d")


def decode(raw, size=2048):
    if raw.startswith(b"\x89PNG"):
        with Image.open(io.BytesIO(raw)) as image:
            if max(image.size) <= size:
                return image.convert("RGBA")
    if raw.startswith(b"Unity"):
        for obj in UnityPy.load(raw).objects:
            if obj.type.name == "Texture2D":
                texture = obj.read()
                if max(texture.m_Width, texture.m_Height) <= size:
                    return texture.image.convert("RGBA")
    return None


class Portraits:
    def __init__(self, root, adb=None, serial=None):
        self.root = root
        self.adb = adb
        self.serial = serial
        self.apk = None
        if adb:
            match = re.fullmatch(r"/sdcard/Android/data/([\w.]+)/files/AssetBundles", root, re.ASCII)
            if not match:
                raise ValueError("Invalid source directory")
            packages = self.remote("pm path " + match[1]).decode("utf8", errors="replace").splitlines()
            for package in packages:
                if re.fullmatch(r"package:/data/app/[a-zA-Z0-9_~./+=-]+/base\.apk", package):
                    self.apk = package[8:]
                    break

    def remote(self, command):
        return subprocess.run(
            [self.adb, "-s", self.serial, "exec-out", command],
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=10,
            creationflags=subprocess.CREATE_NO_WINDOW
        ).stdout

    def icon(self, folder, key):
        limit = 32 * 1024 * 1024 if folder in ("bg", "newshipbg", "commonbg") else MAX_ICON
        size = 4096 if limit > MAX_ICON else 2048
        if self.adb:
            # Updated bundles take precedence over the version shipped in the APK.
            path = f"{self.root}/{folder}/{key}"
            fallback = "true"
            if self.apk:
                fallback = f"unzip -p '{self.apk}' 'assets/AssetBundles/{folder}/{key}.ys'"
            command = (f"if [ -f '{path}' ]; then cat '{path}'; "
                       f"elif [ -f '{path}.ys' ]; then cat '{path}.ys'; "
                       f"else {fallback}; fi 2>/dev/null | head -c {limit}")
            return decode(self.remote(command), size)
        for suffix in EXTENSIONS + (".png",):
            path = Path(self.root, folder, key + suffix)
            if path.is_file() and path.stat().st_size <= limit:
                return decode(path.read_bytes(), size)
        return None

    def portrait(self, key):
        if not re.fullmatch(r"[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,159}", key):
            return None, False
        # Keep the skin number. Only documented variant suffixes can share a portrait.
        variants = [key]
        if key.endswith("_n_hx"):
            variants.append(key[:-5] + "_hx")
        base = re.sub(r"(_n|_hx|_shophx)+$", "", key)
        if base and base != key:
            variants.append(base)
        if key.lower().startswith("cg_"):
            key = key.lower()
            variants = [key]
            image = self.icon("cgpaintingicon", key)
            if image is not None:
                return image, False
        for folder in ("shipyardicon", "squareicon"):
            for name in variants:
                try:
                    image = self.icon(folder, name)
                    if image is not None:
                        return image, name != key
                except (ValueError, OSError, RuntimeError):
                    continue
        # A copied painting directory may not include any portrait bundles.
        if not self.adb:
            for suffix in EXTENSIONS:
                relative = Path("painting", key + suffix)
                if Path(self.root, relative).is_file():
                    from azurpaint import Azurpaint
                    painting = Azurpaint(Path(self.root), relative.as_posix())
                    painting.load_dependencies(force_face_load=False)
                    return painting.create(trim=True, downscale=False), False
        return None, False


def standalone_spine(path):
    # Loose prefabs may be missing their _res sidecar. Check metadata only.
    try:
        env = UnityPy.load(path.read_bytes())
        types = [obj.type.name for obj in env.objects]
        return "Texture2D" in types and types.count("TextAsset") >= 2
    except Exception:
        return False


if __name__ == "__main__" and sys.argv[1:2] == ["--check-spine"]:
    root = Path(sys.argv[2], "spinepainting")
    with contextlib.redirect_stdout(sys.stderr):
        missing = [name for name in sys.argv[3:] if not standalone_spine(root / name)]
    print("\n".join(missing))
    sys.exit(0)


def dependency_rows(root, adb=None, serial=None):
    # Read the source's own Unity manifest once. No icon requests or disk cache.
    limit = 32 * 1024 * 1024
    raw = None
    if adb:
        if not re.fullmatch(r"/sdcard/Android/data/[\w.]+/files/AssetBundles", root, re.ASCII):
            raise ValueError("Invalid source directory")
        raw = subprocess.run(
            [adb, "-s", serial, "exec-out", f"head -c {limit} '{root}/dependencies'"],
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=12,
            creationflags=subprocess.CREATE_NO_WINDOW
        ).stdout
    else:
        for suffix in EXTENSIONS:
            path = Path(root, "dependencies" + suffix)
            if path.is_file() and not path.is_symlink() and path.stat().st_size <= limit:
                raw = path.read_bytes()
                break
    if not raw or not raw.startswith(b"Unity"):
        return
    for obj in UnityPy.load(raw).objects:
        if obj.type.name != "MonoBehaviour":
            continue
        table = obj.read_typetree()
        keys, values = table.get("m_Keys", []), table.get("m_Values", [])
        if not keys or len(keys) != len(values):
            continue
        for key, entry in zip(keys, values):
            if not key.startswith(("painting/", "spinepainting/")) or key.endswith("_tex"):
                continue
            prefix = ("painting/", "paintings/", "paintingface/") if key.startswith("painting/") else ("spinepainting/",)
            deps = [p for p in entry["m_Dependencies"] if p.startswith(prefix)]
            if all(re.fullmatch(r"[a-z]+/[a-zA-Z0-9_.-]+", p) for p in [key, *deps]):
                yield "\t".join([key, *deps])
        return


if __name__ == "__main__" and sys.argv[1:2] == ["--dependencies"]:
    with contextlib.redirect_stdout(sys.stderr):
        rows = list(dependency_rows(*sys.argv[2:]))
    print("\n".join(rows))
    sys.exit(0)


if __name__ == "__main__":
    # Reserve stdout for the line protocol, including when a decoder prints diagnostics.
    output = sys.stdout
    with contextlib.redirect_stdout(sys.stderr):
        source = Portraits(*sys.argv[1:])
        for index, line in enumerate(sys.stdin, 1):
            response = "-"
            try:
                query = line.strip()
                bg = re.fullmatch(r"bg:([A-Za-z0-9_-]{1,32})", query)
                if bg:
                    picture, shared = None, False
                    for folder, key in (("bg", "star_level_bg_" + bg[1]),
                                        ("newshipbg", bg[1]), ("commonbg", bg[1])):
                        try:
                            picture = source.icon(folder, key)
                        except (ValueError, OSError, RuntimeError):
                            continue
                        if picture is not None:
                            break
                else:
                    picture, shared = source.portrait(query)
                if picture is not None:
                    with picture:
                        if not bg:
                            picture.thumbnail((320, 400), Image.Resampling.LANCZOS)
                        data = io.BytesIO()
                        picture.save(data, "PNG", compress_level=1)
                        response = ("~" if shared else "=") + base64.b64encode(data.getvalue()).decode("ascii")
            except Exception as exc:
                print(str(exc), file=sys.stderr)
            print(response, file=output, flush=True)
            # UnityPy environments contain cycles, especially for local full paintings.
            if not source.adb or index % 24 == 0:
                gc.collect()
