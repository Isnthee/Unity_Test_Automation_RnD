# Read-only verification of an existing All run. Never launch Unity or publish to Qase.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$SummaryPath)
$ErrorActionPreference = 'Stop'
$SummaryPath = (Get-Item -LiteralPath $SummaryPath).FullName
$root = Split-Path -Parent $SummaryPath
function Read-EditorJson([string]$File) { Get-Content -LiteralPath $File -Encoding UTF8 -Raw | ConvertFrom-Json }
function Assert-EditorRun($Ok, [string]$Check) { if (!$Ok) { throw "Editor evidence check failed: $Check" } }

$batch = Read-EditorJson $SummaryPath
$plan = Read-EditorJson "$root/editor-plan.json"
$view = Read-EditorJson "$root/editor-results.json"
$catalog = Read-EditorJson "$PSScriptRoot/../Config/CaseCatalog.json"
$ids = @($catalog.PSObject.Properties.Name | Where-Object { $_ -notlike 'DG-*' })
Assert-EditorRun ($batch.suite -ceq 'All' -and $batch.executionMode -ceq 'UnityEditor' -and
    $batch.verdict -cin 'PASS','FAIL' -and $batch.runs.Count -eq 23 -and $batch.expectedAttempts -eq 60 -and
    $batch.observedAttempts -eq 60 -and !$batch.missingIds.Count -and $ids.Count -eq 57 -and
    $batch.journeyModel -ceq 'best-9034.pt') 'completed All batch'
Assert-EditorRun ($plan.batchId -ceq $batch.batchId -and $plan.suite -ceq 'All' -and $plan.jobs.Count -eq 23 -and
    $plan.count -eq 57 -and $plan.attempts -eq 60 -and $view.batchId -ceq $batch.batchId -and
    $view.verdict -ceq $batch.verdict -and !$view.blocked -and !$view.incomplete) 'plan and Editor totals'

