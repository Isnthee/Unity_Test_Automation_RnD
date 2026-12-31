# Verify archived Unity runs and emit a single row per non-diagnostic test case.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]] $SummaryPath,
    [ValidateSet('Final','Legacy')] [string] $JourneyModel = 'Final'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'JourneyChecks.ps1')
# Use the stream overload even in preview mode. In Windows PowerShell 5.1
# Get-FileHash -LiteralPath can return nothing under an inherited -WhatIf.
function Get-QAInputHash([string]$FilePath) {
    $inputStream = [IO.File]::OpenRead($FilePath)
    try { return (Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash }
    finally { $inputStream.Dispose() }
}
$catalog = Get-Content -LiteralPath "$PSScriptRoot/../Config/CaseCatalog.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$results = @{}
$shared = @{}
$conditionIds = @(Get-QAConditionIds)
$linkedIds = @(Get-QAJourneyCheckIds)
$conditionJobs = @{ 'PM-03'=@('KeyFirst','KeyReturn'); 'AI-04'='Zone2b'; 'AI-05'='Zone4b'; 'AI-08'='Retry' }
$skippedJourneys = 0
$finalFixture = 'EllenQA.FinalJourneyTests.OriginalRoute_9034'
$legacyFixture = 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages'
$ids = @($catalog.PSObject.Properties.Name | Where-Object { $_ -notlike 'DG-*' })
foreach ($id in $ids) { $results[$id] = @{} }
$seen = @{}
$sampleBatch = $null
# Decide the scope before comparing timestamps. A later single-stage replay
# must never stand in for a missing condition, even if it uses the same TC ID.
$inputs = @(foreach ($file in $SummaryPath) {
    $batch = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json
    [pscustomobject]@{path=$file; batch=$batch; split=([bool]$batch.independentCases -or $batch.journeyChecks.Count -eq $linkedIds.Count)}
})
$splitReports = $JourneyModel -eq 'Final' -and $inputs.split -contains $true
$keyboardScope = @($inputs | Where-Object {
    $_.batch.conditionInput -ceq 'Keyboard' -and [bool]$_.batch.independentCases -eq $splitReports
}).Count -gt 0
$skipped = @{}
foreach ($report in $inputs) {
    $file = $report.path
    $batch = $report.batch
    if ($null -ne $sampleBatch -and $sampleBatch -ne [bool]$batch.synthetic) {
        throw 'Cannot combine sample data and actual Unity results.'
    }
    $sampleBatch = [bool]$batch.synthetic
    $oldShared = $batch.journeyChecks.Count -eq 12
    if ($batch.journeyChecks) {
        $idsForRun = @(if ($oldShared) { Get-QALegacyJourneyCheckIds } else { Get-QAJourneyCheckIds })
        if (Compare-Object $idsForRun $batch.journeyChecks -CaseSensitive) { throw "Unrecognized linked tests $file" }
    }
    if ($report.split -and $batch.suite -in 'All','Journey' -and $batch.journeyChecks.Count -ne $linkedIds.Count) {
        throw "Missing linked test scope $file"
    }
    if (($batch.suite -eq 'Conditions' -or ($batch.suite -eq 'All' -and $report.split)) -and !$batch.independentCases) {
        throw "Missing independent test scope $file"
    }
    if ($batch.independentCases) {
        if ($batch.suite -notin 'All','Conditions' -or $oldShared -or
            (Compare-Object $conditionIds $batch.independentCases -CaseSensitive)) { throw "Unrecognized independent tests $file" }
    }
    if ($batch.verdict -notin 'PASS','FAIL','INCOMPLETE','ERROR','DEMO_VERIFIED') { throw "Incomplete batch $file" }
    if ($batch.suite -in 'Demo','Fault','Recovery') { throw 'Fault injection / recovery experiments require separate reporting.' }
    $root = Split-Path -Parent (Get-Item -LiteralPath $file).FullName
    foreach ($entry in $batch.runs) {
        if ($entry.report -notmatch '^[a-z0-9_-]+/run\.json$') { throw "Invalid report path $($entry.report)" }
        $path = Join-Path $root $entry.report
        $r = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        if ([bool]$r.synthetic -ne $sampleBatch) { throw "Inconsistent sample marker: $path" }
        if ($r.runId -ne $entry.runId -or $seen[$r.runId] -or $r.verdict -ne $entry.result) { throw "Invalid or duplicate run $path" }
        $seen[$r.runId] = $true
        if ($r.test -in 'Fault','Recovery' -or $r.arguments -match '-ellenRemoveKey1') { throw "Unexpected injection $path" }
        $xml = Join-Path (Split-Path -Parent $path) 'Results.xml'
        if ($r.xmlSha256 -and (Get-QAInputHash $xml) -ne $r.xmlSha256) { throw "Changed XML $xml" }
        $doc = [xml]::new()
        $doc.XmlResolver = $null
        if ($r.xmlSha256) { $doc.Load($xml) }
        $keyboardCondition = $r.arguments -cmatch '(?:^|\s)-ellenConditions(?:\s|$)'
        if (($batch.independentCases -or $keyboardCondition) -and $r.test -ceq 'Zone4b' -and $r.verdict -eq 'PASS') {
            $trace = Join-Path (Split-Path -Parent $path) 'trace.jsonl'
            if ($r.arguments -notmatch '(?:^|\s)-ellenPlatformCheck(?:\s|$)' -or !$r.neutralTraceSha256 -or
                (Get-QAInputHash $trace) -ne $r.neutralTraceSha256) { throw "Missing or changed AI-05 trace $path" }
            Assert-QANeutralRide $trace ([string]$doc.SelectSingleNode('//test-case/output').InnerText)
        }
        if ($r.journeyChecksRequired -and ($r.expectedCases.'E2E-01' -cne $finalFixture -or
                @($r.expectedCases.PSObject.Properties.Name).Count -ne 1)) { throw "Invalid shared fixture $path" }
        foreach ($id in $r.expectedCases.PSObject.Properties.Name) {
            if ($id -like 'DG-*') { continue }
            if ($id -in $conditionIds -and ($batch.conditionInput -ceq 'Keyboard' -or $keyboardCondition)) {
                if (!$keyboardCondition -or $batch.conditionInput -cne 'Keyboard') { throw "Mismatched keyboard condition $path" }
                if ($r.verdict -eq 'PASS') {
                    $trace = Join-Path (Split-Path -Parent $path) 'trace.jsonl'
                    if (!$r.keyboardTraceSha256 -or (Get-QAInputHash $trace) -ne $r.keyboardTraceSha256) {
                        throw "Missing or changed keyboard trace $path"
                    }
                    Assert-QAKeyboardCondition $r $id $trace ([string]$doc.SelectSingleNode('//test-case/output').InnerText)
                }
            }
            # Select the model BEFORE comparing run timestamps. A later ONNX
            # comparison must not replace the signed-off model's result.
            $name = $r.expectedCases.$id
            if ($id -ceq 'E2E-01') {
                if ($catalog.$id -cne $finalFixture -or $r.test -cne 'Journey' -or
                    $name -cnotin $legacyFixture,$finalFixture) {
                    throw "Catalog mismatch $id"
                }
                $isFinal = $name -ceq $finalFixture
                if (($isFinal -and $batch.journeyModel -cne 'best-9034.pt') -or
                    (!$isFinal -and $batch.journeyModel)) { throw "Journey model mismatch $path" }
                if ($isFinal -ne ($JourneyModel -eq 'Final')) {
                    $skippedJourneys++
                    continue
                }
                if ($isFinal -and $r.verdict -in 'PASS','FAIL') {
                    $modelHash = Get-QAInputHash "$PSScriptRoot/../ReinforcementLearning/Final/best-9034.pt"
                    if ($r.models.'best-9034.pt' -ne $modelHash) { throw "Unexpected final model $path" }
                    foreach ($fileName in 'Editor.log','keys.bin','final.json') {
                        $evidence = Join-Path (Split-Path -Parent $path) $fileName
                        if (!$r.evidenceSha256.$fileName -or (Get-QAInputHash $evidence) -ne $r.evidenceSha256.$fileName) {
                            throw "Missing or changed final evidence $evidence"
                        }
                    }
                }
            } elseif (!$catalog.$id -or $catalog.$id -cne $name) { throw "Catalog mismatch $id" }
            if ($batch.independentCases -and $id -in $conditionIds) {
                if ($r.suite -ne $batch.suite -or $r.test -cnotin $conditionJobs[$id] -or
                    ($id -ceq 'AI-05' -and $r.arguments -cnotmatch '(?:^|\s)-ellenPlatformCheck(?:\s|$)') -or
                    ($id -ceq 'PM-03' -and $r.arguments -cnotmatch ('(?:^|\s)-ellen' + $r.test.Substring(3) + 'Key(?:\s|$)'))) {
                    throw "Unexpected independent test $id in $path"
                }
            }
            # Never fill a missing path in the keyboard-only tests with an older policy attempt.
            if (($id -in $conditionIds -and ([bool]$batch.independentCases -ne $splitReports -or
                    ($keyboardScope -and !$keyboardCondition))) -or
                ($splitReports -and ($id -in $linkedIds -or ($id -ceq 'E2E-01' -and !$report.split)))) {
                $skipped[$id] = $true
                continue
            }
            $item = @($r.cases | Where-Object caseId -eq $id)
            $node = @($doc.SelectNodes('//test-case') | Where-Object { $_.GetAttribute('fullname') -ceq $name })
            $invalid = @($r.issues | Where-Object { $_ -notmatch '^[A-Za-z0-9_.-]+ (SETUP|NOT_RUN)$' }).Count -gt 0
            $status = if ($invalid -or $item.Count -ne 1 -or $node.Count -ne 1 -or
                $node[0].GetAttribute('result') -ne $item[0].result -or $item[0].classification -in 'NOT_RUN','SETUP') { 'Blocked' }
                elseif ($item[0].result -eq 'Passed' -and $item[0].classification -eq 'PASS') { 'Pass' }
                else { 'Fail' }
            $slot = 'case'
            if ($id -eq 'PM-03') {
                $slot = if ($r.test -eq 'KeyFirst' -or $r.arguments -match '-ellenFirstKey') { 'First' }
                    elseif ($r.test -eq 'KeyReturn' -or $r.arguments -match '-ellenReturnKey') { 'Return' }
                    else { $r.keyPath }
                if ($status -eq 'Pass' -and ($slot -notin 'First','Return' -or $r.keyPath -ne $slot)) { $status='Blocked' }
                if (!$slot) { $slot='Unknown' }
            }
            if ($id -eq 'TC-BOX-001') { $slot = $r.test }
            $stamp = ([datetimeoffset]$r.startedUtc).UtcDateTime
            $previous = $results[$id][$slot]
            if (!$previous -or $previous.time -lt $stamp) {
                # Use just this case's NUnit time, never the entire fixture or the play clock.
                $seconds = 0.0
                $classification = $message = ''
                if ($item.Count -eq 1) {
                    $classification = [string]$item[0].classification
                    $message = [string]$item[0].message
                    if ($node.Count -eq 1 -and $item[0].duration -ne $null -and $item[0].duration -ne '') {
                        $duration = [string]$item[0].duration
                        if ($duration -cne $node[0].GetAttribute('duration') -or
                            ![double]::TryParse($duration, [Globalization.NumberStyles]::Float,
                                [Globalization.CultureInfo]::InvariantCulture, [ref]$seconds) -or
                            $seconds -lt 0 -or [double]::IsNaN($seconds) -or [double]::IsInfinity($seconds)) {
                            throw "Invalid case duration $id in $path"
                        }
                    }
                }
                $attempt = [pscustomobject]@{
                    test=$r.test; status=$status; classification=$classification; message=$message
                    seconds=$seconds; runId=$r.runId; slot=$slot
                }
                if ($keyboardCondition) { $attempt | Add-Member -NotePropertyName source -NotePropertyValue 'Keyboard' }
                $results[$id][$slot] = @{status=$status;time=$stamp;attempt=$attempt}
            }
            if ($id -ceq 'E2E-01' -and $r.journeyChecksRequired -and $r.verdict -in 'PASS','FAIL') {
                if ($status -eq 'Blocked' -or !$r.xmlSha256 -or !$batch.journeyChecks -or
                    $r.journeyChecks.Count -ne $idsForRun.Count -or $r.cases.Count -ne (1+$idsForRun.Count)) {
                    throw "Missing or invalid shared run $path"
                }
                # Re-evaluate the hash-checked observer output, not a copied
                # status or the overall NUnit result. Preserve one duration.
                $log = Join-Path (Split-Path -Parent $path) 'Editor.log'
                foreach ($check in (Read-QAJourneyChecks $log -LegacyShared:$oldShared)) {
                    $cid = $check.caseId
                    $derived = ConvertTo-QAJourneyCase $check
                    $raw = @($r.journeyChecks | Where-Object caseId -CEQ $cid)
                    $saved = @($r.cases | Where-Object caseId -CEQ $cid)
                    if ($raw.Count -ne 1 -or $saved.Count -ne 1 -or
                        ($raw[0] | ConvertTo-Json -Depth 5 -Compress) -cne ($check | ConvertTo-Json -Depth 5 -Compress) -or
                        $saved[0].source -cne 'FINAL_CHECK' -or $saved[0].test -cne $cid -or
                        $saved[0].classification -cne $derived.classification -or $saved[0].result -cne $derived.result -or
                        $saved[0].message -cne $derived.message -or ($cid -eq 'PM-03' -and $check.keyPath -cne $r.keyPath)) {
                        throw "Changed shared result $cid in $path"
                    }
                    $state = Get-QAJourneyStatus $derived
                    $pathSlot = if ($cid -ne 'PM-03') { 'case' } elseif ($check.keyPath) { $check.keyPath } else { 'Unknown' }
                    if (!$shared[$cid]) { $shared[$cid] = @{} }
                    $prior = $shared[$cid][$pathSlot]
                    # A non-occurrence does not invalidate a previous real
                    # observation of the same condition in the selected runs.
                    if ($prior -and $prior.status -ne 'Incomplete' -and
                        ($state -eq 'Incomplete' -or $prior.time -ge $stamp)) { continue }
                    if ($prior -and $state -eq 'Incomplete' -and $prior.time -ge $stamp) { continue }
                    $attempt = [pscustomobject]@{
                        test=$r.test; source='FINAL_CHECK'; status=$state; classification=$derived.classification
                        message=$derived.message; seconds=0.0; runId=$r.runId; slot=$pathSlot
                    }
                    $shared[$cid][$pathSlot] = @{ status=$state; time=$stamp; attempt=$attempt }
                }
            }
        }
    }
}
# Never use standalone ONNX fixtures for the linked tests.
foreach ($cid in $shared.Keys) { $results[$cid] = $shared[$cid] }
if ($skipped.Count) {
    Write-Warning "Excluded records from a different test scope: $(($skipped.Keys | Sort-Object) -join ', ')."
}
if ($shared['PM-03'].Count -gt 1 -and $shared['PM-03'].Unknown.status -eq 'Incomplete') {
    $shared['PM-03'].Remove('Unknown')
}
if ($skippedJourneys) {
    Write-Warning "E2E-01: selected $JourneyModel. Excluded $skippedJourneys run(s) of the other model."
    if (!$results['E2E-01'].Count) { Write-Warning "No matching E2E-01 run. Result: Incomplete." }
}
function Get-QAVerdict([string]$id) {
    $part = $results[$id]
    $states = @($part.Values | ForEach-Object { $_.status })
    if ($states -contains 'Fail') { return 'Fail' }
    if ($states -contains 'Blocked') { return 'Blocked' }
    if (!$states.Count -or $states -contains 'Incomplete') { return 'Incomplete' }
    if ($id -eq 'PM-03' -and (!$part.First -or !$part.Return)) { return 'Incomplete' }
    if ($id -eq 'TC-BOX-001' -and $states.Count -lt 3) { return 'Incomplete' }
    return 'Pass'
}
foreach ($id in $ids) {
    $part = $results[$id]
    $seconds = 0.0
    $attempts = @(foreach ($slot in ($part.Keys | Sort-Object)) {
        $seconds += $part[$slot].attempt.seconds
        $part[$slot].attempt
    })
    $fixture = if ($shared[$id]) { $id }
        elseif ($id -ceq 'E2E-01' -and $JourneyModel -eq 'Legacy') { $legacyFixture } else { $catalog.$id }
    [pscustomobject]@{
        caseId=$id; status=(Get-QAVerdict $id); seconds=$seconds
        attempts=$attempts; fixture=$fixture
    }
}
