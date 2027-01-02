"""Compile official CN Spine interactions without running Lua."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import sys
import tempfile
import urllib.request

sys.path.insert(0, str(Path(__file__).resolve().parent))
from live_catalog import LuaLiterals, LUA_BASE, read_bytes, parse_lua_records


class Constants(LuaLiterals):
    def value(self):
        self.space()
        match = re.compile(r"slot0\.drag_type_(normal|list)\b").match(self.source, self.at)
        if match:
            self.at = match.end()
            return 1 if match[1] == "normal" else 3
        return super().value()


def strings(value):
    return [str(x) for x in (value if isinstance(value, list) else [value]) if x not in (None, "")]


def rule(row):
    result = {name: strings(row.get(field)) for name, field in (
        ("Idles", "idle"), ("Actions", "action"), ("ChangeIdles", "change_idle"),
        ("Skin", "skin"), ("Events", "event"))}
    return dict(result, Hit=row.get("hit", ""), Click=bool(row.get("click")),
                Active=bool(row.get("active")), Fold=bool(row.get("fold")),
                IsDefault=bool(row.get("is_default")), SkinChange=str(row.get("skin_change", "")),
                ActionCv=row.get("action_cv", ""), Favor=int(row.get("favor", -1)))


def entry(row, default):
    drag = row.get("drag_data") or {}
    kind = drag.get("type", 1)
    config = drag.get("config_client", [])
    face = row.get("multiple_face") or {}
    return dict(DefaultSkin=default, DragType=kind, LockLayer=bool(drag.get("lock_layer")),
                HitAreas=strings(row.get("hit_area")), ReplaceWord=strings(row.get("replace_word")),
                HxIdle=row.get("hx_idle", ""),
                ActionEnable=[dict(Name=g["name"], Ignore=strings(g.get("ignore")))
                              for g in row.get("action_enable", [])],
                MultipleFace=dict(Names=strings(face.get("name")),
                                  Offsets=[dict(Idle=i, Offset=n) for i, n in face.get("data", [])]),
                ListActions=strings(config) if kind == 3 else [],
                Rules=[rule(r) for r in config] if kind == 1 else [])


def canonical(obj):
    return json.dumps(obj, ensure_ascii=False, sort_keys=True, separators=(",", ":"), allow_nan=False).encode()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("dest", type=Path)
    parser.add_argument("cn", nargs="?", type=Path)
    parser.add_argument("--source")
    args = parser.parse_args()

    def load(path):
        with ((args.cn / path).open("rb") if args.cn else
              urllib.request.urlopen(LUA_BASE.format("main") + path, timeout=60)) as stream:
            return read_bytes(stream)

    raw = load("view/ship/spinepaintingconst.lua")
    source = raw.decode("utf-8-sig")

    def literal(name):
        match = re.search(r"(?m)^slot0\." + name + r"\s*=\s*", source)
        return Constants(source[match.end():]).value() if match else {}

    revision = {"spinepaintingconst": hashlib.sha256(raw).hexdigest()}
    defaults = {}
    template = "sharecfgdata/ship_skin_template.lua"
    if not args.cn or (args.cn / template).is_file():
        data = load(template)
        revision["ship_skin_template"] = hashlib.sha256(data).hexdigest()
        for row in parse_lua_records(data.decode("utf-8-sig"), "ship_skin_template").values():
            if row.get("skeleton_default_skin") and row.get("painting"):
                defaults[row["painting"].lower()] = str(row["skeleton_default_skin"])
    entries = {key.lower(): entry(row, defaults.get(key.lower(), ""))
               for key, row in literal("ship_drag_datas").items()}
    if len(entries) < 50:
        raise ValueError("Incomplete Spine catalog")
    doc = dict(SchemaVersion=1, Source=args.source or ("Lua local" if args.cn else "AzurLaneTools/AzurLaneLuaScripts"),
               Revision=revision, Entries=entries, SkinCount=len(entries),
               RuleCount=sum(len(e["Rules"]) for e in entries.values()),
               LitUi=literal("painting_lit_data"), EffectActions=literal("ship_effect_action_able"))
    doc["Sha256"] = hashlib.sha256(canonical(doc)).hexdigest()
    payload = canonical(doc)
    print(doc["SkinCount"], doc["RuleCount"], doc["Sha256"])
    if args.dest.exists() and args.dest.read_bytes() == payload:
        return
    args.dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=args.dest.parent, delete=False) as stream:
        temp = Path(stream.name)
    try:
        temp.write_bytes(payload)
        os.replace(temp, args.dest)
    finally:
        temp.unlink(missing_ok=True)


if __name__ == "__main__":
    main()
