# Export a subset of FailureEvidence.ps1's error.log. Never upload the original
# file, NUnit console output, command lines, camera metadata or full stack paths.
function ConvertTo-QaseLogText {
    param([Parameter(Mandatory)][string]$Text)
    $out = [Text.StringBuilder]::new()
    $bytes = 0
    $section = 'header'
    $sensitive = 'token|secret|pass(?:word|wd|phrase)|\bpwd\b|bearer|authori[sz]ation|cookie|credential|(?:private|access|api)[ _-]?key|connection[ _-]?string|user(?:name|profile)|[a-z0-9]{32,}'
    $unsafe = '[\\@]|(?<!\d)/|/(?!\d)|\b\d{1,3}(?:\.\d{1,3}){3}\b|[^\p{L}\p{N} .,=:_+<>''"(){}\[\]#|!?*&/-]'
    foreach ($raw in ($Text -split '\r\n?|\n')) {
        $line = $raw.Trim()
        if (!$line) { continue }
        if ($line -eq '[Last 40 lines of this test output]') { $section = 'console'; continue }
        if ($line -in '[capture.txt]','[Screenshots]') { break }
        if ($line -eq '[runtime.log]') { $section = 'runtime' }
        elseif ($section -eq 'console') { continue }
        elseif ($section -ne 'runtime' -and $line -eq '[Message]') { $section = 'message' }
        elseif ($section -eq 'message' -and $line -eq '[Stack trace]') { $section = 'stack' }
        elseif ($section -eq 'header') {
            if ($line -cnotmatch '^(TC: [\w.-]+|Test: EllenQA\.[\w.()"-]+|Status: Fail|Classification: [A-Z_]+|Run: \d{8}-\d{6}-\d{3}-[a-f0-9]{6}/[\w-]+|Host: (UnityEditor|Windows launcher) / (EditMode|PlayMode)|Duration \(s\): [0-9.]+)$') { continue }
        }
        elseif ($section -in 'stack','runtime' -and $line -cmatch '(?:^|[\\/ ])([\w.-]+\.cs:\d+)\)?$') {
            # Both NUnit "in C:\...\X.cs:12" and Unity "(at Assets/.../X.cs:12)".
            $line = $Matches[1]
        }
        else {
            if ($section -eq 'stack') { continue }
            if ($section -eq 'runtime' -and $line -cnotmatch '^\d{4}-\d\d-\d\dT[\d:.]+Z frame=\d+ (Error|Exception|Assert) ') { continue }
            if ($line.Length -gt 2048 -or $line -match $unsafe) { $line = '[redacted]' }
        }
        if ($line -match $sensitive) { $line = '[redacted]' }
        if ($line[0] -eq '[' -and $line -ne '[redacted]') { $line = [char]10 + $line }
        $bytes += [Text.Encoding]::UTF8.GetByteCount($line) + 1
        if ($bytes -gt 126KB) { [void]$out.Append("[truncated]").Append([char]10); break }
        [void]$out.Append($line).Append([char]10)
    }
    if (!$out.Length) { throw 'ATTACHMENT' }
    return $out.ToString()
}
