# Offline regression checks using only temporary synthetic data.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
. "$PSScriptRoot/JourneyTiming.ps1"
$repo = Split-Path -Parent $PSScriptRoot
$export = Join-Path $PSScriptRoot 'Export-QAResult.ps1'
$dir = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('JourneyReports-' + [guid]::NewGuid().ToString('N')))).FullName
$checks = 0
function Assert-Report([bool]$Condition,[string]$Label) {
    if (!$Condition) { throw "FAIL $Label ($dir)" }
    $script:checks++
    Write-Output "OK $Label"
}
function Read-ReportJson([string]$FileName) {
    Get-Content -Raw -Encoding UTF8 -LiteralPath $FileName | ConvertFrom-Json
}
function Read-ReportBook([string]$FileName) {
    $archive = [IO.Compression.ZipFile]::OpenRead($FileName)
    $tc = @{}
    $titles = @()
    $labels = @{}
    $internalLinks = @()
    try {
        $guideRelation = $false
        $planRels = $archive.GetEntry('xl/worksheets/_rels/sheet1.xml.rels')
        if ($planRels) {
            $stream = $planRels.Open()
            $rels = [xml]::new()
            $rels.XmlResolver = $null
            try { $rels.Load($stream) } finally { $stream.Dispose() }
            $guideRelation = @($rels.Relationships.Relationship | Where-Object { $_.Target -like '*SetupGuide.md' }).Count -gt 0
        }
        foreach ($i in 1..8) {
            $stream = $archive.GetEntry("xl/worksheets/sheet$i.xml").Open()
            $sheet = [xml]::new()
            $sheet.XmlResolver = $null
            try { $sheet.Load($stream) } finally { $stream.Dispose() }
            foreach ($link in $sheet.SelectNodes("//*[local-name()='hyperlink' and @location]")) {
                $internalLinks += "$i/$($link.ref)=$($link.location)"
            }
            if ($i -eq 8) { continue }
            $titles += $sheet.SelectSingleNode("//*[local-name()='c' and @r='B2']/*[local-name()='v']").InnerText
            if ($i -in 1,2,5,6) {
                foreach ($cell in $sheet.SelectNodes("//*[local-name()='c']")) {
                    $labels["$i/$($cell.r)"] = $cell.SelectSingleNode("*[local-name()='v']").InnerText
                }
            }
            if ($i -eq 1) {
                $guideLink = $null -ne $sheet.SelectSingleNode("//*[local-name()='hyperlink' and @ref='B13']")
                $guideLabel = $sheet.SelectSingleNode("//*[local-name()='c' and @r='B13']/*[local-name()='v']").InnerText
                $guideText = $sheet.SelectSingleNode("//*[local-name()='c' and @r='C13']/*[local-name()='v']").InnerText
            }
            if ($i -eq 2) {
                $total = [int]$sheet.SelectSingleNode("//*[local-name()='c' and @r='C7']/*[local-name()='v']").InnerText
                continue
            }
            if ($i -lt 3) { continue }
            foreach ($row in $sheet.worksheet.sheetData.row) {
                if ([int]$row.GetAttribute('r') -lt 13) { continue }
                $id = $row.SelectSingleNode("*[local-name()='c' and starts-with(@r,'K')]/*[local-name()='v']").InnerText
                if (!$id) { continue }
                if ($tc.ContainsKey($id)) { throw "Duplicate $id" }
                $tc[$id] = $row.SelectSingleNode("*[local-name()='c' and starts-with(@r,'H')]/*[local-name()='v']").InnerText
            }
        }
    } finally { $archive.Dispose() }
    [pscustomobject]@{
        Cases=$tc; Pass=$total; Titles=$titles; InternalLinks=$internalLinks; Labels=$labels
        GuideLink=$guideLink; GuideLabel=$guideLabel; GuideText=$guideText; GuideRelation=$guideRelation
    }
}
function Test-PortableGuide($Book) {
    !$Book.GuideLink -and !$Book.GuideRelation -and $Book.GuideLabel -eq '설치 안내' -and
        $Book.GuideText.Contains('Docs/SetupGuide.md')
}
function Compare-ReportBook($Actual,$Expected) {
    if ($Actual.Cases.Count -ne 57 -or $Expected.Cases.Count -ne 57 -or $Actual.Pass -ne $Expected.Pass) { return $false }
    foreach ($id in $Expected.Cases.Keys) {
        if ($Actual.Cases[$id] -cne $Expected.Cases[$id]) { return $false }
    }
    return $true
}
$sample = Join-Path $dir 'Samples'
& "$PSScriptRoot/New-QASample.ps1" -OutputDirectory $sample
$all = "$sample/All/summary.json"
$legacyPath = "$sample/Legacy/summary.json"
$finalPath = "$sample/Final/summary.json"
$baseline = (Get-FileHash -LiteralPath "$repo/Docs/TestCases.xlsx").Hash
$template = Read-ReportBook "$repo/Docs/TestCases.xlsx"
if ($template.Cases.Count -ne 57 -or @($template.Cases.Values | Where-Object { $_ -cne 'Incomplete' }).Count) {
    throw 'Expected 57 Incomplete cases in the original TC workbook'
}
Assert-Report ($template.Labels['2/C21'] -eq '9' -and $template.Labels['2/C26'] -eq '4' -and
    $template.Labels['5/K13'] -eq 'E2E-01' -and $template.Labels['6/K15'] -eq 'AI-05' -and
    $template.Labels['6/F15'].Contains('0.64') -and $template.Labels['6/F15'].Contains('0.25') -and
    $template.InternalLinks -contains "2/B19='메인 시나리오 연동 테스트'!B2" -and
    $template.InternalLinks -contains "2/B24='독립 기능 테스트'!B2" -and
    $template.InternalLinks -contains "5/B13='Plan'!C39" -and
    $template.InternalLinks -contains "6/B15='Plan'!C36") 'template links, linked 9 and independent 4'
