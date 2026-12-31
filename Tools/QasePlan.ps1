# Read only the title, test condition, steps, expected result and ID of each TC.
# The template is authoritative. Never send the workbook or its reference images.
. "$PSScriptRoot/QaseAttachments.ps1"
. "$PSScriptRoot/JourneyChecks.ps1"
function Get-QaseDefinitions {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.IO.Compression
    $path = (Get-Item -LiteralPath "$PSScriptRoot/../Docs/TestCases.xlsx").FullName
    $file = [IO.File]::Open($path,'Open','Read',([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try {
        $archive = [IO.Compression.ZipArchive]::new($file,[IO.Compression.ZipArchiveMode]::Read)
        try {
            foreach ($index in 3..7) {
                $doc = [xml]::new()
                $doc.XmlResolver = $null
                $stream = $archive.GetEntry("xl/worksheets/sheet$index.xml").Open()
                try { $doc.Load($stream) } finally { $stream.Dispose() }
                $title = $doc.SelectSingleNode("//*[local-name()='c' and @r='B2']/*[local-name()='v']").InnerText
                $category = ''
                foreach ($row in $doc.SelectNodes("//*[local-name()='row']")) {
                    if ([int]$row.r -lt 13) { continue }
                    $fields = @{}
                    foreach ($c in $row.SelectNodes("./*[local-name()='c']")) {
                        $col = $c.r -replace '\d+$',''
                        if ($col -in 'C','D','E','F','G','K') {
                            $fields[$col] = $c.SelectSingleNode("./*[local-name()='v']").InnerText
                        }
                    }
                    if ($fields.C) { $category = $fields.C }
                    if (!$fields.K) { continue }
                    if (!$title -or !$category -or !$fields.D -or !$fields.E -or !$fields.F -or !$fields.G) {
                        throw 'INVALID_BATCH'
                    }
                    $label = "[$($fields.K)] $category · $($fields.D)" -replace '\s+',' '
                    if ($label.Length -gt 255) { throw 'INVALID_BATCH' }
                    [pscustomobject]@{
                        id=$fields.K; suite="Unity QA · $title"; title=$label
                        preconditions=$fields.E; action=$fields.F; expected=$fields.G
                    }
                }
            }
        } finally { $archive.Dispose() }
    } finally { $file.Dispose() }
}

function Get-QaseComment($Row, $Batch) {
    $lines = @("TC $($Row.caseId) / $($Batch.batchId)")
    if ($Batch.executionMode -ceq 'UnityEditor') { $lines += 'Unity Editor · Tools → QA Automation' }
    if ($Row.caseId -ceq 'E2E-01') { $lines += 'best-9034.pt · 1배속 · 배경음악 켬 · 조작 보조 없음' }
    if ($Batch.conditionInput -ceq 'Keyboard' -and $Row.caseId -cin (Get-QAConditionIds)) {
        $condition = switch ($Row.caseId) {
            'PM-03' { 'Zone 2 → 3 → 2 → 4 · 열쇠 직접 획득 · Zone 3에서 지팡이, 총, Key2 지급' }
            'AI-04' { 'Zone 2 귀환 지점에 배치 · 지팡이, 총, Key2 지급 후 Key1 습득 및 유지' }
            'AI-05' { '상자로 압력판 작동 후 발판에 탑승해 모든 키를 놓고 동반 이동 확인' }
            'AI-08' { 'Zone 4 입구에서 사격으로 문 개방 후 상자 이동, 추락, 복귀 및 재시도' }
        }
        $lines += "독립 기능 테스트 · Unity PlayMode · 가상 키보드 · 1배속 · $condition"
    } elseif ($Row.caseId -cin $Batch.independentCases) {
        $condition = switch ($Row.caseId) {
            'PM-03' { 'Key1 첫 방문 획득과 재방문 획득 각각 실행' }
            'AI-04' { 'Zone 2 재방문 조건으로 시작 · 지팡이, 총, Key2 지급' }
            'AI-05' { '발판 탑승 후 이동과 점프 입력을 멈추고 동반 이동 확인' }
            'AI-08' { '상자를 민 뒤 지정된 키 입력으로 추락 및 재시도' }
        }
        $lines += "독립 기능 테스트 · 구간별 ONNX 모델 · 1배속 · 조작 보조 사용 · $condition"
    } elseif ($Row.caseId -cin (Get-QALegacyJourneyCheckIds) -and $Row.attempts[0].source -ne 'FINAL_CHECK') {
        $lines += '구간별 단독 실행 · 구간별 ONNX 모델'
        if ($Row.caseId -ceq 'AI-05') { $lines += '발판에서 모든 키를 놓는 조건은 독립 기능 테스트에서 별도 확인' }
    }
    foreach ($a in $Row.attempts) {
        if ($a.test -cnotmatch '^[A-Za-z0-9_-]+$' -or $a.runId -cne "$($Batch.batchId)/$($a.test)") { throw 'INVALID_BATCH' }
        $duration = $a.seconds.ToString('0.######',[Globalization.CultureInfo]::InvariantCulture)
        $line = "$($a.test) · $($a.status) · $duration s"
        if ($a.source -eq 'FINAL_CHECK') {
            $line = "best-9034.pt · E2E-01 동시 검증 · $($a.status)"
            if ($Row.caseId -eq 'AI-04') { $line += ' · Zone3에서 직접 복귀 · 위치 지정 및 아이템 지급 없음' }
            if ($Row.caseId -eq 'AI-06') { $line += ' · 사격 보조 없음' }
            if ($Row.caseId -eq 'PM-03' -and $a.slot -cin 'First','Return') {
                $line = "Key1 $($a.slot) · $($a.status) · 한 경로만 확인"
            }
        }
        if ($a.status -ne 'Pass') {
            if ($a.classification -cmatch '^[A-Z_]+$') { $line += " · $($a.classification)" }
            # Allow known, terse Unity failure signals only. Never copy free-form logs or stack traces.
            $signal = (([string]$a.message).Trim() -split '[\r\n]')[0]
            if ($signal -cmatch '^(?:BOX_RESPONSE|EFFECT_MISSING|RUN_FAIL|ITEM_MISSING|ROUTE_INCOMPLETE|ROUTE_SIGNAL|INVENTORY_LOST|PRECONDITION_FAILED|CONTROL_TIMEOUT|RESTORE_TIMEOUT)(?: [a-zA-Z0-9 _,.=-]{1,180})?$' -and
                $signal -notmatch 'token|secret|password|bearer|api.?key|[a-zA-Z0-9]{32,}') {
                $line += " · $signal"
            }
        }
        $lines += $line
    }
    return $lines -join [Environment]::NewLine
}

function Get-QasePlan {
    param([Parameter(Mandatory)][string]$SummaryPath)
    $ErrorActionPreference = 'Stop'
    $batch = Get-Content -LiteralPath $SummaryPath -Encoding UTF8 -Raw | ConvertFrom-Json
    $root = (Get-Item -LiteralPath $SummaryPath).Directory.FullName
    if ($batch.batchId -cnotmatch '^\d{8}-\d{6}-\d{3}-[a-f0-9]{6}$' -or
        $batch.suite -cnotmatch '^[A-Za-z0-9_-]+$' -or $batch.verdict -notin 'PASS','FAIL','INCOMPLETE' -or
        $batch.missingIds.Count -or !$batch.plannedIds.Count -or
        $batch.expectedAttempts -ne $batch.observedAttempts -or
        ($batch.plannedIds -contains 'E2E-01' -and $batch.journeyModel -cne 'best-9034.pt')) {
        throw 'INVALID_BATCH'
    }
    $rows = @(& "$PSScriptRoot/Get-QACaseResults.ps1" -SummaryPath $SummaryPath -JourneyModel Final)
    $map = @{}
    foreach ($row in $rows) { $map.Add($row.caseId, $row) }
    $used = @($rows | Where-Object { $_.attempts.Count -gt 0 })
    if (!$used.Count -or (Compare-Object $batch.plannedIds $used.caseId) -or
        (Compare-Object $batch.observedIds $used.caseId) -or
        @($used.attempts).Count -ne $batch.observedAttempts) { throw 'INVALID_BATCH' }
    $checks = @($used | Where-Object { $_.attempts[0].source -ceq 'FINAL_CHECK' })
    # Older reports used twelve in-play checks, including just one Key1 route.
    # The split run has eight checks and both Key1 routes in independent jobs.
    $oldShared = $checks.Count -eq 12
    $split = $checks.Count -eq 8 -or $batch.suite -eq 'Conditions'
    $paths = if ($oldShared) { 1 } else { 2 }
    if ($checks.Count -or $batch.journeyChecks) {
        $expected = if ($oldShared) { Get-QALegacyJourneyCheckIds } else { Get-QAJourneyCheckIds }
        if ($batch.suite -notin 'All','Journey' -or !$checks.Count -or !$batch.journeyChecks -or
            (Compare-Object $expected $checks.caseId -CaseSensitive) -or
            (Compare-Object $expected $batch.journeyChecks -CaseSensitive) -or
            $map.'E2E-01'.attempts.Count -ne 1) { throw 'INVALID_BATCH' }
    }
    if ($batch.suite -eq 'Journey' -and ($used.Count -ne 1+$checks.Count -or !$map.'E2E-01'.attempts.Count)) {
        throw 'INVALID_BATCH'
    }
    if ($split -and $batch.suite -in 'All','Conditions') {
        $independent = @(Get-QAConditionIds)
        if (!$batch.independentCases -or (Compare-Object $independent $batch.independentCases -CaseSensitive) -or
            ($batch.suite -eq 'Conditions' -and (Compare-Object $independent $used.caseId -CaseSensitive)) -or
            ($map.'PM-03'.attempts.test -join ',') -cne 'KeyFirst,KeyReturn' -or
            ($map.'AI-04'.attempts.test -join ',') -cne 'Zone2b' -or
            ($map.'AI-05'.attempts.test -join ',') -cne 'Zone4b' -or
            ($map.'AI-08'.attempts.test -join ',') -cne 'Retry') { throw 'INVALID_BATCH' }
    } elseif ($batch.independentCases) { throw 'INVALID_BATCH' }
    if ($split) {
        if (!$batch.caseStatuses -or (Compare-Object $batch.caseStatuses.PSObject.Properties.Name $used.caseId -CaseSensitive)) {
            throw 'INVALID_BATCH'
        }
        foreach ($row in $used) {
            if ($row.status -cne $batch.caseStatuses.($row.caseId)) { throw 'INVALID_BATCH' }
        }
    }
    if ($batch.suite -eq 'All' -and ($used.Count -ne $rows.Count -or $batch.observedAttempts -ne ($rows.Count+1+$paths) -or
        $map.'TC-BOX-001'.attempts.Count -ne 3 -or $map.'PM-03'.attempts.Count -ne $paths)) { throw 'INVALID_BATCH' }
    $states = @{ Pass='passed'; Fail='failed'; Blocked='blocked'; Incomplete='skipped' }
    $defs = @(Get-QaseDefinitions)
    if ((Compare-Object $rows.caseId $defs.id)) { throw 'INVALID_BATCH' }
    # A historical or single-stage report must not redefine the current TC
    # when it is the first upload to a new project. Its setup goes in the result.
    $linked = @('E2E-01') + @(Get-QAJourneyCheckIds)
    $conditions = @(Get-QAConditionIds)
    foreach ($group in @{'Unity QA · 메인 시나리오 연동 테스트'=$linked; 'Unity QA · 독립 기능 테스트'=$conditions}.GetEnumerator()) {
        $members = @($defs | Where-Object suite -ceq $group.Key | ForEach-Object id)
        if (Compare-Object $group.Value $members -CaseSensitive) { throw 'INVALID_BATCH' }
    }
    $cases = @(foreach ($def in $defs) {
        $row = $map[$def.id]
        if ($row.status -eq 'Incomplete' -and (!$row.attempts.Count -or $row.attempts[0].source -ne 'FINAL_CHECK')) { continue }
        if (!$states[$row.status]) { throw 'INVALID_BATCH' }
        $comment = Get-QaseComment $row $batch
        $files = @(if ($row.status -ceq 'Fail') {
            Get-QaseFailureFiles $root $row
        })
        [pscustomobject]@{
            key=$def.id; suite=$def.suite
            body=[ordered]@{
                # Qase v1 bulk validates isManual as 0/1. JSON false is rejected with HTTP 422.
                title=$def.title; preconditions=$def.preconditions; isManual=0; steps_type='classic'
                steps=@(@{action=$def.action;expected_result=$def.expected})
            }
            status=$states[$row.status]
            time_ms=[long][math]::Round(($row.seconds*1000),[MidpointRounding]::AwayFromZero)
            comment=$comment
            attachments=$files
        }
    })
    if (!$cases.Count) { throw 'INCOMPLETE' }
    if ($cases.Count -ne $used.Count -or ($batch.verdict -eq 'PASS' -and @($cases | Where-Object status -ne 'passed').Count) -or
        ($batch.verdict -eq 'INCOMPLETE' -and ($cases.status -notcontains 'skipped' -or $cases.status -contains 'failed' -or $cases.status -contains 'blocked')) -or
        ($batch.verdict -eq 'FAIL' -and $cases.status -notcontains 'failed' -and $cases.status -notcontains 'blocked')) {
        throw 'INVALID_BATCH'
    }
    [pscustomobject]@{
        batchId=$batch.batchId; title="Unity QA - $($batch.suite) - $($batch.batchId)"
        evidenceRoot=$root; synthetic=[bool]$batch.synthetic
        cases=$cases; attempts=$batch.observedAttempts
        nunit=$batch.observedAttempts-$checks.Count
        skipped=@($cases | Where-Object status -eq 'skipped').Count
        passed=@($cases | Where-Object status -eq 'passed').Count
        failed=@($cases | Where-Object status -eq 'failed').Count
        blocked=@($cases | Where-Object status -eq 'blocked').Count
    }
}
