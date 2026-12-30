[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectPath,
    [string]$Unity = (Join-Path $env:ProgramFiles 'Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'),
    [string]$Python = $env:ELLEN_QA_PYTHON,
    [ValidateRange(1,1000)][int]$Rounds = 1,
    [ValidateRange(1,20)][int]$Parallel = 1,
    [ValidateRange(1,2147482646)][int]$Seed = (Get-Random -Minimum 1 -Maximum 2100000000),
    [switch]$ShowGame,
    [switch]$CollectResult,
    [string]$OutputDir
)
$ErrorActionPreference = 'Stop'
if ($Parallel -gt $Rounds -or ($ShowGame -and $Parallel -ne 1)) { throw 'Visible runs require one player. Parallel must not exceed Rounds.' }
$project = (Get-Item -LiteralPath $ProjectPath).FullName
. (Join-Path $PSScriptRoot 'FinalPlayer.ps1')
$repo = Split-Path $PSScriptRoot -Parent
$Python = Resolve-QAPython -Python $Python
Write-Output "Journey Python $Python"
if (!(Test-Path -LiteralPath "$repo/ReinforcementLearning/Final/best-9034.pt") -or
    (Get-FileHash -LiteralPath "$repo/ReinforcementLearning/Final/best-9034.pt").Hash -ne '1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516') {
    throw 'Unexpected or missing best-9034.pt'
}
$key = Get-FinalPlayerKey $project
$cache = Join-Path $project 'Library/EllenQA9034'
$player = $null
if (Test-Path -LiteralPath "$cache/player.json") {
    $entry = Get-Content -LiteralPath "$cache/player.json" -Encoding UTF8 -Raw | ConvertFrom-Json
    if ($entry.inputs -eq $key -and (Test-Path -LiteralPath "$($entry.path)/FinalQA.exe")) {
        if ((Get-FinalBinaryKey $entry.path) -ne $entry.binary) { throw 'Cached Unity player changed. Build a fresh player with Tools/Build-FinalJourney.ps1.' }
        $player = Join-Path $entry.path 'FinalQA.exe'
    }
}
if (!$player) {
    # Unity rejects a Standalone build inside Library. Only the lookup manifest lives there.
    $dir = Join-Path $project ('Builds/EllenQA9034/' + [guid]::NewGuid().ToString('N'))
    & "$PSScriptRoot/Build-FinalJourney.ps1" -ProjectPath $project -OutputDir $dir -Unity $Unity
    $player = Join-Path $dir 'FinalQA.exe'
}
if (!$OutputDir) { $OutputDir = Join-Path $project ('TestResults/Final9034-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$playerArgs = @('-B','-u',"$PSScriptRoot/FinalRoute/run.py",'--player',$player,'--output',$OutputDir,
    '--seed',$Seed,'--rounds',$Rounds,'--parallel',$Parallel)
if ($ShowGame) { $playerArgs += '--show' }
Write-Output "Journey player $Seed"
Write-Output "best-9034.pt, 1x, music on, $Rounds run(s)  $OutputDir"
& $Python @playerArgs
$code = $LASTEXITCODE
if ((Get-FinalPlayerKey $project) -ne $key) { throw 'Installed sources changed during test' }
if (!(Test-Path -LiteralPath "$OutputDir/summary.json")) { throw "Missing final summary. Check Python, numpy, torch, and player.log. Exit $code" }
if ($code -ne 0 -and !$CollectResult) { throw "Check the failed Unity test in $OutputDir/summary.json" }
