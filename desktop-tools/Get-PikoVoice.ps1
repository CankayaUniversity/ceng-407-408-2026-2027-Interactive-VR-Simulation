# Downloads Piko's natural voice (Kokoro v1.0 run by sherpa-onnx, both Apache 2.0) to ..\.tools\sherpa-onnx.
# The Windows build copies it into the application's PikoVoice folder. About 365 MB; needs Python 3 to unpack.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$target = Join-Path (Split-Path -Parent $repoRoot) '.tools\sherpa-onnx'
New-Item -ItemType Directory -Force $target | Out-Null
$files = [ordered]@{
    'sherpa-onnx-v2.0.3-win-x64-shared-MT-Release.tar.bz2' = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.3/sherpa-onnx-v2.0.3-win-x64-shared-MT-Release.tar.bz2'
    # The full-quality model; kokoro-int8-multi-lang-v1_0 (126 MB) also works, with a slightly rougher voice.
    'kokoro-multi-lang-v1_0.tar.bz2' = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/kokoro-multi-lang-v1_0.tar.bz2'
}
$ProgressPreference = 'SilentlyContinue'
foreach ($name in $files.Keys) {
    $archive = Join-Path $target $name
    if (-not (Test-Path $archive)) { Write-Host "Downloading $name"; Invoke-WebRequest $files[$name] -OutFile $archive -UseBasicParsing }
    # Windows tar cannot read .bz2; Python's tarfile can.
    python -c "import sys, tarfile; tarfile.open(sys.argv[1], 'r:bz2').extractall(sys.argv[2], filter='data')" $archive $target
    if ($LASTEXITCODE -ne 0) { throw "Could not unpack $name (Python 3 is required)." }
}
Write-Host "Piko's voice is ready in $target. Build the Windows application to include it."
