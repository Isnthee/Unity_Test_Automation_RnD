# Qase public API v1. The production entry point never accepts a host from configuration.
. "$PSScriptRoot/QasePlan.ps1"
Add-Type -AssemblyName System.Net.Http

function New-QaseClient {
    param([Parameter(Mandatory)][string]$Token,[string]$BaseUrl='https://api.qase.io/v1/')
    if ($BaseUrl -cne 'https://api.qase.io/v1/' -and
        !($BaseUrl -cmatch '^http://127\.0\.0\.1:\d{1,5}/v1/$' -and $Token -ceq 'fake-qase-test')) {
        throw 'CONFIG'
    }
    if ($Token -cmatch '[^\x21-\x7e]') { throw 'CONFIG' }
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    if ($BaseUrl.StartsWith('http:')) { $handler.UseProxy = $false }
    $client = [Net.Http.HttpClient]::new($handler)
    $client.BaseAddress = [Uri]$BaseUrl
    $client.Timeout = [TimeSpan]::FromSeconds(40)
    $client.DefaultRequestHeaders.Add('Token',$Token)
    $client.DefaultRequestHeaders.Add('Accept','application/json')
    return $client
}

function Invoke-QaseRequest($Client, [string]$Path, $Body=$null) {
    # Only relative v1 endpoints. Do not log headers, server errors, or raw exception text.
    if ($Path -cnotmatch '^(project|case|suite|run|result|attachment)/[A-Za-z0-9/?&=_-]+$') { throw 'API' }
    $response = $null
    $content = $null
    try {
        if ($Body -is [Net.Http.MultipartFormDataContent]) {
            $content = $Body
        } elseif ($null -ne $Body) {
            $json = ConvertTo-Json -InputObject $Body -Compress -Depth 14
            $content = [Net.Http.StringContent]::new($json,[Text.Encoding]::UTF8,'application/json')
        }
        try {
            $task = if ($content) { $Client.PostAsync($Path,$content) } else { $Client.GetAsync($Path) }
            $response = $task.GetAwaiter().GetResult()
            $raw = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        } catch { throw 'NETWORK' }
        switch ([int]$response.StatusCode) {
            401 { throw 'AUTH' }
            402 { throw 'RATE_LIMIT' }
            403 { throw 'FORBIDDEN' }
            404 { throw 'NOT_FOUND' }
            429 { throw 'RATE_LIMIT' }
            413 { throw 'ATTACHMENT' }
            507 { throw 'ATTACHMENT' }
        }
        if (!$response.IsSuccessStatusCode) { throw 'API' }
        try { $payload = $raw | ConvertFrom-Json -ErrorAction Stop } catch { throw 'API' }
        if ($payload.status -isnot [bool] -or !$payload.status) { throw 'API' }
        return $payload.result
    } finally {
        if ($response) { $response.Dispose() }
        if ($content) { $content.Dispose() }
    }
}

function Write-QaseReceipt($Path,$Receipt) {
    # Publish atomically. Keep attachment hashes through all result queue states.
    $tmp = $Path + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    [IO.File]::WriteAllText($tmp,($Receipt | ConvertTo-Json -Depth 6 -Compress))
    if ([IO.File]::Exists($Path)) { [IO.File]::Replace($tmp,$Path,[NullString]::Value) }
    else { [IO.File]::Move($tmp,$Path) }
}

function Send-QaseFileGroup($Client,$Project,$Root,$Key,$Files) {
    $form = [Net.Http.MultipartFormDataContent]::new()
    try {
        foreach ($file in $Files) {
            $dir = Get-QaseEvidenceDir $Root $Key $file.job
            $bytes = Read-QaseAttachment $dir $file.file
            if ((Get-QaseFileDigest $bytes) -cne $file.sha256) { throw 'ATTACHMENT' }
            $part = [Net.Http.ByteArrayContent]::new($bytes)
            $part.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::new($file.mime)
            $form.Add($part,'file[]',$file.name)
        }
        $uploaded = @(Invoke-QaseRequest $Client "attachment/$Project" $form)
        if ($uploaded.Count -ne $Files.Count) { throw 'ATTACHMENT_VERIFY' }
        foreach ($file in $Files) {
            # POST /attachment/{code} returns filename and hash, often without
            # size. GET /attachment/{hash} uses file. GET /result supplies size.
            $remote = @($uploaded | Where-Object { $_.filename -ceq $file.name -or (!$_.filename -and $_.file -ceq $file.name) })
            if ($remote.Count -ne 1 -or $remote[0].hash -cnotmatch '^[A-Za-z0-9_-]{8,128}$' -or
                ($null -ne $remote[0].size -and [long]$remote[0].size -ne $file.size)) { throw 'ATTACHMENT_VERIFY' }
            [pscustomobject]@{
                name=$file.name; sha256=$file.sha256; hash=$remote[0].hash; size=$file.size
            }
        }
    } catch {
        if ($_.Exception.Message -in 'AUTH','FORBIDDEN','NOT_FOUND','RATE_LIMIT','ATTACHMENT_VERIFY') { throw }
        throw 'ATTACHMENT'
    } finally { $form.Dispose() }
}

