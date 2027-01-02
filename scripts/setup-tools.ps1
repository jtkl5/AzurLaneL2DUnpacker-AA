[CmdletBinding(DefaultParameterSetName='Setup')]
param(
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Setup')][switch]$Download,
    [Parameter(Mandatory,ParameterSetName='Strip')][string]$StripProprietary
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$tools = Join-Path $root 'tools'

function Assert-PlainDirectory([string]$path) {
    $item = Get-Item -Force -LiteralPath $path
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected ordinary directory: $path"
    }
}

function Remove-UnusedPackages([string]$site) {
    if (!(Test-Path -LiteralPath $site -PathType Container)) { return }
    $packages = @(Get-ChildItem -LiteralPath $site -Force -Directory)
    $metadata = @($packages | Where-Object Name -Like 'unitypy-*.dist-info')
    if ($metadata.Count) {
        # Read the installed code without importing it or creating bytecode.
        $version = $null
        foreach ($file in 'UnityPy\__init__.py','UnityPy\version.py') {
            $path = Join-Path $site $file
            if ((Test-Path -LiteralPath $path -PathType Leaf) -and
                [IO.File]::ReadAllText($path) -match '(?m)^__version__\s*=\s*["'']([^"'']+)["'']') {
                $version = $Matches[1]
                break
            }
        }
        $active = "unitypy-$version.dist-info"
        if (!$version -or $metadata.Name -notcontains $active) {
            throw "Cannot identify matching UnityPy metadata in $site"
        }
    }
    foreach ($item in $packages) {
        if ($item.Name -in 'fmod_toolkit','pyfmodex' -or
            $item.Name -like 'fmod_toolkit-*.dist-info' -or $item.Name -like 'pyfmodex-*.dist-info' -or
            ($item.Name -like 'unitypy-*.dist-info' -and $item.Name -ne $active)) {
            Remove-Item -LiteralPath $item.FullName -Recurse -Force
        }
    }
}

function Remove-RestrictedFiles([string]$base) {
    Assert-PlainDirectory $base
    foreach ($name in 'AssetStudioModCLI','PaintingRuntime','AiUpscale') {
        $dir = Join-Path $base $name
        if (!(Test-Path -LiteralPath $dir)) { continue }
        Assert-PlainDirectory $dir
        $all = @(Get-ChildItem -LiteralPath $dir -Recurse -Force)
        foreach ($item in $all) {
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                !$item.FullName.StartsWith($dir + '\',[StringComparison]::OrdinalIgnoreCase)) {
                throw "Refusing linked or unexpected path: $item"
            }
        }
        foreach ($item in $all) {
            if (!$item.PSIsContainer -and $item.Name -in 'fmod.dll','AssetStudioFBXNative.dll','vcomp140d.dll') {
                Remove-Item -LiteralPath $item.FullName -Force
            }
        }
        foreach ($item in $all) {
            if ($item.PSIsContainer -and $item.Name -eq 'win-x86' -and (Test-Path -LiteralPath $item.FullName)) {
                Remove-Item -LiteralPath $item.FullName -Recurse -Force
            }
        }
        if ($name -eq 'PaintingRuntime') {
            Remove-UnusedPackages (Join-Path $dir 'Lib\site-packages')
        }
        # UnityPy 1.25.4 eagerly imports the optional FMOD backend even
        # when only Texture2DConverter is requested. Keep it lazy.
        $init = Join-Path $dir 'Lib\site-packages\UnityPy\export\__init__.py'
        if ($name -eq 'PaintingRuntime' -and (Test-Path -LiteralPath $init -PathType Leaf)) {
            $code = [IO.File]::ReadAllText($init)
            $lazy = $code -replace '(?m)^[ \t]+(?:AudioClipConverter|"AudioClipConverter"),\r?\n',''
            if ($lazy -cne $code) { [IO.File]::WriteAllText($init,$lazy) }
        }
        Write-Output "Stripped: $dir"
    }
}

