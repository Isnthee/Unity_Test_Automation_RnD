# Validate the compiled WPF launcher's history and display logic without opening a window.
# Run .\Build-Launcher.cmd --build-only first. No Unity project or Excel installation is needed.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') {
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File $PSCommandPath
    if ($LASTEXITCODE -ne 0) { throw 'Windows PowerShell launcher checks failed.' }
    return
}
$repo = Split-Path -Parent $PSScriptRoot
$exe = Get-Item -LiteralPath "$repo/UnityQA.exe"
foreach ($file in 'Launcher.cs','Tests.cs','Launcher.xaml','Qase.cs') {
    if ((Get-Item -LiteralPath "$PSScriptRoot/Launcher/$file").LastWriteTimeUtc -gt $exe.LastWriteTimeUtc) {
        throw 'Launcher sources changed. Run .\Build-Launcher.cmd --build-only first.'
    }
}
Add-Type -AssemblyName System.Web.Extensions
$null = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe.FullName))
$serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
function New-LauncherSample([string] $Suite = 'Journey', [string[]] $PlannedIds = @('E2E-01'), [switch] $Legacy) {
    # Only the Journey entry is needed to check recovery counters in either suite.
    $summary = @{
        suite = $Suite
        verdict = 'PASS'
        plannedIds = $PlannedIds
        runs = @(@{report='Journey/run.json'; passed=1; failed=0; recoveries=1; resumed=1})
    }
    if (!$Legacy) { $summary.journeyModel = 'best-9034.pt' }
    $serializer.Deserialize(($summary | ConvertTo-Json -Depth 4 -Compress),[UnityQA.Report])
}
$checks = 0
function Assert-LauncherCheck([bool] $ok, [string] $name) {
    if (!$ok) { throw "Launcher check failed: $name" }
    $script:checks++
}
$all = [UnityQA.Preset]::Groups[1][0]
$final = [UnityQA.Preset]::Groups[0][0]
$legacy = [UnityQA.Preset]::Groups[0][1]
$conditions = [UnityQA.Preset]::Groups[2][0]
$ids = [UnityQA.Report]::AllCaseIds("$repo/Config/CaseCatalog.json")
Assert-LauncherCheck ($ids.Count -eq 57 -and !($ids -like 'DG-*')) '57 regular cases only'
$oldIds = @($ids | Where-Object { $_ -notin 'PM-15','PM-16','PM-17','AI-08' })
$old = New-LauncherSample -Suite All -PlannedIds $oldIds -Legacy
Assert-LauncherCheck ($old.plannedIds.Count -eq 53 -and !$old.Matches($all,$ids)) 'no matching All history'
$old.journeyModel = 'best-9034.pt'
Assert-LauncherCheck (!$old.Matches($all,$ids)) '53 cases with current model'

# Simulate a current All run in memory. Exercise order, missing, extra and substituted IDs.
$current = New-LauncherSample -Suite All -PlannedIds ($ids | Sort-Object -Descending)
Assert-LauncherCheck ($current.Matches($all,$ids)) 'current All, order independent'
Assert-LauncherCheck (!$current.Matches($all,$null)) 'missing reference'
$current.journeyModel = $null
Assert-LauncherCheck (!$current.Matches($all,$ids)) 'legacy model, same cases'
$current.journeyModel = 'best-9034.pt'
$current.plannedIds = $ids + 'DG-Frame'
Assert-LauncherCheck (!$current.Matches($all,$ids)) 'extra diagnostic'
$current.plannedIds = [string[]]$ids.Clone()
$current.plannedIds[0] = $current.plannedIds[1]
Assert-LauncherCheck (!$current.Matches($all,$ids)) 'duplicate replacing required case'
$current.plannedIds[0] = 'AI-99'
Assert-LauncherCheck (!$current.Matches($all,$ids)) 'different case, same total'
$current.plannedIds = $ids
$current.verdict = 'RUNNING'
Assert-LauncherCheck (!$current.Matches($all,$ids)) 'incomplete run'
$current.verdict = 'PASS'
Assert-LauncherCheck ($current.Describe($repo).Contains('조작 재개 1회')) 'All includes final recovery counts'

