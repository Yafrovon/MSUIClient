#requires -Version 7.4
# Isolated offline Creator capture. See shared_docs/agent-spell-building-guide.md.
param(
    [string]$mode='tomes',
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]*$')][string]$tag,
    [string]$takes='', [switch]$side, [switch]$wait,
    [ValidateSet('Release','Debug')][string]$config='Release',
    [string]$cam='', [int]$frames=0, [int]$w=1280, [int]$h=720
)
$ErrorActionPreference='Stop'
if ($frames -and ($frames -lt 24 -or $frames -gt 600)) { throw 'Use 24 to 600 frames per take.' }
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$bin="$root/MSUIClient/bin/$config/net8.0"
if (!(Test-Path "$bin/MSUIClient.exe")) { throw "Build MSUIClient -c $config first." }
$c=Get-Content "$root/MSUIClient/client-config.json" -Raw | ConvertFrom-Json
$c.server=@{enabled=$false;autoConnect=$false}
foreach ($key in 'clientDataPath','vmapPath','mmapPath') {
    if ($c.$key) { $c.$key=[IO.Path]::GetFullPath($c.$key, $root) }
}
if (!$c.clientDataPath -or !(Test-Path -LiteralPath $c.clientDataPath -PathType Container)) {
    throw 'Set clientDataPath to the game Data folder in MSUIClient/client-config.json.'
}
# A fresh directory prevents stale frames, accidental deletion and concurrent overwrites.
$work=(New-Item -ItemType Directory -Force -Path "$root/scratch/reel").FullName
if (Test-Path -LiteralPath "$work/$tag") { throw "Tag '$tag' already exists. Use a fresh tag." }
$dir=(New-Item -ItemType Directory -Path "$work/$tag").FullName
New-Item -ItemType File "$dir/MSUIClient.sln" | Out-Null
Get-ChildItem $bin -File | Where-Object Extension -in '.dll','.exe','.json' |
    Where-Object Name -ne 'client-config.json' | Copy-Item -Destination $dir
foreach ($d in 'Assets','Shaders') { Copy-Item "$bin/$d" $dir -Recurse }
# A clean win-x64 build puts native DLLs beside the EXE. Only portable
# builds need the nested runtime tree. Older builds may leave one behind.
if (!(Test-Path "$bin/libSkiaSharp.dll") -and (Test-Path "$bin/runtimes")) {
    Copy-Item "$bin/runtimes" $dir -Recurse
}
$c | ConvertTo-Json -Depth 15 | Set-Content "$dir/client-config.json"
@{Settings=@{Version=13;LaunchMode="Creator";Streaming=@{TileRadius=1;WmoPreloadRadius=0};Lighting=@{TimeSource="Fixed";TimeOfDay=15};Display=@{WindowWidth=$w;WindowHeight=$h;Maximized=$false;Fullscreen=$false;VSync=$true;MsaaSamples=4}}} |
    ConvertTo-Json -Depth 6 | Set-Content "$dir/settings.json"
# Keep capture settings local to this client, even when the caller reuses a shell.
$settings=@{
    MSUI_SETTINGS_PATH="$dir/settings.json"
    MSUI_WORLDPACK_SYNC='off'
    MSUI_SPELLPATCH_SYNC='off'
    MSUI_WB_BACKGROUND=if ($mode -like 'watch*') {'0'} else {'1'}
    MSUI_STUDIO_PROBE=$mode
    MSUI_STUDIO_REEL='1'
    MSUI_STUDIO_TAKES=$takes
    MSUI_STUDIO_CAM=$cam
    MSUI_STUDIO_FRAMES="$frames"
    MSUI_STUDIO_SIDE=if ($side) {'1'} else {'0'}
}
$proc=Start-Process -FilePath "$dir/MSUIClient.exe" -WorkingDirectory $dir -WindowStyle Hidden -Environment $settings -RedirectStandardOutput "$dir/stdout.log" -RedirectStandardError "$dir/stderr.log" -PassThru
"pid $($proc.Id)"
if ($wait) {
    if (!$proc.WaitForExit(540000)) {
        $proc.Kill()
        throw "Capture timed out. See $dir/stdout.log"
    }
    $proc.WaitForExit()
    $log=Select-String -LiteralPath "$dir/stdout.log" -SimpleMatch '[studio-probe]'
    $log | Select-Object -Last 12 -ExpandProperty Line
    if ($proc.ExitCode -ne 0 -or $log.Line -match '^\[studio-probe\] FAIL' -or
        !($log.Line -match '^\[studio-probe\] PASS\b')) {
        throw "Studio probe failed. See $dir/stdout.log and stderr.log"
    }
    if ($mode -eq 'tomes') {
        $per=if ($frames) { $frames } else { 120 }
        $count=@(Get-ChildItem "$dir/dumps/gameplay-studio-reel-*.jpg").Count
        $names=@($log | Where-Object Line -NotMatch '^\[studio-probe\] PASS| offset [\d.,]+ yd$' |
            ForEach-Object { $_.Line -replace '^\[studio-probe\] ','' })
        if ($count -eq 0 -or $count -ne $per*$names.Count) { throw "Incomplete reel. Got $count frames at $per per take." }
        @{frames=$per; takes=$names; width=$w; height=$h} | ConvertTo-Json | Set-Content "$dir/reel.json"
        "frames $count"
    }
}
