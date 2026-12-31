[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProjectPath,
    [ValidateSet('Unit','EditMode','Gameplay','Zone4','Zone4Input','Retry','Smoke','Journey','Conditions','Key1','Fault','Recovery','Basic','All','Demo','AIStage','Box','Door','Music','Respawn','Force','Death','Frame','Gap','GapEarly','GapLate','Exit','ExitRun','ExitPulse')]
    [string]$Suite = 'Basic',
    [string]$Stage,
    [switch]$FromZone4b,
    [ValidateSet('Any','First','Return')]
    [string]$KeyPath = 'Any',
    [ValidateRange(1,10)] [int]$Rounds = 3,
    [ValidateSet('Baseline','Assisted','Replay')]
    [string]$Profile = 'Baseline',
    [switch]$ShotAssist,
    [switch]$StochasticRecovery,
    [switch]$RepeatActions,
    [switch]$RouteAssist,
    [switch]$LegacyJourney,
    [switch]$FixedTime,
    [ValidateSet('0.5','1','2','4','Max')]
    [string]$Speed,
    [switch]$MonitorMusic,
    [switch]$ShowGame,
    [switch]$PlanOnly,
    [ValidatePattern('^\d{8}-\d{6}-\d{3}-[a-f0-9]{6}$')]
    [string]$EditorBatchId,
    [string]$Unity = (Join-Path $env:ProgramFiles "Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe")
)

$ErrorActionPreference = 'Stop'
$ProjectPath = $ProjectPath.Trim().Trim('"')
$Unity = $Unity.Trim().Trim('"')
if (!$ProjectPath -or !(Test-Path -LiteralPath $ProjectPath -PathType Container)) {
    throw "Project folder not found. Set -ProjectPath to the folder containing Assets, Packages and ProjectSettings."
}
$ProjectPath = (Get-Item -LiteralPath $ProjectPath).FullName
foreach ($required in 'ProjectSettings/ProjectVersion.txt','Assets/Tests/EditMode/EllenQA.EditMode.asmdef','Config/EllenQA/CaseCatalog.json') {
    if (!(Test-Path -LiteralPath (Join-Path $ProjectPath $required) -PathType Leaf)) { throw "Missing $required. Check -ProjectPath and run Tools/Install.ps1 first." }
}
if ($PSBoundParameters.ContainsKey('Rounds') -and $Suite -ne 'Box') { throw 'Rounds requires Box.' }
if ($LegacyJourney -and $Suite -notin 'Journey','All') { throw 'LegacyJourney requires Journey or All.' }
$finalJourney = !$LegacyJourney -and $Suite -in 'Journey','All'
$independent = $Suite -eq 'Conditions' -or ($finalJourney -and $Suite -eq 'All')
$conditionJobs = @('Zone4b','Zone2b','Retry','KeyFirst','KeyReturn')
$conditionFlags = @('-ellenConditions')
$conditionOnly = $Suite -in 'Conditions','Key1','Fault','Recovery','Demo','Retry','Zone4' -or
    ($Suite -eq 'AIStage' -and $Stage -in 'Zone2b','Zone4b')
