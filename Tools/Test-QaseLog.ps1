# Pure in-memory upload filter tests. No Qase credentials or network access.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/QaseLog.ps1"

$sample = @'
TC: TC-BOX-001
Test: EllenQA.BoxTests.Zone4e_ReleaseMoveAndJump
Status: Fail
Classification: ASSERTION_FAILED
Run: 20000101-000000-000-000000/Box1
Host: Windows launcher / PlayMode
Source: D:\PrivateDir
Duration (s): 32.549523

[Message]
  BOX_RESPONSE Contact=AIR_LOOP,Reengage=BLOCKED
  Expected: <empty>
  But was: < "Reengage=BLOCKED" >
Authorization: Bearer do_not_send
API_KEY=do_not_send
Token=do_not_send
password: do_not_send
test@example.org
192.168.0.3
\\do_not_send\test
/home/PrivateDir
https://example.org/path
abcdef0123456789abcdef0123456789
[Stack trace]
at EllenQA.BoxTests+<Zone4e>d__4.MoveNext () [0x00311] in C:\Users\PrivateDir\Assets\Tests\BoxTests.cs:50

[Last 40 lines of this test output]
do_not_send
[Message]
do_not_send

[runtime.log]
2026-12-30T20:15:15.6916803Z frame=46 Error Test probe
2026-12-30T20:15:15.6916803Z frame=50 Exception secret=do_not_send
EllenQA.DoorTests/<Check>d__7:MoveNext () (at Assets/Tests/PlayMode/DoorTests.cs:45)

[capture.txt]
do_not_send
'@
$filtered = ConvertTo-QaseLogText $sample
if ($filtered -isnot [string] -or $filtered -match 'do_not_send|PrivateDir|C:\\|Assets|example\.org|192\.168|abcdef|Last 40|capture\.txt') {
    throw 'Unsafe Qase attachment'
}
foreach ($text in 'TC: TC-BOX-001','BOX_RESPONSE','Expected: <empty>','Reengage=BLOCKED','BoxTests.cs:50','[runtime.log]','frame=46 Error Test probe','DoorTests.cs:45') {
    if (!$filtered.Contains($text)) { throw "Missing Qase diagnostic: $text" }
}
if ($filtered -cne (ConvertTo-QaseLogText ($sample -replace '\r?\n', [char]10))) { throw 'Non-deterministic line endings' }

# Use multi-byte letters to catch character limits accidentally treated as bytes.
$korean = ([string][char]0xac00) * 500
$long = ConvertTo-QaseLogText ('[Message]' + [char]10 + (($korean + [char]10) * 120))
if (!$long.Contains($korean) -or !$long.Contains('[truncated]') -or [Text.Encoding]::UTF8.GetByteCount($long) -ge 128KB) {
    throw 'Incorrect attachment size limit'
}
Write-Output 'Qase error log filter checks passed.'
