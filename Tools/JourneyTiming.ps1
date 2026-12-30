# Never substitute the NUnit duration for the time spent playing.
function Get-QAJourneyTiming {
    param([string]$Directory, $Run)
    $case = @($Run.cases)[0]
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $test = [double]::Parse([string]$case.duration, $culture)
    if ($test -le 0 -or [double]::IsNaN($test) -or [double]::IsInfinity($test)) { throw 'Invalid test duration' }
    $clock = [ordered]@{testSeconds=$test; playSeconds=$null}
    if ($Run.expectedCases.'E2E-01' -ceq 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages') { return $clock }
    if ($Run.expectedCases.'E2E-01' -cne 'EllenQA.FinalJourneyTests.OriginalRoute_9034') { throw 'Unknown Journey test' }
    $final = Join-Path $Directory 'final.json'
    if ((Get-FileHash -LiteralPath $final).Hash -ne $Run.evidenceSha256.'final.json') {
        throw "Changed play timing evidence in $Directory"
    }
    $data = Get-Content -LiteralPath $final -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($data.seed -ne $Run.seed) { throw "Wrong timing seed in $Directory" }
    $elapsed = $data.elapsed
    # A timeout may close the client before its terminal observation is sent.
    if ($null -eq $elapsed -and $Run.verdict -eq 'FAIL' -and $Run.routeResult -eq 'timeout') {
        $log = Join-Path $Directory 'Editor.log'
        if ((Get-FileHash -LiteralPath $log).Hash -ne $Run.evidenceSha256.'Editor.log') {
            throw "Changed timeout evidence in $Directory"
        }
        $lines = @(Get-Content -LiteralPath $log -Encoding UTF8 | Where-Object { $_ -cmatch '^FINAL_ROUTE ' })
        if ($lines.Count -ne 1 -or $lines[0] -cnotmatch '^FINAL_ROUTE result=timeout .*?\belapsed=(\d+(?:\.\d+)?)\b') {
            throw "Missing timeout evidence in $Directory"
        }
        $elapsed = [double]::Parse($Matches[1], $culture)
    }
    if ($null -eq $elapsed -and $Run.verdict -eq 'FAIL') { return $clock }
    $seconds = [double]$elapsed
    if ($seconds -le 0 -or [double]::IsNaN($seconds) -or [double]::IsInfinity($seconds) -or
        ($Run.routeResult -eq 'timeout' -and $seconds -lt 600)) { throw "Invalid play time in $Directory" }
    $clock.playSeconds = $seconds
    return $clock
}
