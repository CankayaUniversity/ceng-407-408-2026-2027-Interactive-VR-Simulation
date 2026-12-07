param([string]$Dotnet)
# Builds the "open the newest version" launcher and places it in the repository root.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $Dotnet) {
    $portable = Join-Path (Split-Path -Parent $repoRoot) '.tools\dotnet\dotnet.exe'
    $Dotnet = if (Test-Path -LiteralPath $portable) { $portable } else { 'dotnet' }
}
$project = Join-Path $PSScriptRoot 'Launcher\WorkplaceStudioLauncher.csproj'
& $Dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
$built = Join-Path $PSScriptRoot 'Launcher\bin\Release\net48\WorkplaceStudio_EnSonSurum.exe'
$target = Join-Path $repoRoot 'WorkplaceStudio_EnSonSurum.exe'
Copy-Item -LiteralPath $built -Destination $target -Force
Write-Output "Launcher: $target"
