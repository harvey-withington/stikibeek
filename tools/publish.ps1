# Builds the app and its helper into publish\Stikibeek, ready to run without .NET installed, and then the installer.
# The installer needs Inno Setup 6: winget install JRSoftware.InnoSetup
# The helper is compiled to native code, which needs the Visual Studio C++ build tools.
param([string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'publish\Stikibeek'
$helperOut = Join-Path $root 'publish\helper'

# The native compiler looks for this on the path.
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH"

# Start clean, so files from an older build don't end up in the installer.
$out, $helperOut | Where-Object { Test-Path $_ } | Remove-Item -Recurse -Force

$jobs = @(
    @{ Project = 'src\Stikibeek'; Out = $out }
    @{ Project = 'src\Stikibeek.Helper'; Out = $helperOut }
) | ForEach-Object {
    Start-ThreadJob -ArgumentList (Join-Path $root $_.Project), $_.Out, $Version {
        param($project, $folder, $version)
        $stamp = if ($version) { "-p:Version=$version" }
        $log = dotnet publish $project -c Release -o $folder -v q --nologo $stamp 2>&1
        if ($LASTEXITCODE) { throw ($log -join "`n") }
    }
}
$jobs | Receive-Job -Wait -AutoRemoveJob
Copy-Item (Join-Path $helperOut 'Stikibeek.Helper.exe') $out -Force
Write-Output "Published to $out"

$compiler = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 was not found, so there is no installer. Run: winget install JRSoftware.InnoSetup' }
& $compiler /Qp (Join-Path $root 'installer\Stikibeek.iss')
if ($LASTEXITCODE) { throw 'The installer could not be built.' }
$setup = Join-Path $root 'publish\Stikibeek-Setup.exe'
"$((Get-FileHash $setup -Algorithm SHA256).Hash.ToLower())  Stikibeek-Setup.exe" | Set-Content (Join-Path $root 'publish\SHA256SUMS.txt')
Write-Output "Installer: $(Join-Path $root 'publish\Stikibeek-Setup.exe')"