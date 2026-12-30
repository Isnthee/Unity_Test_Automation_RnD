# Read only the title, test condition, steps, expected result and ID of each TC.
# The template is authoritative. Never send the workbook or its reference images.
. "$PSScriptRoot/QaseAttachments.ps1"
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
    foreach ($a in $Row.attempts) {
        if ($a.test -cnotmatch '^[A-Za-z0-9_-]+$' -or $a.runId -cne "$($Batch.batchId)/$($a.test)") { throw 'INVALID_BATCH' }
        $duration = $a.seconds.ToString('0.######',[Globalization.CultureInfo]::InvariantCulture)
        $line = "$($a.test) · $($a.status) · $duration s"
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
        $batch.suite -cnotmatch '^[A-Za-z0-9_-]+$' -or $batch.verdict -notin 'PASS','FAIL' -or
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
    if ($batch.suite -eq 'All' -and ($used.Count -ne $rows.Count -or $batch.observedAttempts -ne ($rows.Count+3) -or
        $map.'TC-BOX-001'.attempts.Count -ne 3 -or $map.'PM-03'.attempts.Count -ne 2)) { throw 'INVALID_BATCH' }
    $states = @{ Pass='passed'; Fail='failed'; Blocked='blocked' }
    $defs = @(Get-QaseDefinitions)
    if ((Compare-Object $rows.caseId $defs.id)) { throw 'INVALID_BATCH' }
    $cases = @(foreach ($def in $defs) {
        $row = $map[$def.id]
        if ($row.status -eq 'Incomplete') { continue }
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
        ($batch.verdict -eq 'FAIL' -and $cases.status -notcontains 'failed' -and $cases.status -notcontains 'blocked')) {
        throw 'INVALID_BATCH'
    }
    [pscustomobject]@{
        batchId=$batch.batchId; title="Unity QA - $($batch.suite) - $($batch.batchId)"
        evidenceRoot=$root; synthetic=[bool]$batch.synthetic
        cases=$cases; attempts=$batch.observedAttempts
        passed=@($cases | Where-Object status -eq 'passed').Count
        failed=@($cases | Where-Object status -eq 'failed').Count
        blocked=@($cases | Where-Object status -eq 'blocked').Count
    }
}
