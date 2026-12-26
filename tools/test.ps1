# Builds once, then runs the tests in two groups side by side. Tests that open real windows run one at a time in
# their own group. They need a desktop, so build servers leave them out.
param([switch]$WithoutWindows)
$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot) 'tests\Stikibeek.Tests'
$real = 'HelperTests', 'HelperRulesTests', 'MinimizedKeeperTests'

dotnet build $project --nologo -v q
if ($LASTEXITCODE) { exit 1 }

$filters = @(($real | ForEach-Object { "FullyQualifiedName!~$_" }) -join '&')
if (-not $WithoutWindows) { $filters += ($real | ForEach-Object { "FullyQualifiedName~$_" }) -join '|' }
$results = $filters | ForEach-Object -Parallel {
    $log = dotnet test $using:project --no-build --nologo -v q --filter $_ 2>&1
    [pscustomobject]@{ Failed = $LASTEXITCODE -ne 0; Log = $log -join "`n" }
}
$results.Log
if ($results.Failed -contains $true) { exit 1 }