if ($conditionOnly -and ($Profile -eq 'Assisted' -or $ShotAssist -or $RepeatActions -or $StochasticRecovery -or
    $RouteAssist -or $FixedTime -or ($Speed -and $Speed -ne '1'))) {
    throw 'Independent tests use keyboard input at 1x. Remove model, assist and timing options.'
}
if ($finalJourney -and ($RouteAssist -or $Profile -ne 'Baseline' -or $ShotAssist -or $StochasticRecovery -or
        $RepeatActions -or $FixedTime -or ($Speed -and $Speed -ne '1'))) {
    throw 'Journey and All have fixed test profiles at 1x. Choose an individual ONNX test to change options.'
}
if ($finalJourney -or $conditionOnly) { $Speed = '1' }
elseif ($Speed) {
    if ($Suite -notin 'Journey','Smoke','Basic','All','AIStage','Music') {
        throw 'Speed requires a model-driven test. Keyboard replays and EditMode retain their normal timing.'
    }
    if (!(Test-Path -LiteralPath "$ProjectPath/Assets/AIAutomation/PlaybackPacing.cs" -PathType Leaf)) {
        throw 'Speed requires PlaybackPacing.cs. Run Tools/Install.ps1 for this project first.'
    }
    if ($Speed -eq 'Max') { $Speed = 'Max' }
    $FixedTime = $true
}
if ($conditionOnly) { $Profile = 'Replay' }
elseif ($Suite -in 'Gameplay','Zone4Input','Box','Frame','Force','Death','Respawn','Gap','GapEarly','GapLate','Exit','ExitRun','ExitPulse') {
    if ($PSBoundParameters.ContainsKey('Profile') -and $Profile -ne 'Replay') { throw "$Suite requires Replay." }
    $Profile = 'Replay'
    if ($FixedTime -and $Suite -in 'Gameplay','Zone4Input','Box','Force','Death','Respawn') { throw "$Suite uses real time." }
} elseif ($Profile -eq 'Replay') { throw 'Replay requires a keyboard replay suite.' }
if ($MonitorMusic -and $Suite -notin 'Music','All') { throw 'MonitorMusic requires Music or All.' }
if ($ShowGame -and $Suite -in 'Unit','EditMode') { throw 'ShowGame requires a suite with PlayMode tests.' }
if ($ShowGame -and $Suite -in 'Fault','Demo') { throw 'Fault injection requires batch mode. Run this suite without -ShowGame.' }
if ($ShowGame -and !(Test-Path -LiteralPath "$ProjectPath/Assets/Tests/PlayMode/GameViewSetup.cs" -PathType Leaf)) {
    throw 'ShowGame requires GameViewSetup.cs. Run Tools/Install.ps1 for this project first.'
}
if ($Stage -and $Suite -ne 'AIStage') { throw 'Use -Stage with -Suite AIStage.' }
if ($FromZone4b -and ($Suite -ne 'AIStage' -or $Stage -ne 'Zone4c')) { throw 'FromZone4b requires AIStage -Stage Zone4c.' }
if ($KeyPath -ne 'Any' -and $Suite -notin 'Key1','Fault','Recovery','Demo') { throw 'KeyPath requires PM-03.' }
. (Join-Path $PSScriptRoot 'Collect-QA.ps1')
if ($RouteAssist -and ($Suite -notin 'Journey','All' -or $Profile -ne 'Assisted' -or !$RepeatActions)) {
    throw 'RouteAssist requires Journey or All, Assisted and RepeatActions.'
}
if ($RouteAssist -and !(Test-Path -LiteralPath "$ProjectPath/Assets/AIAutomation/JourneyGuide.cs")) {
    throw 'RouteAssist requires the updated QA scripts including JourneyGuide.cs.'
}
$hasAssist = $ShotAssist -or $StochasticRecovery -or $RepeatActions
if (($Profile -eq 'Assisted') -ne $hasAssist) {
    throw 'Use -Profile Assisted together with at least one of -ShotAssist, -StochasticRecovery, -RepeatActions.'
}
$flags = @()
if ($FromZone4b) { $flags += '-ellenFromZone4b' }
if ($KeyPath -eq 'First') { $flags += '-ellenFirstKey' }
if ($KeyPath -eq 'Return') { $flags += '-ellenReturnKey' }
if ($hasAssist) { $flags += '-ellenAssisted' }
if ($ShotAssist) { $flags += '-ellenShotAssist' }
if ($StochasticRecovery) { $flags += '-ellenStochasticRecovery' }
if ($RepeatActions) { $flags += '-ellenRepeatActions' }
if ($FixedTime) { $flags += '-ellenFixedTime' }
if ($Speed -and !$finalJourney -and !$conditionOnly) { $flags += '-ellenSpeed', $Speed }
$catalogFile = Join-Path $ProjectPath 'Config\EllenQA\CaseCatalog.json'
$catalog = Get-Content -LiteralPath $catalogFile -Raw -Encoding UTF8 | ConvertFrom-Json
if ($finalJourney -and $catalog.'E2E-01' -cne 'EllenQA.FinalJourneyTests.OriginalRoute_9034') { throw 'Update the installed QA package before running the final Journey.' }
$playCases = @{Frame='DG-Frame'; Force='PM-05-Force'; Death='PM-05-Death'; Music='PM-06'; Smoke='PM-01'; Key1='PM-03'; Recovery='PM-03'; Fault='PM-03'; Journey='E2E-01'}
$stageModels = @{}
$playCases += @{GapEarly='DG-01-Early'; GapLate='DG-01-Late'; ExitRun='DG-04-Run'; ExitPulse='DG-04-Pulse'}
$gameplayIds = @(7..14 | ForEach-Object { 'PM-{0:D2}' -f $_ })
$zoneIds = @('PM-15','PM-16','PM-17')
$playCases.Retry = 'AI-08'
if ($Suite -in 'Zone4','Zone4Input','Retry','All') {
    foreach ($key in ($zoneIds + 'AI-08')) { if (!$catalog.$key) { throw "Missing $key. Update the installed QA files." } }
}
if ($Suite -in 'Gameplay','All') {
    foreach ($key in $gameplayIds) { if (!$catalog.$key) { throw "Missing $key. Update the installed QA files." } }
}
if ($Suite -in 'Box','All') { foreach ($i in 1..$Rounds) { $playCases["Box$i"] = 'TC-BOX-001' } }
$playCases.KeyFirst = $playCases.KeyReturn = 'PM-03'
if ($independent -or ($Suite -eq 'AIStage' -and $conditionOnly)) {
    # Keep the historical job/category names, without consulting ONNX metadata.
    $playCases.Zone2b = 'AI-04'
    $playCases.Zone4b = 'AI-05'
    $selected = @('Zone2b','Zone4b' | Where-Object { $_ -eq $Stage })
} elseif ($Suite -eq 'AIStage' -or ($Suite -eq 'All' -and $LegacyJourney)) {
    $specs = (Get-Content -LiteralPath "$ProjectPath/Config/EllenQA/RouteSpec.json" -Raw -Encoding UTF8 | ConvertFrom-Json).stages
    $starts = (Get-Content -LiteralPath "$ProjectPath/Config/EllenQA/StageStarts.json" -Raw -Encoding UTF8 | ConvertFrom-Json).starts
    foreach ($point in $starts) {
        $name = $point.stage
        $case = $point.caseId
        $matchesForStage = @($specs | Where-Object stage -CEQ $name)
        if ($name -cnotmatch '^Zone[0-9]+[a-z]?$' -or $playCases.ContainsKey($name) -or
            $case -notmatch '^(AI-\d+|PM-02|DG-02)$' -or !$catalog.$case -or $matchesForStage.Count -ne 1 -or
            $matchesForStage[0].scene -cne $point.scene -or $matchesForStage[0].model -notmatch '^\w+\.onnx$') {
            throw "Invalid stage registration: $name / $case"
        }
        $playCases[$name] = $case
        $stageModels[$name] = $matchesForStage[0].model
    }
    $selected = @($starts | Where-Object { !$Stage -or $_.stage -eq $Stage } | ForEach-Object { $_.stage })
    if (!$selected.Count) { throw "No independent test for '$Stage'. Registered: $($stageModels.Keys -join ', ')" }
}

