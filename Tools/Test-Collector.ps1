# Regression tests for the result reader. Synthetic XML is written only to an isolated temp folder.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Collect-QA.ps1')
$root = Join-Path ([IO.Path]::GetTempPath()) ('EllenCollector-' + [guid]::NewGuid().ToString('N'))
$passed = '<test-case fullname="Example" result="Passed"><output>ELLEN_QA CHECK HP expected=4 actual=4</output></test-case>'
$failed = '<test-case fullname="Example" result="Failed"><failure><message>HP after damage</message></failure></test-case>'
$stalled = $failed.Replace('HP after damage','RUN_FAIL stalled Zone1')

function Test-QAReader {
    param([string]$Name, [string]$Cases, [int]$Code, [string]$Expected, [string]$Kind, [switch]$Fault, [switch]$Journey, [switch]$RouteAssist)
    $dir = Join-Path $root $Name
    New-Item -ItemType Directory -Path $dir | Out-Null
    $record = [ordered]@{runId="synthetic/$Name"; platform='EditMode'; test='Unit'; expectedCases=@{'UT-06'='Example'}; exitCode=$Code}
    if ($Fault) {
        $record.test = 'Fault'
        $record.platform = 'PlayMode'
        $record.expectedCases = @{'PM-03'='Example'}
        Set-Content -LiteralPath "$dir/trace.jsonl" -Value '{}'
    }
    if ($Journey) {
        $record.test = 'Journey'
        $record.platform = 'PlayMode'
        $record.expectedCases = @{'E2E-01'='Example'}
        if ($RouteAssist) { $record.arguments = '-ellenAssisted -ellenRepeatActions -ellenRouteAssist' }
        Set-Content -LiteralPath "$dir/trace.jsonl" -Value '{}'
    }
    Set-Content -LiteralPath "$dir/Editor.log" -Value 'synthetic'
    if ($Cases) {
        $header = if ($Cases -match 'result="Failed"') { 'result="Failed(Child)" passed="0" failed="1"' }
                  else { 'result="Passed" passed="1" failed="0"' }
        Set-Content -LiteralPath "$dir/Results.xml" -Value "<test-run total='1' $header>$Cases</test-run>"
    }
    Complete-QAResult -Directory $dir -Record $record
    if ($record.verdict -ne $Expected) { throw "$Name expected $Expected, got $($record.verdict)" }
    if ($Kind -and $record.cases[0].classification -ne $Kind) { throw "$Name wrong classification" }
    if ($Journey -and ($record.recoveries -ne 3 -or $record.resumed -ne 2)) { throw "$Name incorrect recovery counts" }
    Write-Output "OK $Name"
}

