param([string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Workspace.ps1')
& dotnet run --project (Join-Path $ProjectRoot 'desktop-tests\DesktopCoreTests.csproj') -- $ProjectRoot $CoreTestsDir
if ($LASTEXITCODE -ne 0) { throw 'Masaüstü çekirdek testleri başarısız.' }
