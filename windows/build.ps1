# Builds Cueline for Windows and runs the logic checks. Stops at the first failure.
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

# ---------------------------------------------------------------------------------------------
# APP PUBLISH STEP (to be added with the app project windows/Cueline/, which does not exist yet).
# It should publish windows/Cueline/Cueline.csproj to windows/build/ and copy the strip page
# (mac/web/ and src/parse.js, see mac/web/strip.html) next to the exe. Keep it below the checks
# so a failing check stops the build before anything is published.
# ---------------------------------------------------------------------------------------------

Write-Host 'build.ps1: done'