Test-QAReader 'Success' $passed 0 'PASS' 'PASS'
Test-QAReader 'AssertionFailure' $failed 2 'FAIL' 'ASSERTION_FAILED'
Test-QAReader 'Unreached' $stalled 2 'FAIL' 'RUN_FAIL'
$journey = @'
<test-case fullname="Example" result="Failed"><failure><message>RUN_FAIL completed=11 reason=timeout</message></failure><output>ELLEN_QA CONFIG profile=Assisted
ELLEN_QA JOURNEY result=timeout completed=11 models=12 transitions=4 recoveries=3 resumed=2 scenes=Zone1
</output></test-case>
'@
Test-QAReader 'JourneyTimeoutDuringRespawn' $journey 2 'FAIL' 'RUN_FAIL' -Journey
$guided = $journey.Replace('profile=Assisted','profile=Assisted routeAssist=True')
Test-QAReader 'JourneyAssistEnabled' $guided 2 'FAIL' 'RUN_FAIL' -Journey -RouteAssist
Test-QAReader 'JourneyAssistMissing' $journey 2 'ERROR' 'RUN_FAIL' -Journey -RouteAssist
Test-QAReader 'JourneyAssistUnexpected' $guided 2 'ERROR' 'RUN_FAIL' -Journey
Test-QAReader 'RouteSignal' ($failed.Replace('HP after damage','ROUTE_SIGNAL missed goal')) 2 'FAIL' 'ROUTE_SIGNAL'
Test-QAReader 'MissingEffect' ($failed.Replace('HP after damage','EFFECT_MISSING pressed').Replace('</test-case>','<output>ELLEN_QA END stalled Zone4b</output></test-case>')) 2 'FAIL' 'ASSERTION_FAILED'
Test-QAReader 'PickupUnreached' ($failed.Replace('HP after damage','RUN_FAIL NOT_REACHED WeaponPickup timeout')) 2 'FAIL' 'RUN_FAIL'
Test-QAReader 'PickupSetup' ($failed.Replace('HP after damage','SETUP weapons already present')) 2 'ERROR' 'SETUP'
foreach ($problem in 'WEAPON_MISSING Gun','WEAPON_DISABLED MeleeAttack','WEAPON_BEFORE_CONTACT') {
    $sample = $failed.Replace('HP after damage',$problem).Replace('</test-case>','<output>ELLEN_QA END stalled Zone3b</output></test-case>')
    Test-QAReader ($problem.Split(' ')[0]) $sample 2 'FAIL' 'ASSERTION_FAILED'
}
Test-QAReader 'MissingXml' '' 0 'ERROR'
Test-QAReader 'MalformedXml' '<bad>' 0 'ERROR'
Test-QAReader 'UnexpectedTest' ($passed.Replace('Example','Other')) 0 'ERROR'
Test-QAReader 'Duplicate' ($passed+$passed) 0 'ERROR'
Test-QAReader 'Skipped' ($passed.Replace('Passed','Skipped')) 0 'ERROR' 'NOT_RUN'
Test-QAReader 'NoObservations' ($passed.Replace('CHECK','OTHER')) 0 'ERROR'
Test-QAReader 'BadSuccessExitCode' $passed 2 'ERROR'
Test-QAReader 'BadFailureExitCode' $failed 0 'ERROR'
$faultReport = @'
<test-case fullname="Example" result="Failed"><failure><message>INVENTORY_LOST Key1 remaining=Staff,Gun,Key2
</message></failure><output>ELLEN_QA CONFIG profile=Assisted
ELLEN_QA CONTROL ready=True items=Staff,Gun,Key1,Key2 frame=20
ELLEN_QA INJECT remove=Key1 frame=20
ELLEN_QA KEY1 before=Staff,Gun,Key1,Key2 restored=Staff,Gun,Key1,Key2 injected=True checked=Staff,Gun,Key2
</output></test-case>
'@
Test-QAReader 'ExactInjection' $faultReport 2 'INJECTION_DETECTED' 'ASSERTION_FAILED' -Fault
Test-QAReader 'NoRemoval' ($faultReport.Replace('INJECT ','OTHER ')) 2 'FAIL' 'ASSERTION_FAILED' -Fault
Test-QAReader 'DuplicateRemoval' ($faultReport.Replace('ELLEN_QA KEY1',("ELLEN_QA INJECT remove=Key1 frame=20"+[Environment]::NewLine+'ELLEN_QA KEY1'))) 2 'FAIL' 'ASSERTION_FAILED' -Fault
Test-QAReader 'BeforeControl' ($faultReport.Replace('ready=True','ready=False')) 2 'ERROR' 'ASSERTION_FAILED' -Fault
Test-QAReader 'WrongItem' ($faultReport.Replace('remaining=Staff,Gun,Key2','remaining=Staff,Gun')) 2 'FAIL' 'ASSERTION_FAILED' -Fault
Test-QAReader 'ReplayFailure' ($failed.Replace('HP after damage','BOX_RESPONSE Contact=AIR_LOOP')) 2 'FAIL' 'ASSERTION_FAILED'