function Set-QaseResultFiles($Client,$Project,$Plan,$Receipt,$RunPath,$Ids,$Results) {
    $saved = @{}
    foreach ($file in $Receipt.uploads) { $saved.Add($file.name,$file) }
    $count = 0
    foreach ($tc in $Plan.cases) {
        if (!$tc.attachments.Count) { continue }
        if ($tc.status -cne 'failed') { throw 'ATTACHMENT' }
        $pending = @($tc.attachments | Where-Object { !$saved.ContainsKey($_.name) })
        while ($pending.Count) {
            if ($Receipt.state -cne 'created') { throw 'ATTACHMENT_VERIFY' }
            $group = @()
            $size = 0
            foreach ($f in $pending) {
                if ($group.Count -ge 20 -or $size + $f.size -gt 64MB) { break }
                $group += $f
                $size += $f.size
            }
            $newFiles = @(Send-QaseFileGroup $Client $Project $Plan.evidenceRoot $tc.key $group)
            foreach ($file in $newFiles) { $saved.Add($file.name,$file) }
            $Receipt.uploads = @($saved.Values)
            Write-QaseReceipt $RunPath $Receipt
            $pending = @($pending | Select-Object -Skip $group.Count)
        }
        $hashes = @(foreach ($file in $tc.attachments) {
            $match = $saved[$file.name]
            if ($match.sha256 -cne $file.sha256 -or $match.hash -cnotmatch '^[A-Za-z0-9_-]{8,128}$') {
                throw 'ATTACHMENT_VERIFY'
            }
            $match.hash
        })
        $Results[[string]$Ids[$tc.key]].attachments = $hashes
        $count += $hashes.Count
    }
    if ($count -ne $saved.Count) { throw 'ATTACHMENT_VERIFY' }
    return $count
}

function Get-QaseList($Client,[string]$Resource,[string]$Query='') {
    $offset = 0
    do {
        $url = "$Resource" + "?limit=100&offset=$offset"
        if ($Query) { $url += "&$Query" }
        $page = Invoke-QaseRequest $Client $url
        if ($null -eq $page.entities) { throw 'API' }
        $count = @($page.entities).Count
        if ($null -ne $page.count -and $count -ne [int]$page.count) { throw 'API' }
        $page.entities
        $offset += $count
        if ($count -eq 0 -or ($null -ne $page.filtered -and $offset -ge [int]$page.filtered)) { break }
        if ($null -eq $page.filtered -and $count -lt 100) { break }
        if ($offset -gt 100000) { throw 'API' }
    } while ($true)
}

function Get-QaseCaseMap($Client,$Project,$Plan,$Suites) {
    $ids = @{}
    $keys = @{}
    foreach ($tc in $Plan.cases) { $keys.Add($tc.key,$tc) }
    foreach ($item in (Get-QaseList $Client "case/$Project")) {
        if ($item.title -cnotmatch '^\[([a-zA-Z0-9_.-]+)\] ') { continue }
        $key = $Matches[1]
        if (!$keys.ContainsKey($key)) { continue }
        $tc = $keys[$key]
        # Never bind an existing project case by number or title alone.
        if ($ids.ContainsKey($key) -or $item.title -cne $tc.body.title -or [long]$item.id -le 0 -or
            [long]$item.suite_id -ne $Suites[$tc.suite]) { throw 'CONFLICT' }
        $ids[$key] = [long]$item.id
    }
    return $ids
}

