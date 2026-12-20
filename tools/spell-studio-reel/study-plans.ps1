#requires -Version 7.4
# Run in a fresh pwsh with the same build used for the library export.
param([Parameter(Mandatory)][string]$Study,[ValidateSet("Release","Debug")][string]$Config="Release")
$ErrorActionPreference='Stop'
[void][System.Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot/../../MSUIClient/bin/$Config/net8.0/MSUIClient.dll"))
$starters=[MSUIClient.Engine.UI.SpellStudioLaw]::Starters
$cases=Get-Content -Raw -LiteralPath "$Study/cases.json" | ConvertFrom-Json
if ($starters.Count -ne $cases.Count) { throw 'Library count changed' }
$metadata=for ($i=0; $i -lt $starters.Count; $i++) {
    $s=$starters[$i]
    if ($cases[$i].name -cne $s.Item1) {throw "Starter order changed at $i"}
    $p=$s.Item3
    $review=[MSUIClient.Engine.UI.SpellStudioLaw]::VanillaReview($p)
    [ordered]@{
        name=$s.Item1; intent=$s.Item2; path=$p.Path.ToString(); castMs=$p.CastMs
        form=$p.Form.ToString(); gather=$p.Gather.ToString(); attack=$p.Attack.ToString()
        speed=$p.Speed; after=$p.After; burst=$p.Burst; pace=$p.Pace.ToString()
        ground=$p.Ground; dash=$p.Dash; melee=$p.Melee; ward=$p.Ward; imbue=$p.Imbue
        projected=$p.Projected; ray=$p.Ray.Active; held=$p.HeldKunai; volley=$p.RapidFire
        formation=$p.Formation.Fan; channel=$p.Channel; strands=$p.Strands
        tag=$review.Item1; check=$review.Item2
    }
}
$metadata | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$Study/plans.json" -Encoding utf8NoBOM
