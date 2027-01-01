"""AA local BWIKI snapshot generator. No runtime networking."""
import argparse, datetime, json, re, time, urllib.parse, urllib.request
from pathlib import Path
from collections import defaultdict

ROOT = Path(__file__).resolve().parents[2]
API = 'https://wiki.biligame.com/blhx/api.php'
SOURCE = '碧蓝航线WIKI (wiki.biligame.com/blhx)'
FIELDS = '发色 瞳色 萌点 性格 身份 关键词 持有物 特性标签'.split()
MULTI = {'萌点','特性标签'}

def read(p):
    return json.loads(p.read_text(encoding='utf-8-sig'))

def save(p, data):
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_suffix('.tmp')
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=1), encoding='utf8')
    tmp.replace(p)

class Fetch:
    def __init__(self, args):
        self.args = args
        self.last = 0
        self.errors = []

    def get(self, **params):
        params.update(action='query', format='json', formatversion=2)
        url = API + '?' + urllib.parse.urlencode(params)
        for attempt in range(5):
            time.sleep(max(0, self.last + max(1,self.args.delay) - time.monotonic()))
            try:
                req = urllib.request.Request(url, headers={'User-Agent':'AzurLaneAA/1.0 (personal offline character tag index)'})
                with urllib.request.urlopen(req, timeout=40) as r:
                    result = json.load(r)
                if 'query' not in result:
                    raise ValueError(str(result.get('error'))[:200])
                return result
            except (OSError, ValueError) as e:
                print('retry',attempt,str(e)[:120],flush=True)
                if attempt == 4:
                    raise
                time.sleep(2**(attempt+1))
            finally:
                self.last = time.monotonic()

    def titles(self):
        titles = []
        for category, file in [('舰娘','category.json'), ('方案舰娘','research.json'),
                               ('META舰娘','meta.json'), ('联动舰娘','collab.json')]:
            titles.extend(self.category(category, self.args.cache/file))
        # Verified infobox pages present in the game but absent from categorymembers.
        titles.extend('白上吹雪 时乃空 湊阿库娅 夏色祭 百鬼绫目 紫咲诗音 大神澪'.split())
        return list(dict.fromkeys(titles))

    def category(self, category, file):
        if file.exists() and not self.args.refresh:
            return read(file)
        if self.args.offline:
            raise ValueError('missing category cache: '+category)
        titles, token = [], {}
        while True:
            res = self.get(list='categorymembers', cmtitle='Category:'+category, cmlimit=500, **token)
            titles.extend(p['title'] for p in res['query']['categorymembers'] if p['ns']==0)
            token = res.get('continue')
            if not token:
                break
        titles = list(dict.fromkeys(titles))
        if not titles:
            raise ValueError('empty category')
        save(file,titles)
        return titles

    def pages(self,titles):
        folder = self.args.cache/'pages'
        pages = {}
        for f in folder.glob('*.json'):
            p = read(f)
            pages[p['page_title']] = p
        needed = [t for t in titles if self.args.refresh or t not in pages]
        if not self.args.offline:
            for i in range(0,len(needed),20):
                batch = needed[i:i+20]
                try:
                    data = self.get(prop='revisions',rvslots='main',rvprop='ids|timestamp|content',titles='|'.join(batch))['query']
                    normal = {n['from']:n['to'] for n in data.get('normalized',[])}
                    for t in batch:
                        if t in normal:
                            titles[titles.index(t)] = normal[t]
                    for p in data['pages']:
                        t = p['title']
                        if p['ns'] or not p.get('revisions'):
                            pages.pop(t,None)
                            continue
                        rev = p['revisions'][0]
                        snap = dict(page_title=t,page_id=p['pageid'],revision_id=rev['revid'],
                                    revision_timestamp=rev['timestamp'],text=rev['slots']['main']['content'])
                        save(folder/(str(p['pageid'])+'.json'),snap)
                        pages[t] = snap
                    print(i+len(batch),'/',len(needed),flush=True)
                except (OSError,ValueError,KeyError) as e:
                    self.errors.append(dict(batch=batch,error=str(e)))
        result = {}
        for t in titles:
            if t not in pages:
                self.errors.append(dict(page_title=t,error='missing snapshot'))
            elif re.match(r'^\s*#(?:redirect|重定向)',pages[t]['text'],re.I):
                self.errors.append(dict(page_title=t,error='redirect'))
            else:
                result[t] = pages[t]
        return result

