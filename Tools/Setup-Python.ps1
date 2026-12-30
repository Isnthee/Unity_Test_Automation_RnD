# Bootstrap the CPU inference environment beside this checkout. No activation needed.
[CmdletBinding()]
param([string]$Python)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$venv = Join-Path $repo '.venv'
$exe = Join-Path $venv 'Scripts\python.exe'
$probe = 'import sys; supported = sys.version_info[:2] == (3, 12) and sys.maxsize > 2**32'

if (!(Test-Path -LiteralPath $venv)) {
    $argsForPython = @()
    if ($Python) {
        $base = (Get-Item -LiteralPath $Python.Trim().Trim('"')).FullName
    } else {
        $launcher = Get-Command py.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($launcher) {
            $base = $launcher.Source
            $argsForPython = @('-3.12')
        } else {
            $base = (Get-Command python.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
        }
    }
    if (!$base) { throw 'Install 64-bit Python 3.12 or supply -Python with the path to python.exe.' }
    & $base @argsForPython -I -c "$probe; sys.exit(not supported)"
    if ($LASTEXITCODE) { throw 'Use 64-bit Python 3.12. Pass -Python with the path to python.exe if needed.' }
    & $base @argsForPython -I -m venv $venv
    if ($LASTEXITCODE) { throw 'Python venv creation failed.' }
}
if (!(Test-Path -LiteralPath "$venv\pyvenv.cfg" -PathType Leaf) -or !(Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw 'An existing .venv is incomplete. Move it aside before running setup again.'
}
& $exe -I -c "$probe; sys.exit(not supported or sys.prefix == sys.base_prefix)"
if ($LASTEXITCODE) { throw 'This .venv needs 64-bit Python 3.12. Move it aside and retry.' }

& $exe -I -m pip --disable-pip-version-check install --no-input --only-binary=:all: numpy==2.4.4 torch==2.11.0
if ($LASTEXITCODE) { throw 'Package installation failed. Check the pip output and retry.' }
& $exe -I -m pip check
if ($LASTEXITCODE) { throw 'Conflicting Python dependencies in .venv.' }
& $exe -B "$PSScriptRoot\FinalRoute\policy\test_frozen.py"
if ($LASTEXITCODE) { throw 'Model inference checks failed.' }
Write-Output "QA Python ready: $exe"
