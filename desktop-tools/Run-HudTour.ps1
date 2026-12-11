# Runs the HUD tour of the built app on clean data and lists the screenshots.
#   .\desktop-tools\Run-HudTour.ps1 -Name t09
#   .\desktop-tools\Run-HudTour.ps1 -Name home -Only studio -Width 1280 -Height 720
# Studio's settings and scenes go to Builds\HudTourData (WORKPLACE_STUDIO_DATA / WORKPLACE_STUDIO_PROJECTS),
# so the tour never touches the user's own data. Two of the user's generated scenes are copied in as samples.
# The app opens a window for 1-3 minutes (the full tour takes longer).
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Name,
    [ValidateSet('', 'studio', 'thumbnails')][string]$Only = '',
    [int]$Width = 1440,
    [int]$Height = 900,
    [string]$Exe = '',
    [string]$SceneEngine = 'E:\Ders\Bitirme\ai3d',
    [int]$TimeoutSeconds = 360
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repoRoot 'Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Uygulama bulunamadı: $Exe. Önce desktop-tools\Build-Windows.ps1 çalıştırın." }

$data = Join-Path $repoRoot 'Builds\HudTourData'
$projects = Join-Path $data 'Projects'
if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
New-Item -ItemType Directory -Path $projects -Force | Out-Null
$userProjects = Join-Path $env:LOCALAPPDATA 'Cengaverler\WorkplaceStudio\Projects'
foreach ($sample in @('ai-roma-gladyator-arenasi-atolye-2319bb', 'ai-arena-ee3fe7')) {
    $source = Join-Path $userProjects $sample
    if (Test-Path -LiteralPath (Join-Path $source 'project.json')) { Copy-Item -LiteralPath $source -Destination $projects -Recurse }
    else { Write-Warning "Örnek sahne bulunamadı: $source" }
}
# The Atelier sample's photo and seven layers, laid out as Studio keeps them (source\photo.jpg, source\stage-N.jpg),
# taken from its engine job when the copy does not have them yet; the strip plays them on hover.
$atelierSample = Join-Path $projects 'ai-roma-gladyator-arenasi-atolye-2319bb'
$atelierJob = Get-ChildItem -LiteralPath (Join-Path $SceneEngine 'output\_atelier') -Directory -Filter '2319bb*' -ErrorAction SilentlyContinue | Select-Object -First 1
if ((Test-Path -LiteralPath $atelierSample) -and -not (Test-Path -LiteralPath (Join-Path $atelierSample 'source')) -and $atelierJob -and (Test-Path -LiteralPath (Join-Path $atelierJob.FullName 'photo.jpg'))) {
    $sampleSource = New-Item -ItemType Directory -Path (Join-Path $atelierSample 'source') -Force
    Copy-Item -LiteralPath (Join-Path $atelierJob.FullName 'photo.jpg') -Destination (Join-Path $sampleSource.FullName 'photo.jpg')
    foreach ($number in 1..7) {
        $stage = Join-Path $atelierJob.FullName "stages\$number.jpg"
        if (Test-Path -LiteralPath $stage) { Copy-Item -LiteralPath $stage -Destination (Join-Path $sampleSource.FullName "stage-$number.jpg") }
    }
}

$output = Join-Path $repoRoot ('Builds\HudTour\' + $Name)
if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$log = Join-Path $output 'player.log'
$arguments = @('--hud-tour', ('"' + $output + '"'))
if ($Only) { $arguments += @('--hud-tour-only', $Only) }
$arguments += @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-logFile', ('"' + $log + '"'))

$saved = @{}
foreach ($variable in 'WORKPLACE_STUDIO_DATA', 'WORKPLACE_STUDIO_PROJECTS', 'WORKPLACE_SCENE_ENGINE') { $saved[$variable] = [Environment]::GetEnvironmentVariable($variable, 'Process') }
try {
    [Environment]::SetEnvironmentVariable('WORKPLACE_STUDIO_DATA', $data, 'Process')
    [Environment]::SetEnvironmentVariable('WORKPLACE_STUDIO_PROJECTS', $projects, 'Process')
    [Environment]::SetEnvironmentVariable('WORKPLACE_SCENE_ENGINE', $SceneEngine, 'Process')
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
if (-not $finished) { throw "HUD turu bitmedi (done.txt yok). Günlük: $log" }
Write-Output "HUD turu: $output"
