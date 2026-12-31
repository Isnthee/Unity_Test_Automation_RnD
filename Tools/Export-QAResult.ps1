# Make a result copy from the repository template. Excel, COM and Unity are not required.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]] $SummaryPath,
    [Parameter(Mandatory)] [string] $OutputPath,
    [string] $Template,
    [ValidateSet('Final','Legacy')] [string] $JourneyModel = 'Final'
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/JourneyChecks.ps1"
# Windows PowerShell 5.1 can bind -File parameters before PSScriptRoot is set.
if (!$PSBoundParameters.ContainsKey('Template')) { $Template = Join-Path $PSScriptRoot '../Docs/TestCases.xlsx' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ([IO.Path]::GetExtension($target) -ne '.xlsx' -or (Test-Path -LiteralPath $target)) {
    throw 'Choose a NEW .xlsx output filename. Existing files are never overwritten.'
}
$rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $SummaryPath -JourneyModel $JourneyModel)
$oldShared = $split = $false
$editorOnly = $JourneyModel -eq 'Final' -and $SummaryPath.Count -gt 0
foreach ($src in $SummaryPath) {
    $summary = Get-Content -LiteralPath $src -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($summary.journeyChecks.Count -eq 12) { $oldShared = $true }
    if ($summary.journeyChecks.Count -eq 8 -or $summary.independentCases) { $split = $true }
    if ($summary.executionMode -ne 'UnityEditor') { $editorOnly = $false }
}
$oldShared = $oldShared -and !$split -and $JourneyModel -eq 'Final'
# Get-QACaseResults has verified that all inputs have the same origin.
$sampleOnly = [bool]$summary.synthetic
$statuses = @{}
foreach ($result in $rows) { $statuses[$result.caseId] = $result.status }
function Read-QAXml([string]$part) {
    $stream = $archive.GetEntry($part).Open()
    $s = [xml]::new()
    $s.XmlResolver = $null
    try { $s.Load($stream) } finally { $stream.Dispose() }
    return $s
}
function Save-QAXml([string]$part,[xml]$sheet) {
    $stream = $archive.GetEntry($part).Open()
    try { $stream.SetLength(0); $sheet.Save($stream) } finally { $stream.Dispose() }
}
function Remove-QAPlanGuideLink([xml]$plan) {
    # Only the original workbook lives next to SetupGuide.md. A report can move anywhere.
    $link = $plan.SelectSingleNode("//*[local-name()='hyperlink' and @ref='B13']")
    if (!$link) { return }
    $id = $link.GetAttribute('id','http://schemas.openxmlformats.org/officeDocument/2006/relationships')
    $part = 'xl/worksheets/_rels/sheet1.xml.rels'
    $rels = Read-QAXml $part
    $rel = $rels.SelectNodes("/*/*[local-name()='Relationship']") | Where-Object { $_.GetAttribute('Id') -ceq $id }
    if (!$rel -or $rel.Type -notlike '*/hyperlink' -or $rel.TargetMode -ne 'External' -or
        $rel.Target -notmatch '(^|[\\/])SetupGuide\.md$') {
        throw 'Unexpected Plan B13 link in the workbook template.'
    }
    $links = $link.ParentNode
    [void]$links.RemoveChild($link)
    if (!$links.HasChildNodes) { [void]$links.ParentNode.RemoveChild($links) }
    # A relationship can be shared by more than one cell.
    if ($plan.SelectNodes("//*[local-name()='hyperlink']/@*[local-name()='id']") |
            Where-Object { $_.Value -ceq $id }) { return }
    [void]$rels.DocumentElement.RemoveChild($rel)
    if ($rels.DocumentElement.HasChildNodes) { Save-QAXml $part $rels }
    else { $archive.GetEntry($part).Delete() }
}
function Set-QACache([xml]$sheet,[string]$address,[double]$number) {
    $v = $sheet.SelectSingleNode("//*[local-name()='c' and @r='$address']/*[local-name()='v']")
    if ($null -eq $v) { throw "Missing formula cache $address" }
    $v.InnerText = $number.ToString('R',[Globalization.CultureInfo]::InvariantCulture)
}
function Set-QAReportLabels([xml]$Sheet, [hashtable]$Labels) {
    foreach ($address in $Labels.Keys) {
        $v = $Sheet.SelectSingleNode("//*[local-name()='c' and @t='str' and @r='$address']/*[local-name()='v']")
        if (!$v) { throw "Expected text at $address in the workbook template." }
        $v.InnerText = $Labels[$address]
    }
}
function Set-QASampleTitle([xml]$Sheet) {
    $title = $Sheet.SelectSingleNode("//*[local-name()='c' and @r='B2']/*[local-name()='v']")
    if (!$title) { throw 'Missing worksheet title in sample export.' }
    $title.InnerText = '[샘플] ' + $title.InnerText
}
# Buffer the copy until all IDs, formulas and native sheet names have been validated.
$buffer = [IO.MemoryStream]::new()
try {
    # Read the last saved template even while Excel has it open for editing.
    $source = [IO.File]::Open((Get-Item -LiteralPath $Template).FullName, [IO.FileMode]::Open,
        [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try { $source.CopyTo($buffer) } finally { $source.Dispose() }
    $buffer.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($buffer,[IO.Compression.ZipArchiveMode]::Update,$true)
    try {
        $plan = Read-QAXml 'xl/worksheets/sheet1.xml'
        $progress = Read-QAXml 'xl/worksheets/sheet2.xml'
        Remove-QAPlanGuideLink $plan
        Set-QAReportLabels $plan @{
            B13='설치 안내'
            C13='저장소의 Docs/SetupGuide.md 참고 / 메인 시나리오 테스트 전 Python 환경 준비'
        }
        if ($JourneyModel -eq 'Legacy') {
            # Keep the submitted template intact. Label every visible comparison
            # surface so the workbook stays unambiguous after being renamed.
            Set-QAReportLabels $plan @{
                B2='2D Game Kit QA PLAN  ·  이전 모델 비교용'
                C7='메인 시나리오는 이전 구간별 ONNX 모델 연결 실행 결과만 집계 / 최종 모델 실행 제외'
                C39='.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Journey -LegacyJourney'
                B44='최종 모델 별도 측정'
                C47='이전 모델 비교용 / 배속 및 조작 보조 설정은 해당 실행의 summary.json에서 확인'
                C48='이전 모델 전체 테스트는 Unity 테스트 60회 / 열쇠 획득 2회와 상자 밀기 3회는 각각 1건으로 집계'
                C50='.\Tools\Run-QA.ps1 -ProjectPath $project -Suite All -LegacyJourney -Profile Assisted -RepeatActions -ShotAssist -StochasticRecovery -FixedTime -MonitorMusic'
            }
            Set-QAReportLabels $progress @{B2='2D Game Kit PROGRESS  ·  이전 모델 비교용'}
        } elseif ($editorOnly) {
            Set-QAReportLabels $plan @{
                B2='2D Game Kit QA PLAN  ·  Unity Editor'
                C13='Unity에서 Tools → QA Automation 선택 / 저장소의 Docs/SetupGuide.md 참고'
                C39='Tools → QA Automation → 메인 시나리오 연동 테스트 → 테스트 실행'
                C50='Tools → QA Automation → 전체 테스트 → 테스트 실행'
            }
            Set-QAReportLabels $progress @{B2='2D Game Kit PROGRESS  ·  Unity Editor'}
        }
        if (!$oldShared -and !$split -and $JourneyModel -eq 'Final') {
            Set-QAReportLabels $plan @{
                C7='기능별 단독 실행 기록과 메인 시나리오 기록을 개별 집계'
                C48='전체 테스트의 실행 횟수는 해당 실행의 summary.json 참고 / 메인 시나리오 반복 측정은 별도 집계'
            }
        }
        if ($split -and $editorOnly) {
            $labels = @{}
            foreach ($n in (28,29,31,32,33,34,37,38,39)) {
                $labels["C$n"]='Tools → QA Automation → 메인 시나리오 연동 테스트 → 테스트 실행'
            }
            foreach ($n in (30,35,36,52)) {
                $labels["C$n"]='Tools → QA Automation → 독립 기능 테스트 → 테스트 실행'
            }
            Set-QAReportLabels $plan $labels
        }
        if ($oldShared) {
            $sharedCommand = if ($editorOnly) { 'Tools → QA Automation → 메인 시나리오 + 자동 플레이 → 테스트 실행' }
                else { '.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Journey' }
            $labels = @{
                C7='메인 시나리오 1건과 주요 기능 12건을 best-9034.pt 한 판에서 함께 확인'
                C46='최종 모델에 조작 보조 없음 / 개별 구간 재현용 ONNX 별도 실행 가능'
                C47='1배속, 배경음악 켬 / 실행 시간은 메인 시나리오에 한 번만 반영'
                C48='전체 57건은 Unity 테스트 47회에 동시 검증 12건 포함 / 상자 밀기 3회는 한 건으로 집계'
            }
            foreach ($n in (28..39 + 52)) { $labels["C$n"]=$sharedCommand }
            if (!$editorOnly) { $labels.C50='.\Tools\Run-QA.ps1 -ProjectPath $project -Suite All' }
            Set-QAReportLabels $plan $labels
        }
        if ($sampleOnly) {
            Set-QASampleTitle $plan
            Set-QASampleTitle $progress
        }
        Save-QAXml 'xl/worksheets/sheet1.xml' $plan
        $found = @{}
        $total = $pass = $pending = 0
        foreach ($i in 3..7) {
            $sheet = Read-QAXml "xl/worksheets/sheet$i.xml"
            if ($i -eq 6 -and $JourneyModel -eq 'Legacy') {
                Set-QAReportLabels $sheet @{
                    B2='메인 시나리오 테스트  ·  이전 모델 비교용'
                    E5="1. Zone 1 → Zone 2 → Zone 3 → Zone 2 → Zone 4 → Zone 2 보스방 입구까지 진행`n2. 구간별 ONNX 모델을 연결한 이전 실행 결과만 집계`n3. 배속과 조작 보조는 실행 당시 설정 확인`n4. 최종 모델의 반복 측정은 별도 집계"
                    E13="Zone 1에서 새로 시작`nHP 5, 보유 아이템 없음`n이전 모델 선택 (구간별 ONNX)"
                    F13="1. 이전 모델로 메인 시나리오 실행`n2. 각 구간 통과와 지역 이동 전후 아이템 확인`n3. 마지막 지역의 보스방 입구 도달 여부 확인"
                    G13="600초 미만에 16개 구간 순서대로 통과`n최종 HP 1 이상, 무기 2종과 열쇠 3종 보유`n보스방 입구 도달"
                    M13='Legacy ONNX'
                }
            } elseif ($i -eq 6 -and $editorOnly) {
                Set-QAReportLabels $sheet @{
                    B2='메인 시나리오 테스트  ·  Unity Editor'
                    E13="사진 01  Zone1 우주선 앞에서 새로 시작`nHP 5, 보유 아이템 없음`nTools → QA Automation → 메인 시나리오 연동 테스트 선택`n모델 best-9034.pt, 1배속, 배경음악 켬"
                }
            }
            if ($oldShared -and $i -eq 5) {
                $caseText = Get-QAJourneyCaseText
                Set-QAReportLabels $sheet @{
                    E5="1. Zone1부터 최종 모델로 연속 진행 / 각 항목의 사진은 확인 위치 참고용`n2. 메인 시나리오와 별개로 기능별 결과 확인 / 시작 위치 지정 및 아이템 지급 없음`n3. Key1 첫 방문·재방문 두 경로 중 한쪽만 확인한 경우 PM-03은 Incomplete`n4. 낙하 등 필요한 상황이 발생하지 않은 경우 해당 항목 Incomplete"
                    E20=$caseText.'AI-04'.preconditions
                    F22=$caseText.'AI-06'.action
                    M24="강화학습 모델"
                }
            }
            if ($sampleOnly) { Set-QASampleTitle $sheet }
            $counts = @{Pass=0;Fail=0;Blocked=0;Incomplete=0;'N/A'=0}
            $n = 0
            foreach ($row in $sheet.SelectNodes("//*[local-name()='row']")) {
                if ([int]$row.GetAttribute('r') -lt 13) { continue }
                $cells = @{}
                foreach ($c in $row.SelectNodes("./*[local-name()='c']")) {
                    $cells[($c.GetAttribute('r') -replace '\d+$','')] = $c.SelectSingleNode("./*[local-name()='v']")
                }
                $id = [string]$cells.K.InnerText
                if (!$id) { continue }
                if (!$statuses.ContainsKey($id) -or $found[$id] -or $cells.H.InnerText -ne 'Incomplete') {
                    throw "Use the unfilled repository template. Check row $($row.r), ID $id."
                }
                $found[$id]=$true
                $status=$statuses[$id]
                $cells.H.InnerText=$status
                $counts[$status]++
                $n++
            }
            if (!$n) { throw "No cases in sheet $i" }
            $total += $n
            $pass += $counts.Pass
            $pending += $counts.Incomplete
            $j = 5
            foreach ($label in 'Pass','Fail','Blocked','Incomplete','N/A') {
                $j++
                Set-QACache $sheet "C$j" $counts[$label]
                Set-QACache $sheet "D$j" ($counts[$label]/$n)
            }
            Set-QACache $sheet D5 (1-$counts.Incomplete/$n)
            $baseRow=11+5*($i-3)
            Set-QACache $progress "D$baseRow" (1-$counts.Incomplete/$n)
            Set-QACache $progress "C$($baseRow+1)" $counts.Pass
            Set-QACache $progress "D$($baseRow+1)" ($counts.Pass/$n)
            Save-QAXml "xl/worksheets/sheet$i.xml" $sheet
        }
        if (Compare-Object @($statuses.Keys) @($found.Keys)) { throw 'Template / catalog mismatch' }
        Set-QACache $progress C7 $pass
        Set-QACache $progress D7 ($pass/$total)
        Set-QACache $progress D6 (1-$pending/$total)
        Save-QAXml 'xl/worksheets/sheet2.xml' $progress
    } finally { $archive.Dispose() }
    $out = [IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try { $buffer.WriteTo($out) } finally { $out.Dispose() }
    Write-Output "Written $target  total=$total pass=$pass incomplete=$pending JourneyModel=$JourneyModel"
} finally { $buffer.Dispose() }
