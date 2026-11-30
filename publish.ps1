$ErrorActionPreference = "Stop"

# Publishes Smoke (WPF host + embedded API + smoke-ui) into a sibling folder.
$publishRoot = Join-Path (Split-Path $PSScriptRoot -Parent) "Smoke-Publish"

# Stop a running Smoke so its files are not locked while publishing.
$runningSmoke = Get-Process -Name "Smoke" -ErrorAction SilentlyContinue
$wasRunning = [bool]$runningSmoke
if ($runningSmoke) {
    Write-Host "Stopping running Smoke..."
    # Stop-Process returns before the exe is released, so keep stopping until it is gone.
    for ($i = 0; $i -lt 20 -and (Get-Process -Name "Smoke" -ErrorAction SilentlyContinue); $i++) {
        Get-Process -Name "Smoke" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
    }
}

$exePath = Join-Path $publishRoot "Smoke.exe"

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

    Write-Host "Publishing Smoke..."
    Set-Location "$PSScriptRoot\Smoke"
    dotnet publish -c Release -o "$publishRoot"
}
finally {
    # Always leave the caller in the script's own directory.
    Set-Location $PSScriptRoot
    # Relaunch even when publishing failed, so a failure never leaves Smoke closed.
    if ($wasRunning -and (Test-Path $exePath)) {
        Start-Process -FilePath $exePath -WorkingDirectory $publishRoot
        Write-Host "Restarted Smoke"
    }
}

Write-Host "Published to $publishRoot"
Write-Host "  - Smoke.exe:           $publishRoot\Smoke.exe"

# Create/refresh a Start Menu shortcut for Smoke.
$startMenu = [Environment]::GetFolderPath("Programs")
$shortcutPath = Join-Path $startMenu "Smoke.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $publishRoot
$shortcut.Save()

Write-Host "Created Start Menu shortcut: $shortcutPath"
