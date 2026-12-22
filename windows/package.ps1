# Makes the Windows download files for a release, in windows/dist/:
#   Cueline-<version>-windows-x64.zip        a portable folder, Cueline\, with Cueline.exe and everything beside it
#   Cueline-<version>-windows-x64-setup.exe  a per-user installer (Inno Setup 6, see installer/Cueline.iss)
# and prints the SHA-256 of each. 64-bit Windows (x64) only: the Vosk package has no arm64 libvosk.dll.
# Usage: pwsh -File windows/package.ps1 [-NoBuild] [-Iscc <path to ISCC.exe>]
#   -NoBuild  reuse windows/build/Cueline from the last build.ps1 instead of building again.
# Needs the .NET 8 SDK (through build.ps1), the speech model in windows/models/ and Inno Setup 6.

param([switch]$NoBuild, [string]$Iscc)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$app = Join-Path $root 'build\Cueline'
$dist = Join-Path $root 'dist'

function Stop-Package([string]$why) {
    Write-Host "package.ps1: $why" -ForegroundColor Red
    exit 1
}

# The version comes from the app's project, so the files, the installer and the exe always agree.
$version = ([xml](Get-Content (Join-Path $root 'Cueline\Cueline.csproj'))).Project.PropertyGroup.Version |
    Where-Object { $_ } | Select-Object -First 1
if (-not $version) { Stop-Package 'no <Version> in Cueline/Cueline.csproj' }

if (-not $NoBuild) {
    & (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) { Stop-Package "build.ps1 failed (exit code $LASTEXITCODE)" }
}
foreach ($need in 'Cueline.exe', 'cueline-mcp.exe', 'libvosk.dll', 'web/strip.html', 'models/vosk-model-small-en-us-0.15/am/final.mdl', 'licenses/README.txt') {
    if (-not (Test-Path (Join-Path $app $need))) { Stop-Package "missing $need in $app (run build.ps1 first)" }
}
$built = (Get-Item (Join-Path $app 'Cueline.exe')).VersionInfo.ProductVersion
if (-not $built.StartsWith($version)) { Stop-Package "Cueline.exe is version $built, the project says $version (build again)" }

# Inno Setup's compiler: -Iscc, then ISCC on the PATH, then where Inno Setup 6 records its install, then the usual folders.
function Find-Iscc {
    if ($Iscc) { return $Iscc }
    $onPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    $keys = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
            'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
            'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1'
    foreach ($k in $keys) {
        $dir = (Get-ItemProperty $k -ErrorAction SilentlyContinue).InstallLocation
        if ($dir -and (Test-Path (Join-Path $dir 'ISCC.exe'))) { return (Join-Path $dir 'ISCC.exe') }
    }
    $dirs = "$env:LOCALAPPDATA\Programs\Inno Setup 6", "${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6"
    foreach ($d in $dirs) { if (Test-Path "$d\ISCC.exe") { return "$d\ISCC.exe" } }
    return $null
}
$compiler = Find-Iscc
if (-not $compiler -or -not (Test-Path $compiler)) {
    Stop-Package 'Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php or pass -Iscc <path to ISCC.exe>.'
}

$name = "Cueline-$version-windows-x64"
$zip = Join-Path $dist "$name.zip"
$setup = Join-Path $dist "$name-setup.exe"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
Remove-Item $zip, $setup, (Join-Path $dist 'SHA256SUMS.txt') -ErrorAction SilentlyContinue

# The icon for the installer and its entry in Settings, Apps: the same one the exe carries, made into a stable
# folder (windows/build/installer, git-ignored) rather than taken from obj\.
$icon = Join-Path $root 'build\installer\Cueline.ico'
Write-Host '== Make the installer icon'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Cueline\make-icon.ps1') `
    -Source (Join-Path $root '..\assets\icon-512.png') -Out $icon
if ($LASTEXITCODE -ne 0) { Stop-Package 'make-icon.ps1 failed' }

# The portable zip: one folder, Cueline\, so unzipping never scatters files.
Write-Host "== Zip $name.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)

Write-Host "== Build $name-setup.exe with $compiler"
& $compiler /Q "/DAppVersion=$version" "/DAppSource=$app" "/DAppIcon=$icon" "/DOutputDir=$dist" `
    "/DOutputName=$name-setup" (Join-Path $root 'installer\Cueline.iss')
if ($LASTEXITCODE -ne 0) { Stop-Package "ISCC failed (exit code $LASTEXITCODE)" }

# SHA-256 in the same form as the Mac release notes (and sha256sum): hash, two spaces, file name.
$sums = foreach ($f in $setup, $zip) {
    $h = (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $(Split-Path $f -Leaf)"
}
$sums | Set-Content -Encoding ascii (Join-Path $dist 'SHA256SUMS.txt')
Write-Host ''
Write-Host 'SHA-256:'
$sums | Write-Host
Write-Host ''
foreach ($f in $setup, $zip) { Write-Host ('{0}  {1:N1} MB' -f (Split-Path $f -Leaf), ((Get-Item $f).Length / 1MB)) }
Write-Host 'package.ps1: done'
