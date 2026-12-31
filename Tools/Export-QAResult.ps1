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
$split = $split -and $JourneyModel -eq 'Final'
$oldShared = $oldShared -and !$split -and $JourneyModel -eq 'Final'
$playIds = @('E2E-01') + @(Get-QALegacyJourneyCheckIds)
$conditionAttempts = @($rows | Where-Object { $_.caseId -in (Get-QAConditionIds) } | ForEach-Object attempts)
$keyboard = @($conditionAttempts | Where-Object source -ceq 'Keyboard').Count -gt 0
$oldConditions = !$keyboard -and $conditionAttempts.Count -gt 0 -and !$oldShared
$standalone = $JourneyModel -eq 'Legacy' -or (!$split -and !$oldShared -and
    @($rows | Where-Object { $_.attempts.Count -and $_.caseId -in $playIds }).Count -gt 0)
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
# Older reports and single-stage replays have the same case IDs as the
# current split run. Their instructions must describe the selected scope.
function Set-QASeparatePlan([xml]$Plan, [xml]$Progress) {
    $labels = @{
        C7='단독 테스트와 메인 시나리오를 각각 집계 / 실행하지 않은 항목은 Incomplete'
        C17='테스트별 run.json에서 cases의 caseId와 result 확인 / 반복 항목은 엑셀의 TC별 결과 확인'
        C18='사전 조건 미충족 시 Blocked / 경로별 테스트 중 한쪽만 통과한 경우 Incomplete'
        C22='아이템 유지 첫 방문은 C42, 재방문은 C30 / 기능 08~15번은 C49, 16~18번은 C51'
        B39='메인 시나리오'
        C39='기존 메인 시나리오 단독 실행 기록 / 현재 연동 테스트와 별도 집계'
        C46='구간별 모델의 조작 보조 설정은 각 실행의 run.json에서 확인'
        C47='실행별 배속은 summary.json의 playbackSpeed 항목 참고'
        C48='개별 테스트 기록을 TC별로 집계 / 메인 시나리오 반복 측정 제외'
        C50='기존 개별 실행 방식 / 현재 전체 테스트와 별도 집계'
    }
    $commands = @{
        C28='Smoke'; C29='AIStage -Stage Zone4h'; C30='Key1 -KeyPath Return'
        C31='Music'; C32='AIStage -Stage Zone3b'; C33='AIStage -Stage Zone3c'
        C34='AIStage -Stage Zone3d'; C35='AIStage -Stage Zone2b'; C36='AIStage -Stage Zone4b'
        C37='AIStage -Stage Zone4f'; C38='AIStage -Stage Zone4g'; C52='Retry'
    }
    foreach ($cell in $commands.Keys) {
        $labels[$cell] = '.\Tools\Run-QA.ps1 -ProjectPath $project -Suite ' + $commands[$cell]
    }
    Set-QAReportLabels $Plan $labels
    Set-QAReportLabels $Progress @{B19='메인 시나리오 및 개별 실행'; B24='조건별 개별 실행'}
}
function Set-QAPlaybackLabels([xml]$Sheet, [int]$Index) {
    if ($Index -eq 5) {
        if ($standalone) {
            $labels = @{
                B2='메인 시나리오 및 개별 실행'
                E5="1. 01번은 메인 시나리오 실행 기록, 02~09번은 구간별 단독 실행 기록`n2. 재현 위치와 선행 아이템은 각 항목의 Test-condition 참고`n3. 선택한 기록에 없는 항목은 Incomplete"
                E13="사진 01  Zone1 우주선 앞에서 새로 시작`nHP 5, 보유 아이템 없음`n최종 모델 단독 실행 기록"
                F13="1. Zone1에서 시작해 16개 구간 순서대로 이동`n2. 지역 이동 전후 보유 아이템 확인`n3. 마지막 Zone2에서 보스방 입구 도달 여부 확인"
            }
            foreach ($n in 14..21) { $labels["M$n"]='구간별 ONNX' }
            if ($JourneyModel -eq 'Legacy') {
                $labels.B2='메인 시나리오 및 개별 실행  ·  이전 모델 비교용'
                $labels.E13="사진 01  Zone1 우주선 앞에서 새로 시작`nHP 5, 보유 아이템 없음`n이전 모델 선택 (구간별 ONNX)"
                $labels.G13="600초 미만에 16개 구간 순서대로 통과`n최종 HP 1 이상, 무기 2종과 열쇠 3종 보유`n보스방 입구 도달"
                $labels.M13='Legacy ONNX'
            } elseif ($editorOnly) { $labels.B2 += '  ·  Unity Editor' }
            Set-QAReportLabels $Sheet $labels
        } elseif ($oldShared) {
            Set-QAReportLabels $Sheet @{
                B2='메인 시나리오 연동 테스트  ·  이전 기록'
                E5="1. best-9034.pt로 Zone1에서 시작해 완주 여부와 기능 12건을 같은 판에서 확인`n2. 01번은 완주 여부, 02~09번은 연동 기능 8건 / 다른 시트의 4건도 같은 판에서 확인"
                E13="사진 01  Zone1 우주선 앞에서 새로 시작`nHP 5, 보유 아이템 없음`nbest-9034.pt, 1배속, 배경음악 켬"
                F13="1. Zone1에서 시작해 16개 구간 순서대로 이동`n2. 지역 이동 전후 보유 아이템 확인`n3. 마지막 Zone2에서 보스방 입구 도달 여부 확인"
            }
        } elseif ($editorOnly) {
            Set-QAReportLabels $Sheet @{
                B2='메인 시나리오 연동 테스트  ·  Unity Editor'
                E13="사진 01  Zone1 우주선 앞에서 새로 시작`nHP 5, 보유 아이템 없음`nTools → QA Automation → 메인 시나리오 연동 테스트 선택`n모델 best-9034.pt, 1배속, 배경음악 켬"
            }
        }
    } elseif ($Index -eq 6 -and ($standalone -or $oldShared) -and !$keyboard) {
        $labels = @{
            B2='조건별 개별 실행'
            E5="1. 각 항목의 실행 기록을 별도 집계 / 미실행 항목은 Incomplete`n2. 01번은 Key1 첫 방문과 재방문 경로가 모두 필요`n3. 03번은 발판 동반 이동을 확인한 단독 실행 기록"
            F15="1. 상자를 좌측 압력판에 올린 후 이동 발판 탑승`n2. 발판과 캐릭터가 함께 이동하는지 확인`n3. 상단 몬스터 처치, 최상단 스위치 사격 후 아래로 내려가 좌측 문 통과"
            M15='강화학습 모델'
        }
        if ($oldShared) {
            $labels.B2='메인 시나리오 중 추가 확인  ·  이전 기록'
            $labels.E5="1. Zone1에서 최종 모델로 연속 진행 / 시작 위치 지정 및 아이템 지급 없음`n2. Key1 습득 경로 한쪽만 확인한 경우 Incomplete`n3. 낙하 등 필요한 상황이 발생하지 않은 경우 해당 항목 Incomplete"
            $labels.E13="사진 03~04  Zone1부터 연속 진행`nZone2 첫 방문 또는 재방문 시 Key1 습득"
            $labels.E14="사진 03  Zone3에서 Zone2 우측 상단으로 복귀`n지팡이, 총, Key2 보유, Key1 미보유"
            $labels.E16="Zone2에서 Zone4로 진입한 직후`n지팡이, 총, 열쇠 2개 보유"
            $labels.M13=$labels.M16='강화학습 모델'
        }
        Set-QAReportLabels $Sheet $labels
    }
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
        if ($standalone) { Set-QASeparatePlan $plan $progress }
        elseif (!$split -and !$oldShared) {
            Set-QAReportLabels $plan @{C17='테스트별 run.json에서 caseId와 result 확인 / 반복 항목은 엑셀의 TC별 결과 확인'}
        }
        if ($oldConditions) {
            Set-QAReportLabels $plan @{C46='이전 실행 기록 / 독립 기능 테스트의 구간별 모델과 조작 보조 옵션은 각 run.json 참고'}
            if ($split) {
                Set-QAReportLabels $plan @{ C7='이전 실행 기록 / 메인 시나리오 연동 9건은 최종 모델, 독립 기능 4건은 구간별 모델로 실행' }
            }
        } elseif ($standalone -and $keyboard) {
            Set-QAReportLabels $plan @{C46='독립 기능 테스트는 가상 키보드로 진행 / 구간별 모델과 조작 보조 사용 없음'}
            Set-QAReportLabels $progress @{B24='독립 기능 테스트'}
        }
        if ($JourneyModel -eq 'Legacy') {
            # Keep the submitted template intact. Label every visible comparison
            # surface so the workbook stays unambiguous after being renamed.
            Set-QAReportLabels $plan @{
                B2='2D Game Kit QA PLAN  ·  이전 모델 비교용'
                C7='메인 시나리오는 이전 구간별 ONNX 모델 연결 실행 결과만 집계 / 최종 모델 실행 제외'
                C13='저장소의 Docs/SetupGuide.md에서 구간별 ONNX 모델 실행 방법 확인'
                C39='.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Journey -LegacyJourney'
                B44='메인 시나리오 비교'
                C44='이전 모델 비교용 / 메인 시나리오 반복 측정 제외'
                C47='이전 모델 비교용 / 배속 및 조작 보조 설정은 해당 실행의 summary.json에서 확인'
                C48='이전 모델 전체 테스트는 Unity 테스트 60회 / 열쇠 획득 2회와 상자 밀기 3회는 각각 1건으로 집계'
                C50='.\Tools\Run-QA.ps1 -ProjectPath $project -Suite All -LegacyJourney -Profile Assisted -RepeatActions -ShotAssist -StochasticRecovery -FixedTime -MonitorMusic'
            }
            Set-QAReportLabels $progress @{B2='2D Game Kit PROGRESS  ·  이전 모델 비교용'}
        } elseif ($editorOnly) {
            Set-QAReportLabels $plan @{
                B2='2D Game Kit QA PLAN  ·  Unity Editor'
                C13='Unity에서 Tools → QA Automation 선택 / 저장소의 Docs/SetupGuide.md 참고'
            }
            Set-QAReportLabels $progress @{B2='2D Game Kit PROGRESS  ·  Unity Editor'}
        }
        if ($split -and $editorOnly) {
            $labels = @{C50='Tools → QA Automation → 전체 테스트 → 테스트 실행'}
            foreach ($n in (28,29,31,32,33,34,37,38,39)) {
                $labels["C$n"]='Tools → QA Automation → 메인 시나리오 연동 테스트 → 테스트 실행'
            }
            foreach ($n in (30,35,36,52)) {
                $labels["C$n"]='Tools → QA Automation → 독립 기능 테스트 → 테스트 실행'
            }
            Set-QAReportLabels $plan $labels
        }
        if ($oldShared) {
            $sharedCommand = '이전 연동 기록 / 메인 시나리오 1회 진행 중 함께 확인'
            $labels = @{
                C7='메인 시나리오 1건과 주요 기능 12건을 best-9034.pt 한 판에서 함께 확인'
                C17='메인 시나리오와 기능 12건을 개별 집계 / 각 항목은 Journey의 run.json 참고'
                C19='상자는 3회, Key1은 첫 방문과 재방문 경로 모두 확인 필요'
                C22='기존 실행 기록의 연동 항목은 28~39행과 52행에 표시'
                C46='최종 모델에 조작 보조 없음 / 개별 구간 재현용 ONNX 별도 실행 가능'
                C47='1배속, 배경음악 켬 / 실행 시간은 메인 시나리오에 한 번만 반영'
                C48='전체 57건은 Unity 테스트 47회에 동시 검증 12건 포함 / 상자 밀기 3회는 한 건으로 집계'
                C50='이전 전체 테스트 기록 / 현재 전체 테스트와 실행 범위가 다름'
            }
            foreach ($n in (28..39 + 52)) { $labels["C$n"]=$sharedCommand }
            Set-QAReportLabels $plan $labels
            Set-QAReportLabels $progress @{B24='메인 시나리오 중 추가 확인'}
        }
        if ($sampleOnly) {
            Set-QAReportLabels $plan @{C17='샘플 데이터로 집계한 결과 / 실제 Unity 실행 기록 제외'}
            Set-QASampleTitle $plan
            Set-QASampleTitle $progress
        }
        Save-QAXml 'xl/worksheets/sheet1.xml' $plan
        $found = @{}
        $total = $pass = $pending = 0
        foreach ($i in 3..7) {
            $sheet = Read-QAXml "xl/worksheets/sheet$i.xml"
            if ($i -in 5,6) {
                # The label overrides below depend on the row's TC, not just its address.
                $ids = @(if ($i -eq 5) { 'E2E-01'; Get-QAJourneyCheckIds } else { Get-QAConditionIds })
                foreach ($index in 0..($ids.Count-1)) {
                    $cell = 'K' + (13+$index)
                    if ($sheet.SelectSingleNode("//*[local-name()='c' and @r='$cell']/*[local-name()='v']").InnerText -cne $ids[$index]) {
                        throw "Use the current workbook template. Expected $($ids[$index]) at sheet $i $cell."
                    }
                }
            }
            Set-QAPlaybackLabels $sheet $i
            if ($i -eq 6 -and $oldConditions) {
                $labels = @{
                    E13="사진 03~04  Zone1에서 두 번 출발`n① Zone2 첫 방문에 Key1 습득`n② 첫 방문에 건너뛴 후 재방문 시 습득"
                    F13="1. Zone3에서 지팡이, 총, Key2 습득 후 Zone2 재진입`n2. Key1 미보유 시 열쇠 습득 후 좌측 출구로 이동`n3. Zone4 진입 후 조작 가능한 시점에 이동 전후 보유 아이템 비교"
                    E16="Zone4 입구에서 시작, HP 5`n지팡이, 총, Key1, Key2 지급`n상자를 밀어 떨어뜨린 후 지정된 키 입력으로 전환"
                    M13='모델 및 키 입력'; M14='강화학습 모델'; M16='모델 및 키 입력'
                }
                if ($split) {
                    $labels.E5="1. 이전 실행 기록 / 구간별 모델과 지정 입력으로 5회 실행`n2. 열쇠 유지 검사는 첫 방문과 재방문 두 경로 모두 통과해야 Pass`n3. 발판 탑승 후 모든 키를 놓고 동반 이동 확인"
                    $labels.M15='모델 및 키 입력'
                }
                Set-QAReportLabels $sheet $labels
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
