[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$Repository = '',
    [string]$Output = ''
)
$ErrorActionPreference = 'Stop'
if (-not $PSBoundParameters.ContainsKey('Version')) {
    $Version = (Get-Content -LiteralPath "$PSScriptRoot\..\VERSION" -Raw).Trim()
}
if (-not $PSBoundParameters.ContainsKey('Output')) { $Output = "$PSScriptRoot\..\Pulse.exe" }
if ($Version -cnotmatch '\A(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\z' -or
    ($Version.Split('.') | Where-Object { [int]$_ -gt 65534 })) {
    throw 'Expected a three-part version, e.g. 1.2.0 (each part must be 0..65534).'
}
if ($Repository -ne '' -and $Repository -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z') {
    throw 'Expected a GitHub repository in the format OWNER/REPO.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$generated = Join-Path ([IO.Path]::GetTempPath()) ("Pulse-" + [Guid]::NewGuid().ToString('N') + ".cs")
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
try {
    @"
using System.Reflection;
[assembly: AssemblyVersion("$Version.0")]
[assembly: AssemblyFileVersion("$Version.0")]
[assembly: AssemblyInformationalVersion("$Version")]
internal static class BuildInfo {
    internal static readonly string Repository = "$Repository";
    internal const string Version = "$Version";
}
"@ | Set-Content -LiteralPath $generated -Encoding UTF8
    $sources = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
    & $compiler /nologo /target:winexe /optimize+ /unsafe /platform:x64 /codepage:65001 /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll "/resource:$PSScriptRoot\..\LICENSE,LICENSE" "/win32icon:$PSScriptRoot\Pulse.ico" "/out:$Output" $generated $sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Write-Host "Pulse $Version | $Output"
} finally {
    Remove-Item -LiteralPath $generated -ErrorAction SilentlyContinue
}
