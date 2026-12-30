# Offline tests for the failure archive. Run in Windows PowerShell 5.1 or pwsh.
$ErrorActionPreference = 'Stop'
$WarningPreference = 'Stop'
. "$PSScriptRoot/Collect-QA.ps1"
$root = Join-Path ([IO.Path]::GetTempPath()) ('QA-evidence-' + [guid]::NewGuid().ToString('N'))
function Assert-Evidence($Value, $Check) {
    if (!$Value) { throw "Failure evidence regression: $Check. See $root" }
    Write-Output "OK $Check"
}
function New-QAScreen([string]$Dir, [string]$Name) {
    $dest = [IO.Directory]::CreateDirectory("$Dir/Screens/$Name").FullName
    # Distinct byte markers, not rendered screenshots. The collector moves
    # files unchanged. The live Unity run verifies rendering independently.
    foreach ($file in 'failure.png','before.png','capture.txt','runtime.log') {
        [IO.File]::WriteAllText("$dest/$file","$Name $file")
    }
}
function Invoke-QASynthetic($Record, $Cases, [int]$Failures, [switch]$NoXml) {
    $dir = [IO.Directory]::CreateDirectory("$root/$($Record.test)").FullName
    $Record.runId = "synthetic/$($Record.test)"
    $Record.suite = 'Synthetic'
    Set-Content -LiteralPath "$dir/Editor.log" -Value 'diagnostic tail'
    if (!$NoXml) {
        $status = if ($Failures) { 'Failed' } else { 'Passed' }
        $total = $Record.expectedCases.Count
        $xml = "<test-run result='$status' passed='$($total-$Failures)' failed='$Failures' total='$total'>$Cases</test-run>"
        [IO.File]::WriteAllText("$dir/Results.xml",$xml)
    }
    Complete-QAResult -Directory $dir -Record $Record -CollectFailureEvidence
}

$two = [ordered]@{'PM-04.All'='Test.OK'; 'PM-04.NoKey1'='Test.Broken'}
$pass = '<test-case fullname="Test.OK" result="Passed"><output>ELLEN_QA DOOR do-not-copy</output></test-case>'
$fail = @'
<test-case fullname="Test.Broken" result="Failed" duration="1.25" end-time="2026-12-31 03:00:01Z">
  <failure><message>missing response</message><stack-trace>Example.cs:47</stack-trace></failure>
  <output>ELLEN_QA CONFIG sample
ELLEN_QA DOOR locked=False</output>
</test-case>
'@
foreach ($name in $two.Values) { New-QAScreen "$root/Door" $name }
$editor = [ordered]@{test='Door'; expectedCases=$two; platform='PlayMode'; executionMode='UnityEditor'}
Invoke-QASynthetic $editor ($pass+$fail) 1
$where = "$root/Failures/PM-04.NoKey1/Door"
$log = Get-Content -LiteralPath "$where/error.log" -Raw -Encoding UTF8
Assert-Evidence ($editor.verdict -eq 'FAIL' -and $log.Contains('Test.Broken') -and
    $log.Contains('missing response') -and $log.Contains('Example.cs:47') -and
    $log.Contains('locked=False') -and $log.Contains('Test.Broken runtime.log') -and
    $log.Contains('2026-12-31 03:00:01Z') -and !$log.Contains('do-not-copy')) 'isolated NUnit message, stack, timestamp, events and runtime errors'
Assert-Evidence (!(Test-Path -LiteralPath "$root/Door/Screens") -and !(Test-Path -LiteralPath "$root/Failures/PM-04.All") -and
    (Get-Content -LiteralPath "$where/failure.png" -Raw) -ceq 'Test.Broken failure.png' -and
    (Get-Content -LiteralPath "$where/before.png" -Raw) -ceq 'Test.Broken before.png') 'images mapped by fullname and no pass leftovers'

foreach ($job in 'Box1','Box2') {
    $box = [ordered]@{test=$job; platform='PlayMode'; expectedCases=@{'TC-BOX-001'='Test.Broken'}; exitCode=2}
    New-QAScreen "$root/$job" 'Test.Broken'
    Set-Content -LiteralPath "$root/$job/trace.jsonl" -Value '{}'
    Invoke-QASynthetic $box $fail 1
    Assert-Evidence ($box.verdict -eq 'FAIL' -and (Test-Path -LiteralPath "$root/Failures/TC-BOX-001/$job/error.log")) "$job separate attempt"
}
$edit = [ordered]@{test='Unit'; platform='EditMode'; expectedCases=@{'UT-06'='Test.Broken'}; exitCode=2}
Invoke-QASynthetic $edit $fail 1
$info = Get-Content -LiteralPath "$root/Failures/UT-06/Unit/error.log" -Raw -Encoding UTF8
Assert-Evidence ($info.Contains('Not applicable (EditMode)') -and $info.Contains('Example.cs:47')) 'EditMode log without pictures'

$blocked = [ordered]@{test='Setup'; platform='EditMode'; expectedCases=@{'UT-02'='Test.Broken'}; exitCode=2}
Invoke-QASynthetic $blocked $fail.Replace('missing response','SETUP failure') 1
Assert-Evidence ($blocked.verdict -eq 'ERROR' -and !(Test-Path -LiteralPath "$root/Failures/UT-02") -and
    (Test-Path -LiteralPath "$root/Diagnostics/Setup/UT-02/error.log")) 'setup isolated from failed assertions'

$missing = [ordered]@{test='Smoke'; platform='PlayMode'; expectedCases=@{'PM-01'='Test.Broken'}; exitCode=3}
New-QAScreen "$root/Smoke" 'Test.Broken'
Invoke-QASynthetic $missing '' 0 -NoXml
Assert-Evidence ($missing.verdict -eq 'ERROR' -and !(Test-Path -LiteralPath "$root/Failures/PM-01") -and
    (Test-Path -LiteralPath "$root/Diagnostics/Smoke/PM-01/failure.png") -and
    (Get-Content "$root/Diagnostics/Smoke/error.log" -Raw).Contains('diagnostic tail') -and
    !(Test-Path -LiteralPath "$root/Smoke/Screens")) 'missing XML isolated and runtime evidence preserved'

$journey = [ordered]@{test='Journey'; runId='synthetic/Journey'; platform='PlayMode'; seed=46
    verdict='FAIL'; expectedCases=@{'E2E-01'='Test.Broken'}; issues=@()
    cases=@([ordered]@{caseId='E2E-01'; result='Failed'; classification='RUN_FAIL'})}
New-QAScreen "$root/Journey/Frozen/46" 'Test.Broken'
. "$PSScriptRoot/FailureEvidence.ps1"
Save-QAFailureEvidence "$root/Journey" $journey ([xml]"<test-suite>$fail</test-suite>")
Assert-Evidence ((Test-Path -LiteralPath "$root/Failures/E2E-01/Journey/failure.png") -and
    !(Test-Path -LiteralPath "$root/Journey/Frozen/46/Screens")) 'standalone signed model seed folder'
Write-Output "Synthetic evidence: $root"
