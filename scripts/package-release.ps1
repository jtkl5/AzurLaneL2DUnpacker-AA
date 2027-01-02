[CmdletBinding(DefaultParameterSetName='Source')]
param(
    [Parameter(ParameterSetName='Source')][switch]$SourceOnly,
    [Parameter(ParameterSetName='Source',Position=0)][string]$OutputDir,
    [Parameter(ParameterSetName='Bundle')][switch]$ReleaseBundle,
    [Parameter(ParameterSetName='Bundle')][switch]$IncludeWikiTags,
    [Parameter(ParameterSetName='Bundle')][switch]$IncludeLocalData
)
$ErrorActionPreference = 'Stop'
if ($IncludeWikiTags -and !$ReleaseBundle) { throw '-IncludeWikiTags requires -ReleaseBundle.' }
if ($IncludeLocalData -and !$ReleaseBundle) { throw '-IncludeLocalData requires -ReleaseBundle.' }
$localTables = @('names.json','live-catalog.json','spine-catalog.json','expression-catalog.json','voice-map.json','voice-map-extra.json',
    'ship_skin_words.json','voice-lines-extra.json','oath-lines.json','interaction-states.json','interaction-actions.json')
$bundleTables = @()
if ($IncludeLocalData) { $bundleTables += $localTables }
if ($IncludeWikiTags) { $bundleTables += 'wiki-tags.json' }
$root = Split-Path $PSScriptRoot -Parent
function Assert-PlainPath([string]$path) {
    while ($path) {
        if ((Test-Path -LiteralPath $path) -and ((Get-Item -Force -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Linked path: $path"
        }
        $path = Split-Path $path -Parent
    }
}

# Old snapshots can contain files that the current export policy has retired.
# Walk the disk, never paths supplied by the manifest.
function Get-SnapshotFiles([string]$folder) {
    foreach ($item in Get-ChildItem -Force -LiteralPath $folder) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked item: $item" }
        if ($item.PSIsContainer) { Get-SnapshotFiles $item.FullName }
        else { $item }
    }
}

function Assert-Snapshot([string]$folder, [string]$manifest, [string]$zip) {
    if (!(Test-Path -LiteralPath $folder)) {
        if ((Test-Path -LiteralPath $manifest) -or ($zip -and (Test-Path -LiteralPath $zip))) {
            throw "Incomplete previous export: $folder"
        }
        return
    }
    if (!(Test-Path -LiteralPath $folder -PathType Container) -or
        !(Test-Path -LiteralPath $manifest -PathType Leaf)) { throw "Unverified export: $folder" }
    $expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        if (!$expected.Add($line)) { throw "Duplicate checksum in $manifest" }
    }
    $prefix = ''
    if ($zip) {
        $prefix = 'release-bundle/'
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        if (!$expected.Remove($hash + '  ' + (Split-Path $zip -Leaf))) { throw "Archive mismatch: $zip" }
    }
    foreach ($file in Get-SnapshotFiles $folder) {
        $rel = $file.FullName.Substring($folder.Length + 1).Replace('\','/')
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        if (!$expected.Remove($hash + '  ' + $prefix + $rel)) { throw "Export edited since last run: $rel" }
    }
    if ($expected.Count) { throw "Missing files or invalid checksums in $manifest" }
}

# Use same-volume renames. Keep the old set if rollback itself is interrupted.
function Publish-Snapshot($outputs, [string]$work, [ref]$keepWork) {
    $saved = @{}
    $published = @()
    try {
        foreach ($path in $outputs.Keys) {
            if (Test-Path -LiteralPath $path) {
                $old = Join-Path $work ('old-' + (Split-Path $path -Leaf))
                Move-Item -LiteralPath $path -Destination $old
                $saved[$path] = $old
            }
            Move-Item -LiteralPath $outputs[$path] -Destination $path
            $published += $path
        }
    } catch {
        $keepWork.Value = $true
        foreach ($path in $published) { Move-Item -LiteralPath $path -Destination $outputs[$path] }
        foreach ($path in $saved.Keys) { Move-Item -LiteralPath $saved[$path] -Destination $path }
        $keepWork.Value = $false
        throw
    }
}

function Copy-BundleTool([string]$from, [string]$to) {
    [IO.Directory]::CreateDirectory($to) | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $from -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked tool: $item" }
        if ($item.Name -eq 'vcomp140d.dll') { throw "Forbidden debug CRT: $item" }
        if ($item.Name -in 'tests','__pycache__' -or $item.Extension -eq '.pyc') { continue }
        if ($item.Name -eq 'runtime' -and (Split-Path $from -Leaf) -eq 'CharacterSearch') { continue }
        $dest = Join-Path $to $item.Name
        if ($item.PSIsContainer) { Copy-BundleTool $item.FullName $dest }
        else { [IO.File]::Copy($item.FullName,$dest) }
    }
}

