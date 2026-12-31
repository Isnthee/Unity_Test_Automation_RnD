# One NUnit result owns the test duration. These checks are observations of that
# same play, never extra NUnit fixtures or independently timed playthroughs.
function Get-QAJourneyCheckIds {
    'PM-01','PM-02','PM-06','AI-01','AI-02','AI-03','AI-06','AI-07'
}
function Get-QAConditionIds {
    'PM-03','AI-04','AI-05','AI-08'
}
function Get-QALegacyJourneyCheckIds {
    'PM-01','PM-02','PM-03','PM-06','AI-01','AI-02','AI-03','AI-04','AI-05','AI-06','AI-07','AI-08'
}

# AI-05: the model may move the character onto the platform. Only the
# keyboard-free interval can establish that the platform carried the rider.
function Assert-QANeutralRide([string]$TracePath,[string]$OutputText) {
    $events = [regex]::Matches($OutputText,'ELLEN_QA HANDOFF [^\r\n]*?phase=(neutral_ride|after_ride) action=(\d+)')
    $aboard = $OutputText.IndexOf('ELLEN_QA OBS neutralAboard ',[StringComparison]::Ordinal)
    $carried = $OutputText.IndexOf('ELLEN_QA OBS carried ',[StringComparison]::Ordinal)
    # Earlier contacts may miss the platform edge. Once settled, the first
    # ride must prove both observations within its own measurement window.
    if ($events.Count -lt 2 -or $events.Count % 2 -or
        $events[$events.Count-2].Index -ge $aboard -or $aboard -ge $carried -or
        $carried -ge $events[$events.Count-1].Index) {
        throw 'Missing or out-of-order AI-05 evidence: neutralAboard / carried'
    }
    $end = -1
    $expected = [Collections.Generic.Queue[int]]::new()
    for ($i=0; $i -lt $events.Count; $i+=2) {
        $start = [int]$events[$i].Groups[2].Value
        if ($events[$i].Groups[1].Value -ne 'neutral_ride' -or
            $events[$i+1].Groups[1].Value -ne 'after_ride' -or $start -le $end) {
            throw 'Missing or out-of-order AI-05 evidence: handoff'
        }
        $end = [int]$events[$i+1].Groups[2].Value
        if ($end-$start -ne 32) { throw 'Expected 32 neutral actions per AI-05 handoff' }
        for ($n=$start+1; $n -le $end; $n++) { $expected.Enqueue($n) }
    }
    $count = 0
    # Windows PowerShell keeps a ReadLines enumerator open on an early throw.
    foreach ($line in [IO.File]::ReadAllLines($TracePath)) {
        if (!$line.Contains('PlatformNeutral')) { continue }
        $event = $line | ConvertFrom-Json -ErrorAction Stop
        $count++
        if ($event.caseId -cne 'AI-05' -or $event.source -cne 'PlatformNeutral' -or !$expected.Count -or $event.action -ne $expected.Dequeue() -or
            $event.nextX -ne 0 -or $event.nextJump -ne $false -or $event.nextDown -ne $false -or
            $event.nextGun -ne $false -or $event.nextMelee -ne $false -or $event.nextInteract -ne $false) {
            throw "Unexpected platform input in AI-05 at action $($event.action)"
        }
    }
    if ($expected.Count) { throw "Expected 32 neutral actions per AI-05 handoff, got $count total" }
}

# The independent ONNX tests in the workbook use a different setup.
function Get-QAJourneyCaseText {
    @{
        'AI-04' = @{ preconditions="사진 03  Zone3에서 Zone2 우측 상단으로 복귀`n지팡이, 총, Key2 보유, Key1 미보유" }
        'AI-06' = @{ action="1. 우측 압력판을 밟은 후 가시 발판 통과`n2. 점프 중 문 위 스위치를 향해 O키로 사격 후 우측으로 이동`n3. 문 통과 및 아래층 도달 여부 확인" }
    }
}

