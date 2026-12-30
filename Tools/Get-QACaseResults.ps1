# Verify archived Unity runs and emit a single row per non-diagnostic test case.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]] $SummaryPath,
    [ValidateSet('Final','Legacy')] [string] $JourneyModel = 'Final'
)
$ErrorActionPreference = 'Stop'
# Use the stream overload even in preview mode. In Windows PowerShell 5.1
# Get-FileHash -LiteralPath can return nothing under an inherited -WhatIf.
function Get-QAInputHash([string]$FilePath) {
    $inputStream = [IO.File]::OpenRead($FilePath)
    try { return (Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash }
    finally { $inputStream.Dispose() }
}
$catalog = Get-Content -LiteralPath "$PSScriptRoot/../Config/CaseCatalog.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$results = @{}
$skippedJourneys = 0
$finalFixture = 'EllenQA.FinalJourneyTests.OriginalRoute_9034'
$legacyFixture = 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages'
$ids = @($catalog.PSObject.Properties.Name | Where-Object { $_ -notlike 'DG-*' })
foreach ($id in $ids) { $results[$id] = @{} }
$seen = @{}
$sampleBatch = $null
foreach ($file in $SummaryPath) {
    $batch = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($null -ne $sampleBatch -and $sampleBatch -ne [bool]$batch.synthetic) {
        throw 'Cannot combine sample data and actual Unity results.'
    }
    $sampleBatch = [bool]$batch.synthetic
    if ($batch.verdict -notin 'PASS','FAIL','ERROR','DEMO_VERIFIED') { throw "Incomplete batch $file" }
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
        foreach ($id in $r.expectedCases.PSObject.Properties.Name) {
            if ($id -like 'DG-*') { continue }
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
                $results[$id][$slot] = @{status=$status;time=$stamp;attempt=$attempt}
            }
        }
    }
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
    if (!$states.Count) { return 'Incomplete' }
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
    $fixture = if ($id -ceq 'E2E-01' -and $JourneyModel -eq 'Legacy') { $legacyFixture } else { $catalog.$id }
    [pscustomobject]@{
        caseId=$id; status=(Get-QAVerdict $id); seconds=$seconds
        attempts=$attempts; fixture=$fixture
    }
}