def infobox(text):
    text = re.sub(r'<!--.*?-->', '', text, flags=re.S)
    matches = list(re.finditer(r'(?m)(?:^|(?<=\}\}))\s*\{\{\s*舰娘图鉴\s*(?=\|)', text))
    if len(matches)!=1:
        raise ValueError('missing or ambiguous infobox')
    start = matches[0].end()
    stack, result = ['}}'], {}
    for tok in re.finditer(r'\{\{|\}\}|\[\[|\]\]|\|',text[start:]):
        part = tok.group()
        pos = matches[0].end()+tok.start()
        if len(stack)==1 and part in ('|','}}'):
            k, sep, val = text[start:pos].partition('=')
            k = k.strip()
            if sep and k in FIELDS+['名称','和谐名']:
                result[k] = val.strip() if k not in result else None
            start = pos+1
        if part in ('{{','[['):
            stack.append('}}' if part=='{{' else ']]')
        elif part==']]' and stack[-1]!=']]':
            # Stray closing bracket in an external link (e.g. CV) is literal.
            continue
        elif part in ('}}',']]'):
            if stack.pop()!=part:
                break
            if not stack:
                return result
    raise ValueError('unbalanced template')

def display(s):
    if s is None:
        raise ValueError('duplicate')
    # Paired, attribute-free inline styling only. Reject unbalanced or complex markup.
    s = re.sub(r'<(s|del|strong|big)>([^<>\r\n]+)</\1>',r'\2',s)
    s = re.sub(r"'''([^'\r\n]+)'''",r'\1',s)
    s = re.sub(r"''([^'\r\n]+)''",r'\1',s)
    if re.search(r"[\r\n<>]|''|&(?:#\w+|\w+);|__[A-Z]+__",s.replace('>w<','')):
        raise ValueError('unsupported markup or duplicate')
    pattern = r'\[\[([^\[\]{}|:\n]+)(?:\|([^\[\]{}|\n]+))?\]\]|\{\{黑幕\|([^{}\[\]|=\n]+)\}\}'
    def show(m):
        return m[3] or m[2] or m[1]
    rest = re.sub(pattern,'',s)
    if re.search(r'[{}\[\]|]',rest):
        raise ValueError('unsupported template or link')
    return re.sub(pattern,show,s).strip()

EMPTY = {'','未知','暂无','其他','无','未分类','-','？','?','暂无资料'}
def parse(text,title,errors):
    try:
        box = infobox(text)
    except ValueError as e:
        errors.append(dict(page_title=title,error=str(e)))
        return {}, {}
    fields = {}
    for k in FIELDS:
        try:
            original = box.get(k,'')
            raw = display(original)
            if raw in EMPTY:
                continue
            parts = raw.split('、') if k in MULTI else [raw]
            tags = list(dict.fromkeys(x.strip() for x in parts if x.strip() not in EMPTY))
            if not tags:
                continue
            fields[k] = dict(field_raw=original,raw=raw,tags=tags)
        except ValueError as e:
            errors.append(dict(page_title=title,field=k,error=str(e)))
    return box,fields

def validate(fields):
    for k,f in fields.items():
        raw = display(f['field_raw'])
        pieces = raw.split('、') if k in MULTI else [raw]
        expected = []
        for p in pieces:
            val = p.strip()
            if val not in EMPTY and val not in expected:
                expected.append(val)
        if k not in FIELDS or f['raw']!=raw or f['tags']!=expected or not expected:
            raise ValueError('invalid provenance: '+k)

