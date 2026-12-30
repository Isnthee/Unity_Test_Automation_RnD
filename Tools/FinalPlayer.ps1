function Resolve-QAPython {
    param([string]$Python = $env:ELLEN_QA_PYTHON)
    $repo = Split-Path $PSScriptRoot -Parent
    if ([string]::IsNullOrWhiteSpace($Python)) { $Python = '.venv\Scripts\python.exe' }
    $Python = $Python.Trim().Trim('"')
    if (![IO.Path]::IsPathRooted($Python)) { $Python = Join-Path $repo $Python }
    if (!(Test-Path -LiteralPath $Python -PathType Leaf)) {
        throw 'QA Python not found. Run .\Tools\Setup-Python.ps1 in the repository or set ELLEN_QA_PYTHON to a Python executable.'
    }
    (Get-Item -LiteralPath $Python).FullName
}

# A standalone test player may only be reused for the same installed QA sources and original kit.
function Get-FinalPlayerKey([string]$ProjectPath) {
    $repo = Split-Path $PSScriptRoot -Parent
    $lines = @(Get-Content "$repo/Config/KitScriptsAndScenes.sha256" -Encoding UTF8)
    if ($lines.Count -ne 175) { throw 'Invalid original kit manifest' }
    foreach ($line in $lines) {
        if ($line -notmatch '^([0-9a-f]{64})\s+(Assets/2DGamekit/.+\.(cs|unity))$') { throw 'Invalid original kit entry' }
        if ((Get-FileHash -LiteralPath (Join-Path $ProjectPath $Matches[2])).Hash -ne $Matches[1]) { throw "Kit mismatch $line" }
    }
    $parts = @($lines)
    $sources = Get-ChildItem -LiteralPath "$repo/Assets" -File -Recurse | Where-Object { $_.Extension -in '.cs','.asmdef','.xml' } | Sort-Object FullName
    foreach ($f in $sources) {
        $relative = $f.FullName.Substring($repo.Length + 1)
        $sha = (Get-FileHash -LiteralPath $f.FullName).Hash
        if ($sha -ne (Get-FileHash -LiteralPath "$ProjectPath/$relative").Hash) { throw "Install current QA sources in this project first ($relative)" }
        $parts += "$relative $sha"
    }
    $route = (Get-FileHash -LiteralPath "$repo/Config/RouteSpec.json").Hash
    if ($route -ne (Get-FileHash -LiteralPath "$ProjectPath/Config/EllenQA/RouteSpec.json").Hash) { throw 'Installed route definition differs' }
    $parts += $route
    foreach ($name in 'ProjectSettings/ProjectVersion.txt','Packages/packages-lock.json') {
        $parts += (Get-FileHash -LiteralPath "$ProjectPath/$name").Hash
    }
    $h = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($h.ComputeHash([Text.Encoding]::UTF8.GetBytes(($parts -join "|")))).Replace('-','') }
    finally { $h.Dispose() }
}

function Get-FinalBinaryKey([string]$BuildPath) {
    $items = foreach ($name in 'FinalQA.exe','FinalQA_Data/Managed/Assembly-CSharp.dll','FinalQA_Data/Managed/EllenQA.PlayMode.dll','FinalQA_Data/Managed/EllenQA.Shared.dll','Config/EllenQA/RouteSpec.json') {
        (Get-FileHash -LiteralPath (Join-Path $BuildPath $name)).Hash
    }
    $items -join '|'
}

function Register-FinalPlayer([string]$ProjectPath,[string]$BuildPath) {
    $key = Get-FinalPlayerKey $ProjectPath
    $cache = Join-Path $ProjectPath 'Library/EllenQA9034'
    [void][IO.Directory]::CreateDirectory($cache)
    $manifest = @{ path = (Get-Item -LiteralPath $BuildPath).FullName; inputs = $key; binary = (Get-FinalBinaryKey $BuildPath) }
    $manifest | ConvertTo-Json | Set-Content -LiteralPath "$cache/player.json" -Encoding UTF8
}
