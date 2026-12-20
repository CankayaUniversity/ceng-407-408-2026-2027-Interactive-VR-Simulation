param(
    [string]$UnityEditor = (Join-Path $env:ProgramFiles 'Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe'),
    # Unity -testFilter: test names separated by ';' or a regular expression over full test names.
    [string]$Filter = 'WorkplaceStudio.Tests'
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'Workspace.ps1')
if (-not (Test-Path -LiteralPath $UnityEditor)) { throw 'Unity Editor 6000.6.7f1 kurulu değil. -UnityEditor ile farklı bir Unity.exe yolu belirtebilirsiniz.' }
if ($env:WORKPLACE_TEST_PIKO_VOICE -eq '1') {
    $sdk = Join-Path (Split-Path -Parent $UnityEditor) 'Data\DotNetSdk\dotnet.exe'
    & $sdk build (Join-Path $repoRoot 'desktop-tools\PikoVoiceHost\PikoVoiceHost.csproj') --configuration Release --output (Join-Path $HostsDir 'PikoVoiceHost')
    if ($LASTEXITCODE -ne 0) { throw 'Piko ses yardımcı programı derlenemedi.' }
}
$results = Join-Path $UnityTestsDir 'editmode-results.xml'
$log = Join-Path $repoRoot 'Logs\desktop-tests.log'
New-Item -ItemType Directory -Path (Split-Path -Parent $results), (Split-Path -Parent $log) -Force | Out-Null
# A report left from an earlier run must not pass for this one.
Remove-Item -LiteralPath $results -ErrorAction SilentlyContinue
# UI focus regression tests need a real panel and graphics device.
$testArguments = @('-batchmode', '-projectPath', ('"' + $repoRoot + '"'), '-runTests', '-testPlatform', 'EditMode', '-testFilter', ('"' + $Filter + '"'), '-testResults', ('"' + $results + '"'), '-logFile', ('"' + $log + '"'))
if ($env:PIKO_TEST_LIVE_CHAT -ne '1') { $testArguments += @('-testCategory', '!LiveGemini') }
$testProcess = Start-Process -FilePath $UnityEditor -ArgumentList $testArguments -WindowStyle Hidden -Wait -PassThru
$report = $null
if (Test-Path -LiteralPath $results) {
    [xml]$report = Get-Content -LiteralPath $results -Raw
    # One line per test: its result and full name; a failure adds the start of its message.
    foreach ($case in $report.SelectNodes('//test-case')) {
        Write-Output ('{0} {1}' -f $case.result, $case.fullname)
        if ($case.result -eq 'Failed' -and $case.failure) {
            $message = ($case.failure.message.InnerText -replace '\s+', ' ').Trim()
            Write-Output ('    ' + $message.Substring(0, [Math]::Min(400, $message.Length)))
        }
    }
}
if ($testProcess.ExitCode -ne 0 -or $null -eq $report) { throw 'Unity testleri başarılı tamamlanmadı. Logs/desktop-tests.log dosyasını inceleyin.' }
if ($report.'test-run'.result -ne 'Passed') { throw 'Unity test raporunda başarısız test var.' }
Write-Output "Unity test raporu: $results"
