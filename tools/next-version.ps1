[CmdletBinding()]
param([string[]]$Tags=@(), [string]$Requested='', [string]$First='')
$ErrorActionPreference = 'Stop'
if (-not $PSBoundParameters.ContainsKey('First')) {
    $First = (Get-Content -Raw -LiteralPath "$PSScriptRoot\..\VERSION").Trim()
}
$highest = [version]'0.0.0'
foreach ($tag in $Tags) {
    if ($tag -cmatch '^v([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})$') {
        $seen = [version]$Matches[1]
        if ($seen -gt $highest) { $highest = $seen }
    }
}
$v = $Requested.Trim()
if (!$v) {
    if ($highest -lt [version]$First) { $v = $First }
    else { $v = '{0}.{1}.{2}' -f $highest.Major,$highest.Minor,($highest.Build+1) }
}
if ($v -cnotmatch '\A(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z' -or
    ($v.Split('.') | Where-Object { [int]$_ -gt 65534 })) {
    throw 'Expected a version like 1.2.0 with each part between 0 and 65534.'
}
if ([version]$v -le $highest) { throw "The version must be higher than $highest" }
$v
