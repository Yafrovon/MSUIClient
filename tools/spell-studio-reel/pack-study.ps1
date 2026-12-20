#requires -Version 7.4
# Write beside the study, never into a game install.
param([Parameter(Mandatory)][string]$Study)
$ErrorActionPreference='Stop'
[void][System.Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot/../../MSUIClient/bin/Debug/net8.0/MSUIClient.dll"))
$files=[System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,byte[]]]]::new()
$root=(Resolve-Path "$Study/overlay").Path
foreach ($item in (Get-ChildItem -LiteralPath $root -File -Recurse | Sort-Object FullName)) {
    $relative=[System.IO.Path]::GetRelativePath($root,$item.FullName).Replace('/','\')
    $files.Add([System.Collections.Generic.KeyValuePair[string,byte[]]]::new($relative,[System.IO.File]::ReadAllBytes($item.FullName)))
}
$path=Join-Path (Resolve-Path $Study).Path 'study.MPQ'
$out=[System.IO.File]::Open($path,[System.IO.FileMode]::CreateNew)
try { $out.Write([MSUIClient.Formats.Mpq.MpqArchiveWriter]::Build($files,4096)) } finally { $out.Dispose() }
Get-FileHash $path -Algorithm SHA256
