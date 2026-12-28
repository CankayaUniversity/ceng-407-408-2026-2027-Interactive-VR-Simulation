# Runs the HUD tour of the built app on clean data and lists the screenshots.
#   .\desktop-tools\Run-HudTour.ps1 -Name t09
#   .\desktop-tools\Run-HudTour.ps1 -Name home -Only studio -Width 1280 -Height 720
#   .\desktop-tools\Run-HudTour.ps1 -Name home-light -Only studio -Theme light
#   .\desktop-tools\Run-HudTour.ps1 -Name scene-1440 -Only scene
#   .\desktop-tools\Run-HudTour.ps1 -Name cockpit-1440 -Only cockpit
#   .\desktop-tools\Run-HudTour.ps1 -Name splat-room -Only splat -SplatProject <folder with project.json>
# -Theme passes --theme light|dark to force the startup theme instead of following Windows.
# Studio's settings and scenes go to $HudTourDataDir (WORKPLACE_STUDIO_DATA / WORKPLACE_STUDIO_PROJECTS),
# so the tour never touches the user's own data. Three of the user's generated scenes are copied in as samples.
# Every run logs its frame times (--fps-log); the lines are printed at the end.
# The app opens a window for 1-3 minutes (the full tour takes longer).
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Name,
    [ValidateSet('', 'studio', 'thumbnails', 'scene', 'cockpit', 'library', 'device-thumbnails', 'panels', 'splat')][string]$Only = '',
    [ValidateSet('', 'light', 'dark')][string]$Theme = '',
    [int]$Width = 1440,
    [int]$Height = 900,
    [string]$Exe = '',
    [string]$SplatProject = '',
    [string]$SceneEngine = '',
    [string]$LibraryModel = '',
    [int]$TimeoutSeconds = 360
)
$ErrorActionPreference = 'Stop'
# The cockpit tour flies the training (about 3 minutes) and the exam after it.
if (($Only -eq 'cockpit' -or $Only -eq 'library') -and -not $PSBoundParameters.ContainsKey('TimeoutSeconds')) { $TimeoutSeconds = 720 }
. (Join-Path $PSScriptRoot 'Workspace.ps1')
if (-not $Exe) { $Exe = Join-Path $BuildsDir 'WorkplaceStudio-Windows\Dryrun.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Uygulama bulunamadı: $Exe. Önce desktop-tools\Build-Windows.ps1 çalıştırın." }

$data = $HudTourDataDir
$projects = Join-Path $data 'Projects'
if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
New-Item -ItemType Directory -Path $projects -Force | Out-Null
$userProjects = $StudioProjects
foreach ($sample in @('ai-roma-gladyator-arenasi-atolye-2319bb', 'ai-arena-ee3fe7', 'ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1')) {
    $source = Join-Path $userProjects $sample
    if (Test-Path -LiteralPath (Join-Path $source 'project.json')) { Copy-Item -LiteralPath $source -Destination $projects -Recurse }
    else { Write-Warning "Örnek sahne bulunamadı: $source" }
}
if ($Only -eq 'cockpit' -or $Only -eq 'library') {
    # The cockpit tour needs the rebaked Pist 27 (its folder ends with -v2).
    $v2 = Get-ChildItem -LiteralPath $userProjects -Directory -Filter 'ai-pist-27*-v2' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($v2) { Copy-Item -LiteralPath $v2.FullName -Destination $projects -Recurse }
    else { Write-Warning "Pist 27 v2 bulunamadı: $userProjects" }
}
if ($Only -eq 'library') {
    # The empty room and a captured room with models come from the repository, so the tour never changes the user's copies.
    foreach ($scene in 'training-room', 'hasan-room-4') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot "..\scenes\$scene") -Destination $projects -Recurse }
}

$output = Join-Path $HudTourDir $Name
if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$log = Join-Path $output 'player.log'
$arguments = @('--hud-tour', ('"' + $output + '"'), '--fps-log')
if ($Only) { $arguments += @('--hud-tour-only', $Only) }
if ($LibraryModel) { $arguments += @('--library-model', ('"' + (Resolve-Path -LiteralPath $LibraryModel).Path + '"')) }
if ($Only -eq 'splat') {
    if (-not $SplatProject) { throw 'The splat tour needs -SplatProject <folder with project.json>.' }
    $arguments += @('--splat-project', ('"' + (Resolve-Path -LiteralPath $SplatProject).Path + '"'))
}
if ($Theme) { $arguments += @('--theme', $Theme) }
$arguments += @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-logFile', ('"' + $log + '"'))

$saved = @{}
foreach ($variable in 'WORKPLACE_STUDIO_DATA', 'WORKPLACE_STUDIO_PROJECTS', 'WORKPLACE_SCENE_ENGINE') { $saved[$variable] = [Environment]::GetEnvironmentVariable($variable, 'Process') }
try {
    [Environment]::SetEnvironmentVariable('WORKPLACE_STUDIO_DATA', $data, 'Process')
    [Environment]::SetEnvironmentVariable('WORKPLACE_STUDIO_PROJECTS', $projects, 'Process')
    if ($SceneEngine) { [Environment]::SetEnvironmentVariable('WORKPLACE_SCENE_ENGINE', $SceneEngine, 'Process') }
    $process = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
}
finally {
    foreach ($variable in $saved.Keys) { [Environment]::SetEnvironmentVariable($variable, $saved[$variable], 'Process') }
}

$done = Join-Path $output 'done.txt'
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while (-not (Test-Path -LiteralPath $done) -and -not $process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
$finished = Test-Path -LiteralPath $done
if (-not $process.HasExited) {
    Stop-Process -Id $process.Id -Force
    $process.WaitForExit(10000) | Out-Null
}
Get-ChildItem -LiteralPath $output -Filter *.png | Sort-Object Name | ForEach-Object { Write-Output $_.FullName }
if (Test-Path -LiteralPath $log) { Select-String -LiteralPath $log -Pattern 'Frame time:' | ForEach-Object { Write-Output $_.Line } }
if (-not $finished) { throw "HUD turu bitmedi (done.txt yok). Günlük: $log" }
Write-Output "HUD turu: $output"