function Get-BundleFiles([string]$folder, [string]$stage = $folder) {
    foreach ($item in Get-ChildItem -LiteralPath $folder -Force) {
        $rel = $item.FullName.Substring($stage.Length + 1)
        $table = !$item.PSIsContainer -and $item.Name -cin $bundleTables -and $rel -ceq "data\$($item.Name)"
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -like 'fmod*' -or $item.Name -like 'pyfmodex*' -or $item.Extension -eq '.pyc' -or
            $item.Name -in 'tests','__pycache__','unitypy-1.25.0.dist-info','AGENTS.md','路径规划.md',
                'vcomp140d.dll','AssetStudioFBXNative.dll','win-x86','Live2DCubismCore.dll',
                'Output','CardCache','VoiceCache','scratch','settings.json','skin-catalog.json' -or
            $item.Name -like '*.checked' -or
            (!$table -and ($item.Name -in $localTables -or $item.Name -eq 'wiki-tags.json' -or
                $item.Name -like 'ship_skin_words*' -or ($rel -like 'data\*' -and $rel -cne 'data\README.md'))) -or
            $item.Name -like 'preview-*.txt' -or $item.Name -like '*.interaction.json' -or
            $item.Extension -eq '.onnx') {
            throw "Forbidden bundle item: $($item.FullName)"
        }
        if ($item.PSIsContainer) { Get-BundleFiles $item.FullName $stage }
        else { $item }
    }
}

function Get-BundleSums([string]$folder, $archive) {
    foreach ($file in Get-BundleFiles $folder | Sort-Object FullName) {
        $rel = $file.FullName.Substring($folder.Length + 1).Replace('\','/')
        # Windows PowerShell's CreateFromDirectory can store backslashes in ZIP entry names.
        if ($archive) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,$rel) | Out-Null
        }
        (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  release-bundle/' + $rel
    }
}

