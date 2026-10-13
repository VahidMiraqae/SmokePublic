$ErrorActionPreference = "Stop"

# Publishes AShort (WPF host + embedded API + ashort-ui) and AutomationService
# into a sibling folder. AShort ships the service binaries in an
# 'AutomationService' subfolder so its Service tab can install them.
$publishRoot = Join-Path (Split-Path $PSScriptRoot -Parent) "AShort-Publish"

# Stop a running AShort so its files are not locked while publishing.
$runningAShort = Get-Process -Name "AShort" -ErrorAction SilentlyContinue
$wasRunning = [bool]$runningAShort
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

# Create/refresh a Start Menu shortcut for AShort.
$exePath = Join-Path $publishRoot "AShort.exe"
$startMenu = [Environment]::GetFolderPath("Programs")
$shortcutPath = Join-Path $startMenu "A Short.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $publishRoot
$shortcut.Save()

Write-Host "Created Start Menu shortcut: $shortcutPath"

# Relaunch AShort if it was running before publishing.
if ($wasRunning) {
    Start-Process -FilePath $exePath -WorkingDirectory $publishRoot
    Write-Host "Restarted AShort"
}