$tests = switch ($Suite) {
    'Basic' { 'EditMode','Smoke' }
    'Conditions' { $conditionJobs }
    'All'   {
        if ($independent) { $conditionJobs }
        'EditMode','Door','Gameplay','Force','Death','Box1','Box2','Box3'
        if (!$finalJourney) {
            'Smoke','Music','KeyFirst','KeyReturn'
            $selected | Where-Object { $playCases[$_] -notlike 'DG-*' }
            'Retry'
        }
        'Zone4Input','Journey'
    }
    'Zone4' { 'Zone4Input','Retry' }
    'AIStage' {
        # The Editor's unfiltered selection includes only reportable cases.
        $selected | Where-Object { !$EditorBatchId -or $Stage -or $playCases[$_] -notlike 'DG-*' }
    }
    'Key1' {
        if ($KeyPath -eq 'Any') { 'KeyFirst','KeyReturn' }
        else { 'Key1' }
    }
    'Respawn' { 'Force','Death' }
    'Gap' { 'GapEarly','GapLate' }
    'Exit' { 'ExitRun','ExitPulse' }
    'Box' { foreach ($i in 1..$Rounds) { "Box$i" } }
    'Demo'  { 'Key1','Fault','Recovery' }
    default { $Suite }
}
$planned = foreach ($test in $tests) {
    if ($test -eq 'Gameplay') { $gameplayIds }
    elseif ($test -eq 'Journey' -and $finalJourney) { 'E2E-01'; Get-QAJourneyCheckIds }
    elseif ($test -eq 'Zone4Input') { $zoneIds }
    elseif ($test -eq 'Door') { 'PM-04.All','PM-04.NoKey1','PM-04.NoKey2','PM-04.NoKey3' }
    elseif ($test -in 'EditMode','Unit') {
        $pattern = if ($test -eq 'Unit') { '^UT-' } else { '^(UT|EM|CONFIG)-' }
        $catalog.PSObject.Properties.Name | Where-Object { $_ -match $pattern }
    } else { $playCases[$test] }
}
$unique = @($planned | Sort-Object -Unique)
if ($Suite -eq 'All') {
    $required = @($catalog.PSObject.Properties.Name | Where-Object { $_ -notlike 'DG-*' })
    $diff = Compare-Object $required $unique
    if ($diff) { throw "All / catalog mismatch: $($diff.InputObject -join ', ')" }
}
if ($PlanOnly) {
    [pscustomobject]@{ suite=$Suite; tests=@($tests); caseIds=$unique; count=$unique.Count; attempts=@($planned).Count; showGame=[bool]$ShowGame; speed=$Speed; routeAssist=[bool]$RouteAssist; finalJourney=$finalJourney }
    return
}
if ($EditorBatchId) {
    # An open Editor owns the project. Prepare its TestRunnerApi jobs only.
    $batchId = $EditorBatchId
    $editorJobs = @()
} else {
    if (!$Unity -or !(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw "Unity not found at '$Unity'. Use -Unity to specify the path to Unity.exe." }
    if (Test-Path -LiteralPath "$ProjectPath\Temp\UnityLockfile") { throw 'Close this project in Unity before running tests.' }
    if ($finalJourney) {
        . "$PSScriptRoot/FinalPlayer.ps1"
        $null = Resolve-QAPython
    }
    $batchId = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [guid]::NewGuid().ToString('N').Substring(0,6)
}
$observed = @()
$folder = Join-Path $ProjectPath "TestResults\$batchId"
$summaryPath = Join-Path $folder 'summary.json'
New-Item -ItemType Directory -Path $folder | Out-Null
$summary = [ordered]@{batchId=$batchId; suite=$Suite; showGame=[bool]$ShowGame; requestedProfile=$Profile; requestedFlags=$flags; plannedIds=$unique; verdict='RUNNING'; runs=@()}
if ($Speed) { $summary.playbackSpeed = $Speed }
if ($RouteAssist) { $summary.routeAssist = $true }
$conditionIds = @(Get-QAConditionIds)
if ($planned | Where-Object { $_ -in $conditionIds }) {
    $summary.conditionInput = 'Keyboard'
}
if ($independent) {
    $summary.independentCases = $conditionIds
    $summary.independentFlags = $conditionFlags
    $summary.requestedProfile = if ($finalJourney) { 'Mixed' } else { 'Replay' }
}
if ($finalJourney) {
    $summary.journeyModel = 'best-9034.pt'
    $summary.journeyChecks = @(Get-QAJourneyCheckIds)
}
if ($EditorBatchId) { $summary.executionMode = 'UnityEditor' }
Write-QAJson $summaryPath $summary
Write-Output "$Suite RUNNING  $summaryPath"
foreach ($test in $tests) {
    $directory = Join-Path $folder $test
    New-Item -ItemType Directory -Path $directory | Out-Null
    $xml = Join-Path $directory 'Results.xml'
    $log = Join-Path $directory 'Editor.log'
    $expected = [ordered]@{}
    $id = $null
    $condition = $playCases[$test] -in $conditionIds
    $replay = $condition -or $test -in 'Force','Death','Gameplay','Zone4Input' -or $test -match '^Box\d+$'
    $edit = $test -in 'Unit','EditMode'
    $signed = $finalJourney -and $test -eq 'Journey'
    $visible = $ShowGame -and !$edit
    if ($signed) {
        $id = 'E2E-01'
        $expected[$id] = $catalog.$id
        $seed = Get-Random -Minimum 1 -Maximum 2100000000
        $filter = "-testPlatform StandaloneWindows64 -testFilter $($expected[$id]) -zeroSeed $seed"
    } elseif ($edit) {
        $prefix = if ($test -eq 'Unit') { 'EllenQA.Unit.' } else { 'EllenQA.' }
        $filter = "-testPlatform EditMode -nographics -testFilter $prefix"
        foreach ($item in $catalog.PSObject.Properties) {
            if ($item.Name -match '^(UT|EM|CONFIG)-' -and $item.Value.StartsWith($prefix)) { $expected[$item.Name]=$item.Value }
        }
    } elseif ($test -in 'Gameplay','Zone4Input') {
        $groupIds = if ($test -eq 'Gameplay') { $gameplayIds } else { $zoneIds }
        foreach ($key in $groupIds) { $expected[$key] = $catalog.$key }
        $filter = "-testPlatform PlayMode -testCategory Original$test -ellenTrace $batchId/$test $test"
    } elseif ($test -eq 'Door') {
        $id = 'PM-04'
        foreach ($variant in @('All','NoKey1','NoKey2','NoKey3')) {
            $expected["PM-04.$variant"] = $catalog."PM-04.$variant"
        }
        $filter = '-testPlatform PlayMode -testCategory OriginalDoor'
    } else {
        $id = $playCases[$test]
        $expected[$id] = $catalog.$id
        if ($test -eq 'Journey') { $expected[$id] = 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages' }
        $category = if ($id -eq 'PM-03') { 'OriginalKey1' } elseif ($id -eq 'TC-BOX-001') { 'BoxReplay' } elseif ($test -in 'Zone2b','Zone4b' -or $stageModels.ContainsKey($test)) { "AIStage_$test" } else { "Original$test" }
        $filter = "-testPlatform PlayMode -testCategory $category -ellenTrace $batchId/$test $id"
        if ($condition) {
            $filter += ' ' + ($conditionFlags -join ' ')
            if ($test -eq 'Zone4b') { $filter += ' -ellenPlatformCheck' }
            if ($id -eq 'PM-03' -and $test -notin 'KeyFirst','KeyReturn') {
                $filter += if ($KeyPath -eq 'Return') { ' -ellenReturnKey' } else { ' -ellenFirstKey' }
            }
        } elseif (!$replay) { $filter += ' ' + ($flags -join ' ') }
        if ($RouteAssist -and $test -eq 'Journey') { $filter += ' -ellenRouteAssist' }
        if ($test -eq 'KeyFirst') { $filter += ' -ellenFirstKey' }
        if ($test -eq 'KeyReturn') { $filter += ' -ellenReturnKey' }
        if ($test -eq 'Music' -and $MonitorMusic) { $filter += ' -ellenMonitorMusic' }
        if ($test -eq 'Fault') { $filter += ' -ellenRemoveKey1' }
    }
    if ($visible) { $filter += ' -ellenShowGame' }
    if (!$expected.Count) { throw "No registered cases for $test" }
    $record = [ordered]@{
        runId="$batchId/$test"; test=$test; suite=$Suite; startedUtc=[DateTime]::UtcNow.ToString('o')
        platform=$(if ($edit) {'EditMode'} else {'PlayMode'})
        expectedCases=$expected; arguments=$filter; showGame=$visible; verdict='RUNNING'
        # Windows PowerShell 5.1 otherwise serializes provider metadata with the version string.
        editor=[string](Get-Content -LiteralPath "$ProjectPath/ProjectSettings/ProjectVersion.txt" -First 1)
        system=[Environment]::OSVersion.VersionString
        catalogSha256=(Get-FileHash -LiteralPath $catalogFile).Hash
        routeSha256=$null; models=[ordered]@{}; exitCode=$null
    }
    if ($Speed -and !$edit -and !$replay -and $test -ne 'Door') { $record.playbackSpeed = $Speed }
    if ($signed) {
        $record.seed = $seed
        $record.journeyChecksRequired = $true
        $record.playbackSpeed = '1'
        $record.routeSha256 = (Get-FileHash -LiteralPath "$ProjectPath/Config/EllenQA/RouteSpec.json").Hash
        $record.models['best-9034.pt'] = (Get-FileHash -LiteralPath "$PSScriptRoot/../ReinforcementLearning/Final/best-9034.pt").Hash
    } elseif ($test -ne 'Unit' -and $Profile -ne 'Replay' -and !$replay) {
        $spec = Join-Path $ProjectPath 'Config\EllenQA\RouteSpec.json'
        if (Test-Path -LiteralPath $spec) { $record.routeSha256=(Get-FileHash -LiteralPath $spec).Hash }
        $modelFilter = '*.onnx'
        if ($stageModels.ContainsKey($test)) {
            $record.stage = $test
            $record.startsSha256 = (Get-FileHash -LiteralPath "$ProjectPath/Config/EllenQA/StageStarts.json").Hash
            $modelFilter = $stageModels[$test]
        }
        $related = switch ($test) {
            'Zone4g' { 'Zone4e','Zone4f' }
            'Zone4h' { 'Zone2c' }
            'Zone4c' { if ($FromZone4b) { 'Zone4b' } }
        }
        foreach ($label in $related) {
            $model = ($specs | Where-Object stage -CEQ $label).model
            $record.models[$model] = (Get-FileHash -LiteralPath "$ProjectPath/Assets/MLAgents/Models/$model").Hash
        }
        if ($test -ne 'Door') {
            foreach ($file in (Get-ChildItem -LiteralPath "$ProjectPath/Assets/MLAgents/Models" -File -Filter $modelFilter -ErrorAction SilentlyContinue)) {
                $record.models[$file.Name] = (Get-FileHash -LiteralPath $file.FullName).Hash
            }
        }
    }
    if ($EditorBatchId) {
        # Apply test selectors through Filter.testNames, not through command-line
        # strings. Preserve NUnit parameterized names (including quotes) verbatim.
        $runtime = ($filter -replace '-test(Platform|Filter|Category)\s+\S+|-nographics\b','').Trim()
        $record.executionMode = 'UnityEditor'
        $record.arguments = $runtime
        $editorJobs += [ordered]@{
            name=$test; edit=$edit; journey=$signed; seed=$(if ($signed) { $seed } else { 0 })
            args=@($runtime -split '\s+' | Where-Object { $_ })
            tests=@($expected.Values); ids=@($expected.Keys)
        }
        Write-QAJson "$directory/run.json" $record
        continue
    }
    Write-QAJson "$directory/run.json" $record
    Write-Output "$test starting  $log"
    $options = '--mlagents-port 0 -projectPath "{0}" -logFile "{1}" -runTests -testResults "{2}" {3}' -f $ProjectPath,$log,$xml,$filter
    # Batch PlayMode can skip Game camera rendering entirely. Keep a hidden
    # graphical editor for game tests. The diagnostic injection requires batch.
    if ($edit -or $test -eq 'Fault') {
        $options = '-batchmode ' + $options
    }
    $windowStyle = if ($visible) { 'Normal' } else { 'Hidden' }
    if ($visible -and !$signed) { Write-Output "$test showing Unity Game view. Keep the Game tab active and let the test finish." }
    $launchError = ''
    try {
        if ($signed) {
            & "$PSScriptRoot/Run-FinalJourney.ps1" -ProjectPath $ProjectPath -Unity $Unity -ShowGame:$visible -Seed $seed -OutputDir "$directory/Frozen" -CollectResult
            $record.exitCode = $LASTEXITCODE
            $raw = "$directory/Frozen/$seed"
            foreach ($pair in @{'Results.xml'='Results.xml';'player.log'='Editor.log';'run.json'='final.json';'keys.bin'='keys.bin'}.GetEnumerator()) {
                if (Test-Path -LiteralPath "$raw/$($pair.Key)") { Copy-Item -LiteralPath "$raw/$($pair.Key)" -Destination "$directory/$($pair.Value)" }
            }
        } else {
            $process = Start-Process -FilePath $Unity -ArgumentList $options -WindowStyle $windowStyle -PassThru
            $process.WaitForExit()
            $record.exitCode = $process.ExitCode
        }
    } catch { $launchError = $_.Exception.Message }
    Complete-QAResult -Directory $directory -Record $record -LaunchError $launchError -CollectFailureEvidence
    Add-QARunToSummary $summary $record
    $observed += @($record.cases | Where-Object { $_.source -eq 'FINAL_CHECK' -or $_.classification -notin 'SETUP','NOT_RUN' } | ForEach-Object { $_.caseId })
    Write-QAJson $summaryPath $summary
    $score = if ($null -eq $record.passed) { 'counts unavailable' } else { "$($record.passed)/$($expected.Count)" }
    if ($signed -and $summary.runs[-1].caseStatuses) {
        $joint = $summary.runs[-1]
        Write-Output "$test NUnit $($record.unityResult)  $score  $directory"
        Write-Output "  TC Pass $($joint.casePassed)  Fail $($joint.caseFailed)  Incomplete $($joint.caseIncomplete)  Blocked $($joint.caseBlocked)"
        foreach ($pair in $joint.caseStatuses.GetEnumerator()) {
            Write-Output "  $($pair.Key) $($pair.Value)"
        }
    } else { Write-Output "$test $($record.verdict)  $score  $directory" }
    foreach ($caseResult in $record.cases) {
        if ($caseResult.result -eq 'Passed') { continue }
        $reason = ($caseResult.message.Trim() -split '\r?\n', 2)[0]
        Write-Output "  $($caseResult.caseId) $($caseResult.classification)  $reason"
    }
    if ($record.issues.Count) { Write-Output ($record.issues -join ', ') }
}
if ($EditorBatchId) {
    Write-QAJson "$folder/editor-plan.json" ([ordered]@{
        batchId=$batchId; suite=$Suite; count=$unique.Count; attempts=@($planned).Count; jobs=$editorJobs
    })
    return
}
Complete-QABatch $summary $observed (@($planned).Count)
$null = Write-QACompletedSummary $summaryPath $summary
Write-Output "$Suite $($summary.verdict)  $summaryPath"
if ($summary.verdict -eq 'ERROR') {
    throw "$Suite ERROR. Check setup, run.json issues and Editor.log. See $summaryPath"
}
if ($summary.verdict -eq 'FAIL') {
    throw "$Suite FAIL. Test criteria were not met. Check run.json cases and Results.xml. See $summaryPath"
}
