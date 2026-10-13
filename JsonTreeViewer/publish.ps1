# Publishes JsonTreeViewer using the SingleFile publish profile to ..\JsonTreeView-Publish.

$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'JsonTreeViewer.csproj'
$outputDir = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\JsonTreeView-Publish'))

Write-Host "Publishing $project"
Write-Host "Output: $outputDir"

dotnet publish $project `
    -p:PublishProfile=SingleFile `
    -p:PublishDir="$outputDir\"

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Host "Publish complete: $outputDir"
