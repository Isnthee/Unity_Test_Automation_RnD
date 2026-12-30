# Exercise the comparator with generated traces, without Unity or a recorded play session.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$compare = Join-Path $PSScriptRoot 'Compare-Frames.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('QA-Frames-' + [guid]::NewGuid().ToString('N'))
$normal = Join-Path $root 'Normal'
$fixed = Join-Path $root 'Fixed'

function New-FrameSample([string]$Directory, [switch]$FixedTime) {
    [void][IO.Directory]::CreateDirectory($Directory)
    $capture = if ($FixedTime) { '0.02' } else { '0' }
    $stride = if ($FixedTime) { 1 } else { 2 }
    $xml = Join-Path $Directory 'Results.xml'
    Set-Content -LiteralPath $xml -Encoding UTF8 -Value '<test-run name="Synthetic frame sample" result="Passed"/>'
    $run = @{
        runId = 'sample-' + (Split-Path -Leaf $Directory)
        test = 'Frame'; editor = 'sample'; system = 'sample'; verdict = 'PASS'
        actualConfig = "profile=Replay model=none assists=off captureDeltaTime=$capture fixedDeltaTime=0.02"
        arguments = if ($FixedTime) { '-ellenFixedTime' } else { '' }
        xmlSha256 = (Get-FileHash -LiteralPath $xml).Hash
    }
    $run | ConvertTo-Json | Set-Content -LiteralPath "$Directory/run.json" -Encoding UTF8
    foreach ($i in 1..110) {
        [pscustomobject]@{
            runId=$run.runId; caseId='DG-Frame'; source='Frame'; model=$null
            action=$i; frame=$i*$stride; scene='Sample'; stage=0; stageStep=$i
            nextX=1; nextDown=$false; nextJump=($i -eq 40); nextMelee=$false; nextGun=$false
            readX=1; jumpHeld=($i -eq 40); jumpDown=($i -eq 40); x=$i; y=0
        }
    }
}
function Write-FrameTrace([string]$Directory, $Rows) {
    $Rows | ForEach-Object { $_ | ConvertTo-Json -Compress } |
        Set-Content -LiteralPath "$Directory/trace.jsonl" -Encoding UTF8
}

try {
    Write-FrameTrace $normal (New-FrameSample $normal)
    $rows = New-FrameSample $fixed -FixedTime
    Write-FrameTrace $fixed $rows
    $same = & $compare -RealTime $normal -FixedTime $fixed
    if ($same.identicalInputs -ne 110 -or $same.differentReads -ne 0 -or $same.maxDistance -ne 0 -or
        $same.realFrames -ne 219 -or $same.fixedFrames -ne 110) { throw 'Identical inputs did not match' }
    Write-Output 'OK identical actions at different frame rates'

    # Keep the requested inputs identical, but simulate a missed jump and a shifted position.
    $rows[39].jumpDown = $false
    $rows[39].x += 3
    $rows[39].y += 4
    Write-FrameTrace $fixed $rows
    $changed = & $compare -RealTime $normal -FixedTime $fixed
    if ($changed.differentReads -ne 1 -or $changed.maxDistance -ne 5) { throw 'Missed read or position mismatch' }
    Write-Output 'OK one input read mismatch and position offset'

    $rows[39].nextJump = $false
    Write-FrameTrace $fixed $rows
    try {
        $null = & $compare -RealTime $normal -FixedTime $fixed
        throw 'Different requested inputs were accepted'
    } catch {
        if ($_.Exception.Message -ne 'Different input at action 40 field nextJump') { throw }
    }
    Write-Output 'OK different requested inputs rejected'
} finally {
    foreach ($dir in $normal,$fixed) {
        if (![IO.Directory]::Exists($dir)) { continue }
        foreach ($file in 'Results.xml','run.json','trace.jsonl') {
            [IO.File]::Delete((Join-Path $dir $file))
        }
        [IO.Directory]::Delete($dir)
    }
    if ([IO.Directory]::Exists($root)) { [IO.Directory]::Delete($root) }
}