$finalRun = New-LauncherSample
$prior = New-LauncherSample -Legacy
Assert-LauncherCheck ($finalRun.Matches($final,$null) -and !$finalRun.Matches($legacy,$null)) 'final journey only'
Assert-LauncherCheck ($prior.Matches($legacy,$null) -and !$prior.Matches($final,$null)) 'ONNX comparison only'
$prior.journeyModel = 'unknown.pt'
Assert-LauncherCheck (!$prior.Matches($legacy,$null) -and !$prior.Matches($final,$null)) 'unknown model'
Assert-LauncherCheck ($finalRun.Describe($repo).Contains('복귀·부활 1회  ·  조작 재개 1회')) 'final recovery counters'
$finalRun.runs[0].recoveries = 2
Assert-LauncherCheck ($finalRun.Describe($repo).Contains('복귀·부활 2회  ·  조작 재개 1회')) 'independent counters'
foreach ($choice in $all,$final) {
    $text = $choice.JourneyProgress('Zone 4',13,$true,9)
    Assert-LauncherCheck ($text.Contains('13/16') -and $text.Contains('종료 후 표시') -and $text -notmatch '9회|대기 중') 'no estimated final counters'
    Assert-LauncherCheck ($choice.JourneyExportOption.Trim() -eq '-JourneyModel Final') 'signed-off Excel scope'
}
Assert-LauncherCheck ($legacy.JourneyProgress('Zone 4',13,$true,2) -match '복귀 대기 중.*재개 2회') 'legacy live counters'
Assert-LauncherCheck ($legacy.JourneyExportOption.Trim() -eq '-JourneyModel Legacy') 'legacy Excel scope'

foreach ($choice in $all,$final,$conditions) {
    Assert-LauncherCheck (!$choice.Model -and !$choice.Audio -and
        $choice.Options($true,$true,$true,4,$true) -ceq ("-Suite " + $choice.Suite + " -ShowGame")) 'shared run ignores ONNX toggles'
}
Assert-LauncherCheck ($legacy.Options($false,$true,$true,3,$true) -match 'LegacyJourney.*RouteAssist.*-Speed 4') 'legacy options preserved'
$stage = [UnityQA.Preset]::Groups[5][1]
Assert-LauncherCheck ($stage.Options($false,$true,$true,2,$true) -match 'Assisted.*-Speed 2 -MonitorMusic') 'standalone options preserved'
$keyboard = @([UnityQA.Preset]::Groups[5] | Where-Object Count -in 'PM-03','AI-04','AI-05','AI-08')
Assert-LauncherCheck ($keyboard.Count -eq 5) 'two Key1 paths plus three keyboard cases'
foreach ($choice in ($keyboard + [UnityQA.Preset]::Groups[6])) {
    Assert-LauncherCheck (!$choice.Model -and $choice.Options($true,$true,$true,4,$true) -notmatch 'Assist|Speed|Repeat|Stochastic') "no model options for $($choice.Count)"
}
# Historical reports with twelve shared function checks remain readable.
$states = @{'E2E-01'='Pass'; 'PM-01'='Pass'; 'PM-02'='Pass'; 'PM-03'='Incomplete'; 'PM-06'='Pass'}
foreach ($n in 1..8) { $states["AI-0$n"] = 'Pass' }
$states['AI-08']='Incomplete'
$journey = @{report='Journey/run.json';passed=1;failed=0;caseStatuses=$states;recoveries=1;resumed=1;keyPath='Return'}
$batchData = @{
    suite='Journey';journeyModel='best-9034.pt';verdict='INCOMPLETE'
    plannedIds=@($states.Keys);runs=@($journey)
}
function Read-SharedSample {
    $serializer.Deserialize(($batchData | ConvertTo-Json -Depth 6 -Compress),[UnityQA.Report])
}
$shared = Read-SharedSample
Assert-LauncherCheck ($shared.CanExport -and $shared.Matches($final,$null)) 'incomplete is finished and exportable'
Assert-LauncherCheck ($shared.Describe($repo) -match 'TC 13건.*Pass 11.*Fail 0.*Incomplete 2') 'journey not double counted'
Assert-LauncherCheck ($shared.JourneyDetails() -match '재방문' -and $shared.JourneyDetails() -match 'AI-08   Incomplete') 'individual results and PM-03 path'
$states['AI-05']='Fail'
$batchData.verdict='FAIL'
$shared = Read-SharedSample
Assert-LauncherCheck ($shared.Describe($repo) -match 'TC 13건.*Pass 10.*Fail 1.*Incomplete 2' -and
    $shared.Describe($repo).Contains('메인 시나리오 Pass') -and $shared.Describe($repo).Contains('AI-05 Fail')) 'failed check on successful E2E'
