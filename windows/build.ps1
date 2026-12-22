# Builds Cueline for Windows, runs the logic checks, publishes windows/build/Cueline/Cueline.exe and self-checks it.
# Stops at the first failure.
# Usage: pwsh -File windows/build.ps1   (Windows PowerShell 5.1 works too)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$configuration = 'Release'

function Invoke-Step([string]$what, [scriptblock]$step) {
    Write-Host "== $what"
    & $step
    if ($LASTEXITCODE -ne 0) {
        Write-Host "build.ps1: $what failed (exit code $LASTEXITCODE)" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

Invoke-Step 'Build the solution' {
    dotnet build (Join-Path $root 'Cueline.sln') -c $configuration -nologo -v minimal
}

$checks = Join-Path $root "Cueline.Checks/bin/$configuration/net8.0/Cueline.Checks.dll"
Invoke-Step 'Run the logic checks' {
    dotnet $checks
}

# The app: one self-contained Cueline.exe for 64-bit Windows (never trimmed: Bridge serialises by reflection),
# with the strip page in web\ next to it. Kept below the checks, so a failing check stops the build first.
$out = Join-Path $root 'build/Cueline'
if (Get-Process Cueline -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith((Resolve-Path $root).Path) }) {
    Write-Host 'build.ps1: quit the Cueline built from this folder first (its files are in use)' -ForegroundColor Red
    exit 1
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Invoke-Step 'Publish Cueline.exe' {
    dotnet publish (Join-Path $root 'Cueline/Cueline.csproj') -c $configuration -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:DebugType=embedded `
        -o $out -nologo -v minimal
}

# The helper Claude Code starts for the plugin, beside Cueline.exe, which copies it to %LOCALAPPDATA%\Cueline.
$helper = Join-Path $root 'build/mcp'
Invoke-Step 'Publish cueline-mcp.exe' {
    dotnet publish (Join-Path $root 'Cueline.Mcp/Cueline.Mcp.csproj') -c $configuration -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:PublishTrimmed=true -o $helper -nologo -v minimal
}
Copy-Item (Join-Path $helper 'cueline-mcp.exe') $out

# The published exe checks its own strip window and page (see SelfCheck.cs) and fails if anything required is wrong.
$report = Join-Path $out 'self-check.txt'
Invoke-Step 'Self-check the published app' {
    $p = Start-Process -FilePath (Join-Path $out 'Cueline.exe') -ArgumentList '--self-check', "`"$report`"" -Wait -PassThru
    if (Test-Path $report) { Get-Content $report | Write-Host } else { Write-Host 'no self-check report was written' }
    $global:LASTEXITCODE = $p.ExitCode
}
Remove-Item $report -ErrorAction SilentlyContinue

Write-Host 'build.ps1: done'
