$ErrorActionPreference = "Stop"

# Publishes AShort (WPF host + embedded API + ashort-ui) and AutomationService
# into a sibling folder. AShort ships the service binaries in an
# 'AutomationService' subfolder so its Service tab can install them.
$publishRoot = Join-Path (Split-Path $PSScriptRoot -Parent) "AShort-publish"

# Stop a running AShort so its files are not locked while publishing.
$runningAShort = Get-Process -Name "AShort" -ErrorAction SilentlyContinue
if ($runningAShort) {
    Write-Host "Stopping running AShort..."
    $runningAShort | Stop-Process -Force
    $runningAShort | Wait-Process -ErrorAction SilentlyContinue
}

try {
    # Remove stale output so the publish is clean.
    if (Test-Path $publishRoot) {
        Remove-Item -Recurse -Force $publishRoot
    }

    Write-Host "Publishing AShort..."
    Set-Location "$PSScriptRoot\AShort"
    dotnet publish -c Release -o "$publishRoot"

    Write-Host "Publishing AutomationService..."
    Set-Location "$PSScriptRoot\AutomationService"
    dotnet publish -c Release -o "$publishRoot\AutomationService"
}
finally {
    # Always leave the caller in the script's own directory.
    Set-Location $PSScriptRoot
}

Write-Host "Published to $publishRoot"
Write-Host "  - AShort.exe:           $publishRoot\AShort.exe"
Write-Host "  - AutomationService.exe: $publishRoot\AutomationService\AutomationService.exe"
