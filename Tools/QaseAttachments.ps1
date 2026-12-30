# Only files belonging to a failed XML attempt are eligible. Never glob the
# results tree, send a directory path or pass the original log to HttpClient.
. "$PSScriptRoot/QaseLog.ps1"

function Get-QaseFileDigest([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-','') }
    finally { $sha.Dispose() }
}

function Get-QaseEvidenceDir($Root,$Key,$Job) {
    if ($Key -cnotmatch '^[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*$' -or $Job -cnotmatch '^[A-Za-z0-9_-]+$') {
        throw 'ATTACHMENT'
    }
    $dir = $Root
    foreach ($part in 'Failures',$Key,$Job) {
        $dir = Join-Path $dir $part
        if (![IO.Directory]::Exists($dir)) { return }
        if ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint) { throw 'ATTACHMENT' }
    }
    return $dir
}

function Read-QaseAttachment($Folder,$Leaf,[ref]$LogSource) {
    if (!$Folder -or $Leaf -cnotin 'failure.png','before.png','error.log') { throw 'ATTACHMENT' }
    $file = Get-Item -LiteralPath (Join-Path $Folder $Leaf) -Force -ErrorAction Stop
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -gt 32MB) { throw 'ATTACHMENT' }
    if ($Leaf -ceq 'error.log') {
        if ($file.Length -gt 4MB) { throw 'ATTACHMENT' }
        $raw = [IO.File]::ReadAllText($file.FullName,[Text.Encoding]::UTF8)
        if ($null -ne $LogSource) { $LogSource.Value=$raw }
        $text = ConvertTo-QaseLogText $raw
        return ,([Text.Encoding]::UTF8.GetBytes($text))
    }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ($bytes.Length -lt 45 -or [BitConverter]::ToString($bytes,0,8) -cne '89-50-4E-47-0D-0A-1A-0A' -or
        [BitConverter]::ToString($bytes,$bytes.Length-8,8) -cne '49-45-4E-44-AE-42-60-82') { throw 'ATTACHMENT' }
    return ,$bytes
}

function Get-QaseFailureFiles($Root,$Row) {
    try {
        foreach ($a in $Row.attempts) {
            if ($a.status -cne 'Fail') { continue }
            $dir = Get-QaseEvidenceDir $Root $Row.caseId $a.test
            # Older runs predate capture support. Do not borrow a different run's files.
            if (!$dir) { continue }
            $record = ''
            $log = Read-QaseAttachment $dir 'error.log' ([ref]$record)
            $lines = $record -split '\r?\n',6
            if ($lines[0] -cne "TC: $($Row.caseId)" -or $lines[1] -cne "Test: $($Row.fixture)" -or
                $lines[2] -cne 'Status: Fail' -or $lines[4] -cne "Run: $($a.runId)") { throw 'ATTACHMENT' }
            $screens = ($record -split '(?m)^\[Screenshots\]\s*$')[-1] -split '\r?\n'
            foreach ($leaf in 'failure.png','before.png','error.log') {
                $isLog = $leaf -ceq 'error.log'
                if (!$isLog -and $screens -cnotcontains $leaf) { continue }
                $bytes = $log
                if (!$isLog) { $bytes = Read-QaseAttachment $dir $leaf }
                $suffix = if ($isLog) { 'error.txt' } else { $leaf }
                [pscustomobject]@{
                    job=$a.test; file=$leaf; name="$($Row.caseId)_$($a.test)_$suffix"
                    mime=if ($isLog) { 'text/plain' } else { 'image/png' }
                    size=$bytes.Length; sha256=(Get-QaseFileDigest $bytes)
                }
            }
        }
    } catch { throw 'ATTACHMENT' }
}
