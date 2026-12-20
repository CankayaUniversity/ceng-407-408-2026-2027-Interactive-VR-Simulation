$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Workspace.ps1') 6>$null

function Normalize-PathValue($Value) {
    if ($null -eq $Value) { return $null }
    return [IO.Path]::GetFullPath(([string]$Value -replace '/', '\')).TrimEnd('\')
}

function Paths-Equal($Actual, $Expected) {
    $a = Normalize-PathValue $Actual
    $e = Normalize-PathValue $Expected
    if ($null -eq $a -and $null -eq $e) { return $true }
    if ($null -eq $a -or $null -eq $e) { return $false }
    return [string]::Equals($a, $e, [StringComparison]::OrdinalIgnoreCase)
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$fixturePath = Join-Path $repoRoot 'desktop-tests\workspace-lookup-cases.json'
$fixture = Get-Content -LiteralPath $fixturePath -Raw -Encoding UTF8 | ConvertFrom-Json
$defaultData = Join-Path $env:LOCALAPPDATA 'Cengaverler\WorkplaceStudio'
$envNames = @('BITIRME_WORKSPACE', 'WORKPLACE_STUDIO_DATA', 'WORKPLACE_STUDIO_PROJECTS')

$saved = @{}
foreach ($name in $envNames) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

$failed = 0
try {
    foreach ($case in $fixture.cases) {
        $tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('ws-lookup-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
        try {
            foreach ($name in $envNames) {
                [Environment]::SetEnvironmentVariable($name, $null, 'Process')
            }

            foreach ($entry in $case.tree) {
                $rel = ($entry -replace '/', '\').TrimEnd('\')
                $full = Join-Path $tempRoot $rel
                if ($entry.EndsWith('/')) {
                    New-Item -ItemType Directory -Path $full -Force | Out-Null
                } else {
                    New-Item -ItemType Directory -Path (Split-Path -Parent $full) -Force | Out-Null
                    [IO.File]::WriteAllText($full, '')
                }
            }

            foreach ($prop in $case.env.PSObject.Properties) {
                $val = $prop.Value.Replace('{root}', $tempRoot).Replace('{default}', $defaultData)
                [Environment]::SetEnvironmentVariable($prop.Name, $val, 'Process')
            }

            $start = $case.start.Replace('{root}', $tempRoot).Replace('{default}', $defaultData)
            $actual = Get-WorkspaceLookup -Start $start

            $expWs = if ($null -ne $case.expect.workspace) { $case.expect.workspace.Replace('{root}', $tempRoot).Replace('{default}', $defaultData) } else { $null }
            $expData = $case.expect.studioData.Replace('{root}', $tempRoot).Replace('{default}', $defaultData)
            $expProj = $case.expect.studioProjects.Replace('{root}', $tempRoot).Replace('{default}', $defaultData)
            $expRule = $case.expect.rule

            $errors = @()
            if (-not (Paths-Equal $actual.Workspace $expWs)) { $errors += "workspace: expected '$expWs', got '$($actual.Workspace)'" }
            if (-not (Paths-Equal $actual.StudioData $expData)) { $errors += "studioData: expected '$expData', got '$($actual.StudioData)'" }
            if (-not (Paths-Equal $actual.StudioProjects $expProj)) { $errors += "studioProjects: expected '$expProj', got '$($actual.StudioProjects)'" }
            if ($actual.Rule -cne $expRule) { $errors += "rule: expected '$expRule', got '$($actual.Rule)'" }

            if ($errors.Count -eq 0) {
                Write-Output "PASS $($case.name)"
            } else {
                $failed++
                Write-Output "FAIL $($case.name): $($errors -join '; ')"
            }
        }
        finally {
            if (Test-Path -LiteralPath $tempRoot) {
                Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }
}
finally {
    foreach ($name in $envNames) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
}

if ($failed -gt 0) { exit 1 }