$batchData.suite='All'
$batchData.plannedIds=$ids
$batchData.runs+=@(
    @{report='EditMode/run.json'; passed=26; failed=0}
    @{report='Door/run.json'; passed=4; failed=0}
    @{report='Gameplay/run.json'; passed=8; failed=0}
    @{report='Force/run.json'; passed=1; failed=0}
    @{report='Death/run.json'; passed=1; failed=0}
    @{report='Zone4Input/run.json'; passed=3; failed=0}
    @{report='Box1/run.json'; passed=0; failed=1}
    @{report='Box2/run.json'; passed=1; failed=0}
    @{report='Box3/run.json'; passed=0; failed=1}
)
$shared = Read-SharedSample
Assert-LauncherCheck ($shared.Matches($all,$ids) -and $shared.Describe($repo) -match 'TC 57건.*Pass 53.*Fail 2.*Incomplete 2') 'all collapses three box attempts and excludes raw E2E'
$states['AI-05']='Blocked'
$shared = Read-SharedSample
Assert-LauncherCheck ($shared.Describe($repo) -match 'Pass 53.*Fail 1.*Blocked 1.*Incomplete 2') 'separate Blocked from Incomplete'

# The new split keeps 8 observations with E2E and independently executes 4 TCs.
Assert-LauncherCheck ($conditions.Suite -ceq 'Conditions' -and $conditions.Count -eq '4건' -and $final.Count -eq '9건') 'split menu labels'
[xml]$layout = Get-Content "$repo/Tools/Launcher/Launcher.xaml" -Raw -Encoding UTF8
$menu = $layout.SelectNodes("//*[local-name()='ListBox' and @*[local-name()='Name']='Suites']/*[local-name()='ListBoxItem']")
Assert-LauncherCheck ($menu.Count -eq [UnityQA.Preset]::Groups.Length -and $menu[2].InnerText -eq $conditions.Title) 'sidebar matches presets'
Assert-LauncherCheck ($menu[5].InnerText -eq '구간별 단독 실행') 'standalone runs are separate from the two automatic suites'
foreach ($keyPath in 'First','Return') {
    $key = New-LauncherSample -Suite Key1 -PlannedIds @('PM-03')
    $key.runs[0].keyPath = $keyPath
    Assert-LauncherCheck ($key.NeedsOtherKeyPath -and $key.CanExport -and $key.Describe($repo).Contains('PM-03 Incomplete')) "single $keyPath pass is Excel only"
    $key.verdict='FAIL'
    Assert-LauncherCheck (!$key.NeedsOtherKeyPath -and $key.CanExport) "single $keyPath failure remains reportable"
}
Assert-LauncherCheck (!$current.NeedsOtherKeyPath -and !$finalRun.NeedsOtherKeyPath) 'other suites unaffected'
$linked = @{'E2E-01'='Pass';'PM-01'='Pass';'PM-02'='Pass';'PM-06'='Pass';'AI-01'='Pass';'AI-02'='Pass';'AI-03'='Pass';'AI-06'='Pass';'AI-07'='Fail'}
$journey.caseStatuses=$linked
$jobs = @('Zone4b','Zone2b','Retry','KeyFirst','KeyReturn') | ForEach-Object {
    @{report="$_/run.json";passed=[int]($_ -ne 'KeyReturn');failed=[int]($_ -eq 'KeyReturn')}
}
$independent = @{'AI-04'='Pass';'AI-05'='Pass';'AI-08'='Pass';'PM-03'='Fail'}
$combined = @{}
foreach ($id in $ids) { $combined[$id]='Pass' }
$combined['TC-BOX-001']='Fail'
$combined['PM-03']='Fail'
$combined['AI-07']='Fail'
$batchData.runs += $jobs
$batchData.caseStatuses=$combined
$split = Read-SharedSample
Assert-LauncherCheck ($split.Matches($all,$ids) -and $split.Describe($repo) -match 'TC 57건.*Pass 54.*Fail 3' -and
    $split.Describe($repo) -match 'PM-03 Fail.*TC-BOX-001 Fail') 'All counts both key paths and 3 box attempts once per TC'
