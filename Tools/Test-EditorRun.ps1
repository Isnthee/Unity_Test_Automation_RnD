# Read-only verification of All, Journey or Conditions. Never launch Unity or publish to Qase.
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
. "$PSScriptRoot/Collect-QA.ps1"
$shared = [bool]$batch.journeyChecks
$journeyOnly = $batch.suite -ceq 'Journey'
$conditionsOnly = $batch.suite -ceq 'Conditions'
$oldShared = $batch.journeyChecks.Count -eq 12
$split = $batch.journeyChecks.Count -eq 8 -or $conditionsOnly
$jobs = if ($oldShared) { 10 } elseif ($split) { 15 } else { 23 }
$attempts = if ($oldShared) { 59 } else { 60 }
$playCount = if ($oldShared) { 21 } elseif ($split) { 26 } else { 34 }
$editCount = 26
Assert-EditorRun ($ids.Count -eq 57) '57 catalog IDs'
if ($shared) {
    $expected = if ($oldShared) { Get-QALegacyJourneyCheckIds } else { Get-QAJourneyCheckIds }
    Assert-EditorRun (!$conditionsOnly -and !(Compare-Object $expected $batch.journeyChecks -CaseSensitive)) 'shared checks'
}
if ($split -and !$journeyOnly) {
    Assert-EditorRun ($batch.independentCases -and
        !(Compare-Object (Get-QAConditionIds) $batch.independentCases -CaseSensitive)) 'independent case IDs'
}
if ($journeyOnly) {
    $ids = @('E2E-01') + @($batch.journeyChecks | Where-Object { $_ })
    $jobs = $playCount = 1
    $editCount = 0
    $attempts = $ids.Count
} elseif ($conditionsOnly) {
    $ids = @(Get-QAConditionIds)
    $jobs = $playCount = $attempts = 5
    $editCount = 0
}
Assert-EditorRun (($batch.suite -ceq 'All' -or $journeyOnly -or $conditionsOnly) -and $batch.executionMode -ceq 'UnityEditor' -and
    $batch.verdict -cin 'PASS','FAIL','INCOMPLETE' -and $batch.runs.Count -eq $jobs -and $batch.expectedAttempts -eq $attempts -and
    $batch.observedAttempts -eq $attempts -and !$batch.missingIds.Count -and
    ($conditionsOnly -or $batch.journeyModel -ceq 'best-9034.pt')) 'completed Editor batch'
Assert-EditorRun ($plan.batchId -ceq $batch.batchId -and $plan.suite -ceq $batch.suite -and $plan.jobs.Count -eq $jobs -and
    $plan.count -eq $ids.Count -and $plan.attempts -eq $attempts -and $view.batchId -ceq $batch.batchId -and
    $view.verdict -ceq $batch.verdict -and ($shared -or (!$view.blocked -and !$view.incomplete))) 'plan and Editor totals'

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
    $xmlCases = @($r.cases | Where-Object { $_.source -ne 'FINAL_CHECK' })
    $observations = @($r.cases | Where-Object { $_.source -eq 'FINAL_CHECK' })
    $failedObservations = @($observations | Where-Object { $_.classification -in 'SETUP','ASSERTION_FAILED' })
    if ($shared -and $job.journey) {
        Assert-EditorRun ($r.journeyChecksRequired -and $observations.Count -eq $batch.journeyChecks.Count -and
            !(Compare-Object $batch.journeyChecks $observations.caseId -CaseSensitive)) 'shared case identities'
        $journeyStatuses = $entry[0].caseStatuses
    } else { Assert-EditorRun (!$observations.Count) "$name unexpected shared checks" }
    Assert-EditorRun ($run.PSBase.Name -ceq 'test-run' -and $run.result -ceq $r.unityResult -and
        $assemblies.Count -eq 1 -and $assemblies[0].fullname.Replace('\','/') -clike "*/Library/ScriptAssemblies/EllenQA.$mode.dll" -and
        $r.xmlSha256 -eq (Get-FileHash -LiteralPath "$dir/Results.xml").Hash -and
        [int]$run.skipped -eq 0 -and [int]$run.inconclusive -eq 0 -and [int]$run.total -eq $tests.Count -and
        $tests.Count -eq $job.tests.Count -and $tests.Count -eq $xmlCases.Count -and
        $tests.Count -eq [int]$run.passed + [int]$run.failed -and [int]$run.passed -eq $r.passed -and
        [int]$run.failed -eq $r.failed -and ($r.verdict -eq 'PASS') -eq ($r.failed -eq 0 -and !$failedObservations.Count) -and
        !($tests | Where-Object { $_.result -cnotin 'Passed','Failed' }) -and
        !(Compare-Object $job.tests $tests.fullname -CaseSensitive) -and
        !(Compare-Object $job.ids $xmlCases.caseId -CaseSensitive)) "$name NUnit XML"
    $counts[$mode] += $tests.Count
    if ($split -and $name -ceq 'Zone4b') {
        Assert-EditorRun ($job.args -ccontains '-ellenPlatformCheck') 'independent platform ride'
    }
    if ($batch.conditionInput -ceq 'Keyboard' -and $job.ids[0] -cin (Get-QAConditionIds)) {
        Assert-EditorRun ($job.args -ccontains '-ellenConditions' -and !@($r.models.PSObject.Properties).Count -and
            $r.actualConfig -clike 'profile=Replay model=none assists=off *' -and
            $r.arguments -notmatch 'Assist|RepeatActions|StochasticRecovery|FixedTime|Speed') "$name keyboard-only PlayMode"
    }
    if ($job.journey) {
        $final = Read-EditorJson "$dir/final.json"
        Assert-EditorRun ($final.host -ceq 'UnityEditor' -and $r.exitCodeSource -ceq 'Python' -and
            $job.ids[0] -ceq 'E2E-01' -and $job.seed -eq $final.seed -and $r.playbackSpeed -eq '1' -and
            $r.arguments -ceq "-zeroSeed $($job.seed) -ellenShowGame") 'unassisted Editor Journey'
        # Recheck model identity, terminal observations, actions, gates and BGM from the raw log.
        $check = @{}
        foreach ($field in $r.PSObject.Properties) { $check[$field.Name] = $field.Value }
        $check.expectedCases = @{'E2E-01'=$r.expectedCases.'E2E-01'}
        $check.models = @{'best-9034.pt'=$r.models.'best-9034.pt'}
        $null = Read-QAFinalJourney -Directory $dir -Record $check -Status $tests[0].result
    }
}
Assert-EditorRun ($counts.EditMode -eq $editCount -and $counts.PlayMode -eq $playCount -and
    [bool]$seen.Journey -eq (!$conditionsOnly)) 'NUnit mode totals'

