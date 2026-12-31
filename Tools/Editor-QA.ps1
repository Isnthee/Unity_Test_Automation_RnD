# The Editor owns Unity and runs TestRunnerApi. This helper only plans and verifies jobs.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProjectPath,
    [Parameter(Mandatory)] [ValidateSet('Plan','Collect')] [string]$Action,
    [Parameter(Mandatory)] [ValidatePattern('^\d{8}-\d{6}-\d{3}-[a-f0-9]{6}$')] [string]$BatchId,
    [ValidateSet('All','EditMode','Unit','Door','Gameplay','Zone4Input','Respawn','Force','Death',
                 'Box','Smoke','Music','Key1','AIStage','Retry','Zone4','Journey','Conditions','Basic')]
    [string]$Suite = 'All',
    [string]$Stage,
    [ValidateSet('Any','First','Return')] [string]$KeyPath = 'Any',
    [ValidateSet('0.5','1','2','4','Max')] [string]$Speed = '1',
    [switch]$NoAssist,
    [switch]$MonitorMusic
)

$ErrorActionPreference = 'Stop'
$ProjectPath = (Get-Item -LiteralPath $ProjectPath).FullName
$folder = Join-Path $ProjectPath "TestResults/$BatchId"
$summaryPath = Join-Path $folder 'summary.json'
if ($Action -eq 'Plan') {
    $options = @{
        ProjectPath=$ProjectPath; EditorBatchId=$BatchId; Suite=$Suite
        ShowGame=($Suite -notin 'EditMode','Unit'); MonitorMusic=$MonitorMusic
        Stage=$Stage; KeyPath=$KeyPath
    }
    # Match the launcher's ONNX defaults. Journey always uses the frozen
    # policy with no assists, and input replays keep their original timing.
    if ($Suite -in 'Music','Smoke','Basic' -or ($Suite -eq 'AIStage' -and $Stage -notin 'Zone2b','Zone4b')) {
        $options.Speed = $Speed
        if (!$NoAssist) {
            $options.Profile = 'Assisted'
            $options.RepeatActions = $true
            $options.ShotAssist = $true
            $options.StochasticRecovery = $true
        }
    }
    & "$PSScriptRoot/Run-QA.ps1" @options
    return
}

. "$PSScriptRoot/Collect-QA.ps1"

# Windows PowerShell 5.1 does not support ConvertFrom-Json -AsHashtable.
function ConvertTo-QARecord($Object) {
    $map = [ordered]@{}
    foreach ($p in $Object.PSObject.Properties) { $map[$p.Name] = $p.Value }
    return $map
}

$plan = Get-Content -LiteralPath "$folder/editor-plan.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$summary = ConvertTo-QARecord (Get-Content -LiteralPath $summaryPath -Raw -Encoding UTF8 | ConvertFrom-Json)
if ($summary.executionMode -cne 'UnityEditor' -or $summary.batchId -cne $BatchId -or $summary.suite -ne $Suite -or
    $plan.batchId -cne $BatchId -or $plan.suite -ne $Suite -or !$plan.jobs.Count -or $summary.verdict -ne 'RUNNING') {
    throw "Expected an open Unity Editor batch for $Suite at $folder"
}
$observed = @()
$seen = @{}
foreach ($job in $plan.jobs) {
    $name = $job.name
    if ($name -notmatch '^[A-Za-z0-9]+$' -or $seen[$name]) { throw "Invalid or duplicate editor job: $name" }
    $seen[$name] = $true
    $dir = Join-Path $folder $name
    $r = ConvertTo-QARecord (Get-Content -LiteralPath "$dir/run.json" -Raw -Encoding UTF8 | ConvertFrom-Json)
    $r.expectedCases = ConvertTo-QARecord $r.expectedCases
    $r.models = ConvertTo-QARecord $r.models
    if ($r.executionMode -cne 'UnityEditor' -or $r.runId -cne "$BatchId/$name" -or $r.test -cne $name -or
        $r.suite -ne $Suite -or ($r.expectedCases.Values -join '|') -cne ($job.tests -join '|') -or
        ($r.expectedCases.Keys -join '|') -cne ($job.ids -join '|')) {
        throw "Unexpected Editor run metadata for $name"
    }
    $problem = ''
    if (Test-Path -LiteralPath "$dir/editor-error.txt") {
        $problem = 'Editor: ' + (Get-Content -LiteralPath "$dir/editor-error.txt" -Encoding UTF8 -Raw)
    }
    if (Test-Path -LiteralPath "$dir/editor-started.flag") {
        $r.startedUtc = (Get-Item -LiteralPath "$dir/editor-started.flag").LastWriteTimeUtc.ToString('o')
    }
    if ($job.journey -and (Test-Path -LiteralPath "$dir/final.json")) {
        try {
            $final = Get-Content -LiteralPath "$dir/final.json" -Encoding UTF8 -Raw | ConvertFrom-Json
            $r.exitCode = $final.exit
            $r.exitCodeSource = 'Python'
        } catch { $problem += ' Invalid final.json' }
    }
    Complete-QAResult -Directory $dir -Record $r -LaunchError $problem -CollectFailureEvidence
    if (Test-Path -LiteralPath "$dir/Results.xml") {
        $r.endedUtc = (Get-Item -LiteralPath "$dir/Results.xml").LastWriteTimeUtc.ToString('o')
        Write-QAJson "$dir/run.json" $r
    }
    Add-QARunToSummary $summary $r
    $observed += @($r.cases | Where-Object { $_.source -eq 'FINAL_CHECK' -or $_.classification -notin 'SETUP','NOT_RUN' } | ForEach-Object { $_.caseId })
    Write-Output "$name $($r.verdict) $($r.issues -join ', ')"
}
Complete-QABatch $summary $observed $plan.attempts
$rows = @(Write-QACompletedSummary $summaryPath $summary)
if (!$rows.Count) {
    $rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $summaryPath | Where-Object { $_.caseId -in $summary.plannedIds })
}
$report = [ordered]@{
    batchId=$BatchId; suite=$summary.suite; verdict=$summary.verdict; cases=$rows
    pass=@($rows | Where-Object status -eq 'Pass').Count
    fail=@($rows | Where-Object status -eq 'Fail').Count
    blocked=@($rows | Where-Object status -eq 'Blocked').Count
    incomplete=@($rows | Where-Object status -eq 'Incomplete').Count
}
Write-QAJson "$folder/editor-results.json" $report
Write-Output "$Suite $($summary.verdict)  $summaryPath"
if ($summary.verdict -eq 'ERROR') { throw "Editor suite incomplete. See $summaryPath" }