# The standalone test player writes a named test-suite, not the editor's
# test-run. Generate all four inputs here so these checks need no local model,
# Unity project, Python install or previous execution records.
function Test-QAFinalReader {
    param([string]$Name, [string]$Expected, [string]$Issue)
    $dir = (New-Item -ItemType Directory -Path (Join-Path $root $Name)).FullName
    $testName = 'EllenQA.FinalJourneyTests.OriginalRoute_9034'
    $hash = '1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516'
    $timeout = $Name -eq 'FinalTimeout'
    $record = [ordered]@{
        runId="synthetic/$Name"; platform='PlayMode'; suite='Journey'; test='Journey'
        expectedCases=@{'E2E-01'=$testName}; models=@{'best-9034.pt'=$hash}
        seed=42; playbackSpeed='1'; arguments="-testPlatform StandaloneWindows64 -testFilter $testName -zeroSeed 42"
        exitCode=[int]$timeout
    }
    $zones = 1,2,3,2,4,2
    $result = 'success'
    $elapsed = '225.000'
    $stages = 16
    $failure = ''
    $data = [ordered]@{
        seed=42; model_sha256=$hash; actions=2800; passed=(!$timeout); exit=$record.exitCode
        utf='Passed'; mismatches=0; arrivals=0; graces=0
    }
    if ($timeout) {
        # A timeout closes the player without a terminal policy observation.
        # Its NUnit message has no RUN_FAIL prefix. FINAL_ROUTE identifies it.
        $zones = 1,2,3,2,4
        $result = 'timeout'
        $elapsed = '600.014'
        $stages = 14
        $data.actions = 7496
        $data.utf = 'Failed'
        $data.error = 'Closed by test player'
        $failure = '<failure><message>Expected: "success" But was: "timeout"</message></failure>'
    } else {
        $data.end=1; $data.stage=$stages; $data.zone=2; $data.hp=4; $data.items=31
        $data.deaths=0; $data.forced=1; $data.resumed=1; $data.elapsed=225.0
    }
    $data.music = @($zones | ForEach-Object { "Zone$_" })
    if ($Name -eq 'FinalWrongHash') { $data.model_sha256 = '0' * 64 }
    Write-QAJson "$dir/final.json" $data
    if ($Name -ne 'FinalMissingKeys') {
        $length = $data.actions - [int]($Name -eq 'FinalShortKeys')
        [IO.File]::WriteAllBytes("$dir/keys.bin", [byte[]]::new($length))
    }
    $log = @(
        "ELLEN_QA MODEL seed=42 hash=$hash speed=1 capture=0 musicListener=1"
        for ($i=0; $i -lt $zones.Count; $i++) {
            if ($Name -eq 'FinalMissingMusic' -and $i -eq 2) { continue }
            $peak = if ($Name -eq 'FinalSilentMusic' -and $i -eq 2) { '0.000' } else { '0.004' }
            "FINAL_MUSIC visit=$($i+1) zone=Zone$($zones[$i]) clip=MusicGameplay playing=True loop=True mute=False volume=1.000 samples=1024->8192 listenerVolume=1.000 paused=False dspDelta=0.149 sourcePeak=0.003 listenerPeak=$peak"
        }
        for ($i=0; $i -lt $stages; $i++) { "ZERO gate=$i hp=4" }
        "FINAL_ROUTE result=$result elapsed=$elapsed stages=$stages actions=$($data.actions) deaths=0 forced=1 resumed=1 mismatches=0 arrivals=0 graces=0 scenes=$($zones -join ',')"
        if (!$timeout) { 'ELLEN_QA FINAL_DOOR prompt=True sprite=HubDoor3' }
    )
    Set-Content -LiteralPath "$dir/Editor.log" -Value $log -Encoding UTF8
    $xml = @"
<test-suite name="Platformer-2D" total="1" result="$($data.utf)" passed="$([int]$data.passed)" failed="$($data.exit)">
  <test-case fullname="$testName" result="$($data.utf)">$failure</test-case>
</test-suite>
"@
    Set-Content -LiteralPath "$dir/Results.xml" -Value $xml -Encoding UTF8
    Complete-QAResult -Directory $dir -Record $record
    if ($record.verdict -ne $Expected -or ($record.issues -join '; ') -cne $Issue) {
        throw "$Name expected $Expected ($Issue), got $($record.verdict) ($($record.issues -join '; '))"
    }
    if (!$Issue) {
        $kind = if ($timeout) { 'RUN_FAIL' } else { 'PASS' }
        if ($record.cases[0].classification -ne $kind -or $record.routeResult -ne $result -or
            $record.stages -ne $stages -or $record.recoveries -ne 1 -or $record.resumed -ne 1 -or
            $record.music.Count -ne $zones.Count -or $record.evidenceSha256.Count -ne 3) {
            throw "$Name incorrect standalone evidence or classification"
        }
    }
    Write-Output "OK $Name"
}