def map_assets(chars, names, records, errors, ships=None):
    # Only exact role names. Package is a local ship group, never a Wiki number.
    index = defaultdict(set)
    for title,p in chars.items():
        for key in (title,p['name']):
            if key:
                index[key].add(title)
    votes, groups = defaultdict(set), defaultdict(set)
    for key, label in names.items():
        role = re.split(r'\.皮肤\d+|【|\[\d+\]',label,1)[0]
        possible = set(index.get(role,()))
        alt = re.fullmatch(r'(.+)\(([^()]+)\)',role)
        if alt:
            for t in index.get(alt[1],()):
                if chars[t]['alias']==alt[2]:
                    possible.add(t)
        votes[key].update(possible)
    for key,rec in records.items():
        if rec['Package'] and rec['SkinId']//10==rec['Package']:
            groups[rec['Package']].add(key)
    if ships:
        for group,keys in groups.items():
            exact = ships.get(str(group),{}).get('name')
            if exact:
                for key in keys:
                    votes[key].update(index.get(exact,()))
    claims = defaultdict(set)
    for group,keys in groups.items():
        found = set().union(*(votes[key] for key in keys))
        for t in found:
            claims[t].add(group)
        if len(found)==1:
            for key in keys:
                votes[key].update(found)
        elif found:
            for key in keys:
                votes[key]=found.copy()
    assets = {}
    for key,found in sorted(votes.items()):
        if len(found)==1 and len(claims[next(iter(found))])<=1:
            assets[key] = next(iter(found))
        else:
            errors.append(dict(asset=key,error='ambiguous' if found else 'unmapped', candidates=sorted(found)))
    return dict(sorted(assets.items()))

# Verified using the ship group, in-game name, faction and hull type on the role page.
# The two names below are identity checks, never edits to tag values.
ROLE_PAGES = {
    20109: ('新月','新月'), 30156: ('新月','新月JP'),
    20307: ('约克','约克'), 40311: ('约克','约克DE'),
    30181: ('霞','霞'), 1060003: ('霞','霞DOA'),
    30405: ('天城','天城'), 30715: ('天城','天城CV'),
    30507: ('加贺','加贺BB'), 30702: ('加贺','加贺'),
    69901: ('马可波罗','马可·波罗'), 1070004: ('三浦 梓','三浦梓'),
    1080003: ('莲','莲SSSS'), 1080007: ('貉','貉SSSS'),
    1150006: ('八舞耶俱矢·八舞夕弦','八舞耶倶矢·八舞夕弦'),
    1180001: ('莉莉艾露 天使空降队/理理沙','莉莉艾露 天使空降队／理理沙'),
    1180002: ('美莉艾拉 天使空降队/美花莉','美莉艾拉 天使空降队／美花莉'),
}

def catalog_assets(chars, catalog, assets, errors):
    # Prefer the actual skin -> group relation over approximation by voice package or display text.
    ships = catalog['ships']
    groups, claims, paintings = {}, defaultdict(set), defaultdict(set)
    for skin in catalog['skins'].values():
        group = skin['group']
        ship = ships.get(str(group))
        if not ship or not skin['painting']:
            continue
        name = ship['name'].strip()
        expected,title = ROLE_PAGES.get(group,(name,name))
        if name!=expected or title not in chars or chars[title]['name']!=title:
            title = None
        groups[group] = (name,title)
        if title:
            claims[title].add(group)
        paintings[skin['painting'].lower()].add((group,skin['name'].strip()))

    confirmed, labels = {}, {}
    for key, rows in paintings.items():
        if len(rows)==1:
            group,skin = next(iter(rows))
            name,title = groups[group]
            if title and len(claims[title])==1:
                confirmed[key] = title
                # Store only lookup names. Game strings are never added to Wiki fields.
                labels[key] = [name]
                if skin and skin!=name and '{' not in skin and '}' not in skin:
                    labels[key].append(skin)
                continue
        errors.append(dict(asset=key,error='unresolved catalog identity'))

    # A conflict in the catalog must not fall through to a stale name or a different ship.
    resolved = {}
    for key in set(assets) | set(confirmed) | {e['asset'] for e in errors if 'asset' in e}:
        base = key.lower()
        if base not in paintings:
            base = re.sub(r'(?:_n|_hx|_shophx|_rw[0-9]*|_bj)+$','',base)
        if base in paintings:
            if base in confirmed:
                resolved[key] = confirmed[base]
        elif key in assets:
            resolved[key] = assets[key]
    errors[:] = [e for e in errors if e.get('asset') not in resolved]
    return dict(sorted(resolved.items())),dict(sorted(labels.items()))

