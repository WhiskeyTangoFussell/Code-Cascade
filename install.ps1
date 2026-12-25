<#
.SYNOPSIS
    Downloads the latest Code-Cascade for Windows and runs its Setup.

.DESCRIPTION
        irm https://raw.githubusercontent.com/WhiskeyTangoFussell/Code-Cascade/main/install.ps1 | iex

    Setup asks whether to install for everyone on this PC or just for you. Run
    it again to update; uninstall in Settings > Apps.
#>
$ErrorActionPreference = 'Stop'

$repo = 'WhiskeyTangoFussell/Code-Cascade'
# Not releases/latest: the repository may hold releases for other systems too.
$release = (Invoke-RestMethod "https://api.github.com/repos/$repo/releases") |
    Where-Object { $_.tag_name -like 'windows-*' -and -not $_.prerelease } | Select-Object -First 1
$asset = $release.assets | Where-Object name -like '*-setup.exe' | Select-Object -First 1
if (-not $asset) { throw "No Windows release found in $repo." }

$work = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
New-Item $work -ItemType Directory | Out-Null
try {
    Write-Host "Downloading $($asset.name)..."
    Invoke-WebRequest $asset.browser_download_url -OutFile "$work\$($asset.name)" -UseBasicParsing
    Start-Process "$work\$($asset.name)" -Wait
} finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