if ($StripProprietary) {
    $base = (Resolve-Path -LiteralPath $StripProprietary).Path
    if ($base.TrimEnd('\') -eq $tools) { throw '请指定隔离的工具副本。不会清理当前项目的 tools。' }
    Remove-RestrictedFiles $base
    return
}

function Show-Status {
    foreach ($path in 'AssetStudioModCLI\AssetStudioModCLI.exe','AssetStudioModCLI\LICENSE',
        'PaintingRuntime\python.exe','PaintingRuntime\Lib\site-packages\UnityPy\__init__.py',
        'PaintingRuntime\Lib\site-packages\azurpaint\__init__.py','PaintingRuntime\Lib\site-packages\PIL\Image.py',
        'Voice\vgmstream\vgmstream-cli.exe','Voice\vgmstream\COPYING','Voice\vgmstream\THIRD_PARTY.txt',
        'AiUpscale\realcugan\realcugan-ncnn-vulkan.exe','AiUpscale\realcugan\LICENSE',
        'AiUpscale\realcugan\models-pro\up2x-conservative.bin','AiUpscale\realcugan\models-se\up4x-conservative.bin',
        'AiUpscale\realesrgan\realesrgan-ncnn-vulkan.exe','AiUpscale\realesrgan\LICENSE','AiUpscale\realesrgan\LICENSE-ncnn-vulkan',
        'PreviewRuntime\Live2DCubismCore.dll','PreviewRuntime\spine-csharp.dll') {
        $state = if (Test-Path -LiteralPath (Join-Path $tools $path) -PathType Leaf) { 'OK' } else { 'MISSING' }
        "[$state] tools\$path"
    }
    '用户自行取得许可并提供以下组件，详见 docs\THIRD_PARTY_NOTICES.md'
    'Live2D Native SDK (Windows x64) https://www.live2d.com/en/sdk/download/native/ → tools\PreviewRuntime\Live2DCubismCore.dll'
    'Spine 4.3 通用 C# 运行时 https://github.com/EsotericSoftware/spine-runtimes/tree/4.3/spine-csharp → tools\PreviewRuntime\spine-csharp.dll，放好后重新编译。'
}
Show-Status
if ($CheckOnly) { return }
if (!$Download -and (Read-Host '下载并安装缺少的 AssetStudioModCLI、Python、vgmstream、Real-CUGAN 与 Real-ESRGAN？[y/N]') -notin 'y','yes') { return }

$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-CheckedFile($url,$path,$sha) {
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $path
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $sha) { throw "SHA256 mismatch: $url" }
}
function Install-AssetStudio {
    $zip = "$work\asset.zip"
    Get-CheckedFile 'https://github.com/aelurum/AssetStudioMod/releases/download/v0.19.0/AssetStudioModCLI_net472_win32_64.zip' $zip 'CAD5B9E2084DDA85007012F94C6D3AD1944BA153796C4E80027792D0BA7BE285'
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,"$work\asset")
    [IO.Directory]::Move("$work\asset\AssetStudioModCLI_net472_win32_64","$work\AssetStudioModCLI")
    Get-CheckedFile 'https://raw.githubusercontent.com/aelurum/AssetStudioMod/v0.19.0/LICENSE' "$work\AssetStudioModCLI\LICENSE" '63F9E12E6EDC0116374728FB7DB751EB7DAEA4631856A6D211FDB55EAF1BDCF1'
}
function Install-PaintingRuntime {
    $dir = "$work\PaintingRuntime"
    Get-CheckedFile 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip' "$work\python.zip" '4ACBED6DD1C744B0376E3B1CF57CE906F9DC9E95E68824584C8099A63025A3C3'
    [IO.Compression.ZipFile]::ExtractToDirectory("$work\python.zip",$dir)
    $wheel = "$work\pip-25.1.1-py3-none-any.whl"
    Get-CheckedFile 'https://files.pythonhosted.org/packages/29/a2/d40fb2460e883eca5199c62cfc2463fd261f760556ae6290f88488c362c0/pip-25.1.1-py3-none-any.whl' $wheel '2913a38a2abf4ea6b64ab507bd9e967f3b53dc1ede74b01b0931e1ce548751af'
    $site = "$dir\Lib\site-packages"
    [IO.Compression.ZipFile]::ExtractToDirectory($wheel,$site)
    Set-Content -LiteralPath "$dir\python312._pth" -Encoding ASCII -Value @('python312.zip','.','Lib\site-packages','import site')
    # tpk-ar is a pure-Python source release. Embedded Python ignores
    # PYTHONPATH, so its build backend must be local to this runtime.
    $pip = @('-B','-m','pip','--isolated','--disable-pip-version-check','install','--no-cache-dir','--no-compile')
    & "$dir\python.exe" @pip --only-binary=:all: 'setuptools==80.9.0'
    if ($LASTEXITCODE) { throw 'setuptools install failed' }
    & "$dir\python.exe" @pip --only-binary=:all: --no-binary=tpk-ar --no-build-isolation --no-deps -r "$tools\PaintingExtractor\requirements.txt"
    if ($LASTEXITCODE) { throw 'pip install failed' }
}
function Install-VoiceDecoder {
    $dir = "$work\vgmstream"
    Get-CheckedFile 'https://github.com/vgmstream/vgmstream/releases/download/r2168/vgmstream-win64.zip' "$work\vgm.zip" '692D45070852A35C1FA42726AA3C9DE528E44EEC925D37D99B1074256B99A229'
    [IO.Compression.ZipFile]::ExtractToDirectory("$work\vgm.zip",$dir)
    if (!(Test-Path -LiteralPath "$dir\COPYING")) { throw 'Missing vgmstream COPYING' }
    # The release ZIP includes COPYING. Collect the dependency notices at the same tag.
    $url = 'https://raw.githubusercontent.com/vgmstream/vgmstream/r2168/ext_libs/licenses'
    $notice = "$dir\THIRD_PARTY.txt"
    Set-Content -LiteralPath $notice -Encoding UTF8 -Value @('https://github.com/vgmstream/vgmstream/tree/r2168','https://ffmpeg.org/download.html','https://www.mpg123.de/download/')
    foreach ($file in 'celt-0.11.0.COPYING','celt-0.6.1.COPYING','ffmpeg-9.0.2.COPYING.LGPLv2.1','ffmpeg-9.0.2.COPYING.LGPLv3',
        'libogg-1.3.5.COPYING','libvorbis-1.3.7.COPYING','mpg123-1.33.7-COPYING','opus-1.6.1-COPYING','speex-1.2.1.COPYING') {
        Invoke-WebRequest -UseBasicParsing -Uri "$url/$file" -OutFile "$work\$file"
        Add-Content -LiteralPath $notice -Encoding UTF8 -Value @($file,[IO.File]::ReadAllText("$work\$file"))
    }
}

