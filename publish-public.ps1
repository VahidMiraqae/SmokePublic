$ErrorActionPreference = "Stop"

# Publishes the public branch of Smoke (this worktree) into its own sibling folder.
# Kept apart from publish.ps1 so the master copy is never stopped, overwritten or re-pointed.
$branch = (git -C $PSScriptRoot branch --show-current).Trim()
if ($branch -ne "public") {
    throw "publish-public.ps1 must run from the public worktree (current branch: '$branch')."
}
$commit = (git -C $PSScriptRoot rev-parse --short HEAD).Trim()
Write-Host "Publishing public branch at $commit"

$publishRoot = Join-Path (Split-Path $PSScriptRoot -Parent) "Smoke-Publish-Public"
$exePath = Join-Path $publishRoot "Smoke.exe"

# Stop only the public copy. Other Smoke.exe processes (the master build) are left running.
$wasRunning = $false
$running = Get-Process -Name "Smoke" -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exePath }
if ($running) {
    $wasRunning = $true
    Write-Host "Stopping running public Smoke..."
    for ($i = 0; $i -lt 20 -and (Get-Process -Name "Smoke" -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exePath }); $i++) {
        Get-Process -Name "Smoke" -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -eq $exePath } |
            Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
    }
}

try {
    # Remove stale output so the publish is clean. Retry while antivirus releases files.
    for ($attempt = 1; Test-Path $publishRoot; $attempt++) {
        try {
            Remove-Item -Recurse -Force $publishRoot
        }
        catch {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Milliseconds 500
        }
    }

    Write-Host "Publishing Smoke (public)..."
    Set-Location "$PSScriptRoot\Smoke"
    dotnet publish -c Release -o "$publishRoot"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}
finally {
    Set-Location $PSScriptRoot
    # Relaunch only if no other Smoke is running: both builds share port 5253 and the single-instance mutex.
    if ($wasRunning -and (Test-Path $exePath)) {
        $other = Get-Process -Name "Smoke" -ErrorAction SilentlyContinue | Where-Object { $_.Path -ne $exePath }
        if ($other) {
            Write-Host "Not restarted: another Smoke (master build) is running. Close it, then start the public copy."
        }
        else {
            Start-Process -FilePath $exePath -WorkingDirectory $publishRoot
            Write-Host "Restarted public Smoke"
        }
    }
}

Write-Host "Published public branch to $publishRoot"
Write-Host "  - Smoke.exe: $exePath"

# Separate Start Menu shortcut so the master "Smoke.lnk" is not overwritten.
$startMenu = [Environment]::GetFolderPath("Programs")
$shortcutPath = Join-Path $startMenu "Smoke Public.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $publishRoot
$shortcut.Save()
Write-Host "Created Start Menu shortcut: $shortcutPath"