Test-QAFinalReader 'FinalSuccess' 'PASS'
Test-QAFinalReader 'FinalTimeout' 'FAIL'
Test-QAFinalReader 'FinalWrongHash' 'ERROR' 'Final model / player / NUnit result mismatch'
Test-QAFinalReader 'FinalMissingKeys' 'ERROR' 'Missing keys.bin'
Test-QAFinalReader 'FinalShortKeys' 'ERROR' 'Final action trace length mismatch'
Test-QAFinalReader 'FinalMissingMusic' 'ERROR' 'Incomplete music visits'
Test-QAFinalReader 'FinalSilentMusic' 'ERROR' 'Invalid music playback evidence at visit 3'

# Preserve a single genuine XML layout while varying observation logs independently.
function Test-SharedJourney([string]$Name,[string]$Expected) {
    $dir = (New-Item -ItemType Directory -Path "$root/$Name/Journey").FullName
    foreach ($file in 'Results.xml','Editor.log','keys.bin','final.json') {
        Copy-Item -LiteralPath "$root/FinalSuccess/$file" -Destination $dir
    }
    $record = [ordered]@{
        synthetic=$true; runId="$Name/Journey"; platform='PlayMode'; suite='Journey'; test='Journey'
        expectedCases=@{'E2E-01'='EllenQA.FinalJourneyTests.OriginalRoute_9034'}
        models=@{'best-9034.pt'='1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516'}
        journeyChecksRequired=$true; seed=42; playbackSpeed='1'; exitCode=0; startedUtc=[DateTime]::UtcNow.ToString('o')
    }
    $legacy = $Name -like 'Shared*'
    $record.legacyShared = $legacy
    $ids = @(if ($legacy) { Get-QALegacyJourneyCheckIds } else { Get-QAJourneyCheckIds })
    foreach ($id in $ids) {
        $check = [ordered]@{caseId=$id; required=@('contact','effect'); facts=@('contact','effect'); optional=@(); keyPath=''; error=''}
        if ($id -eq 'PM-03') { $check.keyPath = if ($Name -eq 'SharedReturn') { 'Return' } else { 'First' } }
        if ($id -eq 'AI-05' -and $Name -eq 'SharedSetup') { $check.error = 'SETUP sensor' }
        if ($id -eq 'AI-07' -and $Name -in 'SharedFail','LinkedFail') { $check.facts = @('contact') }
        if ($id -eq 'AI-08' -and $Name -eq 'SharedFirst') { $check.facts = @(); $check.optional = @('contact') }
        if ($id -eq 'PM-06' -and $Name -eq 'SharedMissing') { continue }
        if ($id -eq 'AI-02' -and $Name -eq 'LinkedUnreached') { $check.optional=@('contact'); $check.facts=@() }
        if ($id -eq 'AI-01' -and $Name -eq 'LinkedMissing') { continue }
        if ($id -eq 'PM-02' -and $Name -eq 'LinkedExtra') { $check.caseId = 'AI-05' }
        $line = 'FINAL_CHECK ' + (ConvertTo-Json -InputObject $check -Compress)
        Add-Content -LiteralPath "$dir/Editor.log" -Encoding UTF8 -Value $line
        if ($id -eq 'AI-01' -and $Name -eq 'SharedDuplicate') {
            Add-Content -LiteralPath "$dir/Editor.log" -Encoding UTF8 -Value $line
        }
    }
    Complete-QAResult -Directory $dir -Record $record
    $summary = [ordered]@{
        batchId=$Name; synthetic=$true; suite='Journey'; plannedIds=(@('E2E-01')+$ids)
        journeyModel='best-9034.pt'; journeyChecks=$ids; runs=@()
    }
    Add-QARunToSummary $summary $record
    Complete-QABatch $summary $record.cases.caseId (1+$ids.Count)
    $null = Write-QACompletedSummary "$root/$Name/summary.json" $summary
    $entry = $summary.runs[0]
    if ($summary.verdict -ne $Expected -or $record.passed -ne 1 -or $record.failed -ne 0) { throw "$Name $($record.issues)" }
    if ($Expected -ne 'ERROR' -and !$legacy) {
        if ($summary.caseStatuses.Count -ne 9 -or $entry.caseStatuses.Count -ne 9 -or
            $summary.caseStatuses.'E2E-01' -ne 'Pass' -or
            @((Get-QAConditionIds) | Where-Object { $summary.caseStatuses.Contains($_) }).Count -or
            ($Name -eq 'LinkedFail' -and $summary.caseStatuses.'AI-07' -ne 'Fail') -or
            ($Name -eq 'LinkedUnreached' -and $summary.caseStatuses.'AI-02' -ne 'Incomplete')) {
            throw "Unexpected linked result $Name"
        }
    } elseif ($Expected -ne 'ERROR') {
        if ($record.cases.Count -ne 13 -or $entry.caseStatuses.'E2E-01' -ne 'Pass' -or
            $entry.caseStatuses.'PM-03' -ne 'Incomplete' -or ($Name -eq 'SharedFail' -and $entry.caseStatuses.'AI-07' -ne 'Fail') -or
            ($Name -eq 'SharedSetup' -and $entry.caseStatuses.'AI-05' -ne 'Blocked') -or
            ($Name -eq 'SharedFirst' -and $entry.caseStatuses.'AI-08' -ne 'Incomplete')) { throw "Shared breakdown $Name" }
    } elseif (!($record.issues -match 'FINAL_CHECK')) { throw "Expected missing or duplicate observation in $Name" }
    Write-Output "OK $Name"
}
Test-SharedJourney 'SharedFirst' 'INCOMPLETE'
Test-SharedJourney 'SharedReturn' 'INCOMPLETE'
Test-SharedJourney 'SharedFail' 'FAIL'
Test-SharedJourney 'SharedSetup' 'FAIL'
Test-SharedJourney 'SharedMissing' 'ERROR'
Test-SharedJourney 'SharedDuplicate' 'ERROR'
Test-SharedJourney 'LinkedOnly' 'PASS'
Test-SharedJourney 'LinkedFail' 'FAIL'
Test-SharedJourney 'LinkedUnreached' 'INCOMPLETE'
Test-SharedJourney 'LinkedMissing' 'ERROR'
Test-SharedJourney 'LinkedExtra' 'ERROR'

