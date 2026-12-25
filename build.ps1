<#
.SYNOPSIS
    Builds the installer: dist\Code-Cascade-<version>-setup.exe.

.DESCRIPTION
    Publishes Code-Cascade.scr and the Settings app with Native AOT for each
    architecture to dist\win-<arch>, then packs both into one installer. Needs
    the .NET 10 SDK, the Visual Studio Build Tools' C++ workload with the ARM64
    tools (Native AOT links with MSVC), and Inno Setup 6.

.EXAMPLE
    .\build.ps1                # x64 and arm64, and the installer
    .\build.ps1 -Arch arm64    # just one, without the installer
#>
param(
    [ValidateSet('x64', 'arm64')]
    [string[]] $Arch = @('x64', 'arm64')
)
$ErrorActionPreference = 'Stop'

# Native AOT finds MSVC through vcvarsall.bat, which runs vswhere.exe by bare
# name; the Build Tools installer doesn't put it on PATH.
$env:Path = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:Path"

$version = ([xml](Get-Content "$PSScriptRoot\Directory.Build.props")).Project.PropertyGroup.Version
$dist = "$PSScriptRoot\dist"

foreach ($a in $Arch) {
    $out = "$dist\win-$a"
    Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue

    dotnet publish "$PSScriptRoot\src\CodeCascade" -c Release -r "win-$a" -o $out
    if ($LASTEXITCODE) { throw "Publishing Code-Cascade.scr for $a failed." }
    dotnet publish "$PSScriptRoot\src\CodeCascadeSettings" -c Release -r "win-$a" -o "$out\Settings"
    if ($LASTEXITCODE) { throw "Publishing the Settings app for $a failed." }

    # Windows only treats it as a screen saver with the .scr extension.
    Move-Item "$out\CodeCascade.exe" "$out\Code-Cascade.scr" -Force
    Copy-Item "$PSScriptRoot\LICENSE" $out
    Copy-Item "$PSScriptRoot\assets\fonts\OFL.txt" "$out\Font-LICENSE.txt"

    $saver = (Get-Item "$out\Code-Cascade.scr").Length / 1MB
    $total = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ("{0}: Code-Cascade.scr {1:N1} MB, {2:N1} MB installed" -f $a, $saver, $total)
}

if ($Arch.Count -lt 2) { return }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found: winget install JRSoftware.InnoSetup' }
& $iscc /Q "/DVersion=$version" "$PSScriptRoot\installer\Code-Cascade.iss"
if ($LASTEXITCODE) { throw 'Building the installer failed.' }
$setup = Get-Item "$dist\Code-Cascade-$version-setup.exe"
Write-Host ("installer: {0:N1} MB, {1}" -f ($setup.Length / 1MB), $setup.Name)
