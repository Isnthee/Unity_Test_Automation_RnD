[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectPath,
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$Unity = (Join-Path $env:ProgramFiles 'Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe')
)
$ErrorActionPreference = 'Stop'
$project = (Get-Item -LiteralPath $ProjectPath).FullName
$repo = Split-Path $PSScriptRoot -Parent
function Confirm-FinalKit {
    $files = Get-Content -LiteralPath "$repo/Config/KitScriptsAndScenes.sha256" -Encoding UTF8
    if ($files.Count -ne 175) { throw 'Invalid source manifest' }
    foreach ($line in $files) {
        if ($line -notmatch '^([0-9a-f]{64})\s+(Assets/2DGamekit/.+\.(cs|unity))$') { throw 'Invalid kit file' }
        if ((Get-FileHash -LiteralPath (Join-Path $project $Matches[2])).Hash -ne $Matches[1]) { throw "Original file changed: $line" }
    }
    Write-Output 'Kit baseline verified 175/175'
}
Confirm-FinalKit
if (Test-Path -LiteralPath "$project/Temp/UnityLockfile") {
    try { [IO.File]::Open("$project/Temp/UnityLockfile", 'Open', 'Read', 'None').Dispose() }
    catch { throw 'Close this project in Unity before building' }
}
if (!(Test-Path -LiteralPath "$project/Assets/Tests/PlayMode/FinalJourneyTests.cs")) {throw 'Install the final PlayMode tests first'}
$out = (New-Item -Path $OutputDir -ItemType Directory -Force).FullName
$player = Join-Path $out 'FinalQA.exe'
if(Test-Path -LiteralPath $player){ throw 'Use a fresh output directory for this build' }
$log = Join-Path $out 'build.log'
$flags = @('-batchmode','-force-d3d11','-projectPath',('"'+$project+'"'),'-runTests','-testPlatform','StandaloneWindows64',
    '-testFilter','EllenQA.FinalJourneyTests.OriginalRoute_9034','-qaTestOutput',('"'+$player+'"'),'-logFile',('"'+$log+'"'))
Write-Output $log
try {
    $p = Start-Process -FilePath $Unity -WindowStyle Hidden -ArgumentList $flags -Wait -PassThru
    if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $player)) {
        Get-Content $log -Tail 25
        throw "Unity Test Framework build failed ($($p.ExitCode))"
    }
    $config = New-Item "$out/Config/EllenQA" -ItemType Directory -Force
    Copy-Item -LiteralPath "$repo/Config/RouteSpec.json" -Destination $config.FullName
} finally { Confirm-FinalKit }
. (Join-Path $PSScriptRoot 'FinalPlayer.ps1')
Register-FinalPlayer $project $out
