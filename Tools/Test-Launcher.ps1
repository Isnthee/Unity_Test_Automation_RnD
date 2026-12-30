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
