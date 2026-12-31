# Qase Cloud only. No secrets on the command line, in the repository, or in errors.
[CmdletBinding(DefaultParameterSetName='Publish')]
param(
    [Parameter(Mandatory)][string]$SummaryPath,
    [Parameter(Mandatory,ParameterSetName='Publish')][string]$ExpectedProject,
    [Parameter(Mandatory,ParameterSetName='Preview')][switch]$Preview
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/QaseApi.ps1"

function Get-QaseLocalClient([string]$Directory, [string]$Project) {
    Add-Type -AssemblyName System.Security
    $account = Get-Content -LiteralPath (Join-Path $Directory 'account.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    if ($Project -cnotmatch '^[A-Z0-9]{2,10}$' -or $account.project -cne $Project) { throw 'PROJECT_CHANGED' }
    $bytes = [Security.Cryptography.ProtectedData]::Unprotect(
        [Convert]::FromBase64String($account.token),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    try { New-QaseClient -Token ([Text.Encoding]::UTF8.GetString($bytes)) }
    finally { [Array]::Clear($bytes,0,$bytes.Length) }
}

$stage = 'INVALID_BATCH'
try {
    $plan = Get-QasePlan -SummaryPath $SummaryPath
    if ($Preview) {
        $plan | Select-Object -Property * -ExcludeProperty evidenceRoot | ConvertTo-Json -Depth 12
        return
    }
    # Sample reports are for offline checks only. Never read credentials for them.
    if ($plan.synthetic) { throw 'INVALID_BATCH' }
    $stage = 'CONFIG'
    $directory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'UnityGameQA\Qase'
    $client = Get-QaseLocalClient $directory $ExpectedProject
    $stage = 'API'
    try {
        $r = Send-QasePlan -Plan $plan -Project $ExpectedProject -Client $client -StateDir (Join-Path $directory 'receipts')
    } finally { $client.Dispose() }
    $extra = if ($r.skipped) { " skipped=$($r.skipped)" } else { '' }
    Write-Output "QASE_VERIFIED run_id=$($r.run_id) total=$($r.total) passed=$($r.passed) failed=$($r.failed) blocked=$($r.blocked) project=$($r.project) attachments=$($r.attachments)$extra"
} catch {
    $message = $_.Exception.Message
    if ($message -cin 'CONFIG','PROJECT_CHANGED','INCOMPLETE','INVALID_BATCH','AUTH','FORBIDDEN','NOT_FOUND',
        'RATE_LIMIT','NETWORK','API','CONFLICT','VERIFY','BUSY','ATTACHMENT','ATTACHMENT_VERIFY') { $stage = $message }
    Write-Output "QASE_ERROR $stage"
    exit 1
}
