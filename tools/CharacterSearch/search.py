"""Offline experimental character retrieval. Standard input never goes to disk."""
import argparse
import base64
import hashlib
import io
import json
import os
from pathlib import Path
import re
import sys
import uuid

os.environ["OPENBLAS_NUM_THREADS"] = "1"
import numpy as np
from PIL import Image, ImageOps

ROOT = Path(__file__).resolve().parents[2] / "CharacterSearch"
MODEL = "583fd1110a514667812fee7d684952aaf82a99b959760c8d7dca7e0ab9839299"
POLICY = dict(schema=1, modelSha256=MODEL, dimension=512, dtype="<f4",
              preprocess="matte127-long384-pad224-clip-v1", aggregation="top3-mean",
              scoreThreshold=0.9052991072336832, marginThreshold=0.012561500072479248)
MAX_BYTES = 32 * 1024 * 1024


def digest(data):
    return hashlib.sha256(data).hexdigest()


def encode_json(obj):
    return json.dumps(obj, ensure_ascii=False, allow_nan=False).encode("utf8")


def decode(data):
    if len(data) > MAX_BYTES:
        raise ValueError("size")
    with Image.open(io.BytesIO(data), formats=("JPEG", "PNG", "BMP")) as src:
        if min(src.size) < 8 or max(src.size) > 16000 or src.width * src.height > 24_000_000:
            raise ValueError("dimensions")
        pic = ImageOps.exif_transpose(src).convert("RGBA")
        flat = Image.new("RGB", pic.size, (127, 127, 127))
        flat.paste(pic, mask=pic.getchannel("A"))
        flat.thumbnail((384, 384), Image.Resampling.LANCZOS)
        return flat


class Encoder:
    def __init__(self):
        import onnxruntime as ort
        model = (ROOT / "model.onnx").read_bytes()
        if digest(model) != MODEL:
            raise ValueError("model checksum")
        options = ort.SessionOptions()
        options.intra_op_num_threads = 4
        options.log_severity_level = 3
        self.session = ort.InferenceSession(model, options, providers=["CPUExecutionProvider"])

    def __call__(self, image):
        im = ImageOps.pad(image, (224, 224), method=Image.Resampling.BICUBIC, color=(127,)*3)
        x = np.asarray(im, dtype="f") / 255
        x -= np.array([0.48145466, 0.4578275, 0.40821073], dtype="f")
        x /= np.array([0.26862954, 0.26130258, 0.27577711], dtype="f")
        y = self.session.run(["image_embeds"], {"pixel_values": x.transpose(2, 0, 1)[None]})[0][0]
        norm = np.linalg.norm(y)
        if y.shape != (POLICY["dimension"],) or not np.isfinite(norm) or norm < 1e-7:
            raise ValueError("invalid embedding")
        return y / norm


def build(source, encoder):
    roles = json.loads((source / "roles.json").read_bytes())
    cards = json.loads((source / "cards.json").read_bytes())
    folder = ROOT / ("index-" + uuid.uuid4().hex)
    folder.mkdir(parents=True)
    refs, matrix, thumbs = [], [], []
    for i, row in enumerate(cards):
        path = (source / row["image"]).resolve()
        if not path.is_relative_to(source.resolve()) or path.stat().st_size > MAX_BYTES:
            raise ValueError("invalid reference")
        data = path.read_bytes()
        if digest(data) != row.get("imageSha256", digest(data)):
            raise ValueError("reference changed")
        pic = decode(data)
        matrix.append(encoder(pic))
        pic.thumbnail((72, 96), Image.Resampling.LANCZOS)
        buf = io.BytesIO()
        pic.save(buf, format="JPEG", quality=88)
        thumbs.append(base64.b64encode(buf.getvalue()).decode("ascii"))
        refs.append(dict(roleId=row["roleId"], assetKey=row["assetKey"]))
        if (i+1) % 250 == 0:
            print(i+1, "/", len(cards), flush=True)
    ids = sorted({r["roleId"] for r in refs})
    selected = {k: dict(name=roles[k]["roleName"], keys=roles[k]["assetKeys"]) for k in ids}
    files = {"roles.json": encode_json(selected), "refs.json": encode_json(refs),
             "thumbs.json": encode_json(thumbs), "vectors.f32": np.asarray(matrix, dtype="<f4").tobytes()}
    for name, data in files.items():
        (folder / name).write_bytes(data)
    manifest = dict(POLICY, roles=len(ids), references=len(refs),
                    hashes={name: digest(data) for name, data in files.items()})
    (folder / "manifest.json").write_bytes(encode_json(manifest))
    load(folder)
    tmp = ROOT / (folder.name + ".tmp")
    tmp.write_text(folder.name, encoding="ascii")
    os.replace(tmp, ROOT / "current.txt")
    print("indexed", len(ids), "roles,", len(refs), "images")


