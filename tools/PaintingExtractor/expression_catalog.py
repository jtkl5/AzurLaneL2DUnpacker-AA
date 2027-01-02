"""Compile literal expression tables without running game scripts."""
import argparse
import hashlib
import os
from pathlib import Path
import re
import tempfile

import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from live_catalog import LuaLiterals, read_bytes
from spine_catalog import canonical


def records(path):
    source = read_bytes(path.open("rb")).decode("utf-8-sig")
    reader = LuaLiterals(source)
    pattern = re.compile(r'pg\.base\.' + path.stem + r'(?:\.(\w+)|\["([^"]+)"\])\s*=\s*')
    seen = set()
    while reader.at < len(source):
        reader.space()
        match = pattern.match(source, reader.at)
        if match:
            reader.at = match.end()
            row = reader.value()
            key = (match[1] or match[2]).lower()
            if key in seen or not isinstance(row, dict) or row.get("painting", "").lower() != key:
                reader.fail("invalid expression record")
            seen.add(key)
            reader.space()
            if reader.at < len(source) and not source.startswith(("pg.", "end", ";"), reader.at):
                reader.fail("unexpected expression")
            yield key, row
        elif source[reader.at:reader.at+1] in ("'", '"'):
            reader.string()
        elif reader.long_open.match(source, reader.at):
            reader.long_string()
        else:
            reader.at += 1
    if not seen:
        raise ValueError("Empty expression table")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("dest", type=Path)
    parser.add_argument("cn", type=Path)
    parser.add_argument("--source", default="Lua local")
    args = parser.parse_args()
    entries = {}
    for suffix in ("", "_ex"):
        path = args.cn / "sharecfg" / ("ship_skin_expression" + suffix + ".lua")
        if suffix and not path.exists():
            continue
        for key, row in records(path):
            entry = entries.setdefault(key, dict(Default="", Map={}, ExMap={}))
            row.pop("painting")
            if not suffix:
                entry["Default"] = str(row.pop("default", ""))
                entry["Map"] = {k: str(v) for k, v in row.items() if v and isinstance(v, (int, str))}
            else:
                for k, v in row.items():
                    if isinstance(v, list) and v:
                        entry["ExMap"][k] = [[str(a), str(b)] for a, b in v]
    doc = dict(SchemaVersion=1, Source=args.source, Entries=entries, EntryCount=len(entries))
    doc["Sha256"] = hashlib.sha256(canonical(doc)).hexdigest()
    payload = canonical(doc)
    print(len(entries), doc["Sha256"])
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
