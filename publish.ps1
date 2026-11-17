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
    # Stop-Process returns before the exe is released, so keep stopping until it is gone.
    for ($i = 0; $i -lt 20 -and (Get-Process -Name "AShort" -ErrorAction SilentlyContinue); $i++) {
        Get-Process -Name "AShort" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
    }
}

$exePath = Join-Path $publishRoot "AShort.exe"

try {
    # Remove stale output so the publish is clean. Retry: antivirus or the just-exited
    # process can hold a file for a moment.
    for ($attempt = 1; Test-Path $publishRoot; $attempt++) {
        try {
            Remove-Item -Recurse -Force $publishRoot
        }
        catch {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Milliseconds 500
        }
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
    # Relaunch even when publishing failed, so a failure never leaves AShort closed.
    if ($wasRunning -and (Test-Path $exePath)) {
        Start-Process -FilePath $exePath -WorkingDirectory $publishRoot
        Write-Host "Restarted AShort"
    }
}

Write-Host "Published to $publishRoot"
Write-Host "  - AShort.exe:           $publishRoot\AShort.exe"
Write-Host "  - AutomationService.exe: $publishRoot\AutomationService\AutomationService.exe"

# Create/refresh a Start Menu shortcut for AShort.
$startMenu = [Environment]::GetFolderPath("Programs")
$shortcutPath = Join-Path $startMenu "A Short.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $publishRoot
$shortcut.Save()

Write-Host "Created Start Menu shortcut: $shortcutPath"
