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
Write-Output "Synthetic reports: $root"