function Expand-AiEngine($zip,$folder,$prefix,$files) {
    # Extract only named entries. Never unpack samples, debug CRT or other models.
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($file in $files) {
            if ((Split-Path $file -Leaf) -eq 'vcomp140d.dll') { throw 'Forbidden debug CRT' }
            $entry = $archive.GetEntry($prefix + $file)
            if (!$entry) { throw "Missing archive entry: $file" }
            $dest = Join-Path $folder $file
            [IO.Directory]::CreateDirectory((Split-Path $dest -Parent)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest)
        }
    } finally { $archive.Dispose() }
}

function Install-RealCugan {
    $zip = "$work\realcugan.zip"
    Get-CheckedFile 'https://github.com/nihui/realcugan-ncnn-vulkan/releases/download/20220728/realcugan-ncnn-vulkan-20220728-windows.zip' $zip 'C6E08D46C11704B1E3A1ADA9DDD591CB5005F52F132136C8633BA25DEF400E01'
    $files = @('realcugan-ncnn-vulkan.exe','vcomp140.dll','LICENSE')
    foreach ($model in 'up2x-conservative','up2x-no-denoise','up4x-conservative','up4x-no-denoise') {
        $dir = if ($model -like 'up2x-*') { 'models-pro' } else { 'models-se' }
        $files += "$dir/$model.bin","$dir/$model.param"
    }
    Expand-AiEngine $zip "$work\realcugan" 'realcugan-ncnn-vulkan-20220728-windows/' $files
    if ((Get-FileHash -LiteralPath "$work\realcugan\LICENSE").Hash -ne '0100DDA18FAE09954490A58690D1DDD9355794A0A60DA80609C9A8886CA587C6') {
        throw 'Unexpected Real-CUGAN license'
    }
}