Assert-LauncherCheck ($split.JourneyDetails() -match '독립 기능 테스트' -and $split.JourneyDetails() -match 'AI-07   Fail' -and
    $split.JourneyDetails() -match 'PM-03   Fail') 'All shows both groups'
$split.caseStatuses['AI-07']='Pass'
Assert-LauncherCheck (!$split.Matches($all,$ids)) 'changed shared result rejected'
$batchData=@{suite='Conditions';verdict='FAIL';plannedIds=@($independent.Keys);caseStatuses=$independent;runs=$jobs}
$split=Read-SharedSample
Assert-LauncherCheck ($split.Matches($conditions,$null) -and !$split.Matches($final,$null) -and
    $split.Describe($repo) -match 'TC 4건.*Pass 3.*Fail 1' -and $split.Describe($repo).Contains('5회 실행') -and
    !$split.JourneyDetails().Contains('E2E-01')) 'independent 5 runs map to 4 TCs'
$split.plannedIds[0]='AI-07'
Assert-LauncherCheck (!$split.Matches($conditions,$null)) 'unrelated check cannot replace independent condition'
$batchData=@{suite='Journey';verdict='FAIL';plannedIds=@($linked.Keys);caseStatuses=$linked;runs=@($journey);journeyModel='best-9034.pt'}
$split=Read-SharedSample
Assert-LauncherCheck ($split.Matches($final,$null) -and $split.Describe($repo) -match 'TC 9건.*Pass 8.*Fail 1' -and
    $split.Describe($repo).Contains('메인 시나리오 Pass') -and !$split.JourneyDetails().Contains('AI-05')) '9 linked TCs exclude independent conditions'

# A history item can have several attempts for a single TC, or a log without any image.
$batch = Join-Path ([IO.Path]::GetTempPath()) ('QA-Launcher-' + [Guid]::NewGuid().ToString('N'))
$files = @('EM-06.Key1/EditMode/error.log','TC-BOX-001/Box1/failure.png','TC-BOX-001/Box1/error.log',
    'TC-BOX-001/Box2/before.png','TC-BOX-001/Box3/other.txt')
