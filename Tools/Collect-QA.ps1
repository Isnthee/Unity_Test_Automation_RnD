# Shared NUnit result processing. This file does not start Unity.
. (Join-Path $PSScriptRoot 'JourneyChecks.ps1')

function Write-QAJson {
    param([string]$Path, $Value)
    $json = ConvertTo-Json -InputObject $Value -Depth 12
    [IO.File]::WriteAllText($Path, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
}

function Get-QAClassification {
    param([string]$Result, [string]$Message, [string]$OutputText)
    if ($Result -eq 'Passed') { return 'PASS' }
    if ($Result -notlike 'Failed*') { return 'NOT_RUN' }
    if ($Message -match 'SETUP|Exception|TearDown') { return 'SETUP' }
    if ($Message -match 'ROUTE_SIGNAL') { return 'ROUTE_SIGNAL' }
    if ($Message -match 'EFFECT_MISSING|INVENTORY_LOST|ITEM_MISSING|RESTORE_MISSING|UNEXPECTED_ITEM|WEAPON_(BEFORE_CONTACT|MISSING|DISABLED)') { return 'ASSERTION_FAILED' }
    if ($Message -match 'ROUTE_INCOMPLETE|RUN_FAIL' -or
        $OutputText -match 'ELLEN_QA END (dead|forced_respawn|fell|stalled)') { return 'RUN_FAIL' }
    return 'ASSERTION_FAILED'
}

# The final journey uses the runtime log and one byte per model decision. An NUnit
# pass alone is insufficient if the model, speed, route or audio evidence differs.
function Read-QAFinalJourney {
    param([string]$Directory, [System.Collections.IDictionary]$Record, [string]$Status)
    $identity = '1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516'
    if ($Record.test -ne 'Journey' -or $Record.platform -ne 'PlayMode' -or $Record.expectedCases.Count -ne 1 -or
        $Record.arguments -match '(?:^|\s)-ellen(Assisted|RouteAssist|ShotAssist|StochasticRecovery|RepeatActions|FixedTime)\b' -or
        $Record.models['best-9034.pt'] -ne $identity -or ($Record.playbackSpeed -and $Record.playbackSpeed -ne '1')) {
        throw 'Unexpected final Journey configuration'
    }
    $Record.evidenceSha256 = [ordered]@{}
    foreach ($file in 'Editor.log','keys.bin','final.json') {
        $path = Join-Path $Directory $file
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $file" }
        $Record.evidenceSha256[$file] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
    $data = Get-Content -LiteralPath (Join-Path $Directory 'final.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    $pass = $Status -eq 'Passed'
    if ($data.model_sha256 -ne $identity -or ($Record.Contains('seed') -and $Record.seed -ne $data.seed) -or
        $data.utf -cne $Status -or $data.passed -isnot [bool] -or
        $data.passed -ne $pass -or $data.exit -ne $Record.exitCode -or $data.xml_error -or
        ($data.error -and ($pass -or $data.error -ne 'Closed by test player'))) {
        throw 'Final model / player / NUnit result mismatch'
    }
    if ($data.actions -le 0 -or $data.actions -ne (Get-Item -LiteralPath (Join-Path $Directory 'keys.bin')).Length) {
        throw 'Final action trace length mismatch'
    }
    $lines = @(Get-Content -LiteralPath (Join-Path $Directory 'Editor.log') -Encoding UTF8 |
        Where-Object { $_ -cmatch '^(ELLEN_QA |FINAL_ROUTE |FINAL_MUSIC |ZERO (scene|gate|result)=)' })
    $model = @($lines -clike 'ELLEN_QA MODEL *')
    if ($model.Count -ne 1 -or $model[0] -cnotmatch '^ELLEN_QA MODEL seed=(\d+) hash=(\w+) speed=1 capture=0 musicListener=([\d.,]+)$' -or
        [long]$Matches[1] -ne $data.seed -or $Matches[2] -ne $identity -or [double]$Matches[3].Replace(',','.') -le 0) {
        throw 'Missing or incorrect final model, seed, speed or audio settings'
    }
    $Record.actualConfig = $model[0].Substring('ELLEN_QA MODEL '.Length)
    $Record.activeSpeed = '1'
    $Record.seed = $data.seed
    $Record.actions = $data.actions
    $route = @($lines -clike 'FINAL_ROUTE *')
    # A failed UTF assertion can stop the player before the final observation.
    if ($route.Count -gt 1 -or ($pass -and !$route.Count)) { throw 'Missing or duplicate FINAL_ROUTE' }
    if ($route.Count) {
        $fields = @{}
        foreach ($pair in ($route[0] -split ' ')) {
            if ($pair -cmatch '^(\w+)=(\S+)$') { $fields[$Matches[1]] = $Matches[2] }
        }
        $Record.routeResult = $fields.result
        $Record.recoveries = [int]$fields.forced + [int]$fields.deaths
        $Record.resumed = [int]$fields.resumed
        $Record.stages = [int]$fields.stages
        if ($data.end) {
            foreach ($key in 'actions','deaths','forced','resumed','mismatches','arrivals','graces') {
                if ($fields[$key] -notmatch '^\d+$' -or [int]$fields[$key] -ne $data.$key) { throw "Final evidence mismatch for $key" }
            }
            if ($Record.stages -ne $data.stage) { throw 'Final stage mismatch' }
        } elseif ($fields.result -ne 'timeout' -or [double]$fields.elapsed -lt 600 -or [int]$fields.actions -ne $data.actions) {
            throw 'Missing terminal model observation'
        }
    }
    if ($pass) {
        if ($data.end -ne 1 -or $data.zone -ne 2 -or $data.items -ne 31 -or $data.hp -le 0 -or
            $data.mismatches -ne 0 -or $Record.recoveries -ne $Record.resumed -or
            $Record.stages -ne 16 -or $fields.result -ne 'success' -or $fields.scenes -ne '1,2,3,2,4,2') {
            throw 'Incomplete final route or input mismatch'
        }
        $gates = @($lines -clike 'ZERO gate=*' -replace '^ZERO gate=(\d+) .*$', '$1')
        if (($gates -join ',') -ne (0..15 -join ',')) { throw 'Missing or unordered stage evidence' }
        if (@($lines -cmatch '^ELLEN_QA FINAL_DOOR prompt=True sprite=.+$').Count -ne 1) { throw 'Missing final door evidence' }
        $music = @($lines -clike 'FINAL_MUSIC *')
        $zones = 'Zone1','Zone2','Zone3','Zone2','Zone4','Zone2'
        if ($music.Count -ne 6 -or ($data.music -join ',') -cne ($zones -join ',')) { throw 'Incomplete music visits' }
        for ($i = 0; $i -lt $zones.Count; $i++) {
            $prefix = "FINAL_MUSIC visit=$($i+1) zone=$($zones[$i]) clip=MusicGameplay playing=True loop=True mute=False "
            if (!$music[$i].StartsWith($prefix) -or
                $music[$i] -cnotmatch ' volume=([\d.]+) samples=(\d+)->(\d+) listenerVolume=([\d.]+) paused=False dspDelta=([\d.]+) sourcePeak=([\d.E+-]+) listenerPeak=([\d.E+-]+)$' -or
                [double]$Matches[1] -le 0 -or $Matches[2] -eq $Matches[3] -or [double]$Matches[4] -le 0 -or
                [double]$Matches[5] -le 0 -or [double]$Matches[6] -le 0 -or [double]$Matches[7] -le 0) {
                throw "Invalid music playback evidence at visit $($i+1)"
            }
        }
    }
    $Record.music = $data.music
    # Keep one source of events even when ToXml(true) also includes log output.
    return (($lines -creplace '^(FINAL_ROUTE |FINAL_MUSIC |ZERO )','ELLEN_QA $1') -join [Environment]::NewLine)
}

function Complete-QAResult {
    param([string]$Directory, [System.Collections.IDictionary]$Record, [string]$LaunchError,
          [switch]$CollectFailureEvidence)
    $doc = $null
    $issues = [Collections.Generic.List[string]]::new()
    $cases = [Collections.Generic.List[object]]::new()
    if ($LaunchError) { $issues.Add($LaunchError) }
    $xmlPath = Join-Path $Directory 'Results.xml'
    $logPath = Join-Path $Directory 'Editor.log'
    $tracePath = Join-Path $Directory 'trace.jsonl'
    $expected = $Record.expectedCases
    $finalJourney = $expected['E2E-01'] -ceq 'EllenQA.FinalJourneyTests.OriginalRoute_9034'
    $lookup = @{}
    foreach ($id in $expected.Keys) { $lookup[$expected[$id]] = $id }
    $seen = @{}
    $eventFile = [IO.StreamWriter]::new((Join-Path $Directory 'events.jsonl'), $false, [Text.UTF8Encoding]::new($false))
    $sequence = 0
    $injection = $false
    $removed = 0
    $controlReady = $false
    $box = [ordered]@{}
    try {
        if (-not (Test-Path -LiteralPath $logPath -PathType Leaf)) { $issues.Add('Missing Editor.log') }
        if (-not (Test-Path -LiteralPath $xmlPath -PathType Leaf)) { throw 'Missing Results.xml' }
        $Record.xmlSha256 = (Get-FileHash -LiteralPath $xmlPath -Algorithm SHA256).Hash
        $doc = [xml]::new()
        $doc.XmlResolver = $null
        $doc.Load($xmlPath)
        $run = $doc.DocumentElement
        # The standalone suite also has a "name" attribute, which shadows .Name in PowerShell.
        $rootName = $run.PSBase.Name
        if ($rootName -ne 'test-run' -and !($finalJourney -and $rootName -eq 'test-suite')) { throw 'Invalid NUnit root' }
        $Record.unityResult = $run.GetAttribute('result')
        $Record.duration = $run.GetAttribute('duration')
        $Record.passed = [int]$run.GetAttribute('passed')
        $Record.failed = [int]$run.GetAttribute('failed')
        $nodes = $run.SelectNodes('.//test-case')
        if ($nodes.Count -ne [int]$run.GetAttribute('total') -or $nodes.Count -ne $expected.Count) {
            $issues.Add("Wrong case count, expected $($expected.Count), read $($nodes.Count)")
        }

        foreach ($node in $nodes) {
            $name = $node.GetAttribute('fullname')
            $caseId = $lookup[$name]
            if ($finalJourney -and $name -cne $expected['E2E-01']) { throw "Unexpected final test $name" }
            if (-not $caseId) { $issues.Add("Unexpected case $name"); $caseId = 'UNKNOWN' }
            if ($seen.ContainsKey($caseId)) { $issues.Add("Duplicate $caseId") }
            $seen[$caseId] = $true
            $status = $node.GetAttribute('result')
            $message = [string]$node.SelectSingleNode('failure/message').InnerText
            $outputText = [string]$node.SelectSingleNode('output').InnerText
            if ($finalJourney) {
                try { $outputText = Read-QAFinalJourney -Directory $Directory -Record $Record -Status $status }
                catch { $issues.Add($_.Exception.Message) }
            }
            $kind = Get-QAClassification $status $message $outputText
            if ($finalJourney -and $kind -eq 'ASSERTION_FAILED' -and $Record.routeResult -and $Record.routeResult -ne 'success') {
                $kind = 'RUN_FAIL'
            }
            if ($kind -in 'NOT_RUN','SETUP') { $issues.Add("$caseId $kind") }
            $checks = 0
            foreach ($line in ($outputText -split '\r?\n')) {
                if ($line -notmatch '^ELLEN_QA ([A-Z0-9_]+) (.+)$') { continue }
                $type = $Matches[1]
                $detail = $Matches[2]
                $evt = [ordered]@{runId=$Record.runId; caseId=$caseId; seq=(++$sequence); event=$type; detail=$detail}
                if ($type -eq 'CHECK' -and $detail -match '^(\S+) expected=(\S+) actual=(\S+)$') {
                    $evt.observation = $Matches[1]
                    $evt.expected = $Matches[2]
                    $evt.actual = $Matches[3]
                    $checks++
                }
                if ($type -eq 'CONFIG') { $Record.actualConfig = $detail }
                if ($type -eq 'JOURNEY' -and $caseId -eq 'E2E-01' -and $detail -match '\brecoveries=(\d+) resumed=(\d+)\b') {
                    $Record.recoveries = [int]$Matches[1]
                    $Record.resumed = [int]$Matches[2]
                }
                if ($type -eq 'SPEED' -and $detail -match '^target=(\S+)$') { $Record.activeSpeed = $Matches[1] }
                if ($type -eq 'CONTROL' -and $detail -match '^ready=True items=Staff,Gun,Key1,Key2 ') { $controlReady = $true }
                if ($type -eq 'INJECT') {
                    $removed++
                    if (!$controlReady -or $Record.test -ne 'Fault' -or $detail -notmatch '^remove=Key1 ') { $issues.Add('Invalid injection') }
                }
                if ($type -eq 'BOX_RESULT' -and $detail -match '^scenario=(\w+) .* status=(\w+)$') {
                    if ($box.Contains($Matches[1])) { $issues.Add("Duplicate replay $($Matches[1])") }
                    $box[$Matches[1]] = $Matches[2]
                }
                if ($type -eq 'PATH' -and $detail -match '^key=Key1 acquired=(First|Return) ') { $Record.keyPath = $Matches[1] }
                if ($type -eq 'KEY1' -and $detail -eq 'before=Staff,Gun,Key1,Key2 restored=Staff,Gun,Key1,Key2 injected=True checked=Staff,Gun,Key2') {
                    $injection = $true
                }
                $eventFile.WriteLine((ConvertTo-Json -InputObject $evt -Compress))
            }
            if ($Record.test -in 'Gameplay','Zone4Input') {
                $trace = Join-Path $Directory "trace-$caseId.jsonl"
                if ($outputText -notmatch 'ELLEN_QA CONFIG profile=Replay model=none assists=off ') { $issues.Add("Wrong profile $caseId") }
                if ($status -eq 'Passed' -and ($outputText -notmatch "ELLEN_QA GAMEPLAY id=$caseId completed=True actions=[1-9]\d* models=0" -or
                    !(Test-Path -LiteralPath $trace -PathType Leaf) -or !(Get-Item -LiteralPath $trace).Length)) {
                    $issues.Add("Missing gameplay evidence $caseId")
                }
            }
            $keyboardCondition = $Record.arguments -cmatch '(?:^|\s)-ellenConditions(?:\s|$)'
            if ($keyboardCondition -and $status -eq 'Passed') {
                Assert-QAKeyboardCondition $Record $caseId $tracePath $outputText
                $Record.keyboardTraceSha256 = (Get-FileHash -LiteralPath $tracePath).Hash
            }
            if ($status -eq 'Passed' -and $caseId -in 'PM-15','PM-16','PM-17','AI-08') {
                $markers = switch ($caseId) {
                    'PM-15' { 'PROTECTED_FALL','RECOVER' }
                    'PM-16' { 'DISPLACED','RESET','REBOARD' }
                    'PM-17' { 'STOP','REBOARD' }
                    'AI-08' {
                        if ($keyboardCondition) { 'PREREQ','ENTRANCE','CROSS' }
                        else { 'SELECT Zone4a','HANDOFF' }
                        'RETRY','BOX','CROSS_RESULT'
                    }
                }
                foreach ($marker in $markers) {
                    if (!$outputText.Contains("ELLEN_QA $marker ")) { $issues.Add("Missing $caseId observation: $marker") }
                }
            }
            if ($caseId -like 'PM-04.*' -and $status -eq 'Passed' -and $outputText -notmatch 'ELLEN_QA DOOR ') {
                $issues.Add("Door evidence missing $caseId")
            }
            if ($caseId -eq 'AI-05' -and $status -eq 'Passed' -and $Record.arguments -match '(?:^|\s)-ellenPlatformCheck(?:\s|$)') {
                Assert-QANeutralRide $tracePath $outputText
                $Record.neutralTraceSha256 = (Get-FileHash -LiteralPath $tracePath).Hash
            }
            if ($caseId -eq 'PM-06' -and $status -eq 'Passed') {
                foreach ($phase in 'before','during','transition','stopped') {
                    if ($outputText -notmatch "ELLEN_QA MUSIC phase=$phase ") { $issues.Add("Music evidence missing $phase") }
                }
            }
            if ($caseId -like 'UT-*' -and $status -eq 'Passed' -and !$checks) { $issues.Add("Missing observations $caseId") }
            $result = [ordered]@{caseId=$caseId; test=$name; result=$status; classification=$kind;
                duration=$node.GetAttribute('duration'); checks=$checks; message=$message}
            $cases.Add($result)
            $eventFile.WriteLine((ConvertTo-Json -Compress -InputObject ([ordered]@{
                runId=$Record.runId; caseId=$caseId; seq=(++$sequence); event='RESULT'; result=$status; classification=$kind; message=$message
            })))
        }
        foreach ($id in $expected.Keys) { if (!$seen.ContainsKey($id)) { $issues.Add("Missing $id") } }
        $passed = @($cases | Where-Object result -eq 'Passed').Count
        $failed = @($cases | Where-Object result -like 'Failed*').Count
        if ($Record.passed -ne $passed -or $Record.failed -ne $failed) { $issues.Add('NUnit totals disagree') }
        # TestRunnerApi runs inside a persistent Editor, which has no per-job
        # process exit code. Its Python sidecar still has a separate exit code.
        $checkExit = $Record.executionMode -ne 'UnityEditor' -or $finalJourney
        if ($failed -gt 0) {
            $failureCode = if ($finalJourney) { 1 } else { 2 }
            if (($checkExit -and $Record.exitCode -ne $failureCode) -or $Record.unityResult -notlike 'Failed*') { $issues.Add('Failure/exit code mismatch') }
        } elseif (($checkExit -and $Record.exitCode -ne 0) -or $Record.unityResult -ne 'Passed' -or $passed -ne $expected.Count) {
            $issues.Add('Incomplete or inconsistent success')
        }
        # Keep the XML totals, player exit code and original E2E verdict intact.
        # Only jobs planned for the new observer may contribute shared checks.
        if ($Record.journeyChecksRequired) {
            if (!$finalJourney) { throw 'Unexpected shared checks on a non-final test' }
            $Record.journeyChecks = @(Read-QAJourneyChecks $logPath -LegacyShared:([bool]$Record.legacyShared))
            foreach ($check in $Record.journeyChecks) {
                $derived = ConvertTo-QAJourneyCase $check
                if ($check.caseId -eq 'PM-03') { $Record.keyPath = $check.keyPath }
                $cases.Add($derived)
                $eventFile.WriteLine((ConvertTo-Json -Depth 5 -Compress -InputObject ([ordered]@{
                    runId=$Record.runId; caseId=$derived.caseId; seq=(++$sequence); event='FINAL_CHECK'
                    required=$check.required; facts=$check.facts; optional=$check.optional; keyPath=$check.keyPath
                })))
                $eventFile.WriteLine((ConvertTo-Json -Compress -InputObject ([ordered]@{
                    runId=$Record.runId; caseId=$derived.caseId; seq=(++$sequence); event='RESULT'
                    result=$derived.result; classification=$derived.classification; message=$derived.message
                })))
            }
        }
        if ($Record.platform -eq 'PlayMode' -and !$finalJourney) {
            if (!$Record.actualConfig) { $issues.Add('No runtime configuration') }
            if ($Record.test -eq 'Journey') {
                $requested = $Record.arguments -match '(?:^|\s)-ellenRouteAssist(?:\s|$)'
                $observedGuide = $Record.actualConfig -match '\brouteAssist=True\b'
                if ([bool]$requested -ne [bool]$observedGuide) { $issues.Add('Journey route assistance mismatch') }
            }
            if ($Record.playbackSpeed -and ($Record.actualConfig -notmatch '\bfixedTime=True\b' -or
                ($Record.playbackSpeed -ne 'Max' -and $Record.activeSpeed -ne $Record.playbackSpeed))) {
                $issues.Add('Requested playback speed was not activated')
            }
            if ($Record.test -notin 'Door','Gameplay','Zone4Input' -and (!(Test-Path -LiteralPath $tracePath -PathType Leaf) -or !(Get-Item -LiteralPath $tracePath).Length)) {
                $issues.Add('No action trace')
            }
        }
    } catch {
        $issues.Add($_.Exception.Message)
    } finally {
        $eventFile.Dispose()
    }
    if ($Record.suite -eq 'Box' -or $Record.expectedCases['TC-BOX-001']) { $Record.scenarios = $box }
    if ($Record.expectedCases['PM-03']) { $Record.removals = $removed }
    $Record.cases = $cases.ToArray()
    $Record.issues = $issues.ToArray()
    $Record.eventCount = $sequence
    $Record.endedUtc = [DateTime]::UtcNow.ToString('o')
    $Record.verdict = if ($issues.Count) { 'ERROR' }
        elseif ($Record.test -eq 'Fault' -and $Record.failed -eq 1 -and $injection -and $removed -eq 1 -and
            $cases[0].message -match '^\s*INVENTORY_LOST Key1 remaining=Staff,Gun,Key2\s') { 'INJECTION_DETECTED' }
        elseif ($Record.test -eq 'Fault' -or $Record.failed -or
                ($Record.journeyChecksRequired -and @($cases | Where-Object { $_.classification -in 'SETUP','ASSERTION_FAILED' }).Count)) { 'FAIL' }
        else { 'PASS' }
    Write-QAJson (Join-Path $Directory 'run.json') $Record
    # Only live launchers opt in. Evidence I/O must never change the verdict or
    # affect Excel and Qase, even when a capture is missing or cannot be moved.
    if ($CollectFailureEvidence) {
        try {
            . "$PSScriptRoot/FailureEvidence.ps1"
            Save-QAFailureEvidence -Directory $Directory -Record $Record -Document $doc
        } catch { Write-Warning "Evidence for $($Record.runId): $($_.Exception.Message)" }
    }
}

# Keep the Windows launcher and the Editor equivalent for Excel/Qase reporting.
function Add-QARunToSummary($Summary, $Record) {
    $entry = [ordered]@{
        runId=$Record.runId; result=$Record.verdict; unityResult=$Record.unityResult
        passed=$Record.passed; failed=$Record.failed; report="$($Record.test)/run.json"; issues=$Record.issues
    }
    if ($Record.expectedCases['TC-BOX-001']) { $entry.scenarios = $Record.scenarios }
    if ($Record.test -eq 'Journey' -and $Record.Contains('resumed')) {
        $entry.recoveries = $Record.recoveries
        $entry.resumed = $Record.resumed
    }
    if ($Record.journeyChecksRequired) {
        $entry.keyPath = $Record.keyPath
        $entry.caseStatuses = [ordered]@{}
        foreach ($case in $Record.cases) {
            $status = Get-QAJourneyStatus $case
            # A single run can only cover one of the two required paths.
            if ($case.caseId -eq 'PM-03' -and $status -eq 'Pass') { $status = 'Incomplete' }
            if ($Record.issues.Count) { $status = 'Blocked' }
            $entry.caseStatuses[$case.caseId] = $status
        }
        foreach ($state in 'Pass','Fail','Blocked','Incomplete') {
            $field = switch ($state) { 'Pass' { 'Passed' } 'Fail' { 'Failed' } default { $state } }
            $entry["case$field"] = @($entry.caseStatuses.Values | Where-Object { $_ -eq $state }).Count
        }
    }
    if ($Record.expectedCases['PM-03']) {
        $entry.keyPath = $Record.keyPath
        $entry.removals = $Record.removals
    }
    $Summary.runs += $entry
}

function Complete-QABatch($Summary, $Observed, [int]$Attempts) {
    $verdicts = $Summary.runs.result -join ','
    $Summary.observedIds = @($Observed | Sort-Object -Unique)
    $Summary.missingIds = @($Summary.plannedIds | Where-Object { $_ -notin $Observed })
    $Summary.expectedAttempts = $Attempts
    $Summary.observedAttempts = $Observed.Count
    $Summary.verdict = if ($verdicts -match 'ERROR') { 'ERROR' }
        elseif ($Summary.suite -eq 'Demo' -and $verdicts -eq 'PASS,INJECTION_DETECTED,PASS' -and
                ($Summary.runs.removals -join ',') -eq '0,1,0' -and ($Summary.runs.keyPath -join ',') -in 'First,First,First','Return,Return,Return') { 'DEMO_VERIFIED' }
        elseif ($Summary.missingIds.Count -or $Observed.Count -ne $Attempts) { 'ERROR' }
        elseif ($Summary.suite -eq 'Demo' -or $verdicts -match 'FAIL|INJECTION_DETECTED') { 'FAIL' }
        elseif (@($Summary.runs | Where-Object { $_.caseIncomplete -gt 0 }).Count) { 'INCOMPLETE' }
        else { 'PASS' }
}

# The two launchers use the same XML-verified rollup as Excel. In particular
# PM-03 is one case with two mandatory paths and TC-BOX-001 has three trials.
function Write-QACompletedSummary($SummaryPath,$Summary) {
    Write-QAJson $SummaryPath $Summary
    if ($Summary.verdict -eq 'ERROR' -or (!$Summary.independentCases -and !$Summary.journeyChecks)) { return }
    try {
        $rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $SummaryPath |
            Where-Object { $_.caseId -in $Summary.plannedIds })
        if ($rows.Count -ne $Summary.plannedIds.Count -or @($rows.attempts).Count -ne $Summary.expectedAttempts) {
            throw 'Inconsistent TC totals'
        }
        $Summary.caseStatuses = [ordered]@{}
        foreach ($row in $rows) { $Summary.caseStatuses[$row.caseId] = $row.status }
        if ($rows.status -contains 'Fail' -or $rows.status -contains 'Blocked') { $Summary.verdict='FAIL' }
        elseif ($rows.status -contains 'Incomplete') { $Summary.verdict='INCOMPLETE' }
        Write-QAJson $SummaryPath $Summary
        $rows
    } catch {
        $Summary.verdict = 'ERROR'
        Write-QAJson $SummaryPath $Summary
        throw
    }
}