function Resolve-QaseCases($Client,$Project,$Plan,[bool]$Create) {
    $suites = @{}
    $names = @($Plan.cases.suite | Sort-Object -Unique)
    foreach ($item in (Get-QaseList $Client "suite/$Project")) {
        if ($item.title -notin $names) { continue }
        if ($suites.ContainsKey($item.title) -or $item.parent_id -or [long]$item.id -le 0) { throw 'CONFLICT' }
        $suites[$item.title] = [long]$item.id
    }
    $ids = Get-QaseCaseMap $Client $Project $Plan $suites
    if ($ids.Count -eq $Plan.cases.Count) { return $ids }
    if (!$Create) { throw 'CONFLICT' }
    foreach ($name in $names) {
        if ($suites.ContainsKey($name)) { continue }
        $created = Invoke-QaseRequest $Client "suite/$Project" @{title=$name}
        if ([long]$created.id -le 0) { throw 'API' }
        $suites[$name] = [long]$created.id
    }
    $newCases = @(foreach ($tc in $Plan.cases) {
        if ($ids.ContainsKey($tc.key)) { continue }
        $tc.body + @{suite_id=$suites[$tc.suite]}
    })
    if ($newCases.Count) {
        $created = Invoke-QaseRequest $Client "case/$Project/bulk" @{cases=$newCases}
        if ($created.ids.Count -ne $newCases.Count) { throw 'VERIFY' }
        # Resolve from the service; bulk responses need not preserve local ordering.
        $ids = Get-QaseCaseMap $Client $Project $Plan $suites
        if ($ids.Count -ne $Plan.cases.Count) { throw 'VERIFY' }
    }
    return $ids
}

function Get-QaseCheckedRun($Client,$Project,$RunId,$Expected,$Title) {
    $run = Invoke-QaseRequest $Client ("run/$Project/"+$RunId+'?include=cases')
    if ([long]$run.id -ne $RunId -or $run.title -cne $Title -or $run.status_text -in 'aborted','abort' -or
        @($run.cases).Count -ne $Expected.Count) { throw 'VERIFY' }
    $seen = @{}
    foreach ($case in $run.cases) {
        $id = if ($null -ne $case.case_id) { [string]$case.case_id } else { [string]$case }
        if (!$Expected.ContainsKey($id) -or $seen.ContainsKey($id)) { throw 'VERIFY' }
        $seen[$id] = $true
    }
    return $run
}

function Test-QaseResults($Client,$Project,$RunId,$Expected,$Uploads) {
    $seen = @{}
    foreach ($item in (Get-QaseList $Client "result/$Project" "run=$RunId")) {
        $id = [string]$item.case_id
        $target = $Expected[$id]
        if (!$target -or $seen.ContainsKey($id) -or [long]$item.run_id -ne $RunId -or
            $item.status -cne $target.status -or
            ($null -ne $item.time_spent_ms -and [long]$item.time_spent_ms -ne $target.time_ms)) {
            throw 'VERIFY'
        }
        if ($target.attachments -or $item.attachments) {
            if (!$target.attachments -or $item.attachments.Count -ne $target.attachments.Count) {
                throw 'ATTACHMENT_VERIFY'
            }
            # GET result returns filename/size and a signed URL, not the upload
            # response. Match the exact hash segment without logging the URL.
            foreach ($hash in $target.attachments) {
                $saved = @($Uploads | Where-Object hash -ceq $hash)
                if ($saved.Count -ne 1) { throw 'ATTACHMENT_VERIFY' }
                $linked = @($item.attachments | Where-Object {
                    $_.filename -ceq $saved[0].name -and [long]$_.size -eq $saved[0].size -and
                    $_.url -and (([Uri]$_.url).AbsolutePath.Split('/') -ccontains $hash)
                })
                if ($linked.Count -ne 1) { throw 'ATTACHMENT_VERIFY' }
            }
        }
        $seen[$id] = $true
    }
    return ($seen.Count -eq $Expected.Count)
}

function Confirm-QaseResults($Client,$Project,$RunId,$Expected,$Title,$Uploads) {
    # Acknowledgement of a bulk POST does not mean that the asynchronous queue has finished.
    # Never retry a POST on a timeout. Reopen the existing run and compare its contents.
    # Bulk processing can leave the whole run untested for over a minute.
    # Poll quickly at first, then every ten seconds (three minutes of waits).
    $delays = @(0,1,2,4,5,8) + (@(10) * 16)
    foreach ($delay in $delays) {
        if ($delay) { Start-Sleep -Seconds $delay }
        $run = Get-QaseCheckedRun $Client $Project $RunId $Expected $Title
        if ($run.status_text -notin 'passed','failed','complete') { continue }
        if (Test-QaseResults $Client $Project $RunId $Expected $Uploads) { return }
    }
    throw 'VERIFY'
}

