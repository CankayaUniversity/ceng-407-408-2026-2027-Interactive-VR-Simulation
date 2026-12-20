# Downloads the two programs that build a room from a phone video: COLMAP 4.2.1 (BSD) and Brush 0.3.0 (Apache 2.0).
# They go to $ToolsDir\colmap and $ToolsDir\brush; every archive is checked against a fixed SHA-256 first.
# Both addresses and hashes are the ones GitHub lists for these releases (checked on 2026-12-20).
# Without internet: put the same-named archives into $ToolsDir\dl first; the script uses what is already there.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Workspace.ps1')
$downloads = Join-Path $ToolsDir 'dl'
New-Item -ItemType Directory -Force $downloads | Out-Null
$tools = @(
    @{ Folder = 'colmap'; Archive = 'colmap-x64-windows-nocuda.zip'
       Url = 'https://github.com/colmap/colmap/releases/download/4.2.1/colmap-x64-windows-nocuda.zip'
       Sha256 = 'c493d88cb4a43f21afba42cb55bf786e5434a0420e73db0ba1454c5d8b3686ae'; Exe = 'bin\colmap.exe' },
    @{ Folder = 'brush'; Archive = 'brush-app-x86_64-pc-windows-msvc.zip'
       Url = 'https://github.com/ArthurBrussee/brush/releases/download/v0.3.0/brush-app-x86_64-pc-windows-msvc.zip'
       Sha256 = 'b68e3e9cf052d51bf3ee30776fa5a364de7f2ba13b58443128ff797bb7bcfcd6'; Exe = 'brush_app.exe' }
)
$ProgressPreference = 'SilentlyContinue'
foreach ($tool in $tools) {
    $target = Join-Path $ToolsDir $tool.Folder
    if (Test-Path (Join-Path $target $tool.Exe)) { Write-Host "$($tool.Folder) is already installed."; continue }
    $archive = Join-Path $downloads $tool.Archive
    if (-not (Test-Path $archive)) { Write-Host "Downloading $($tool.Archive)"; Invoke-WebRequest $tool.Url -OutFile $archive -UseBasicParsing }
    $hash = (Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $tool.Sha256) { Remove-Item $archive; throw "$($tool.Archive) does not match its SHA-256 ($hash). It was deleted; nothing was installed." }
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Expand-Archive $archive -DestinationPath $target
    if (-not (Test-Path (Join-Path $target $tool.Exe))) { throw "$($tool.Folder) unpacked without $($tool.Exe)." }
}
Write-Host "COLMAP and Brush are ready in $ToolsDir."
