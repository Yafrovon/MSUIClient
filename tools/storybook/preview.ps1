<#
.SYNOPSIS
One Storybook picture through the Release client, offline. Kept for its short command line:
tools/storybook/study.py does the work and keeps one client open for a whole session.
.EXAMPLE
powershell -File tools/storybook/preview.ps1 -View goldshire -Compare
#>
param(
    [string]$View = 'abbey',
    [switch]$Compare,
    [switch]$WorldOnly,
    [ValidateRange(640, 7680)][int]$Width = 2560,
    [ValidateRange(480, 4320)][int]$Height = 1440
)
$study = Join-Path $PSScriptRoot 'study.py'
$shot = @('--name', 'preview', 'shot', $View)
if ($Compare) { $shot += '--raw' }
if ($WorldOnly) { $shot += '--no-hud' }
python $study --name preview start --width $Width --height $Height
if ($LASTEXITCODE) { exit $LASTEXITCODE }
python $study @shot
$result = $LASTEXITCODE
python $study --name preview stop
exit $result