function Install-RealEsrgan {
    $zip = "$work\realesrgan.zip"
    Get-CheckedFile 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip' $zip 'ABC02804E17982A3BE33675E4D471E91EA374E65B70167ABC09E31ACB412802D'
    $folder = "$work\realesrgan"
    Expand-AiEngine $zip $folder '' @('realesrgan-ncnn-vulkan.exe','vcomp140.dll',
        'models/realesrgan-x4plus-anime.bin','models/realesrgan-x4plus-anime.param')
    $sha = '4A699EC4863D96A91FC265948A0C90033F7E8735D515524DCF3444736406E0C2'
    try {
        Get-CheckedFile 'https://raw.githubusercontent.com/xinntao/Real-ESRGAN/v0.2.5.0/LICENSE' "$folder\LICENSE" $sha
    } catch {
        if (!$_.Exception.Response -or [int]$_.Exception.Response.StatusCode -ne 404) { throw }
        Get-CheckedFile 'https://raw.githubusercontent.com/xinntao/Real-ESRGAN/master/LICENSE' "$folder\LICENSE" $sha
    }
    Get-CheckedFile 'https://raw.githubusercontent.com/xinntao/Real-ESRGAN-ncnn-vulkan/master/LICENSE' "$folder\LICENSE-ncnn-vulkan" '5ABB941454DE437B0E90D78DCB72E3688F74E14BCD4E24393273CB5CD0E9C937'
}

# Stage downloads on the same volume. Existing user installations are never cleaned or replaced.
Assert-PlainDirectory $tools
$work = Join-Path $tools ('.setup-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    foreach ($name in 'AssetStudioModCLI','PaintingRuntime','Voice\vgmstream','AiUpscale\realcugan','AiUpscale\realesrgan') {
        $to = Join-Path $tools $name
        if (Test-Path -LiteralPath $to) { Write-Output "保留已有目录 $to"; continue }
        switch ($name) {
            'AssetStudioModCLI' { Install-AssetStudio }
            'PaintingRuntime' { Install-PaintingRuntime }
            'Voice\vgmstream' { Install-VoiceDecoder }
            'AiUpscale\realcugan' { Install-RealCugan }
            'AiUpscale\realesrgan' { Install-RealEsrgan }
        }
        Remove-RestrictedFiles $work
        if ($name -eq 'PaintingRuntime') {
            & "$work\PaintingRuntime\python.exe" -B -c 'import UnityPy, PIL.Image; from azurpaint import Azurpaint; from UnityPy.export import Texture2DConverter'
            if ($LASTEXITCODE) { throw 'Python import check failed' }
        }
        $parent = Split-Path $to -Parent
        [IO.Directory]::CreateDirectory($parent) | Out-Null
        Assert-PlainDirectory $parent
        [IO.Directory]::Move((Join-Path $work (Split-Path $name -Leaf)),$to)
    }
    Show-Status
} finally {
    if ($work.StartsWith($tools + '\.setup-') -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
