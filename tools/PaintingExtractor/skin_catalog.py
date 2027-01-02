"""Build the embedded gallery index from a local AzurLaneTools/AzurLaneLuaScripts CN snapshot."""
import argparse
from collections import Counter
from datetime import date
import json
from pathlib import Path
import re
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
from live_catalog import parse_lua_records, read_bytes


def table(cn, name):
    folder = 'sharecfg' if name == 'ship_l2d_tips' else 'sharecfgdata'
    raw = read_bytes((cn / folder / (name + '.lua')).open('rb'))
    return parse_lua_records(raw.decode('utf-8-sig'), name)


def identities(cn):
    ships = {}
    for ship in sorted(table(cn, 'ship_data_statistics').values(), key=lambda r: r['id']):
        ships.setdefault(str(ship['id'] // 10), ship)
    return ships, table(cn, 'ship_skin_template')


# Retain the alternate Chinese display names used by existing searches.
DISPLAY_ALIASES = {30409: ('安土', '鮟'), 70502: ('苏维埃同盟', '苏维埃萨尤斯')}


def pairs(ships, skins):
    candidates = {}
    for row in skins.values():
        key = row['painting'].lower()
        change = row.get('change_skin')
        if not isinstance(change, dict) or not change.get('next') or 'asmr' in str(change).lower():
            continue
        if not re.fullmatch('[a-z0-9_-]{1,100}', key) or key.startswith('cg_') or re.search('_(asmr|n|hx|shophx)$', key):
            continue
        candidates[row['id']] = row
    counts = Counter(row['painting'].lower() for row in candidates.values())
    for first in candidates.values():
        second = candidates.get(first['change_skin']['next'])
        group = first['ship_group']
        if not second or first['id'] >= second['id'] or second['change_skin']['next'] != first['id']:
            continue
        if not group or group != second['ship_group'] or str(group) not in ships:
            continue
        a, b = first['painting'].lower(), second['painting'].lower()
        if counts[a] != 1 or counts[b] != 1:
            continue
        # Tags are used for missing-side hints. Both assets must still exist to merge.
        tags = [set(row['tag']) for row in (first, second)]
        mixed = None
        if all({7, 10} <= t for t in tags):
            mixed = False
        elif {8, 1} <= tags[0] and {8, 6} <= tags[1]:
            mixed = True
        elif {8, 1} <= tags[1] and {8, 6} <= tags[0]:
            a, b = b, a
            mixed = True
        name = ships[str(group)]['name']
        if group in DISPLAY_ALIASES and name == DISPLAY_ALIASES[group][0]:
            name += '（' + DISPLAY_ALIASES[group][1] + '）'
        title = name + ' · ' + ' / '.join(dict.fromkeys([first['name'], second['name']]))
        yield dict(First=a, Second=b, Title=title, Mixed=mixed)


def markers(row):
    result = {}
    for field in ('tips_icon', 'tips_offset', 'tips_scale', 'idle_black_list', 'anim_white_list'):
        for rule in row.get(field) or []:
            for key in rule['drawable']:
                if not re.fullmatch('[A-Za-z0-9_]+', key):
                    continue
                item = result.setdefault(key, {})
                if field == 'tips_icon' and re.fullmatch('l2dui(_[2-6])?', rule['icon']):
                    item['Icon'] = rule['icon']
                elif field == 'idle_black_list':
                    item.setdefault('Hide', []).extend(rule['idle'])
                elif field == 'anim_white_list':
                    item.setdefault('Allow', []).extend(rule['white_list'])
                elif field == 'tips_offset':
                    x, y = rule['offset'][:2]
                    if max(abs(x), abs(y)) <= 2048:
                        item.update(X=x, Y=y)
                elif field == 'tips_scale':
                    x, y = rule['scale'][:2]
                    if min(x, y) > 0:
                        item.update(ScaleX=max(.5, min(3, x)), ScaleY=max(.5, min(3, y)))
    return result


def build(cn):
    ships, skins = identities(cn)
    shops = table(cn, 'shop_template')
    tips = {k: markers(row) for k, row in table(cn, 'ship_l2d_tips').items()}
    links = list(pairs(ships, skins))
    rows = {}
    for skin in skins.values():
        key = skin['painting'].lower()
        if not re.fullmatch('[a-z0-9_.-]+', key) or 'asmr' in key or key.startswith('cg_'):
            continue
        ship = ships.get(str(skin['ship_group']), {})
        row = rows.setdefault(key, {})
        row.update(Hull=ship.get('type', -1), Nation=ship.get('nationality', -1), Theme=skin['shop_type_id'])
        for field, name in [('bg_sp', 'Special'), ('bg', 'Background')]:
            value = str(skin[field] or '').strip()
            if value != '0' and re.fullmatch('[A-Za-z0-9_-]{1,32}', value):
                row[name] = value
        music = skin['bgm'].strip()
        if re.fullmatch('[a-zA-Z0-9_-]{1,100}', music):
            row['Music'] = music
        shop = shops.get(str(skin['shop_id']), {})
        window = shop.get('time')
        if isinstance(window, list) and window and skin['id'] in (shop.get('effect_args') or []):
            row['Sale'] = date(*window[0][0]).isoformat()
    for link in links:
        a, b = rows[link['First']], rows[link['Second']]
        if 'Sale' in a or 'Sale' in b:
            a.setdefault('Sale', b.get('Sale'))
            b.setdefault('Sale', a['Sale'])
    if len(rows) < 2500 or len(links) < 14 or len(tips) < 70:
        raise ValueError('Incomplete CN tables')
    return dict(Rows=rows, Pairs=links, Tips=tips)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cn', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    data = build(args.cn)
    content = json.dumps(data, ensure_ascii=False, allow_nan=False, sort_keys=True, separators=(',', ':'))
    with tempfile.NamedTemporaryFile(dir=args.output.parent, delete=False) as out:
        temp = Path(out.name)
        out.write(content.encode('utf-8'))
    try:
        temp.replace(args.output)
    finally:
        temp.unlink(missing_ok=True)
    print({k: len(v) for k, v in data.items()})