$reader = Join-Path $PSScriptRoot 'Get-QACaseResults.ps1'
$bothPaths = @("$root/SharedReturn/summary.json","$root/SharedFirst/summary.json")
$merged = @(& $reader -SummaryPath $bothPaths)
$keys = $merged | Where-Object caseId -eq 'PM-03'
if ($keys.status -ne 'Pass' -or $keys.attempts.Count -ne 2 -or $keys.seconds -ne 0 -or
    $keys.attempts.slot -notcontains 'First' -or $keys.attempts.slot -notcontains 'Return' -or
    ($merged | Where-Object caseId -eq 'AI-08').status -ne 'Pass') {
    throw 'Both paths or previously observed fall not accounted for'
}
Write-Output 'OK SharedTwoPaths'
$partial = @(& $reader -SummaryPath @("$root/SharedFirst/summary.json","$root/SharedFail/summary.json"))
if (($partial | Where-Object caseId -eq 'PM-03').status -ne 'Incomplete' -or
    ($partial | Where-Object caseId -eq 'E2E-01').status -ne 'Pass' -or
    ($partial | Where-Object caseId -eq 'AI-07').status -ne 'Fail') {
    throw 'Repeated visits to the same path must not complete PM-03 or mask independent failures'
}
Write-Output 'OK SharedRepeatedPath'
# Mutate only the synthetic report to ensure that cached result labels
# cannot be used in place of the original observations.
$syntheticPath = "$root/SharedFail/Journey/run.json"
$unmodified = [IO.File]::ReadAllBytes($syntheticPath)
try {
    $bad = Get-Content $syntheticPath -Raw -Encoding UTF8 | ConvertFrom-Json
    ($bad.cases | Where-Object caseId -eq 'AI-07').result='Passed'
    Write-QAJson $syntheticPath $bad
    try { $null = & $reader -SummaryPath "$root/SharedFail/summary.json"; throw 'Accepted incorrect AI-07' }
    catch { if ($_.Exception.Message -notlike 'Changed shared result AI-07*') { throw } }
} finally { [IO.File]::WriteAllBytes($syntheticPath,$unmodified) }
Write-Output 'OK SharedChangedCase'

