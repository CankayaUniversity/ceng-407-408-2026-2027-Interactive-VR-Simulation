# Takes a picture of the home screen over every scene and puts them on one sheet, to check the view the app chose and
# where the title stands (HomeFraming, HomeTitle). It works on a copy of the scenes; the user's data is not touched.
#   .\desktop-tools\Show-HomeScreens.ps1                      every scene of this computer, light theme
#   .\desktop-tools\Show-HomeScreens.ps1 -Match kokpit        only scenes whose folder or id contains "kokpit"
#   .\desktop-tools\Show-HomeScreens.ps1 -Theme dark
#   .\desktop-tools\Show-HomeScreens.ps1 -HomeLine 5          the title line 0..5 (see HomeLines); without it the first one is used
# The app opens and closes once per scene, about 15 s each. Result: Builds\HomeScreens\sheet.png and one picture per scene.
param(
    [string]$Match = '',
    [ValidateSet('light', 'dark')][string]$Theme = 'light',
    [string]$Source = (Join-Path $env:LOCALAPPDATA 'Cengaverler\WorkplaceStudio'),
    [ValidateRange(0, 5)][int]$HomeLine = 0,
    [int]$TimeoutSeconds = 90
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repoRoot 'Builds\WorkplaceStudio-Windows\Dryrun.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "App not found: $exe. Run desktop-tools\Build-Windows.ps1 first." }
if (Get-Process Dryrun -ErrorAction SilentlyContinue) { throw 'Dryrun is open. Close it first.' }

$out = Join-Path $repoRoot 'Builds\HomeScreens'
$data = Join-Path $out 'data'
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $data 'Projects') | Out-Null
$sourceProjects = Join-Path $Source 'Projects'
if (Test-Path -LiteralPath $sourceProjects) { Copy-Item (Join-Path $sourceProjects '*') (Join-Path $data 'Projects') -Recurse -Force }

$catalogue = Get-Content -Raw -Encoding UTF8 (Join-Path $repoRoot 'Assets\_Project\Desktop\Resources\DesktopCatalogue.json') | ConvertFrom-Json
$scenes = @($catalogue.environments | ForEach-Object { [pscustomobject]@{ Name = $_.environmentId; Key = 'team:' + $_.environmentId } })
$scenes += @(Get-ChildItem (Join-Path $data 'Projects') -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'project.json') } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Key = 'folder:' + $_.FullName } })
if ($Match) { $scenes = @($scenes | Where-Object { $_.Name -like "*$Match*" }) }
if (-not $scenes) { throw "No scene matches '$Match'." }

$oldData = $env:WORKPLACE_STUDIO_DATA; $oldProjects = $env:WORKPLACE_STUDIO_PROJECTS
$env:WORKPLACE_STUDIO_DATA = $data; $env:WORKPLACE_STUDIO_PROJECTS = Join-Path $data 'Projects'
$pictures = @()
try {
    foreach ($scene in $scenes) {
        # The home screen shows the most recently opened scene.
        $recent = ConvertTo-Json @(, @{ key = $scene.Key; openedUtc = '2026-01-01T00:00:00Z' }) -Compress
        [IO.File]::WriteAllText((Join-Path $data 'recent.json'), $recent)
        $folder = Join-Path $out ('tour-' + $scene.Name)
        New-Item -ItemType Directory -Force $folder | Out-Null
        $arguments = @('--hud-tour', "`"$folder`"", '--hud-tour-only', 'studio', '--theme', $Theme, '--home-line', $HomeLine, '-logFile', "`"$(Join-Path $folder 'player.log')`"",
            '-screen-width', 1920, '-screen-height', 1080, '-screen-fullscreen', 0)
        $app = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
        $shot = Join-Path $folder 'studio-00-descent.png'; $next = Join-Path $folder 'studio-01-home.png'
        $until = (Get-Date).AddSeconds($TimeoutSeconds)
        while (-not (Test-Path -LiteralPath $next) -and -not $app.HasExited -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 500 }
        Start-Sleep -Seconds 1
        if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
        if (Test-Path -LiteralPath $next) { $pictures += [pscustomobject]@{ Name = $scene.Name; First = $shot; Second = $next }; Write-Host "ok      $($scene.Name)" }
        else { Write-Host "MISSING $($scene.Name)  (see $folder\player.log)" }
    }
}
finally { $env:WORKPLACE_STUDIO_DATA = $oldData; $env:WORKPLACE_STUDIO_PROJECTS = $oldProjects }
if (-not $pictures) { throw 'No picture was taken.' }

# The sheet: for each scene the opening view and the first stop of the tour.
Add-Type -AssemblyName System.Drawing
$w = 800; $h = 450; $bar = 28
$sheet = New-Object Drawing.Bitmap (2 * $w), ($pictures.Count * ($h + $bar))
$g = [Drawing.Graphics]::FromImage($sheet); $g.Clear([Drawing.Color]::FromArgb(24, 26, 31)); $g.InterpolationMode = 'HighQualityBicubic'
$font = New-Object Drawing.Font 'Segoe UI', 11
for ($i = 0; $i -lt $pictures.Count; $i++) {
    $y = $i * ($h + $bar)
    $g.DrawString($pictures[$i].Name, $font, [Drawing.Brushes]::White, 8, ($y + 4))
    $x = 0
    foreach ($file in $pictures[$i].First, $pictures[$i].Second) {
        if (Test-Path -LiteralPath $file) { $image = [Drawing.Image]::FromFile($file); $g.DrawImage($image, $x, ($y + $bar), $w, $h); $image.Dispose() }
        $x += $w
    }
}
$file = Join-Path $out 'sheet.png'; $sheet.Save($file); $g.Dispose(); $sheet.Dispose()
Write-Host "Sheet: $file"
