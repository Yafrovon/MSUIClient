#requires -Version 7.4
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]*$')][string]$tag,
    [int]$take=-1, [int]$from=0, [int]$step=0, [int]$cols=4, [int]$rows=3,
    [string]$crop='', [int]$width=400, [string]$out='', [int]$per=0
)
# Read left to right, then down. Default to the full take.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$work=(New-Item -ItemType Directory -Force "$root/scratch/reel").FullName
Push-Location $work
try{
# ffmpeg: MSUI_FFMPEG, then PATH, then the imageio-ffmpeg Python package (pip install imageio-ffmpeg).
$ff=if($env:MSUI_FFMPEG){$env:MSUI_FFMPEG}elseif(Get-Command ffmpeg -ErrorAction SilentlyContinue){(Get-Command ffmpeg).Source}else{(& python -c "import imageio_ffmpeg;print(imageio_ffmpeg.get_ffmpeg_exe())")}
if(!$ff -or !(Test-Path $ff)){throw "ffmpeg not found: set MSUI_FFMPEG, put ffmpeg on PATH or pip install imageio-ffmpeg"}
$meta=$null
if (Test-Path "$tag/reel.json") {
  $meta=Get-Content "$tag/reel.json" -Raw | ConvertFrom-Json
  if ($per -and $per -ne $meta.frames) { throw "-per disagrees with reel.json ($($meta.frames))." }
  $per=$meta.frames
}
if (!$per) { $per=120 }
if ($per -lt 1 -or $from -lt 0 -or $from -ge $per -or $step -lt 0 -or $cols -lt 1 -or $rows -lt 1 -or $width -lt 1) {
  throw 'Check frame range and sheet dimensions.'
}
$src=@(Get-ChildItem "$tag/dumps/gameplay-studio-reel-*.jpg" | Sort-Object Name)
if (!$src.Count -or $src.Count % $per -or ($meta -and $src.Count -ne $meta.takes.Count*$per)) {
  throw "Incomplete capture. Found $($src.Count) frames at $per per take."
}
$count=$src.Count/$per
if ($take -lt -1 -or $take -ge $count) { throw "Choose a take from 0 to $($count-1)." }
if ($out -and $take -lt 0 -and $count -gt 1) { throw 'Use -take with -out to avoid overwriting another sheet.' }
$takes=if ($take -ge 0) { $take } else { 0..($count-1) }
if (!$step) { $step=[Math]::Max(1,[int][Math]::Floor(($per-$from)/($cols*$rows))) }
foreach($t in $takes){
  $indices=foreach($k in 0..($cols*$rows-1)){
    $i=$t*$per+$from+$k*$step
    if($i -ge $src.Count -or $i -ge ($t+1)*$per){break}
    if (!$src[$i].Name.StartsWith(('gameplay-studio-reel-{0:D5}-' -f $i))) { throw "Missing frame $i." }
    $i-$t*$per
  }
  $list="$tag/sheet$t.txt"
  $indices | ForEach-Object { "file 'dumps/$($src[$t*$per+$_].Name)'" } | Set-Content $list
  $vf=if($crop){"crop=$crop,"}else{''}
  $name=if($out){$out}else{"$tag/sheet$t.jpg"}
  & $ff -y -v error -f concat -safe 0 -i $list -vf "${vf}scale=${width}:-1,tile=${cols}x${rows}" -frames:v 1 -q:v 3 $name
  if($LASTEXITCODE){throw "sheet failed"}
  if ($meta) { "Take $t  $($meta.takes[$t])" }
  "Frames at 24 fps  $($indices -join ', ')"
  (Resolve-Path -LiteralPath $name).Path
}
}finally{Pop-Location}