# Recording a ride alone does not prove the player was carried: AI-05 must
# release every key for its entire independent measurement interval.
$trace = Join-Path $root 'Ride.jsonl'
$text = @(
    'ELLEN_QA HANDOFF policy=EllenZone4b input=keyboard phase=neutral_ride action=78'
    'ELLEN_QA OBS neutralAboard frame=101 step=81'
    'ELLEN_QA OBS carried frame=109 step=89'
    'ELLEN_QA HANDOFF policy=EllenZone4b input=policy phase=after_ride action=110'
) -join [Environment]::NewLine
$samples = @(79..110 | ForEach-Object {
    [ordered]@{ caseId='AI-05'; source='PlatformNeutral'; action=$_; nextX=0; nextJump=$false
        nextDown=$false; nextGun=$false; nextMelee=$false; nextInteract=$false } | ConvertTo-Json -Compress
})
Set-Content -LiteralPath $trace -Value $samples -Encoding UTF8
Assert-QANeutralRide $trace $text
Write-Output 'OK IndependentRide'

# Two selections can carry the same TC ID with different input contracts.
# A later ONNX replay must not replace either the verified ride or its peers.
function New-ScopeSample([string]$Name, [int]$Day, [switch]$Standalone) {
    $catalog = Get-Content -LiteralPath "$PSScriptRoot/../Config/CaseCatalog.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $suite = if ($Standalone) { 'All' } else { 'Conditions' }
    $batch = [ordered]@{ synthetic=$true; suite=$suite; verdict='PASS'; runs=@() }
    if (!$Standalone) { $batch.independentCases = @(Get-QAConditionIds) }
    $jobs = @{KeyFirst='PM-03'; KeyReturn='PM-03'; Zone2b='AI-04'; Zone4b='AI-05'; Retry='AI-08'}
    if ($Standalone) { $jobs.Zone3b='AI-01' }
    foreach ($job in $jobs.Keys) {
        $dir = (New-Item -ItemType Directory -Path "$root/$Name/$job").FullName
        $id = $jobs[$job]
        $run = [ordered]@{
            synthetic=$true; suite=$suite; test=$job; runId="$Name/$job"; startedUtc="2000-01-${Day}T00:00:00Z"
            verdict='PASS'; expectedCases=@{$id=$catalog.$id}; issues=@(); arguments=''
            cases=@(@{caseId=$id; result='Passed'; classification='PASS'})
        }
        if ($job -like 'Key*') {
            $run.keyPath = $job.Substring(3)
            $run.arguments = "-ellen$($run.keyPath)Key"
        }
        $output = ''
        if (!$Standalone -and $id -eq 'AI-05') {
            Copy-Item -LiteralPath $trace -Destination "$dir/trace.jsonl"
            $run.neutralTraceSha256 = (Get-FileHash -LiteralPath "$dir/trace.jsonl").Hash
            $run.arguments = '-ellenPlatformCheck'
            $output = $text
        }
        $xml = "<test-case fullname='$($catalog.$id)' result='Passed'><output>$output</output></test-case>"
        Set-Content -LiteralPath "$dir/Results.xml" -Value $xml -Encoding UTF8
        $run.xmlSha256 = (Get-FileHash -LiteralPath "$dir/Results.xml").Hash
        Write-QAJson "$dir/run.json" $run
        $batch.runs += @{report="$job/run.json"; result='PASS'; runId=$run.runId}
    }
    Write-QAJson "$root/$Name/summary.json" $batch
    "$root/$Name/summary.json"
}
$first = New-ScopeSample 'FirstConditions' 11
$second = New-ScopeSample 'SecondConditions' 12
$stages = New-ScopeSample 'LaterStages' 13 -Standalone
$inputs = @("$root/LinkedOnly/summary.json",$first,$stages,$second,"$root/SharedFail/summary.json")
foreach ($order in 'Forward','Reverse') {
    if ($order -eq 'Reverse') { [array]::Reverse($inputs) }
    $mixed = @(& $reader -SummaryPath $inputs -WarningAction SilentlyContinue)
    $used = @($mixed | Where-Object { $_.attempts.Count })
    $independent = @($used | Where-Object caseId -in (Get-QAConditionIds))
    if ($used.Count -ne 13 -or @($used.status -ne 'Pass').Count -or
        @($independent.attempts).Count -ne 5 -or @($independent.attempts.runId -notlike 'SecondConditions/*').Count -or
        @($used.attempts.runId -like 'LinkedOnly/*').Count -ne 9) { throw "Mixed scopes $order" }
    Write-Output "OK IndependentScope$order"
}
$only = @(& $reader -SummaryPath @($stages,"$root/LinkedOnly/summary.json") -WarningAction SilentlyContinue)
if (@($only | Where-Object { $_.caseId -in (Get-QAConditionIds) -and $_.status -eq 'Incomplete' }).Count -ne 4) {
    throw 'Unverified standalone conditions substituted for the independent tests'
}
Write-Output 'OK IndependentScopeMissing'
$solo = @(& $reader -SummaryPath $stages)
if (($solo | Where-Object caseId -eq 'AI-05').status -ne 'Pass') { throw 'Lost standalone test' }
Write-Output 'OK IndependentScopeStandalone'
Add-Content -LiteralPath "$root/SecondConditions/Zone4b/trace.jsonl" -Value 'changed'
try { $null = & $reader -SummaryPath $inputs -WarningAction SilentlyContinue; throw 'Accepted a changed neutral trace' }
catch { if ($_.Exception.Message -notlike 'Missing or changed AI-05*') { throw } }
Write-Output 'OK IndependentScopeChangedTrace'
$edge = "ELLEN_QA HANDOFF input=keyboard phase=neutral_ride action=6`nELLEN_QA HANDOFF input=policy phase=after_ride action=38`n"
$earlier = @($samples | ForEach-Object {
    $row = $_ | ConvertFrom-Json
    $row.action -= 72
    $row | ConvertTo-Json -Compress
})
Set-Content -LiteralPath $trace -Value ($earlier + $samples) -Encoding UTF8
Assert-QANeutralRide $trace ($edge + $text)
Write-Output 'OK IndependentRideAfterEdge'
$failedRide = $edge.Replace('ELLEN_QA HANDOFF input=policy', "ELLEN_QA OBS neutralAboard frame=11 step=10`nELLEN_QA HANDOFF input=policy")
try { Assert-QANeutralRide $trace ($failedRide + $text); throw 'Accepted second ride after a failed first ride' }
catch { if ($_.Exception.Message -notlike 'Missing or out-of-order AI-05*') { throw } }
Write-Output 'OK IndependentRideNoReplacement'
$samples[9] = $samples[9].Replace('"nextX":0','"nextX":1')
Set-Content -LiteralPath $trace -Value $samples -Encoding UTF8
try { Assert-QANeutralRide $trace $text; throw 'Accepted active movement' }
catch { if ($_.Exception.Message -notlike 'Unexpected platform input*') { throw } }
Write-Output 'OK IndependentRideActive'
Set-Content -LiteralPath $trace -Value $samples[0..8] -Encoding UTF8
try { Assert-QANeutralRide $trace $text; throw 'Accepted partial neutral window' }
catch { if ($_.Exception.Message -notlike 'Expected 32 neutral actions*') { throw } }
Write-Output 'OK IndependentRideShort'