function New-ReleaseBundle {
    Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
    $dist = Join-Path $root 'dist'
    $bundle = Join-Path $dist 'release-bundle'
    $name = 'AzurLaneL2DUnpacker-AA-Release'
    $zip = Join-Path $dist "$name.zip"
    $sums = Join-Path $dist "$name-SHA256SUMS.txt"
    foreach ($path in $bundle,$zip,$sums) { Assert-PlainPath $path }

    # Only replace a previous, unmodified export. Never clean an installation in place.
    Assert-Snapshot $bundle $sums $zip
    $work = Join-Path $dist ('.bundle-' + [Guid]::NewGuid().ToString('N'))
    $stage = Join-Path $work 'release-bundle'
    $tools = Join-Path $stage 'tools'
    $runtime = Join-Path $tools 'PreviewRuntime'
    $keepWork = $false
    [IO.Directory]::CreateDirectory($runtime) | Out-Null
    try {
        & "$root\build.ps1" -TestOutput "$stage\1.0.4.exe"
        $core = 'Live2DCubismCore.dll'
        $archive = [IO.Compression.ZipFile]::Open("$runtime\Live2DCubismCore.zip",'Create')
        try {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,"$root\tools\PreviewRuntime\$core",$core) | Out-Null
        } finally { $archive.Dispose() }

        foreach ($dir in 'AssetStudioModCLI','PaintingRuntime','Voice','PaintingExtractor','AiUpscale','CharacterSearch','WikiTags') {
            $source = Join-Path $root "tools\$dir"
            Assert-PlainPath $source
            Copy-BundleTool $source "$tools\$dir"
        }
        & "$PSScriptRoot\setup-tools.ps1" -StripProprietary $tools
        foreach ($kind in 'realcugan','realesrgan') {
            $src = "$root\tools\AiUpscale\$kind"
            if (!(Test-Path -LiteralPath $src -PathType Container)) { continue }
            $required = @("$kind-ncnn-vulkan.exe",'LICENSE','vcomp140.dll')
            if ($kind -eq 'realesrgan') {
                $required += 'LICENSE-ncnn-vulkan','models\realesrgan-x4plus-anime.bin','models\realesrgan-x4plus-anime.param'
            } else {
                foreach ($model in 'up2x-conservative','up2x-no-denoise','up4x-conservative','up4x-no-denoise') {
                    $dir = if ($model -like 'up2x-*') { 'models-pro' } else { 'models-se' }
                    $required += "$dir\$model.bin","$dir\$model.param"
                }
            }
            foreach ($file in $required) {
                $dest = "$tools\AiUpscale\$kind\$file"
                if (!(Test-Path -LiteralPath $dest -PathType Leaf) -or
                    (Get-FileHash -LiteralPath "$src\$file").Hash -ne (Get-FileHash -LiteralPath $dest).Hash) {
                    throw "Bundle engine mismatch: $kind\$file"
                }
            }
            foreach ($file in Get-ChildItem -LiteralPath "$tools\AiUpscale\$kind" -Recurse -File -Force) {
                if ($file.FullName.Substring("$tools\AiUpscale\$kind\".Length) -notin $required) {
                    throw "Unexpected engine file: $file"
                }
            }
        }
        foreach ($rel in 'LICENSE','README.md','使用说明.txt','docs\THIRD_PARTY_NOTICES.md','scripts\fetch-data.ps1','data\README.md') {
            [IO.Directory]::CreateDirectory((Split-Path "$stage\$rel" -Parent)) | Out-Null
            [IO.File]::Copy("$root\$rel","$stage\$rel")
        }
        foreach ($nameOfTable in $bundleTables) {
            $source = "$root\data\$nameOfTable"
            $copy = "$stage\data\$nameOfTable"
            Assert-PlainPath $source
            Assert-PlainPath $copy
            if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Expected data file: $source" }
            [IO.File]::Copy($source,$copy)
            if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne
                (Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash) {
                throw "Bundle copy mismatch: data\$nameOfTable"
            }
        }
        foreach ($rel in 'Voice\vgmstream\COPYING','Voice\vgmstream\THIRD_PARTY.txt','AssetStudioModCLI\LICENSE',
            'AssetStudioModCLI\AssetStudioModCLI.exe','PaintingRuntime\python.exe','Voice\vgmstream\vgmstream-cli.exe') {
            if ((Get-FileHash -LiteralPath "$root\tools\$rel").Hash -ne (Get-FileHash -LiteralPath "$tools\$rel").Hash) {
                throw "Bundle copy mismatch: $rel"
            }
        }
        $tempZip = Join-Path $work "$name.zip"
        $archive = [IO.Compression.ZipFile]::Open($tempZip,'Create')
        try { $lines = @(Get-BundleSums $stage $archive) }
        finally { $archive.Dispose() }
        $zipSum = (Get-FileHash -LiteralPath $tempZip -Algorithm SHA256).Hash.ToLowerInvariant() + "  $name.zip"
        [IO.File]::WriteAllLines("$work\sums.txt",[string[]](@($zipSum) + $lines),[Text.UTF8Encoding]::new($false))

        # Keep the previous set together if a destination is locked.
        $outputs = [ordered]@{ $bundle=$stage; $zip=$tempZip; $sums="$work\sums.txt" }
        Publish-Snapshot $outputs $work ([ref]$keepWork)
        "PASS: 0 bundle violations, $($lines.Count) files"
        $bundle
        $zip
        $sums
    } finally {
        if ($keepWork) { Write-Warning "Incomplete rollback. Previous files retained in $work" }
        elseif ($work.StartsWith($dist + '\.bundle-') -and (Test-Path -LiteralPath $work)) {
            Remove-Item -LiteralPath $work -Force -Recurse
        }
    }
}

if ($ReleaseBundle) { New-ReleaseBundle; return }

