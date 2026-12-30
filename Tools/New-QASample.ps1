# Synthetic input for offline reporting tests. No Unity runs or external services.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$catalog = Get-Content -LiteralPath "$repo/Config/CaseCatalog.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$ids = @($catalog.PSObject.Properties.Name | Where-Object { $_ -notlike 'DG-*' })
$modelHash = (Get-FileHash -LiteralPath "$repo/ReinforcementLearning/Final/best-9034.pt").Hash
Add-Type -AssemblyName System.Drawing
# No -Force: never merge with, or overwrite, an existing report.
$output = (New-Item -ItemType Directory -Path $OutputDirectory).FullName

function Write-SampleJson($Data, $File) {
    ConvertTo-Json -InputObject $Data -Depth 8 | Set-Content -LiteralPath $File -Encoding UTF8
}

function Write-BoxSample($Folder, $Run) {
    $dir = (New-Item -ItemType Directory -Path "$Folder/Failures/TC-BOX-001/Box2").FullName
    $case = $Run.cases[0]
    @('TC: TC-BOX-001', "Test: $($Run.expectedCases['TC-BOX-001'])", 'Status: Fail',
      "Classification: $($case.classification)", "Run: $($Run.runId)", '[Message]', $case.message,
      '[Screenshots]', 'before.png', 'failure.png') | Set-Content -LiteralPath "$dir/error.log" -Encoding UTF8
    # Distinct one-pixel images verify attachment routing without game screenshots.
    $pixel = [Drawing.Bitmap]::new(1,1)
    try {
        $pixel.SetPixel(0,0,[Drawing.Color]::Black)
        $pixel.Save("$dir/before.png",[Drawing.Imaging.ImageFormat]::Png)
        $pixel.SetPixel(0,0,[Drawing.Color]::White)
        $pixel.Save("$dir/failure.png",[Drawing.Imaging.ImageFormat]::Png)
    } finally { $pixel.Dispose() }
}

function New-SampleBatch($Name, $Day) {
    $folder = (New-Item -ItemType Directory -Path "$output/$Name").FullName
    $batchId = "200001$Day-000000-000-000000"
    $legacy = $Name -eq 'Legacy'
    $jobs = [ordered]@{}
    if ($Name -eq 'All') {
        $regular = @($ids | Where-Object { $_ -notin 'PM-03','TC-BOX-001','E2E-01' })
        $jobs.EditMode = @($regular | Where-Object { $_ -match '^(UT-|EM-|CONFIG-)' })
        $jobs.PlayMode = @($regular | Where-Object { $_ -notin $jobs.EditMode })
        foreach ($slot in 'KeyFirst','KeyReturn') { $jobs[$slot] = @('PM-03') }
        foreach ($slot in 'Box1','Box2','Box3') { $jobs[$slot] = @('TC-BOX-001') }
    }
    $jobs.Journey = @('E2E-01')
    $batch = [ordered]@{
        synthetic=$true; batchId=$batchId; suite='Journey'; verdict='PASS'
        plannedIds=@('E2E-01'); observedAttempts=0; missingIds=@(); runs=@()
    }
    if (!$legacy) { $batch.journeyModel = 'best-9034.pt' }
    if ($Name -eq 'All') { $batch.suite = 'All'; $batch.plannedIds = $ids }
    foreach ($job in $jobs.Keys) {
        $dir = (New-Item -ItemType Directory -Path "$folder/$job").FullName
        $fail = $job -eq 'Box2' -or $legacy
        $run = [ordered]@{
            synthetic=$true; runId="$batchId/$job"; test=$job; startedUtc="2000-01-${Day}T00:00:00Z"
            expectedCases=[ordered]@{}; cases=@(); issues=@(); verdict='PASS'
        }
        if ($fail) { $run.verdict = $batch.verdict = 'FAIL' }
        if ($job -like 'Key*') { $run.keyPath = $job.Substring(3) }
        $xml = [xml]'<test-run name="Synthetic sample" />'
        foreach ($id in $jobs[$job]) {
            $fixture = if ($legacy) { 'EllenQA.OriginalSceneTests.OriginalRoute_All16Stages' } else { $catalog.$id }
            $run.expectedCases[$id] = $fixture
            $case = [ordered]@{
                caseId=$id; result='Passed'; classification='PASS'; message=''
                duration=if ($job -eq 'Journey') {'15.750'} else {'0.125'}
            }
            if ($fail) {
                $case.result = 'Failed'
                $case.classification = if ($legacy) {'RUN_FAIL'} else {'ASSERTION_FAILED'}
                $case.message = if ($legacy) {'RUN_FAIL sample'} else {'BOX_RESPONSE sample'}
            }
            $run.cases += $case
            $node = $xml.DocumentElement.AppendChild($xml.CreateElement('test-case'))
            $node.SetAttribute('fullname',$fixture)
            $node.SetAttribute('result',$case.result)
            $node.SetAttribute('duration',$case.duration)
        }
        $xml.Save("$dir/Results.xml")
        $run.xmlSha256 = (Get-FileHash -LiteralPath "$dir/Results.xml").Hash
        $entry = [ordered]@{
            runId=$run.runId; result=$run.verdict; report="$job/run.json"
            passed=if ($fail) {0} else {$run.cases.Count}
            failed=if ($fail) {$run.cases.Count} else {0}
        }
        if ($job -eq 'Box2') { Write-BoxSample $folder $run }
        if ($job -eq 'Journey' -and !$legacy) {
            $entry.recoveries = $entry.resumed = 1
            $run.models = @{'best-9034.pt'=$modelHash}
            $run.seed = 42
            $run.routeResult = 'success'
            Write-SampleJson @{synthetic=$true;seed=$run.seed;elapsed=12.5} "$dir/final.json"
            'FINAL_ROUTE result=success synthetic=true elapsed=12.5' | Set-Content -LiteralPath "$dir/Editor.log" -Encoding UTF8
            [IO.File]::WriteAllBytes("$dir/keys.bin",[byte[]](0,1,0))
            $run.evidenceSha256 = @{}
            foreach ($leaf in 'final.json','Editor.log','keys.bin') {
                $run.evidenceSha256[$leaf] = (Get-FileHash -LiteralPath "$dir/$leaf").Hash
            }
        }
        Write-SampleJson $run "$dir/run.json"
        $batch.runs += $entry
        $batch.observedAttempts += $run.cases.Count
    }
    $batch.expectedAttempts = $batch.observedAttempts
    $batch.observedIds = $batch.plannedIds
    Write-SampleJson $batch "$folder/summary.json"
}

New-SampleBatch All '01'
New-SampleBatch Final '02'
New-SampleBatch Legacy '03'