# Box2 fails in All. The legacy model has a later, separate E2E-01 failure.
$expected = [pscustomobject]@{Cases=@{}; Pass=56}
foreach ($id in $template.Cases.Keys) {
    $expected.Cases[$id] = if ($id -eq 'TC-BOX-001') { 'Fail' } else { 'Pass' }
}
$prior = [pscustomobject]@{Cases=$expected.Cases.Clone(); Pass=55}
$prior.Cases['E2E-01'] = 'Fail'

$reports = @($all,$legacyPath)
& $export -SummaryPath $reports -OutputPath "$dir/Final.xlsx" -WarningAction SilentlyContinue | Out-Null
$final = Read-ReportBook "$dir/Final.xlsx"
Assert-Report (Compare-ReportBook $final $expected) 'all 57 final results and progress'
& $export -SummaryPath $reports -JourneyModel Legacy -OutputPath "$dir/Legacy.xlsx" -WarningAction SilentlyContinue | Out-Null
$legacy = Read-ReportBook "$dir/Legacy.xlsx"
Assert-Report (Compare-ReportBook $legacy $prior) 'all 57 legacy results and progress'
Assert-Report ($legacy.Labels['5/M13'] -eq 'Legacy ONNX' -and $legacy.Labels['1/C39'].Contains('-LegacyJourney') -and
    !($legacy.Labels.Values -match 'best-9034\.pt') -and $final.Labels['5/M13'] -eq 'best-9034.pt') 'comparison labels'
foreach ($book in $final,$legacy) {
    Assert-Report ($book.Labels['1/C36'].Contains('-Stage Zone4b') -and
        !$book.Labels['6/F15'].Contains('0.64') -and !($book.Labels.Values -match '-Suite Conditions') -and
        $book.Labels['1/C17'].Contains('샘플 데이터')) 'single-stage and sample instructions'
}
$tagged = @(($legacy.Titles + $final.Titles) | Where-Object { $_.StartsWith('[샘플] ') })
Assert-Report ($tagged.Count -eq 14 -and !($template.Titles -match '^\[샘플\]')) 'sample labels on all seven sheets for both models'
Assert-Report ($template.GuideLink -and $template.GuideRelation -and (Test-PortableGuide $final) -and
    (Test-PortableGuide $legacy)) 'only the template links to a neighboring setup guide'
$editorBatch = Read-ReportJson $all
$editorBatch | Add-Member -NotePropertyName executionMode -NotePropertyValue UnityEditor
$editorPath = "$sample/All/Editor.json"
$editorBatch | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $editorPath -Encoding UTF8
& $export -SummaryPath $editorPath -OutputPath "$dir/Editor.xlsx" | Out-Null
$editor = Read-ReportBook "$dir/Editor.xlsx"
Assert-Report ((Test-PortableGuide $editor) -and $editor.GuideText.Contains('QA Automation') -and
    $editor.Labels['5/B2'].Contains('Unity Editor') -and (Compare-ReportBook $editor $expected)) 'portable Unity editor instructions and results'