# Plan with no model folders, Python, RouteSpec or StageStarts on disk.
# -EditorBatchId writes jobs only. Do not launch a Unity process here.
$project = Join-Path $root 'KeyboardProject'
foreach ($rel in 'ProjectSettings','Assets/Tests/EditMode','Assets/Tests/PlayMode','Config/EllenQA') {
    $null = New-Item -ItemType Directory -Path "$project/$rel"
}
foreach ($rel in 'ProjectSettings/ProjectVersion.txt','Assets/Tests/EditMode/EllenQA.EditMode.asmdef','Assets/Tests/PlayMode/GameViewSetup.cs') {
    Set-Content -LiteralPath "$project/$rel" -Value 'sample'
}
Copy-Item -LiteralPath "$PSScriptRoot/../Config/CaseCatalog.json" -Destination "$project/Config/EllenQA"
$keyboardSuites = @(
    @{Suite='Conditions'}, @{Suite='Key1'}, @{Suite='Retry'},
    @{Suite='AIStage'; Stage='Zone2b'}, @{Suite='AIStage'; Stage='Zone4b'}
)
foreach ($option in $keyboardSuites) {
    $key = '20000101-000000-000-' + [Guid]::NewGuid().ToString('N').Substring(0,6)
    $null = & "$PSScriptRoot/Editor-QA.ps1" -Action Plan -ProjectPath $project -BatchId $key @option
    $dir = "$project/TestResults/$key"
    $plan = Get-Content "$dir/editor-plan.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $expectedJobs = if ($option.Suite -eq 'Conditions') { 'Zone4b,Zone2b,Retry,KeyFirst,KeyReturn' }
        elseif ($option.Suite -eq 'Key1') { 'KeyFirst,KeyReturn' }
        elseif ($option.Suite -eq 'AIStage') { $option.Stage } else { 'Retry' }
    if (($plan.jobs.name -join ',') -cne $expectedJobs) { throw "Wrong keyboard jobs $expectedJobs" }
    foreach ($job in $plan.jobs) {
        $rec = Get-Content "$dir/$($job.name)/run.json" -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($job.edit -or $job.journey -or @($rec.models.PSObject.Properties).Count -or
            $job.args -cnotcontains '-ellenConditions' -or $rec.arguments -match 'Assist|Speed|Stochastic|RepeatActions|FixedTime') {
            throw "Model or assist in keyboard plan for $($job.name)"
        }
    }
}
Write-Output 'OK KeyboardPlanning'
$rec = @{runId='sample/Zone2b'; arguments='-ellenConditions'; models=[ordered]@{}}
$log = 'ELLEN_QA CONFIG profile=Replay model=none assists=off captureDeltaTime=0' + [Environment]::NewLine +
    'ELLEN_QA GAMEPLAY id=AI-04 completed=True actions=1 models=0'