def load(folder=None):
    if folder is None:
        name = (ROOT / "current.txt").read_text("ascii").strip()
        if not re.fullmatch("index-[0-9a-f]{32}", name):
            raise ValueError("invalid pointer")
        folder = ROOT / name
    manifest = json.loads((folder / "manifest.json").read_bytes())
    if any(manifest[k] != value for k, value in POLICY.items()):
        raise ValueError("incompatible index")

    def checked(name):
        data = (folder / name).read_bytes()
        if digest(data) != manifest["hashes"][name]:
            raise ValueError("corrupt index")
        return data

    roles = json.loads(checked("roles.json"))
    refs = json.loads(checked("refs.json"))
    thumbs = json.loads(checked("thumbs.json"))
    n = len(refs)
    if not (n == manifest["references"] == len(thumbs) and len(roles) == manifest["roles"] > 0):
        raise ValueError("incomplete index")
    matrix = np.frombuffer(checked("vectors.f32"), dtype="<f4").reshape(n, POLICY["dimension"])
    if not np.allclose(np.linalg.norm(matrix, axis=1), 1, atol=1e-4):
        raise ValueError("bad vectors")
    groups = {key: [] for key in roles}
    seen = set()
    for role in roles.values():
        keys = role["keys"]
        if not isinstance(keys, list) or not keys or not isinstance(role["name"], str) or not role["name"].strip():
            raise ValueError("invalid role")
        for key in keys:
            if not isinstance(key, str) or not key or key.casefold() in seen:
                raise ValueError("ambiguous asset")
            seen.add(key.casefold())
    for i, row in enumerate(refs):
        key = row["roleId"]
        if row["assetKey"] not in roles[key]["keys"]:
            raise ValueError("unmapped asset")
        groups[key].append(i)
    if not all(groups.values()) or len({r["assetKey"] for r in refs}) != n:
        raise ValueError("empty role or duplicate reference")
    return roles, groups, matrix, thumbs


def rank(index, query):
    roles, groups, matrix, thumbs = index
    dots = matrix @ query
    rows = []
    for key, indices in groups.items():
        best = sorted(indices, key=lambda j: -dots[j])[:3]
        score = float(dots[best].sum()) / len(best)
        rows.append((score, key, best))
    rows.sort(key=lambda row: (-row[0], row[1]))
    uncertain = (len(rows) < 2 or rows[0][0] < POLICY["scoreThreshold"] or
                 rows[0][0] - rows[1][0] < POLICY["marginThreshold"])
    return dict(uncertain=uncertain, results=[
        dict(**roles[key], count=len(groups[key]), images=[thumbs[i] for i in best])
        for _, key, best in rows[:5]])


def query():
    error = "image"
    try:
        image = decode(sys.stdin.buffer.read(MAX_BYTES + 1))
        error = "index"
        index = load()
        error = "model"
        encoder = Encoder()
        return rank(index, encoder(image))
    except MemoryError:
        return dict(error="memory")
    except Exception:
        return dict(error=error)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--build", type=Path, help="Local directory with roles.json and cards.json")
    args = parser.parse_args()
    if args.build:
        build(args.build, Encoder())
    else:
        print(json.dumps(query(), ensure_ascii=True))
