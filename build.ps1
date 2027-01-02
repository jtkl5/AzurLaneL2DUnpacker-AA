param([string]$TestOutput, [switch]$OpenSource, [switch]$NoSpine)
# Build AzurLaneL2DUnpacker with the C# 5 compiler that ships with .NET Framework 4.8.
# Run from anywhere: powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc (requires 64-bit .NET Framework 4.8)" }
$files = @((Join-Path $src 'L2dRuleEngine.cs'),(Join-Path $src 'LiveCatalog.cs'),(Join-Path $src 'Immersive.cs'),(Join-Path $src 'InteractionSequence.cs'),(Join-Path $src 'InteractionEvents.cs'),(Join-Path $src 'FramePacer.cs'))
foreach ($name in 'Core.cs','DataFetcher.cs','PreviewTheme.cs','LoadingArt.cs','AssetLayout.cs','SkinFinder.cs','Gallery.cs','ImageSearch.cs','ImageSearchForm.cs','WikiTags.cs','SkinCardGrid.cs','SkinFinderForm.cs','PreviewModel.cs','SpineModel.cs','SpineCatalog.cs','SpineRuleEngine.cs','CubismModel.cs','ModelSurface.cs','TextureFilter.cs','PictureQuality.cs','ExperimentalAi.cs','TextureUpscale.cs','LivePreview.cs','MotionPicker.cs','InteractionPanel.cs','InteractionProfile.cs','HitDetection.cs','VoicePlayer.cs','VoiceSource.cs','SpineStateStore.cs','ExpressionCatalog.cs','StaticPaintingEngine.cs','PaintingPreview.cs','UI.cs','Program.cs') {
    $p = Join-Path $src $name
    if (-not (Test-Path $p)) { throw "missing source: $p" }
    $files += $p
}
$out = if ($TestOutput) { $TestOutput } else { Join-Path $root '1.0.0.exe' }
$argsList = @('/nologo','/langversion:5','/define:DATA_FETCHER','/target:winexe','/codepage:65001','/optimize+','/unsafe+','/platform:x64','/debug-')
$manifest = Join-Path $src 'app.manifest'
if (Test-Path $manifest) { $argsList += ('/win32manifest:' + $manifest) }
$ico = Join-Path $src 'app.ico'
if (Test-Path $ico) { $argsList += ('/win32icon:' + $ico) }
$argsList += ('/out:' + $out)
$argsList += ('/resource:' + (Join-Path $src 'AnimeRestore.glsl') + ',AnimeRestore.glsl')
$argsList += ('/resource:' + (Join-Path $src 'AnimeUpscale.glsl') + ',AnimeUpscale.glsl')
$argsList += ('/resource:' + (Join-Path $src 'Assets\patchouli-loading.png') + ',Loading.Patchouli.png')
$argsList += $files
$refs = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Web.Extensions.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')
foreach ($r in $refs) { $argsList += ('/reference:' + $r) }
$runtime = Join-Path $root 'tools\PreviewRuntime'
$core = Join-Path $runtime 'Live2DCubismCore.dll'
$spine = Join-Path $runtime 'spine-csharp.dll'
if (!$OpenSource -and !(Test-Path -LiteralPath $core -PathType Leaf)) { throw "Missing bundled preview component: $core" }
if ($NoSpine -or ($OpenSource -and !(Test-Path -LiteralPath $spine -PathType Leaf))) {
    Write-Output 'NO_SPINE: Spine preview disabled. Supply tools\PreviewRuntime\spine-csharp.dll and rebuild without -NoSpine to enable.'
    $argsList += '/define:NO_SPINE'
} else {
    if (!(Test-Path -LiteralPath $spine -PathType Leaf)) { throw "Missing bundled preview component: $spine" }
    $argsList += "/reference:$spine"
    if (!$OpenSource) { $argsList += "/resource:$spine,Preview.spine-csharp.dll" }
}
$catalog = Join-Path $root 'data\skin-catalog.json'
$temporary = $null
try {
    if ($OpenSource -and !(Test-Path -LiteralPath $catalog -PathType Leaf)) {
        $temporary = [IO.Path]::GetTempFileName()
        $catalog = $temporary
        [IO.File]::WriteAllText($catalog, '{"Pairs":[]}')
        Write-Output 'Embedding empty SkinCatalog.json. Fetch local data and rebuild for gallery metadata.'
    }
    $argsList += "/resource:$catalog,SkinCatalog.json"
    & $csc @argsList
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
} finally {
    if ($temporary) { Remove-Item -LiteralPath $temporary -Force }
}
Write-Output "Built: $out"