$sample = '{"caseId":"AI-04","runId":"sample/Zone2b","model":"","source":"Approach","guide":""}'
Set-Content -LiteralPath $trace -Value $sample -Encoding UTF8
Assert-QAKeyboardCondition $rec 'AI-04' $trace $log
Assert-QAKeyboardCondition ($rec | ConvertTo-Json | ConvertFrom-Json) 'AI-04' $trace $log
foreach ($bad in 'Assist','Model','Trace','Missing') {
    $probe = $rec.Clone()
    $badLog = $log
    $inputLine = $sample
    switch ($bad) {
        'Assist' { $probe.arguments += ' -ellenShotAssist' }
        'Model' { $probe.models = @{'test.onnx'='hash'} }
        'Trace' { $inputLine = $sample.Replace('Approach','Policy') }
        'Missing' { $badLog = $log.Replace('models=0','models=1') }
    }
    Set-Content -LiteralPath $trace -Value $inputLine -Encoding UTF8
    try { Assert-QAKeyboardCondition $probe 'AI-04' $trace $badLog; throw "Accepted wrong keyboard evidence $bad" }
    catch { if ($_.Exception.Message -notmatch '^Invalid keyboard condition|^Unexpected input sample') { throw } }
}
Write-Output 'OK KeyboardEvidence'
Write-Output "Synthetic reports: $root"
