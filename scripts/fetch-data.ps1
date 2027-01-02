param(
    [switch]$CheckOnly,
    [switch]$IncludeWikiTags,
    [string]$LocalCN,
    [ValidatePattern('^[a-fA-F0-9]{40}$')][string]$Revision = 'a815b9ff6b714d11167ebccb52ff0c3d69c365f0',
    [string]$OutputDir,
    [switch]$Refresh,
    [string]$Python
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$root = Split-Path $PSScriptRoot -Parent
$data = if ($OutputDir) { [IO.Path]::GetFullPath($OutputDir) } else { Join-Path $root 'data' }
$extract = Join-Path $root 'tools\PaintingExtractor'
if (!$Python) { $Python = "$root\tools\PaintingRuntime\python.exe" }
$files = @('skin-catalog.json','live-catalog.json','spine-catalog.json','expression-catalog.json','names.json','voice-map.json','ship_skin_words.json',
    'voice-map-extra.json','voice-lines-extra.json','oath-lines.json')
if ($IncludeWikiTags) { '可选来源：碧蓝航线 WIKI https://wiki.biligame.com/blhx/首页 · 各页编者 · CC BY-NC-SA 3.0（另有声明和游戏素材除外）。仅在本机生成。' }
if ($CheckOnly) {
    foreach ($path in @($Python) + (($files + 'wiki-tags.json') | ForEach-Object { Join-Path $data $_ })) {
        $state = if (Test-Path -LiteralPath $path -PathType Leaf) { 'OK' } else { 'MISSING' }
        "[$state] $path"
    }
    return
}
if (!(Test-Path -LiteralPath $Python -PathType Leaf)) { throw '请先运行 scripts\setup-tools.ps1，或用 -Python 指定 Python 3.12 可执行文件。' }
function Invoke-Generator {
    & $Python -B -X utf8 @args
    if ($LASTEXITCODE) { throw "生成失败：$($args[0])" }
}
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$parent = if ($OutputDir) { $data } else { Join-Path $root 'scratch' }
$work = Join-Path $parent ('fetch-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'generated'
$baseline = Join-Path $work 'baseline'
$voice = Join-Path $work 'voice'
try {
    foreach ($dir in $stage,$baseline,$voice,$data) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    if ($LocalCN) { $cn = (Resolve-Path -LiteralPath $LocalCN).Path }
    else { $cn = Join-Path $work 'CN' }
    $tables = @('sharecfgdata/ship_skin_template','sharecfgdata/ship_data_statistics','sharecfgdata/shop_template',
        'sharecfgdata/ship_skin_words','sharecfg/ship_l2d','sharecfg/ship_l2d_tips','sharecfg/ship_skin_words_extra','view/ship/spinepaintingconst','sharecfg/ship_skin_expression','sharecfg/ship_skin_expression_ex')
    foreach ($table in $tables) {
        $path = Join-Path $cn "$table.lua"
        if (!$LocalCN) {
            [IO.Directory]::CreateDirectory((Split-Path $path -Parent)) | Out-Null
            $url = "https://raw.githubusercontent.com/AzurLaneTools/AzurLaneLuaScripts/$Revision/CN/$table.lua"
            Write-Output $url
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $path -TimeoutSec 120
        }
        if ($LocalCN -and $table -like 'sharecfg/ship_skin_expression*' -and !(Test-Path -LiteralPath $path)) {
        Write-Warning "Missing optional table $table"
        if ($table -eq 'sharecfg/ship_skin_expression') { $files = @($files | Where-Object { $_ -ne 'expression-catalog.json' }) }
        continue
    }
    if ($LocalCN -and $table -eq 'view/ship/spinepaintingconst' -and !(Test-Path -LiteralPath $path)) {
            Write-Warning '缺少 Spine 互动表，保留已有配置。'
            $files = @($files | Where-Object { $_ -ne 'spine-catalog.json' })
            continue
        }
        if ($LocalCN -and $table -eq 'sharecfg/ship_l2d_tips' -and !(Test-Path -LiteralPath $path)) { continue }
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少 $path" }
        if ($table -match '/ship_skin_(template|words|words_extra)$') {
            Copy-Item -LiteralPath $path -Destination $voice
        }
    }
    $origin = if ($LocalCN) { 'Lua local' } else { "AzurLaneTools/AzurLaneLuaScripts@$Revision" }
    $prior = if ($OutputDir -and (Test-Path -LiteralPath "$root\data\live-catalog.json")) { "$root\data\live-catalog.json" } else { "$data\live-catalog.json" }
    Invoke-Generator "$extract\live_catalog.py" "$stage\live-catalog.json" $cn --baseline $prior --source $origin --compare "$data\live-catalog-fallback.json"
    if ('expression-catalog.json' -in $files) {
        Invoke-Generator "$extract\expression_catalog.py" "$stage\expression-catalog.json" $cn --source $origin
    }
    if ('spine-catalog.json' -in $files) {
        Invoke-Generator "$extract\spine_catalog.py" "$stage\spine-catalog.json" $cn --source $origin
    }
    Invoke-Generator "$extract\skin_catalog.py" $cn "$stage\skin-catalog.json"
    # voice_tables compares against two base dictionaries. A first installation
    # has no base, so promote the full generated dictionaries to base tables.
    $pairs = @{'voice-map.json'='voice-map-extra.json'; 'ship_skin_words.json'='voice-lines-extra.json'}
    foreach ($file in $pairs.Keys) {
        if (Test-Path -LiteralPath "$data\$file") { Copy-Item -LiteralPath "$data\$file" -Destination $baseline }
        else { [IO.File]::WriteAllText("$baseline\$file",'{}') }
    }
    Invoke-Generator "$extract\voice_tables.py" $voice $baseline $stage
    foreach ($file in $pairs.Keys) {
        if (!(Test-Path -LiteralPath "$data\$file")) {
            $extra = Join-Path $stage $pairs[$file]
            [IO.File]::Move($extra,"$stage\$file")
            [IO.File]::WriteAllText($extra,'{}')
        }
    }
    if ($Refresh -or !(Test-Path -LiteralPath "$data\names.json")) {
        $names = @'
import sys, json
from pathlib import Path
sys.path.insert(0, sys.argv[1])
from skin_catalog import table
skins = table(Path(sys.argv[2]), 'ship_skin_template')
names = {s['painting'].lower(): s['name'] for s in skins.values() if s.get('painting') and s.get('name')}
for path in map(Path, sys.argv[4:]):
    if path.is_file():
        names.update(json.loads(path.read_text(encoding="utf-8-sig")))
import re
def clean(raw):
    name = re.sub(r'(?:\[\d+\])+$', '', raw.strip()).strip()
    return re.sub(r'^.*?\.\s*\u76ae\u80a4\d+\s+(.+)$', r'\1', name).strip()
names = {k: clean(v) if isinstance(v, str) else v for k, v in names.items()}
Path(sys.argv[3]).write_text(json.dumps(names, ensure_ascii=False, sort_keys=True), encoding='utf-8')
'@
        $names | & $Python -B -X utf8 - $extract $cn "$stage\names.json" "$root\data\names.json" "$data\names.json"
        if ($LASTEXITCODE) { throw '名称表生成失败' }
    }
    # Never replace local imports or hand-maintained data.
    foreach ($file in ($files + 'catalog-audit.json')) {
        if ($Refresh -and $file -in 'names.json','live-catalog.json','spine-catalog.json','expression-catalog.json','skin-catalog.json','catalog-audit.json' -and
            (Test-Path -LiteralPath "$data\$file")) {
            [IO.File]::Replace("$stage\$file","$data\$file","$work\old-$file")
            continue
        }
        if (Test-Path -LiteralPath "$data\$file") { "保留已有 data\$file"; continue }
        [IO.File]::Move("$stage\$file","$data\$file")
        "已生成 data\$file"
    }
    if ($IncludeWikiTags -and !(Test-Path -LiteralPath "$data\wiki-tags.json")) {
        Invoke-Generator "$root\tools\WikiTags\fetch_wiki_tags.py" --cn $cn --out "$data\wiki-tags.json" --delay 3
    }
    if (Test-Path -LiteralPath "$root\build.ps1" -PathType Leaf) {
        '请重新编译以嵌入本地皮肤索引。'
    } else {
        '本地名称、互动与语音表已写入 data\。在程序内下载时，关闭下载窗口即生效。手动执行脚本后请重新打开程序。'
    }
} finally {
    if ($work.StartsWith($parent + '\fetch-') -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
    $scratch = Join-Path $root 'scratch'
    if ((Test-Path -LiteralPath $scratch -PathType Container) -and
        !((Get-Item -Force -LiteralPath $scratch).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        !(Get-ChildItem -LiteralPath $scratch -Force | Select-Object -First 1)) {
        [IO.Directory]::Delete($scratch, $false)
    }
}
