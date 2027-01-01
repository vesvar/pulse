$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ('pulse-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $fixture = Join-Path $work 'Pulse.exe'
    $test = Join-Path $work 'UpdatesTest.exe'
    & "$root\src\build.ps1" -Repository example/Pulse -Version 1.2.1 -Output $fixture
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /platform:x64 /codepage:65001 /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll "/out:$test" "$root\src\Updates.cs" "$PSScriptRoot\UpdatesTest.cs"
    if ($LASTEXITCODE -ne 0) {throw 'Test compilation failed'}
    & $test $fixture
    if ($LASTEXITCODE -ne 0) {throw 'Tests failed'}
    $display = Join-Path $work 'DisplayTest.exe'
    $sources = 'Artwork','Display','Sensors','Counters','Gpu','Replay','Playback','ReplayArt' |
        ForEach-Object {Join-Path $root "src\$_.cs"}
    & $compiler /nologo /unsafe /platform:x64 /codepage:65001 "/out:$display" $sources "$PSScriptRoot\DisplayTest.cs" "$PSScriptRoot\ReplayTest.cs"
    if ($LASTEXITCODE -ne 0) {throw 'Display test compilation failed'}
    & $display
    if ($LASTEXITCODE -ne 0) {throw 'Display tests failed'}
} finally {
    foreach ($item in @('Pulse.exe','UpdatesTest.exe','UpdatesTest.exe.1.0.0.bak','UpdatesTest.ini','DisplayTest.exe')) {
        Remove-Item -LiteralPath (Join-Path $work $item) -ErrorAction SilentlyContinue
    }
    if (-not (Get-ChildItem -LiteralPath $work -Force)) {Remove-Item -LiteralPath $work}
}
