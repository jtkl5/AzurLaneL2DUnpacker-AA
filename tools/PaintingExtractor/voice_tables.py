"""Build supplemental CN voice mappings from local AzurLaneTools/AzurLaneLuaScripts
sharecfgdata/ship_skin_{template,words}.lua and sharecfg/ship_skin_words_extra.lua.
Use a staging directory. No Lua code is evaluated and no game audio is read.
"""
import argparse
import json
import re
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from live_catalog import parse_lua_records


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Directory with all three Lua files")
    parser.add_argument("baseline", type=Path, help="Bundled data directory")
    parser.add_argument("dest", type=Path, help="Staging directory for supplemental tables")
    args = parser.parse_args()

    def read(name):
        return parse_lua_records((args.source / (name + ".lua")).read_text("utf-8-sig"), name)

    def existing(name):
        return json.loads((args.baseline / name).read_text("utf-8-sig"))

    def save(name, data):
        with (args.dest / name).open("x", encoding="utf-8") as output:
            json.dump(data, output, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        print(name, len(data))

    base = existing("voice-map.json")
    old_lines = existing("ship_skin_words.json")
    skins, lines, oaths = {}, {}, {}
    ambiguous = set()
    for item in read("ship_skin_template").values():
        key = item.get("painting", "").lower()
        if key in base or not re.fullmatch(r"[a-z0-9_-]{1,120}", key):
            continue
        if key in skins:
            ambiguous.add(key)
        if item.get("ship_group", 0) > 0 and item.get("group_index", -1) >= 0:
            skins[key] = dict(Package=item["ship_group"], Index=item["group_index"], SkinId=item["id"])
    for key in ambiguous:
        skins.pop(key, None)
    for key, row in read("ship_skin_words").items():
        if key not in old_lines:
            lines[key] = {k: v for k, v in row.items() if isinstance(v, str) and v and
                          k not in ("drop_descrip", "voice_key", "voice_key_2")}
    for key, row in read("ship_skin_words_extra").items():
        for field, variants in row.items():
            if not isinstance(variants, list):
                continue
            for pair in variants:
                if (isinstance(pair, list) and len(pair) == 2 and pair[0] == 1100
                        and isinstance(pair[1], str) and pair[1]):
                    oaths.setdefault(key, {})[field] = pair[1]
    if len(oaths) < 300 or not oaths.get("805030", {}).get("main_extra"):
        raise ValueError("Incomplete CN oath table")
    args.dest.mkdir(parents=True, exist_ok=True)
    save("voice-map-extra.json", skins)
    save("voice-lines-extra.json", lines)
    save("oath-lines.json", oaths)


if __name__ == "__main__":
    main()
