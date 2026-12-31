# Run each main scenario in a fresh Unity process. Never reuse a previous result.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectPath,
    [ValidateRange(1,100)][int]$Rounds = 5,
    [ValidateSet('0.5','1','2','4','Max')][string]$Speed = '1',
    [switch]$LegacyJourney,
    [switch]$RouteAssist,
    [switch]$ShowGame,
    [string]$Unity
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Collect-QA.ps1')
. (Join-Path $PSScriptRoot 'JourneyTiming.ps1')
$runner = Join-Path $PSScriptRoot 'Run-QA.ps1'
$project = (Get-Item -LiteralPath $ProjectPath).FullName
$options = @{
    ProjectPath=$project; Suite='Journey'; Speed=$Speed
    RouteAssist=[bool]$RouteAssist; ShowGame=[bool]$ShowGame
}
if ($LegacyJourney) {
    $options += @{ LegacyJourney=$true; Profile='Assisted'; RepeatActions=$true; ShotAssist=$true; StochasticRecovery=$true }
}
if ($Unity) { $options.Unity = $Unity }
$null = & $runner @options -PlanOnly
$series = 'Journey-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,6)
$output = Join-Path $project "TestResults/$series.json"
$report = [ordered]@{rounds=$Rounds; speed=$Speed; showGame=[bool]$ShowGame; routeAssist=[bool]$RouteAssist
    runs=@(); passed=0; failed=0; errors=0; complete=$false; percent=$null}
$report.model = if ($LegacyJourney) { 'Legacy ONNX' } else { 'best-9034.pt' }
for ($i=1; $i -le $Rounds; $i++) {
    $batch = $null
    $errorMessage = $null
    try {
        & $runner @options | ForEach-Object {
            if ($_ -match '^Journey RUNNING\s+.*[\\/](\d{8}-\d{6}-\d{3}-[a-f0-9]{6})[\\/]summary\.json$') {
                $batch=$Matches[1]
            }
            Write-Output "$i/$Rounds $_"
        }
    } catch { $errorMessage=$_.Exception.Message }
    if (!$batch) { throw "Could not start round $i. $errorMessage" }
    $dir=Join-Path $project "TestResults/$batch"
    $summary=Get-Content -LiteralPath "$dir/summary.json" -Encoding UTF8 -Raw | ConvertFrom-Json
    if ($summary.verdict -notin 'PASS','FAIL','INCOMPLETE') {
        $report.errors++
        $report.runs += [ordered]@{batch=$batch; result='ERROR'; message=$errorMessage}
        Write-QAJson $output $report
        throw "Round $i incomplete. Review $output and $dir before measuring again. $errorMessage"
    }
    $run=Get-Content -LiteralPath "$dir/Journey/run.json" -Encoding UTF8 -Raw | ConvertFrom-Json
    $case=@($run.cases)[0]
    $expectedFixture = if ($LegacyJourney) { 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages' } else { 'EllenQA.FinalJourneyTests.OriginalRoute_9034' }
    # Only the NUnit E2E result measures completion. A failed gameplay check
    # or an unobserved branch can coexist with a successful full journey.
    $outcome = if ($case.result -ceq 'Passed') { 'PASS' } else { 'FAIL' }
    if ((!$LegacyJourney -and $summary.journeyModel -ne 'best-9034.pt') -or $run.runId -ne "$batch/Journey" -or $case.caseId -ne 'E2E-01' -or
        $run.expectedCases.'E2E-01' -cne $expectedFixture -or ($case.result -cne 'Passed' -and $case.result -cnotlike 'Failed*') -or
        $summary.runs.Count -ne 1 -or $summary.runs[0].result -ne $run.verdict -or $run.unityResult -notlike "$($case.result)*" -or
        ($LegacyJourney -and $summary.verdict -ne $outcome) -or
        (!$LegacyJourney -and (!$run.journeyChecksRequired -or $summary.runs[0].caseStatuses.'E2E-01' -ne $outcome)) -or
        [bool]$summary.routeAssist -ne [bool]$RouteAssist) {
        throw "Inconsistent results in $dir"
    }
    $clock = Get-QAJourneyTiming "$dir/Journey" $run
    if ($outcome -eq 'PASS') { $report.passed++ } else { $report.failed++ }
    $report.runs += [ordered]@{ batch=$batch; result=$outcome; batchVerdict=$summary.verdict; recoveries=$run.recoveries
        resumed=$run.resumed; seconds=$case.duration; testSeconds=$clock.testSeconds; playSeconds=$clock.playSeconds
        reason=(([string]$case.message).Trim() -split '\r?\n',2)[0] }
    if ($i -eq $Rounds) {
        $report.complete = $true
        $report.percent = [math]::Round(100.0 * $report.passed / $Rounds, 2)
    }
    Write-QAJson $output $report
}
Write-Output "Journey complete $($report.passed)/$Rounds ($($report.percent)%)  $output"
