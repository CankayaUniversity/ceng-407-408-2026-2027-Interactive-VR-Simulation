param([string]$Dotnet)
# Builds the "open the newest version" launcher and places it in $LauncherDir (ws\builds or repo root).
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'Workspace.ps1')
if (-not $Dotnet) {
    $portable = Join-Path $ToolsDir 'dotnet\dotnet.exe'
    $Dotnet = if (Test-Path -LiteralPath $portable) { $portable } else { 'dotnet' }
}
$project = Join-Path $PSScriptRoot 'Launcher\WorkplaceStudioLauncher.csproj'
& $Dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
$built = Join-Path $PSScriptRoot 'Launcher\bin\Release\net48\WorkplaceStudio_EnSonSurum.exe'
New-Item -ItemType Directory -Path $LauncherDir -Force | Out-Null
$target = Join-Path $LauncherDir 'WorkplaceStudio_EnSonSurum.exe'
Copy-Item -LiteralPath $built -Destination $target -Force
if ($null -ne $Workspace) {
    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    [IO.File]::WriteAllText((Join-Path $LauncherDir 'repo-path.txt'), $repoRoot, $utf8NoBom)
}
Write-Output "Launcher: $target"
