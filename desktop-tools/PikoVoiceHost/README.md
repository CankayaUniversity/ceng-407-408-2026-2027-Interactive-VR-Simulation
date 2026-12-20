# PikoVoiceHost

## Overview
A .NET Framework 4.8 text-to-speech helper for Piko. It uses the Kokoro v1.0 voice
(`af_heart`, sid 3) through sherpa-onnx when a `PikoVoice/` folder ships next to it.
Otherwise it falls back to an installed English Windows SAPI voice. It returns 16-bit
mono WAV bytes. `../Get-PikoVoice.ps1` downloads the voice files.

## Interface
- One-shot mode: read one base64 UTF-8 line from stdin and write the WAV bytes to stdout. Exit 0 on success, 1 on error (`Program.cs:25-50`).
- Preview mode: `PikoVoiceHost.exe --wav <file> <text...>` writes a WAV file (`Program.cs:30-40`).
- Server mode: `PikoVoiceHost.exe --serve`. For each base64 stdin line it writes a 4-byte little-endian length, then the WAV; length 0 means nothing could be spoken. End of stdin stops the server (`Program.cs:63-87`).
- `Program.Wav(byte[] pcm, int rate)` (`Program.cs:119`): 44-byte RIFF header plus PCM.
- `KokoroVoice.Find()` (`KokoroVoice.cs:26`), `LoadEngine()`, `UnloadEngine()`, `Speak(text)`.
- `KokoroEngine` (`KokoroEngine.cs:12`): P/Invoke wrapper over `sherpa-onnx-c-api.dll` (`SherpaOnnxCreateOfflineTts`, `...GenerateWithConfig`, etc.). Its structs mirror sherpa-onnx v2.0.3 `c-api.h` field for field (`KokoroEngine.cs`).
- References `System.Speech` (`PikoVoiceHost.csproj:9`).

## Invariants
- The voice folder is `<exe dir>/PikoVoice` or `<exe dir>/../PikoVoice`. It must contain `sherpa-onnx-offline-tts.exe` and `kokoro/model.onnx` or `kokoro/model.int8.onnx` (`KokoroVoice.cs:15-18`, `:26-35`).
- The cache key is the SHA-256 of `kokoro-v1.0|<modelFile>|af_heart|1|<text>`. Changing the model or voice must change `CacheVersion` (`KokoroVoice.cs:23-24`, `:51-53`).
- A cached clip counts only if it is larger than 44 bytes. The cache keeps the newest 400 WAV files (`KokoroVoice.cs:16`, `:55`, `:125-129`).
- The sherpa-onnx CLI is killed after 60 s (`KokoroVoice.cs:108-112`). Leading `-` and spaces are stripped from the text so it is not read as an option (`:89`).
- If Kokoro fails, it falls back to the Windows voice. If no enabled English voice exists, it throws (`Program.cs:52-61`, `:103`).
- `KokoroEngine` paths are passed as ANSI strings (system code page) (`KokoroEngine.cs`, `Ansi`).

## Side Effects
`<cache>` = `%WORKPLACE_STUDIO_DATA%/PikoVoice/`, falling back to `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/PikoVoice/` when `WORKPLACE_STUDIO_DATA` is unset (`KokoroVoice.cs:50-52`).
- WRITE: desktop-tools/PikoVoiceHost/Program.cs:40 | preview WAV | path given by `--wav <file>`
- WRITE: desktop-tools/PikoVoiceHost/KokoroVoice.cs:53 | creates the voice-clip cache folder | `<cache>`
- WRITE: desktop-tools/PikoVoiceHost/KokoroVoice.cs:71 | engine-rendered WAV, written as `<sha>.wav.<guid>.tmp` and then copied to `<sha>.wav` | `<cache><sha256>.wav`
- WRITE: desktop-tools/PikoVoiceHost/KokoroVoice.cs:78 | sherpa-onnx CLI `--output-filename` temp WAV | `<cache><sha>.<guid>.tmp`
- WRITE: desktop-tools/PikoVoiceHost/KokoroVoice.cs:121 | copies the CLI output to the cache | `<cache><sha256>.wav`
- WRITE: desktop-tools/PikoVoiceHost/KokoroVoice.cs:60 | touches the last-write time of a cache hit (LRU) | `<cache><sha256>.wav`
- DELETE: `KokoroVoice.cs:73` and `:125` delete the temp files; `KokoroVoice.cs:130-131` deletes cached WAVs beyond the newest 400 in `<cache>`.
- Environment read: `WORKPLACE_STUDIO_DATA` (`KokoroVoice.cs:50`).
- Process launch: `<PikoVoice>/sherpa-onnx-offline-tts.exe` with Kokoro model arguments, working directory = voice folder (`KokoroVoice.cs:91-102`).
- Native load: `LoadLibraryEx(<PikoVoice>/sherpa-onnx-c-api.dll)` with altered search path, so `onnxruntime.dll` resolves from the voice folder (`KokoroEngine.cs`).
- Windows SAPI synthesis to an in-memory stream (`Program.cs:94-117`).
- stdout carries binary WAV data; diagnostics go to stderr.

## Verification
- Run: `dotnet build desktop-tools/PikoVoiceHost/PikoVoiceHost.csproj -c Release`
- Unity tests build it into `$HostsDir/PikoVoiceHost` (`<workspace>\builds\hosts\PikoVoiceHost` or `Builds\PikoVoiceHost`) when `WORKPLACE_TEST_PIKO_VOICE=1` (`../Test-Unity.ps1:10-14`).