# The Excel reader verifies each case against its XML and rechecks evidence hashes.
$rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $SummaryPath | Where-Object { $_.caseId -in $ids })
$preview = & "$PSScriptRoot/Publish-Qase.ps1" -SummaryPath $SummaryPath -Preview | ConvertFrom-Json
foreach ($set in @($batch.plannedIds,$batch.observedIds,$view.cases.caseId,$rows.caseId,$preview.cases.key)) {
    Assert-EditorRun (!(Compare-Object $ids $set -CaseSensitive)) 'planned catalog IDs'
}
$states = @{ Pass='passed'; Fail='failed'; Blocked='blocked'; Incomplete='skipped' }
foreach ($row in $rows) {
    $id = $row.caseId
    $ui = $view.cases | Where-Object caseId -ceq $id
    $item = $preview.cases | Where-Object key -ceq $id
    $ms = [math]::Round($row.seconds * 1000,[MidpointRounding]::AwayFromZero)
    # Windows PowerShell can read a JSON duration as Decimal but sum the
    # same XML timings as Double. Compare in the accumulator's numeric type.
    Assert-EditorRun ($states.ContainsKey($row.status) -and $ui.status -ceq $row.status -and
        (!$split -or $batch.caseStatuses.$id -ceq $row.status) -and
        $null -ne $ui.seconds -and $null -ne $row.seconds -and [double]$ui.seconds -eq [double]$row.seconds -and
        $item.time_ms -eq $ms -and $item.status -eq $states[$row.status] -and
        $ui.attempts.Count -eq $row.attempts.Count) "$id Editor, Excel and Qase preview"
    if ($shared -and $id -in $batch.journeyChecks) {
        Assert-EditorRun ($row.attempts.Count -eq 1 -and $row.attempts[0].source -ceq 'FINAL_CHECK' -and
            $row.attempts[0].test -ceq 'Journey' -and $row.seconds -eq 0 -and $journeyStatuses.$id -ceq $row.status) "$id shared check"
    }
    elseif ($id -eq 'PM-03') { Assert-EditorRun (($row.attempts.test -join ',') -ceq 'KeyFirst,KeyReturn') 'both Key1 paths' }
    elseif ($id -eq 'TC-BOX-001') { Assert-EditorRun (($row.attempts.test -join ',') -ceq 'Box1,Box2,Box3') 'three box replays' }
    else { Assert-EditorRun ($row.attempts.Count -eq 1) "$id attempts" }
}
Assert-EditorRun ($preview.passed -eq $view.pass -and $preview.failed -eq $view.fail -and
    $preview.blocked -eq $view.blocked -and $preview.skipped -eq $view.incomplete -and
    $preview.attempts -eq $attempts -and $preview.nunit -eq $editCount+$playCount -and
    $view.pass + $view.fail + $view.blocked + $view.incomplete -eq $ids.Count) 'case totals'
$journeyNote = if (!$conditionsOnly) { "Journey $($final.utf) | " } else { '' }
Write-Output "VERIFIED $($batch.batchId) | $jobs jobs, $editCount EditMode + $playCount PlayMode | $($ids.Count) TC: $($view.pass) Pass, $($view.fail) Fail, $($view.blocked) Blocked, $($view.incomplete) Incomplete | ${journeyNote}Qase preview only"