if (!$OutputDir) { $OutputDir = Join-Path $root 'dist\source-clean' }
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir).TrimEnd('\')
if (!$out -or $out -eq $root -or $root.StartsWith($out + '\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a separate export directory.'
}
$sumPath = $out + '-SHA256SUMS.txt'
$allow = @{}
$dirs = @{}
function Add-PublicFile([string]$relative) {
    $path = Join-Path $root $relative
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing source: $relative" }
    $allow[$relative] = $path
    $folder = Split-Path $relative -Parent
    while ($folder) {
        $dirs[$folder] = $true
        $folder = Split-Path $folder -Parent
    }
}
foreach ($file in 'LICENSE','.gitignore','README.md','使用说明.txt','build.ps1',
    'docs\THIRD_PARTY_NOTICES.md','data\README.md','src\app.manifest','src\app.ico',
    'docs\images\main-window.png','docs\images\preview-window.png',
    'src\Assets\patchouli-loading.png','src\AnimeRestore.glsl','src\AnimeUpscale.glsl',
    'scripts\setup-tools.ps1','scripts\fetch-data.ps1','scripts\package-release.ps1') { Add-PublicFile $file }
foreach ($file in Get-ChildItem -LiteralPath "$root\src" -File) {
    if ($file.Extension -eq '.cs') { Add-PublicFile "src\$($file.Name)" }
}
foreach ($dir in 'AiUpscale','CharacterSearch','PaintingExtractor','Voice','WikiTags') {
    foreach ($file in Get-ChildItem -File -LiteralPath "$root\tools\$dir") {
        if ($file.Extension -eq '.py' -or $file.Name -in 'README.md','requirements.txt') {
            Add-PublicFile "tools\$dir\$($file.Name)"
        }
    }
}

$forbidden = @('vcomp140d.dll','realcugan*','realesrgan*','tests','AGENTS.md','路径规划.md','fmod*','*FBX*','Live2DCubismCore*','spine-csharp*','ship_skin_words*','oath-lines*',
    'wiki-tags.json','names.json','live-catalog.json','spine-catalog.json','expression-catalog.json','spine-state.json','skin-catalog.json','voice-map*','voice-lines*',
    'interaction-actions.json','interaction-states.json','settings.json','preview-*.txt','app-icon.png')
# Match either path separator, including doubled backslashes in source literals.
$personal = '(?i)(?:\b[A-Z]:[\\/]+(?:Users|Downloads|Documents and Settings)[\\/]+|\bF:[\\/]+(?!/)|新建文[件]夹)'
function Assert-PublicFile($item,$relative) {
    if (!$allow.ContainsKey($relative) -or $item.Extension -match '^\.(exe|dll|pyd|pdb|onnx|bin|param|rar|zip)$') {
        throw "Unexpected or binary file: $relative"
    }
    foreach ($pattern in $forbidden) {
        if ($item.Name -like $pattern) { throw "Forbidden filename: $relative" }
    }
    if ($item.Extension -notin '.ico','.png') {
        $content = [IO.File]::ReadAllText($item.FullName)
        if ($content -match $personal -or $relative -match $personal) { throw "Personal path in $relative" }
        if ($content.Contains([char]0) -or $content.StartsWith('MZ')) { throw "Unexpected binary content: $relative" }
    }
}
function Test-ExportTree([string]$folder, [string]$base) {
    foreach ($item in Get-ChildItem -Force -LiteralPath $folder) {
        $rel = $item.FullName.Substring($base.Length + 1)
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link in export: $rel" }
        if ($item.PSIsContainer) {
            if (!$dirs.ContainsKey($rel) -or $item.Name -in 'tests','Output','CardCache','VoiceCache','scratch') {
                throw "Forbidden directory: $rel"
            }
            Test-ExportTree $item.FullName $base
        } else {
            Assert-PublicFile $item $rel
            $item
        }
    }
}

# Check inputs before copying. Never recursively clear a caller-supplied path.
Assert-PlainPath $out
Assert-PlainPath $sumPath
foreach ($relative in $allow.Keys) {
    Assert-PlainPath $allow[$relative]
    Assert-PublicFile (Get-Item -Force -LiteralPath $allow[$relative]) $relative
}
Assert-Snapshot $out $sumPath
$parent = Split-Path $out -Parent
$work = Join-Path $parent ('.source-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'source-clean'
$keepWork = $false
try {
    foreach ($relative in $allow.Keys) {
        $dest = Join-Path $stage $relative
        [IO.Directory]::CreateDirectory((Split-Path $dest -Parent)) | Out-Null
        [IO.File]::Copy($allow[$relative],$dest)
    }
    $files = @(Test-ExportTree $stage $stage | Sort-Object FullName)
    if ($files.Count -ne $allow.Count) { throw 'Incomplete export' }
    $lines = foreach ($file in $files) {
        $rel = $file.FullName.Substring($stage.Length + 1)
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash
        if ($hash -ne (Get-FileHash -LiteralPath $allow[$rel]).Hash) { throw "Copy mismatch: $rel" }
        $hash.ToLowerInvariant() + '  ' + $rel.Replace('\','/')
    }
    [IO.File]::WriteAllLines("$work\sums.txt",[string[]]$lines,[Text.UTF8Encoding]::new($false))
    $outputs = [ordered]@{ $out=$stage; $sumPath="$work\sums.txt" }
    Publish-Snapshot $outputs $work ([ref]$keepWork)
    $size = ($files | Measure-Object Length -Sum).Sum
    "PASS: 0 violations, $($files.Count) files, $size bytes"
    $out
    $sumPath
} finally {
    if ($keepWork) { Write-Warning "Incomplete rollback. Previous files retained in $work" }
    elseif (Test-Path -LiteralPath $work) {
        Remove-Item -LiteralPath $work -Force -Recurse
    }
}