function Read-QAJourneyChecks([string]$LogPath,[switch]$LegacyShared) {
    $ids = @(if ($LegacyShared) { Get-QALegacyJourneyCheckIds } else { Get-QAJourneyCheckIds })
    $checks = @{}
    foreach ($line in [IO.File]::ReadLines($LogPath, [Text.Encoding]::UTF8)) {
        if (!$line.StartsWith('FINAL_CHECK ', [StringComparison]::Ordinal)) { continue }
        $check = $line.Substring('FINAL_CHECK '.Length) | ConvertFrom-Json -ErrorAction Stop
        $id = $check.caseId
        if ($id -isnot [string] -or $id -cnotin $ids -or $checks.ContainsKey($id)) {
            throw "Invalid or duplicate FINAL_CHECK $id"
        }
        foreach ($field in 'required','facts','optional') {
            if ($check.$field -isnot [array]) { throw "Invalid FINAL_CHECK $id $field" }
            $seen = [Collections.Generic.HashSet[string]]::new()
            foreach ($fact in $check.$field) {
                if ($fact -isnot [string] -or $fact -cnotmatch '^[a-zA-Z0-9_.-]+$' -or !$seen.Add($fact) -or
                    ($field -eq 'optional' -and $fact -cnotin $check.required)) {
                    throw "Invalid FINAL_CHECK $id $field fact"
                }
            }
        }
        if ((!$check.required.Count -and !$check.error) -or $check.error -isnot [string] -or
            $check.keyPath -isnot [string] -or $check.keyPath -cnotin '','First','Return' -or
            ($id -ne 'PM-03' -and $check.keyPath)) { throw "Invalid FINAL_CHECK $id metadata" }
        $checks[$id] = $check
    }
    foreach ($id in $ids) {
        if (!$checks.ContainsKey($id)) { throw "Missing FINAL_CHECK $id" }
        $checks[$id]
    }
}

function ConvertTo-QAJourneyCase($Check) {
    $missing = @($Check.required | Where-Object { $_ -cnotin $Check.facts })
    $unseen = @($missing | Where-Object { $_ -cin $Check.optional })
    if ($Check.caseId -ceq 'PM-03' -and !$Check.keyPath) { $unseen += 'keyPath' }
    # Do not hide an already triggered effect behind a later precondition.
    $violated = @(
        if ('onPad' -cin $Check.facts -and 'pressed' -cin $missing) { 'pressed' }
        if ('pressed' -cin $Check.facts -and 'liftMoved' -cin $missing) { 'liftMoved' }
        if ('switchEvent' -cin $Check.facts -and 'opened' -cin $missing) { 'opened' }
    )
    $message = ''
    if ($Check.error -cmatch '^INVENTORY_LOST ') {
        $result = 'Failed'
        $classification = 'ASSERTION_FAILED'
        $message = $Check.error
    } elseif ($Check.error) {
        $result = 'Inconclusive'
        $classification = 'SETUP'
        $message = [string]$Check.error
    } elseif ($unseen.Count -and !$violated.Count) {
        $result = 'Inconclusive'
        $classification = 'NOT_EXERCISED'
        $message = 'PRECONDITION_FAILED ' + ($unseen -join ',')
    } elseif ($missing.Count) {
        $result = 'Failed'
        $classification = 'ASSERTION_FAILED'
        $signals = if ($violated.Count) { $violated } else { $missing }
        $message = 'EFFECT_MISSING ' + ($signals -join ',')
    } else {
        $result = 'Passed'
        $classification = 'PASS'
    }
    [pscustomobject]@{
        caseId=$Check.caseId; test=$Check.caseId; result=$result; classification=$classification
        duration=$null; message=$message; source='FINAL_CHECK'; checks=($Check.required.Count - $missing.Count)
    }
}

function Get-QAJourneyStatus($Case) {
    switch ($Case.classification) {
        'PASS' { 'Pass' }
        'NOT_EXERCISED' { 'Incomplete' }
        'SETUP' { 'Blocked' }
        'NOT_RUN' { 'Blocked' }
        default { 'Fail' }
    }
}
