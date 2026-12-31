# Original evidence stays local. Only Publish-Qase.ps1 exports selected files on request.
function Move-QACaseScreens {
    param([string]$Source, [string]$Destination)
    if (![IO.Directory]::Exists($Source)) { return }
    if ((Get-Item -LiteralPath $Source -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Unexpected screenshot directory link'
    }
    # A passing case must not leave behind provisional captures. Only touch
    # the files owned by the capture component, never recurse over the job.
    foreach ($file in 'failure.png','before.png','capture.txt','runtime.log') {
        $path = Join-Path $Source $file
        if (![IO.File]::Exists($path)) { continue }
        if ($Destination) {
            [IO.File]::Move($path, (Join-Path $Destination $file))
        } else {
            Remove-Item -LiteralPath $path -ErrorAction Stop
        }
    }
    if (![IO.Directory]::GetFileSystemEntries($Source).Length) { [IO.Directory]::Delete($Source) }
}

function Save-QAFailureEvidence {
    param([string]$Directory, [System.Collections.IDictionary]$Record, [xml]$Document)
    $job = $Record.test
    $dir = Get-Item -LiteralPath $Directory -ErrorAction Stop
    if ($job -cnotmatch '^[A-Za-z0-9_-]+$' -or $dir.Name -cne $job) { throw 'Unexpected job folder' }
    $batch = $dir.Parent.FullName
    $diagnostics = Join-Path $batch "Diagnostics/$job"
    $screens = Join-Path $dir.FullName 'Screens'
    if ($job -ceq 'Journey' -and $Record.executionMode -ne 'UnityEditor' -and
        $Record.seed -match '^[0-9]+$') {
        $screens = Join-Path $dir.FullName "Frozen/$($Record.seed)/Screens"
    }
    if ([IO.Directory]::Exists($screens) -and
        ((Get-Item -LiteralPath $screens -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected Screens link'
    }

    $hostName = if ($Record.executionMode -eq 'UnityEditor') { 'UnityEditor' } else { 'Windows launcher' }
    $common = @(
        "Run: $($Record.runId)"
        "Suite: $($Record.suite) / $job"
        "Host: $hostName / $($Record.platform)"
        "Job verdict: $($Record.verdict)"
        "Source: $job/Results.xml, $job/run.json, $job/Editor.log"
    )
    if ($Record.verdict -eq 'ERROR') {
        [IO.Directory]::CreateDirectory($diagnostics) | Out-Null
        $jobLog = @(
            $common
            "Started UTC: $($Record.startedUtc)"
            "Exit code: $($Record.exitCode)"
            ''
            '[Job issues]'
            $Record.issues
            if (Test-Path -LiteralPath "$Directory/Editor.log" -PathType Leaf) {
                ''
                '[Last 60 lines of job log]'
                Get-Content -LiteralPath "$Directory/Editor.log" -Tail 60 -Encoding UTF8
            }
        )
        Set-Content -LiteralPath "$diagnostics/error.log" -Value $jobLog -Encoding UTF8 -ErrorAction Stop
    }
    # Mirror Get-QACaseResults. A failed assertion and a separate SETUP case
    # may coexist in one job. Invalid evidence instead blocks the entire job.
    $invalid = @($Record.issues | Where-Object { $_ -notmatch '^[A-Za-z0-9_.-]+ (SETUP|NOT_RUN)$' }).Count -gt 0
    $byTest = @{}
    if ($Document) {
        foreach ($node in $Document.SelectNodes('//test-case')) { $byTest[$node.GetAttribute('fullname')] = $node }
    }
    $shared = @{}
    if ($Record.journeyChecksRequired -and $job -ceq 'Journey') {
        foreach ($check in $Record.cases) {
            if ($check.source -eq 'FINAL_CHECK' -and $check.caseId -cmatch '^(AI-0[1-8]|PM-0[1236])$') {
                $shared[$check.caseId] = $check
            }
        }
    }
    foreach ($id in (@($Record.expectedCases.Keys) + @($shared.Keys))) {
        try {
            if ($id -cnotmatch '^[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*$') { throw 'Invalid TC ID' }
            $joint = $shared.ContainsKey($id)
            $name = if ($joint) { $id } else { $Record.expectedCases[$id] }
            $source = $null
            if ($Record.platform -eq 'PlayMode' -and ($joint -or $name -cmatch '^[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)+$')) {
                $source = Join-Path $screens $name
            }
            $node = $byTest[$name]
            $entries = @($Record.cases | Where-Object caseId -ceq $id)
            $item = $entries | Select-Object -First 1
            if (($node -and $node.GetAttribute('result') -eq 'Passed' -and !$invalid) -or
                ($joint -and $item.classification -in 'PASS','NOT_EXERCISED')) {
                if ($source) { Move-QACaseScreens -Source $source }
                continue
            }
            if (!$node -and !$joint -and (!$source -or ![IO.Directory]::Exists($source))) { continue }
            $status = if ($Record.verdict -eq 'INJECTION_DETECTED') { 'Injection detected' }
                elseif ($invalid -or $entries.Count -ne 1 -or $item.classification -in 'SETUP','NOT_RUN' -or
                        $item.result -notlike 'Failed*') { 'Blocked' }
                else { 'Fail' }
            $folder = if ($status -eq 'Fail') { Join-Path $batch "Failures/$id/$job" }
                else { Join-Path $diagnostics $id }
            [IO.Directory]::CreateDirectory($folder) | Out-Null
            $captureError = ''
            if ($source) {
                try { Move-QACaseScreens -Source $source -Destination $folder }
                catch { $captureError = $_.Exception.Message }
            }
            $log = @(
                "TC: $id"
                "Test: $name"
                "Status: $status"
                "Classification: $($item.classification)"
                $common
                if ($joint) {
                    "Shared NUnit: $($Record.expectedCases['E2E-01'])"
                    '[Message]'
                    $item.message
                    # Keep the local trace focused on this check, even when
                    # the rest of the scenario ran for several more minutes.
                    if (Test-Path -LiteralPath "$Directory/Editor.log" -PathType Leaf) {
                        ''
                        '[Last 40 lines of this test output]'
                        [IO.File]::ReadLines("$Directory/Editor.log",[Text.Encoding]::UTF8) |
                            Where-Object { $_.StartsWith("FINAL_OBS $id ",[StringComparison]::Ordinal) } |
                            Select-Object -Last 40
                    }
                }
                if ($node) {
                    "NUnit: $($node.GetAttribute('result'))"
                    "Start: $($node.GetAttribute('start-time'))"
                    "End: $($node.GetAttribute('end-time'))"
                    "Duration (s): $($node.GetAttribute('duration'))"
                    foreach ($failure in $node.SelectNodes('failure|assertions/assertion|reason')) {
                        ''
                        '[Message]'
                        [string]$failure.SelectSingleNode('message').InnerText
                        '[Stack trace]'
                        [string]$failure.SelectSingleNode('stack-trace').InnerText
                    }
                    $outputText = [string]$node.SelectSingleNode('output').InnerText
                    if ($outputText) {
                        ''
                        '[Last 40 lines of this test output]'
                        $outputText.TrimEnd() -split '\r?\n' | Select-Object -Last 40
                    }
                }
                foreach ($file in 'runtime.log','capture.txt') {
                    if (Test-Path -LiteralPath "$folder/$file" -PathType Leaf) {
                        ''
                        "[$file]"
                        Get-Content -LiteralPath "$folder/$file" -Encoding UTF8 -Tail 80
                    }
                }
                ''
                '[Screenshots]'
                if ($Record.platform -eq 'EditMode') { 'Not applicable (EditMode)' }
                else {
                    if ($captureError) { "Capture error: $captureError" }
                    foreach ($file in 'failure.png','before.png') {
                        if (Test-Path -LiteralPath "$folder/$file" -PathType Leaf) { $file }
                        else { "$file unavailable" }
                    }
                }
            )
            Set-Content -LiteralPath "$folder/error.log" -Value $log -Encoding UTF8 -ErrorAction Stop
        } catch {
            Write-Warning "Evidence for $($Record.runId) / $id failed: $($_.Exception.Message)"
        }
    }
    if ([IO.Directory]::Exists($screens) -and ![IO.Directory]::GetFileSystemEntries($screens).Length) {
        [IO.Directory]::Delete($screens)
    }
}