function Send-QasePlan {
    param($Plan,[ValidatePattern('^[A-Z0-9]{2,10}$')][string]$Project,$Client,[string]$StateDir)
    $ErrorActionPreference = 'Stop'
    if ($Plan.synthetic -and $Client.BaseAddress.AbsoluteUri -cnotmatch '^http://127\.0\.0\.1:\d{1,5}/v1/$') {
        throw 'INVALID_BATCH'
    }
    [void][IO.Directory]::CreateDirectory($StateDir)
    try { $lock = [IO.File]::Open((Join-Path $StateDir "$Project.lock"),'OpenOrCreate','ReadWrite','None') }
    catch { throw 'BUSY' }
    try {
        $info = Invoke-QaseRequest $Client "project/$Project"
        if ($info.code -cne $Project) { throw 'PROJECT_CHANGED' }
        $runPath = Join-Path $StateDir "$Project-$($Plan.batchId).json"
        $receipt = $null
        if (Test-Path -LiteralPath $runPath) {
            $receipt = Get-Content -LiteralPath $runPath -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($receipt.batch -cne $Plan.batchId -or $receipt.project -cne $Project -or [long]$receipt.run_id -le 0) { throw 'CONFLICT' }
        }
        $found = @(Get-QaseList $Client "run/$Project" "search=$($Plan.batchId)" | Where-Object title -CEQ $Plan.title)
        if ($found.Count -gt 1 -or ($found.Count -and [long]$found[0].id -le 0)) { throw 'CONFLICT' }
        $runId = if ($found.Count) { [long]$found[0].id } else { 0 }
        if ($receipt -and $receipt.run_id -ne $runId) { throw 'CONFLICT' }
        $ids = Resolve-QaseCases $Client $Project $Plan (!$runId)
        $results = @{}
        $items = @(foreach ($tc in $Plan.cases) {
            $caseId = $ids[$tc.key]
            $one = [ordered]@{case_id=$caseId;status=$tc.status;time_ms=$tc.time_ms;comment=$tc.comment;defect=$false}
            $results.Add([string]$caseId,$one)
            $one
        })
        if (!$runId) {
            $new = Invoke-QaseRequest $Client "run/$Project" @{
                title=$Plan.title; include_all_cases=$false; cases=@($items.case_id); is_autotest=$true
                description="Unity Test Framework · $($Plan.nunit)회 실행 · TC $($items.Count)건"
            }
            $runId = [long]$new.id
            if ($runId -le 0) { throw 'API' }
            $receipt = [ordered]@{batch=$Plan.batchId; project=$Project; run_id=$runId; state='created'; uploads=@()}
            Write-QaseReceipt $runPath $receipt
        }
        if ($receipt -and $receipt.state -eq 'created') {
            $current = Get-QaseCheckedRun $Client $Project $runId $results $Plan.title
            if ($current.status_text -notin 'in_progress','active' -or
                @(Get-QaseList $Client "result/$Project" "run=$runId").Count) { throw 'CONFLICT' }
        }
        if ($receipt -and $null -eq $receipt.uploads) {
            Add-Member -InputObject $receipt -MemberType NoteProperty -Name uploads -Value @() -Force
        }
        $fileCount = Set-QaseResultFiles $Client $Project $Plan $receipt $runPath $ids $results
        if ($receipt -and $receipt.state -eq 'created') {
            # Mark the write as uncertain before sending to prevent duplicate results after a disconnect.
            $receipt.state = 'submitting'
            Write-QaseReceipt $runPath $receipt
            try {
                $null = Invoke-QaseRequest $Client "result/$Project/$runId/bulk" @{results=$items}
            } catch {
                if ($_.Exception.Message -in 'AUTH','FORBIDDEN','NOT_FOUND','RATE_LIMIT') {
                    $receipt.state = 'created'
                    Write-QaseReceipt $runPath $receipt
                }
                throw
            }
            $receipt.state = 'accepted'
            Write-QaseReceipt $runPath $receipt
        }
        if ($receipt -and $receipt.state -in 'submitting','accepted') {
            $current = Get-QaseCheckedRun $Client $Project $runId $results $Plan.title
            if ($current.status_text -in 'in_progress','active') {
                if ($receipt.state -eq 'submitting' -and !(Test-QaseResults $Client $Project $runId $results $receipt.uploads)) {
                    throw 'VERIFY'
                }
                $null = Invoke-QaseRequest $Client "run/$Project/$runId/complete" @{}
                # Reopening a pending run should only poll. Completion was already requested.
                $receipt.state = 'completing'
                Write-QaseReceipt $runPath $receipt
            }
        }
        Confirm-QaseResults $Client $Project $runId $results $Plan.title $receipt.uploads
        $receipt = [ordered]@{batch=$Plan.batchId; project=$Project; run_id=$runId; state='verified'; uploads=@($receipt.uploads | Where-Object { $_ })}
        Write-QaseReceipt $runPath $receipt
        [pscustomobject]@{
            project=$Project; run_id=$runId; total=$items.Count
            passed=$Plan.passed; failed=$Plan.failed; blocked=$Plan.blocked; attachments=$fileCount; skipped=$Plan.skipped
        }
    } finally { $lock.Dispose() }
}
