[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$RealTime,
    [Parameter(Mandatory)] [string]$FixedTime
)
$ErrorActionPreference = 'Stop'
function Read-FrameRun {
    param([string]$Directory, [bool]$Fixed)
    $run = Get-Content -LiteralPath "$Directory/run.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $trace = @(Get-Content -LiteralPath "$Directory/trace.jsonl" -Encoding UTF8 | ConvertFrom-Json)
    if ($run.test -ne 'Frame' -or $run.actualConfig -notlike 'profile=Replay model=none assists=off *' -or
        $run.xmlSha256 -ne (Get-FileHash -LiteralPath "$Directory/Results.xml").Hash -or $trace.Count -ne 110 -or
        ($run.arguments -match '-ellenFixedTime') -ne $Fixed -or $run.actualConfig -notmatch 'captureDeltaTime=(\S+) fixedDeltaTime=(\S+)') {
        throw "Not a complete frame experiment at $Directory"
    }
    $capture = [double]$Matches[1]
    $delta = [double]$Matches[2]
    if ($delta -le 0 -or ($Fixed -and $capture -ne $delta) -or (!$Fixed -and $capture -ne 0)) { throw 'Timing mismatch' }
    for ($i = 0; $i -lt $trace.Count; $i++) {
        $row = $trace[$i]
        if ($row.runId -ne $run.runId -or $row.caseId -ne 'DG-Frame' -or $row.action -ne ($i+1) -or
            $row.source -ne 'Frame' -or $row.model) { throw "Invalid sample at $i" }
    }
    [pscustomobject]@{run=$run; trace=$trace; delta=$delta}
}
$a = Read-FrameRun $RealTime $false
$b = Read-FrameRun $FixedTime $true
if ($a.delta -ne $b.delta -or $a.run.editor -ne $b.run.editor -or $a.run.system -ne $b.run.system) { throw 'Different environments' }
$peak = 0.0
$reads = 0
for ($i=0; $i -lt $a.trace.Count; ++$i) {
    $x = $a.trace[$i]
    $y = $b.trace[$i]
    foreach ($field in 'scene','stage','stageStep','nextX','nextDown','nextJump','nextMelee','nextGun') {
        if ($x.$field -ne $y.$field) { throw "Different input at action $($i+1) field $field" }
    }
    if ($x.readX -ne $y.readX -or $x.jumpHeld -ne $y.jumpHeld -or $x.jumpDown -ne $y.jumpDown) { $reads++ }
    $peak = [Math]::Max($peak,[Math]::Sqrt([Math]::Pow($x.x-$y.x,2)+[Math]::Pow($x.y-$y.y,2)))
}
[pscustomobject]@{
    realRun=$a.run.runId; fixedRun=$b.run.runId; identicalInputs=$a.trace.Count
    realFrames=$a.trace[-1].frame-$a.trace[0].frame+1; fixedFrames=$b.trace[-1].frame-$b.trace[0].frame+1
    differentReads=$reads; maxDistance=$peak; realVerdict=$a.run.verdict; fixedVerdict=$b.run.verdict
}