$counts = @{EditMode=0; PlayMode=0}
$seen = @{}
foreach ($job in $plan.jobs) {
    $name = $job.name
    Assert-EditorRun ($name -cmatch '^[a-zA-Z0-9]+$' -and !$seen[$name]) "unique job $name"
    $seen[$name] = $true
    $dir = Join-Path $root $name
    $r = Read-EditorJson "$dir/run.json"
    $entry = @($batch.runs | Where-Object runId -ceq $r.runId)
    $mode = if ($name -ceq 'EditMode') { 'EditMode' } else { 'PlayMode' }
    Assert-EditorRun ($r.executionMode -ceq 'UnityEditor' -and $r.platform -ceq $mode -and $r.test -ceq $name -and
        $r.runId -ceq "$($batch.batchId)/$name" -and $r.verdict -cin 'PASS','FAIL' -and !$r.issues.Count -and
        $entry.Count -eq 1 -and $entry[0].passed -eq $r.passed -and $entry[0].failed -eq $r.failed -and
        $entry[0].result -ceq $r.verdict -and $entry[0].report -ceq "$name/run.json" -and
        $job.edit -eq ($mode -eq 'EditMode') -and $job.journey -eq ($name -ceq 'Journey') -and
        $r.arguments -ceq ($job.args -join ' ') -and $r.arguments -notmatch 'Standalone|FinalQA\.exe' -and
        (Test-Path -LiteralPath "$dir/editor-started.flag") -and (Test-Path -LiteralPath "$dir/editor-finished.flag") -and
        !(Test-Path -LiteralPath "$dir/editor-error.txt") -and
        (Get-Content -LiteralPath "$dir/Editor.log" -Encoding UTF8 -First 1) -ceq "EDITOR_QA $name") "$name Editor provenance"
    $xml = [xml]::new()
    $xml.XmlResolver = $null
    $xml.Load("$dir/Results.xml")
    $run = $xml.DocumentElement
    $tests = @($run.SelectNodes('.//test-case'))
    $assemblies = @($run.SelectNodes('.//test-suite[@type="Assembly"]'))
    Assert-EditorRun ($run.PSBase.Name -ceq 'test-run' -and $run.result -ceq $r.unityResult -and
        $assemblies.Count -eq 1 -and $assemblies[0].fullname.Replace('\','/') -clike "*/Library/ScriptAssemblies/EllenQA.$mode.dll" -and
        $r.xmlSha256 -eq (Get-FileHash -LiteralPath "$dir/Results.xml").Hash -and
        [int]$run.skipped -eq 0 -and [int]$run.inconclusive -eq 0 -and [int]$run.total -eq $tests.Count -and
        $tests.Count -eq $job.tests.Count -and $tests.Count -eq $r.cases.Count -and
        $tests.Count -eq [int]$run.passed + [int]$run.failed -and [int]$run.passed -eq $r.passed -and
        [int]$run.failed -eq $r.failed -and ($r.verdict -eq 'PASS') -eq ($r.failed -eq 0) -and
        !($tests | Where-Object { $_.result -cnotin 'Passed','Failed' }) -and
        !(Compare-Object $job.tests $tests.fullname -CaseSensitive) -and
        !(Compare-Object $job.ids $r.cases.caseId -CaseSensitive)) "$name NUnit XML"
    $counts[$mode] += $tests.Count
    if ($job.journey) {
        $final = Read-EditorJson "$dir/final.json"
        Assert-EditorRun ($final.host -ceq 'UnityEditor' -and $r.exitCodeSource -ceq 'Python' -and
            $job.ids[0] -ceq 'E2E-01' -and $job.seed -eq $final.seed -and $r.playbackSpeed -eq '1' -and
            $r.arguments -ceq "-zeroSeed $($job.seed) -ellenShowGame") 'unassisted Editor Journey'
        # Recheck model identity, terminal observations, actions, gates and BGM from the raw log.
        . "$PSScriptRoot/Collect-QA.ps1"
        $check = @{}
        foreach ($field in $r.PSObject.Properties) { $check[$field.Name] = $field.Value }
        $check.expectedCases = @{'E2E-01'=$r.expectedCases.'E2E-01'}
        $check.models = @{'best-9034.pt'=$r.models.'best-9034.pt'}
        $null = Read-QAFinalJourney -Directory $dir -Record $check -Status $tests[0].result
    }
}
Assert-EditorRun ($counts.EditMode -eq 26 -and $counts.PlayMode -eq 34 -and $seen.Journey) '26 EditMode + 34 PlayMode'

# The Excel reader verifies each case against its XML and rechecks evidence hashes.
$rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $SummaryPath)
$preview = & "$PSScriptRoot/Publish-Qase.ps1" -SummaryPath $SummaryPath -Preview | ConvertFrom-Json
foreach ($set in @($batch.plannedIds,$batch.observedIds,$view.cases.caseId,$rows.caseId,$preview.cases.key)) {
    Assert-EditorRun (!(Compare-Object $ids $set -CaseSensitive)) '57 catalog IDs'
}
foreach ($row in $rows) {
    $id = $row.caseId
    $ui = $view.cases | Where-Object caseId -ceq $id
    $item = $preview.cases | Where-Object key -ceq $id
    $ms = [math]::Round($row.seconds * 1000,[MidpointRounding]::AwayFromZero)
    Assert-EditorRun ($row.status -cin 'Pass','Fail' -and $ui.status -ceq $row.status -and
        $ui.seconds -eq $row.seconds -and $item.time_ms -eq $ms -and $item.status -eq ($row.status+'ed') -and
        $ui.attempts.Count -eq $row.attempts.Count) "$id Editor, Excel and Qase preview"
    if ($id -eq 'PM-03') { Assert-EditorRun (($row.attempts.test -join ',') -ceq 'KeyFirst,KeyReturn') 'both Key1 paths' }
    elseif ($id -eq 'TC-BOX-001') { Assert-EditorRun (($row.attempts.test -join ',') -ceq 'Box1,Box2,Box3') 'three box replays' }
    else { Assert-EditorRun ($row.attempts.Count -eq 1) "$id attempts" }
}
Assert-EditorRun ($preview.passed -eq $view.pass -and $preview.failed -eq $view.fail -and
    $preview.attempts -eq 60 -and $view.pass + $view.fail -eq 57) 'case totals'
Write-Output "VERIFIED $($batch.batchId) | 23 jobs, 26 EditMode + 34 PlayMode | 57 TC: $($view.pass) Pass, $($view.fail) Fail | Journey $($final.utf) | Qase preview only"