$expectedLinks = $template.InternalLinks -join '|'
Assert-Report (@(@($final,$legacy,$editor) | Where-Object { ($_.InternalLinks -join '|') -cne $expectedLinks }).Count -eq 0) `
    "all $($template.InternalLinks.Count) internal links preserved"
& $export -SummaryPath @($legacyPath,$all) -OutputPath "$dir/Reverse.xlsx" -WarningAction SilentlyContinue | Out-Null
Assert-Report (Compare-ReportBook (Read-ReportBook "$dir/Reverse.xlsx") $expected) 'later legacy failure listed first'

& $export -SummaryPath $legacyPath -OutputPath "$dir/NoFinal.xlsx" -WarningAction SilentlyContinue -WarningVariable note | Out-Null
$missing = Read-ReportBook "$dir/NoFinal.xlsx"
Assert-Report ($missing.Cases['E2E-01'] -eq 'Incomplete' -and $missing.Pass -eq 0 -and "$note" -match 'Incomplete') 'no silent fallback to ONNX'
& $export -SummaryPath $finalPath -JourneyModel Legacy -OutputPath "$dir/NoLegacy.xlsx" -WarningAction SilentlyContinue | Out-Null
$other = Read-ReportBook "$dir/NoLegacy.xlsx"
Assert-Report ($other.Cases['E2E-01'] -eq 'Incomplete' -and $other.Pass -eq 0) 'no silent fallback to final model'

# Only edit the temporary synthetic data. Never modify a real test report.
$unmarked = Read-ReportJson $legacyPath
$unmarked.PSObject.Properties.Remove('synthetic')
$unmarkedPath = "$sample/Legacy/Unmarked.json"
$unmarked | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $unmarkedPath -Encoding UTF8
foreach ($kind in 'Mixed','Unmarked') {
    $inputs = if ($kind -eq 'Mixed') { @($all,$unmarkedPath) } else { $unmarkedPath }
    $reason = if ($kind -eq 'Mixed') { '^Cannot combine sample data' } else { '^Inconsistent sample marker' }
    $rejected = $false
    try { & $export -SummaryPath $inputs -OutputPath "$dir/$kind.xlsx" | Out-Null }
    catch { if ($_.Exception.Message -notmatch $reason) { throw }; $rejected = $true }
    Assert-Report ($rejected -and !(Test-Path "$dir/$kind.xlsx")) "$kind sample data rejected"
}

$mislabelled = Read-ReportJson $legacyPath
$mislabelled | Add-Member -NotePropertyName journeyModel -NotePropertyValue 'best-9034.pt'
$mislabelled | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $legacyPath -Encoding UTF8
$rejected = $false
try { & $export -SummaryPath $legacyPath -OutputPath "$dir/Wrong.xlsx" | Out-Null }
catch { if ($_.Exception.Message -notmatch 'Journey model mismatch') {throw}; $rejected=$true }
Assert-Report ($rejected -and !(Test-Path "$dir/Wrong.xlsx")) 'mislabelled fixture rejected'

$oldDir = "$sample/Legacy/Journey"
$t = Get-QAJourneyTiming $oldDir (Read-ReportJson "$oldDir/run.json")
Assert-Report ($null -eq $t.playSeconds -and $t.testSeconds -eq 15.75) 'no invented ONNX play time'
$finalDir = "$sample/Final/Journey"
$run = Read-ReportJson "$finalDir/run.json"
$t = Get-QAJourneyTiming $finalDir $run
Assert-Report ($t.testSeconds -eq 15.75 -and $t.playSeconds -eq 12.5) 'separate test and play clocks'

# A later final-model timeout has an XML duration and only the log's play clock.
$batch = Read-ReportJson $finalPath
$batch.verdict = $batch.runs[0].result = $run.verdict = 'FAIL'
$batch.runs[0].passed = 0
$batch.runs[0].failed = 1
$run.routeResult = 'timeout'
$run.cases[0].result = 'Failed'
$run.cases[0].classification = 'RUN_FAIL'
$run.cases[0].duration = '601.500'
$xml = [xml](Get-Content -LiteralPath "$finalDir/Results.xml" -Raw -Encoding UTF8)
$node = $xml.SelectSingleNode('//test-case')
$node.SetAttribute('result','Failed')
$node.SetAttribute('duration','601.500')
$xml.Save("$finalDir/Results.xml")
$run.xmlSha256 = (Get-FileHash -LiteralPath "$finalDir/Results.xml").Hash
@{synthetic=$true;seed=$run.seed} | ConvertTo-Json | Set-Content -LiteralPath "$finalDir/final.json" -Encoding UTF8
'FINAL_ROUTE result=timeout synthetic=true elapsed=600.0' | Set-Content -LiteralPath "$finalDir/Editor.log" -Encoding UTF8
foreach ($file in 'final.json','Editor.log') {
    $run.evidenceSha256.$file = (Get-FileHash -LiteralPath "$finalDir/$file").Hash
}
$run | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$finalDir/run.json" -Encoding UTF8
$batch | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $finalPath -Encoding UTF8
$t = Get-QAJourneyTiming $finalDir $run
Assert-Report ($t.testSeconds -eq 601.5 -and $t.playSeconds -eq 600) 'timeout falls back to verified play clock'
& $export -SummaryPath @($finalPath,$all) -OutputPath "$dir/Timeout.xlsx" | Out-Null
Assert-Report (Compare-ReportBook (Read-ReportBook "$dir/Timeout.xlsx") $prior) 'latest final result wins even when listed first'

foreach ($file in 'Results.xml','Editor.log') {
    Add-Content -LiteralPath "$finalDir/$file" -Value 'changed' -Encoding UTF8
    $rejected = $false
    try {
        if ($file -eq 'Results.xml') { & $export -SummaryPath $finalPath -OutputPath "$dir/Tampered.xlsx" | Out-Null }
        else { Get-QAJourneyTiming $finalDir $run | Out-Null }
    } catch {
        if ($_.Exception.Message -notmatch '^Changed (XML|timeout evidence) ') { throw }
        $rejected = $true
    }
    Assert-Report ($rejected -and !(Test-Path "$dir/Tampered.xlsx")) "changed $file rejected"
}
Assert-Report ((Get-FileHash -LiteralPath "$repo/Docs/TestCases.xlsx").Hash -eq $baseline) 'unchanged input template'
Write-Output "Journey reporting checks passed: $checks. Files: $dir"