def game_catalog(cn):
    import sys
    sys.path.insert(0, str(ROOT/'tools/PaintingExtractor'))
    from skin_catalog import identities
    ships, skins = identities(cn)
    return dict(ships=ships, skins={
        key: dict(group=row['ship_group'], name=row['name'], painting=row['painting'])
        for key, row in skins.items()
    })


def generate(pages,errors,out,cn):
    chars, missing = {}, {}
    for t,p in pages.items():
        box,fields = parse(p['text'],t,errors)
        validate(fields)
        missing[t] = [k for k in FIELDS if k not in fields]
        if not box:
            continue
        try:
            name,alias = [display(box.get(k,'')) for k in ('名称','和谐名')]
        except ValueError:
            name=alias=''
        chars[t] = dict((k,v) for k,v in p.items() if k!='text')
        chars[t].update(name=name,alias=alias,fields=fields)
    data = ROOT/'data'
    records = read(data/'voice-map-extra.json')
    records.update(read(data/'voice-map.json'))
    tables = game_catalog(cn)
    assets = map_assets(chars,read(data/'names.json'),records,errors,tables['ships'])
    assets,labels = catalog_assets(chars,tables,assets,errors)
    now = datetime.datetime.now().astimezone().isoformat()
    info = dict(schema=1,source=SOURCE,api=API,fetched_at=now)
    report = ROOT/'scratch/wiki-tags'/(out.stem+'.report.json')
    save(report,dict(**info,success=list(chars),missing=missing,errors=errors,
                     unmapped_pages=sorted(set(chars)-set(assets.values()))))
    if not assets or not any(c['fields'] for c in chars.values()):
        raise ValueError('no usable data')
    if any(e.get('batch') or e.get('error')=='missing snapshot' for e in errors):
        raise ValueError('incomplete refresh; existing output retained')
    save(out,dict(**info,characters=chars,assets=assets,finder_names=labels))
    print('pages',len(chars),'mapped',len(set(assets.values())),'assets',len(assets),'report',report)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--cache',type=Path,default=ROOT/'scratch/wiki-tags/cache')
    ap.add_argument('--out',type=Path,default=ROOT/'data/wiki-tags.json')
    ap.add_argument('--cn',type=Path,default=ROOT/'scratch/independent/cn',
                    help='Local AzurLaneLuaScripts CN directory with sharecfgdata')
    ap.add_argument('--delay',type=float,default=1)
    ap.add_argument('--page',action='append')
    ap.add_argument('--limit',type=int)
    ap.add_argument('--refresh',action='store_true')
    ap.add_argument('--offline',action='store_true')
    args = ap.parse_args()
    if args.offline and args.refresh:
        ap.error('choose either --offline or --refresh')
    if (args.page or args.limit) and args.out.resolve()==ROOT/'data/wiki-tags.json':
        ap.error('choose a separate --out for partial runs')
    for path in (args.cache,args.out):
        if path.resolve().drive.upper()=='F:':
            ap.error('Wiki data must stay off F:')
    client = Fetch(args)
    titles = args.page or client.titles()
    pages = client.pages(titles[:args.limit])
    print(len(titles),len(pages),client.errors[:2])
    generate(pages,client.errors,args.out,args.cn)

if __name__=='__main__':
    main()
