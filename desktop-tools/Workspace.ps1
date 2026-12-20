function Get-WorkspaceLookup {
    param([Parameter(Mandatory = $true)][string]$Start)

    $wsEnv = [Environment]::GetEnvironmentVariable('BITIRME_WORKSPACE', 'Process')
    $workspace = $null
    $rule = 'none'

    if (-not [string]::IsNullOrWhiteSpace($wsEnv)) {
        $workspace = [IO.Path]::GetFullPath($wsEnv.Trim())
        $rule = 'env'
    } else {
        $dir = New-Object IO.DirectoryInfo ([IO.Path]::GetFullPath($Start))
        while ($null -ne $dir) {
            if (Test-Path -LiteralPath (Join-Path $dir.FullName '.bitirme-workspace') -PathType Leaf) {
                $workspace = $dir.FullName
                $rule = 'marker'
                break
            }
            $nested = Join-Path $dir.FullName 'workspace'
            if (Test-Path -LiteralPath (Join-Path $nested '.bitirme-workspace') -PathType Leaf) {
                $workspace = $nested
                $rule = 'marker'
                break
            }
            $dir = $dir.Parent
        }
    }

    $dataEnv = [Environment]::GetEnvironmentVariable('WORKPLACE_STUDIO_DATA', 'Process')
    if (-not [string]::IsNullOrWhiteSpace($dataEnv)) {
        $studioData = [IO.Path]::GetFullPath($dataEnv.Trim())
    } elseif ($null -ne $workspace) {
        $studioData = Join-Path $workspace 'studio'
    } else {
        $studioData = Join-Path $env:LOCALAPPDATA 'Cengaverler\WorkplaceStudio'
    }

    $projectsEnv = [Environment]::GetEnvironmentVariable('WORKPLACE_STUDIO_PROJECTS', 'Process')
    if (-not [string]::IsNullOrWhiteSpace($projectsEnv)) {
        $studioProjects = [IO.Path]::GetFullPath($projectsEnv.Trim())
    } else {
        $studioProjects = Join-Path $studioData 'Projects'
    }

    [pscustomobject]@{
        Workspace      = $workspace
        Rule           = $rule
        StudioData     = $studioData
        StudioProjects = $studioProjects
    }
}

$_wsRepoRoot = Split-Path -Parent $PSScriptRoot
$_wsLookup = Get-WorkspaceLookup -Start $_wsRepoRoot

$Workspace      = $_wsLookup.Workspace
$WorkspaceRule  = $_wsLookup.Rule
$StudioData     = $_wsLookup.StudioData
$StudioProjects = $_wsLookup.StudioProjects

if ($null -ne $Workspace) {
    $BuildsDir      = Join-Path $Workspace 'builds'
    $HostsDir       = Join-Path $BuildsDir 'hosts'
    $LauncherDir    = $BuildsDir
    $TestResultsDir = Join-Path $Workspace 'test-results'
    $UnityTestsDir  = Join-Path $TestResultsDir 'unity'
    $CoreTestsDir   = Join-Path $TestResultsDir 'desktop-core'
    $HudTourDir     = Join-Path $TestResultsDir 'hud-tour'
    $HudTourDataDir = Join-Path $TestResultsDir 'hud-tour-data'
    $HomeScreensDir = Join-Path $TestResultsDir 'home-screens'
    $ToolsDir       = Join-Path $Workspace 'tools'
    Write-Host "Workspace: $Workspace (rule $WorkspaceRule)"
} else {
    $BuildsDir      = Join-Path $_wsRepoRoot 'Builds'
    $HostsDir       = $BuildsDir
    $LauncherDir    = $_wsRepoRoot
    $TestResultsDir = $BuildsDir
    $UnityTestsDir  = Join-Path $BuildsDir 'DesktopTests'
    $CoreTestsDir   = Join-Path $BuildsDir 'DesktopCoreTests'
    $HudTourDir     = Join-Path $BuildsDir 'HudTour'
    $HudTourDataDir = Join-Path $BuildsDir 'HudTourData'
    $HomeScreensDir = Join-Path $BuildsDir 'HomeScreens'
    $ToolsDir       = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $_wsRepoRoot) '.tools'))
    Write-Host 'Workspace: none, current locations'
}

Remove-Variable _wsRepoRoot, _wsLookup -ErrorAction SilentlyContinue
