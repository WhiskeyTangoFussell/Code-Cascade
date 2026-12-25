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

Add-Type -Namespace Win32 -Name Resources -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern System.IntPtr BeginUpdateResource(string file, bool deleteExisting);
[DllImport("kernel32.dll")] public static extern bool UpdateResource(System.IntPtr update, System.IntPtr type, System.IntPtr name, ushort language, byte[] data, int size);
[DllImport("kernel32.dll")] public static extern bool EndUpdateResource(System.IntPtr update, bool discard);
'@
# Windows lists a screen saver by string resource 1, or by its file name without one.
# A title keeps the space out of the path, which some screen saver code mishandles.
function Set-SaverTitle([string] $file, [string] $title) {
    # A string table holds 16 strings, each a UTF-16 length and its characters; ours is the second.
    $table = [byte[]](0, 0, $title.Length, 0) + [Text.Encoding]::Unicode.GetBytes($title) + [byte[]]::new(28)
    $update = [Win32.Resources]::BeginUpdateResource($file, $false)
    $ok = [Win32.Resources]::UpdateResource($update, 6, 1, 1033, $table, $table.Length)   # RT_STRING, en-US
    if (-not ([Win32.Resources]::EndUpdateResource($update, $false) -and $ok)) { throw "Setting the title of $file failed." }
}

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
    Set-SaverTitle "$out\Code-Cascade.scr" 'Code Cascade'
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
