#requires -Version 7.4
# Isolated offline Creator capture. See shared_docs/agent-spell-building-guide.md.
param(
    [string]$mode='tomes',
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]*$')][string]$tag,
    [string]$takes='', [switch]$side, [switch]$wait,
    [ValidateSet('Release','Debug')][string]$config='Release',
    [string]$cam='', [int]$frames=0, [int]$w=1280, [int]$h=720, [string]$archiveData='',
    [string]$recipe='', [string]$brief='', [switch]$sculpt, [ValidateRange(0,4)][int]$modelTakes=0,
    [switch]$awaitRefine, [string]$refinement='', [string[]]$compareRecipes=@()
)
$ErrorActionPreference='Stop'
if ($mode -eq 'edit' -and ($wait -or !$takes -or $takes.Contains('|') -or $recipe -or $frames)) {
    throw "Use -mode edit -tag NAME -takes 'One starter'. The window stays open until you close it."
}
if ($mode -eq 'model' -and (!$brief -or $recipe)) { throw 'Use -mode model -brief "..." with a configured local-model.json.' }
if ($recipe) {
    if ($mode -ne 'tomes' -or $takes) { throw 'A preview recipe selects its own single take in tomes mode.' }
    $request=Get-Content -LiteralPath $recipe -Raw -Encoding utf8
    if (!$request -or $request.Length -gt 4096) { throw 'Expected a preview request of at most 4096 characters.' }
    $call=$request | ConvertFrom-Json
    $takes=$call.arguments.starter
    if ($call.name -cne 'preview_spell' -or !$takes -or $takes.Contains('|')) { throw 'Expected preview_spell with one starter.' }
}
if ($frames -and ($frames -lt 24 -or $frames -gt 600)) { throw 'Use 24 to 600 frames per take.' }
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$bin="$root/MSUIClient/bin/$config/net8.0"
if (!(Test-Path "$bin/MSUIClient.exe")) { throw "Build MSUIClient -c $config first." }
$c=Get-Content "$root/MSUIClient/client-config.json" -Raw | ConvertFrom-Json
$c.server=@{enabled=$false;autoConnect=$false}
if ($mode -eq 'archive') {
    if (!$archiveData -or $takes -notmatch '^\d+(\|\d+)*$') { throw 'Use -archiveData DATA -takes "spellID|spellID".' }
    $c.clientDataPath=(Resolve-Path -LiteralPath $archiveData).Path
}
foreach ($key in 'clientDataPath','vmapPath','mmapPath') {
    if ($c.$key) { $c.$key=[IO.Path]::GetFullPath($c.$key, $root) }
}
if (!$c.clientDataPath -or !(Test-Path -LiteralPath $c.clientDataPath -PathType Container)) {
    throw 'Set clientDataPath to the game Data folder in MSUIClient/client-config.json.'
}
# A fresh directory prevents stale frames, accidental deletion and concurrent overwrites.
$work=if ($recipe) { (Get-Item -LiteralPath $recipe).DirectoryName }
      else { (New-Item -ItemType Directory -Force -Path "$root/scratch/reel").FullName }
if (Test-Path -LiteralPath "$work/$tag") { throw "Tag '$tag' already exists. Use a fresh tag." }
$dir=(New-Item -ItemType Directory -Path "$work/$tag").FullName
if ($mode -eq 'model') {
    if ($compareRecipes.Count -gt 3 -or ($compareRecipes.Count -and (!$brief.TrimStart().StartsWith('{') -or $awaitRefine -or $refinement))) {
        throw 'Compare up to three more recipes alongside an imported draft.'
    }
    for ($i=0;$i -lt $compareRecipes.Count;$i++) {
        $extra=Get-Content -LiteralPath $compareRecipes[$i] -Raw
        if (!$extra.TrimStart().StartsWith('{')) {throw 'Expected a JSON recipe.'}
        [IO.File]::WriteAllText("$dir/compare-$($i+2).json",$extra)
    }
    if ($refinement) {
        $edit=$refinement | ConvertFrom-Json
        if ($edit.phase -cnotin 'Charge','Flight','Impact' -or !$edit.brief) { throw 'Expected a phase and brief.' }
        $awaitRefine=$true
        [IO.File]::WriteAllText("$dir/refine.json",$refinement)
    }
    $options=Get-Content -LiteralPath "$root/local-model.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($sculpt) { $options['Sculpt']=$true }
    if ($modelTakes) { $options['Takes']=$modelTakes }
    if ($awaitRefine) {
        $options['Takes']=1
        $options['Sculpt']=$true
        $options['Vision']=$true
        $options['HandStreams']=$false
    }
    $options | ConvertTo-Json | Set-Content -LiteralPath "$dir/local-model.json" -Encoding utf8NoBOM
    [IO.File]::WriteAllText("$dir/brief.txt",$brief)
}
if ($recipe) { [IO.File]::WriteAllText("$dir/studio-request.json",$request) }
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
    MSUI_WB_BACKGROUND=if ($mode -like 'watch*' -or $mode -eq 'edit') {'0'} else {'1'}
    MSUI_STUDIO_PROBE=if ($mode -eq 'library') {'export'} else {$mode}
    MSUI_STUDIO_EXPORT_ALL=if ($mode -eq 'library') {'1'} else {'0'}
    MSUI_STUDIO_REEL='1'
    MSUI_STUDIO_REFINE=if ($awaitRefine) {'1'} else {'0'}
    MSUI_STUDIO_RECIPE=if ($recipe) {'1'} else {'0'}
    MSUI_STUDIO_TAKES=$takes
    MSUI_STUDIO_CAM=$cam
    MSUI_STUDIO_FRAMES="$frames"
    MSUI_STUDIO_SIDE=if ($side) {'1'} else {'0'}
}
$style=if ($mode -eq 'edit') {'Normal'} else {'Hidden'}
$proc=Start-Process -FilePath "$dir/MSUIClient.exe" -WorkingDirectory $dir -WindowStyle $style -Environment $settings -RedirectStandardOutput "$dir/stdout.log" -RedirectStandardError "$dir/stderr.log" -PassThru
"pid $($proc.Id)"
if ($wait) {
    if (!$proc.WaitForExit($(if ($mode -eq 'model') { 1800000 } else { 540000 }))) {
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
    if ($mode -in 'tomes','archive') {
        if ($recipe -and !(Test-Path -LiteralPath "$dir/spell-session.json")) { throw 'The client did not export the requested draft.' }
        $per=if ($frames) { $frames } else { 120 }
        $count=@(Get-ChildItem "$dir/dumps/gameplay-studio-reel-*.jpg").Count
        $names=@($log | Where-Object Line -NotMatch '^\[studio-probe\] PASS| offset [\d.,]+ yd$' |
            ForEach-Object { $_.Line -replace '^\[studio-probe\] ','' })
        if ($count -eq 0 -or $count -ne $per*$names.Count) { throw "Incomplete reel. Got $count frames at $per per take." }
        @{frames=$per; takes=$names; width=$w; height=$h} | ConvertTo-Json | Set-Content "$dir/reel.json"
        "frames $count"
    }
}