$failureRoot = Join-Path $batch 'Failures'
try {
    [void][IO.Directory]::CreateDirectory($batch)
    Assert-LauncherCheck ([UnityQA.Report]::FailureFolders($batch).Length -eq 0) 'old run without failure records'
    foreach ($file in $files) {
        $path = Join-Path $failureRoot $file
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::WriteAllText($path,'synthetic')
    }
    $found = [UnityQA.Report]::FailureFolders($batch)
    Assert-LauncherCheck (($found | ForEach-Object { Split-Path -Leaf $_ }) -join ',' -eq 'EditMode,Box1,Box2') 'failure folders per attempt'
}
finally {
    foreach ($file in $files) { [IO.File]::Delete((Join-Path $failureRoot $file)) }
    foreach ($part in 'EM-06.Key1/EditMode','TC-BOX-001/Box1','TC-BOX-001/Box2','TC-BOX-001/Box3','EM-06.Key1','TC-BOX-001','') {
        $path = if ($part) { Join-Path $failureRoot $part } else { $failureRoot }
        if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path) }
    }
    if ([IO.Directory]::Exists($batch)) { [IO.Directory]::Delete($batch) }
}

# Use synthetic data only. Never read, change, or test the user's saved account.
Assert-LauncherCheck ([UnityQA.QaseAccount]::ValidProject('UGQA')) 'valid Qase project'
Assert-LauncherCheck (![UnityQA.QaseAccount]::ValidProject('UGQA --other')) 'invalid Qase project'
$receipt = [UnityQA.Launcher].GetMethod('QaseReceipt', [Reflection.BindingFlags]'NonPublic, Static')
$verified = 'QASE_VERIFIED run_id=12 total=57 passed=54 failed=3 blocked=0 project=UGQA'
$match = $receipt.Invoke($null,@("$verified attachments=9" + [Environment]::NewLine))
Assert-LauncherCheck ($match.Success -and $match.Groups[6].Value -ceq 'UGQA' -and $match.Groups[7].Value -ceq '9') 'Qase attachment count'
$match = $receipt.Invoke($null,@("$verified attachments=0"))
Assert-LauncherCheck ($match.Success -and $match.Groups[7].Value -ceq '0') 'Qase no attachments'
$match = $receipt.Invoke($null,@('QASE_VERIFIED run_id=12 total=13 passed=11 failed=0 blocked=0 project=UGQA attachments=0 skipped=2'))
Assert-LauncherCheck ($match.Success -and $match.Groups[6].Value -ceq 'UGQA' -and $match.Groups[7].Value -ceq '0' -and
    $match.Groups[8].Value -ceq '2') 'Qase skipped shared checks'
$match = $receipt.Invoke($null,@($verified))
Assert-LauncherCheck ($match.Success -and !$match.Groups[7].Success) 'Qase old receipt without attachment count'
Assert-LauncherCheck (!$receipt.Invoke($null,@("$verified attachments=-1")).Success) 'Qase invalid attachment count'
$errorText = [UnityQA.Launcher].GetMethod('QaseErrorMessage', [Reflection.BindingFlags]'NonPublic, Static')
Assert-LauncherCheck ($errorText.Invoke($null,@('ATTACHMENT')).Contains('첨부하지 못했습니다')) 'Qase attachment failure'
Assert-LauncherCheck ($errorText.Invoke($null,@('ATTACHMENT_VERIFY')).Contains('첨부 파일')) 'Qase attachment verification failure'
Add-Type -AssemblyName System.Security
$testToken = 'test-' + [Guid]::NewGuid().ToString('N')
$protect = [UnityQA.QaseAccount].GetMethod('Protect', [Reflection.BindingFlags]'NonPublic, Static')
$encrypted = $protect.Invoke($null,@($testToken))
$account = New-Object UnityQA.QaseAccount
$account.project = 'UGQA'
$account.token = $encrypted
$saved = $serializer.Serialize($account)
Assert-LauncherCheck (!$saved.Contains($testToken)) 'Qase settings do not serialize cleartext'
$protected = [Convert]::FromBase64String(($saved | ConvertFrom-Json).token)
$decrypted = [Security.Cryptography.ProtectedData]::Unprotect(
    $protected, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
Assert-LauncherCheck ([Text.Encoding]::UTF8.GetString($decrypted) -ceq $testToken) 'Qase DPAPI round trip'
Write-Output "Launcher checks passed: $checks"
