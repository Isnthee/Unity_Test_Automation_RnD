# Copy the QA overlay into an independently obtained 2D Game Kit project.
[CmdletBinding(SupportsShouldProcess)]
param([Parameter(Mandatory)] [string]$ProjectPath)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$target = (Get-Item -LiteralPath $ProjectPath).FullName
$requirements = Get-Content -LiteralPath "$repo/Config/Dependencies.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$issues = [Collections.Generic.List[string]]::new()
$pending = [Collections.Generic.List[object]]::new()

function Get-QAFileDigest([string]$FilePath) {
    # Windows PowerShell 5.1 skips Get-FileHash's path resolution under -WhatIf.
    # Only read the stream here. All writes remain guarded by ShouldProcess.
    $stream = [IO.File]::OpenRead($FilePath)
    try { (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
}

function Test-QAHashList {
    param([string]$Root, [string]$File, [string]$Pattern, [int]$Count)
    $seen = @{}
    foreach ($line in (Get-Content -LiteralPath $File -Encoding UTF8)) {
        if ($line -notmatch '^([a-f0-9]{64})  (.+)$') { throw "Invalid digest in $File" }
        $expected = $Matches[1]
        $relative = $Matches[2]
        if ($relative -notmatch $Pattern -or $relative.Contains('..') -or $seen.ContainsKey($relative)) {
            throw "Unexpected path in digest list: $relative"
        }
        $seen[$relative] = $true
        $path = Join-Path $Root $relative
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { $issues.Add("Missing $relative") }
        elseif ((Get-QAFileDigest $path) -ne $expected) { $issues.Add("Hash mismatch $relative") }
    }
    if ($seen.Count -ne $Count) { throw "Expected $Count entries in $File" }
}

if (Test-Path -LiteralPath "$target/Temp/UnityLockfile") { throw 'Close the target Unity project before installing.' }
foreach ($item in 'Assets/2DGamekit','ProjectSettings/ProjectVersion.txt','Packages/manifest.json','Packages/packages-lock.json') {
    if (!(Test-Path -LiteralPath "$target/$item")) { throw "Missing $item. Import the original kit and resolve packages in Unity first." }
}
$version = (Get-Content -LiteralPath "$target/ProjectSettings/ProjectVersion.txt" -First 1) -replace '^m_EditorVersion:\s*',''
if ($version -ne $requirements.editor) { $issues.Add("Editor $version, expected $($requirements.editor)") }
$packages = (Get-Content -LiteralPath "$target/Packages/packages-lock.json" -Raw -Encoding UTF8 | ConvertFrom-Json).dependencies
foreach ($item in $requirements.packages.PSObject.Properties) {
    $actual = $packages.($item.Name).version
    if ($actual -ne $item.Value) { $issues.Add("Package $($item.Name) '$actual', expected '$($item.Value)'") }
}
Test-QAHashList $target "$repo/Config/KitScriptsAndScenes.sha256" '^Assets/2DGamekit/[^\\:]+\.(cs|unity)$' 175
Test-QAHashList $repo "$repo/Config/Models.sha256" '^Assets/MLAgents/Models/Ellen\w*\.onnx$' 16

# Include only explicitly supported folders and file types, even with local files in the checkout.
# The frozen model and Python runner stay in the repository, outside the Unity project.
$finalAsset = '^Assets/FinalRoute(?:/[\w/-]+\.cs(?:\.meta)?|/link\.xml(?:\.meta)?|(?:/[\w/-]+)?\.meta)$'
$payload = @{}
foreach ($file in Get-ChildItem -LiteralPath "$repo/Assets" -File -Recurse) {
    $relative = $file.FullName.Substring($repo.Length+1).Replace('\','/')
    if ($relative -cnotmatch $finalAsset -and $relative -cnotmatch '^Assets/(?:(?:AIAutomation|Tests)/[\w./-]+\.(?:cs|asmdef)(?:\.meta)?|MLAgents/Models/Ellen\w*\.onnx(?:\.meta)?|(?:AIAutomation|Tests(?:/[\w/-]+)?|MLAgents(?:/Models)?)\.meta)$') { continue }
    if ($file.Extension -eq '.meta' -and !(Test-Path -LiteralPath ($file.FullName -replace '\.meta$',''))) { throw "Orphan $relative" }
    $payload[$relative] = $file.FullName
}
foreach ($name in 'Dependencies.json','KitScriptsAndScenes.sha256','Models.sha256','RouteSpec.json','StageStarts.json','CaseCatalog.json',
                  'TransitionSamples.json') {
    $payload["Config/EllenQA/$name"] = (Get-Item -LiteralPath "$repo/Config/$name").FullName
}

function Get-QAMetaGuid([string]$File) {
    if ([IO.File]::ReadAllText($File) -match '(?m)^guid: ([0-9a-f]{32})\s*$') { return $Matches[1] }
}
$guids = @{}
foreach ($relative in $payload.Keys) {
    $src = $payload[$relative]
    $dst = Join-Path $target $relative
    $parent = [IO.Path]::GetDirectoryName($dst)
    while ($parent.Length -gt $target.Length) {
        if (Test-Path -LiteralPath $parent) {
            $directory = Get-Item -LiteralPath $parent -Force
            if (!$directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unsafe destination $parent" }
        }
        $parent = [IO.Path]::GetDirectoryName($parent)
    }
    if ($relative.EndsWith('.meta')) {
        $guid = Get-QAMetaGuid $src
        if (!$guid -or $guids.ContainsKey($guid)) { throw "Invalid or duplicate GUID in $relative" }
        $guids[$guid] = $relative
    } elseif ($relative.StartsWith('Assets/') -and !$payload.ContainsKey("$relative.meta")) { throw "Missing metadata for $relative" }
    if (Test-Path -LiteralPath $dst) {
        if (!(Test-Path -LiteralPath $dst -PathType Leaf) -or (Get-QAFileDigest $src) -ne (Get-QAFileDigest $dst)) {
            $issues.Add("Existing file differs: $relative")
        }
    } else {
        $pending.Add([pscustomobject]@{Name=$relative; Source=$src; Destination=$dst})
    }
}
foreach ($file in Get-ChildItem -LiteralPath "$target/Assets" -Recurse -File -Filter '*.meta') {
    $guid = Get-QAMetaGuid $file.FullName
    $relative = $file.FullName.Substring($target.Length+1).Replace('\','/')
    if ($guid -and $guids.ContainsKey($guid) -and $guids[$guid] -ne $relative) { $issues.Add("GUID collision: $relative and $($guids[$guid])") }
}
Write-Output "Checked $($payload.Count) QA files. Missing $($pending.Count). Conflicts $($issues.Count)."
$pending | Sort-Object Name | ForEach-Object { Write-Output "+ $($_.Name)" }
if ($issues.Count) { throw ($issues -join [Environment]::NewLine) }
if ($pending.Count -and $PSCmdlet.ShouldProcess($target, "Add $($pending.Count) QA files without overwriting existing files")) {
    foreach ($entry in $pending) {
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($entry.Destination)) | Out-Null
        [IO.File]::Copy($entry.Source, $entry.Destination, $false)
        if ((Get-QAFileDigest $entry.Source) -ne (Get-QAFileDigest $entry.Destination)) {
            throw "Copy verification failed for $($entry.Name)"
        }
    }
    Write-Output "Verified $($pending.Count) new QA files."
}
