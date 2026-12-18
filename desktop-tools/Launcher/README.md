# Launcher (WorkplaceStudio_EnSonSurum)

## Overview
A .NET Framework 4.8 WinForms launcher that opens the newest Workplace Studio Windows
build found under `Builds/`. If project sources changed after that build, it offers to
rebuild first by running `desktop-tools/Build-Windows.ps1`. Messages are in Turkish.
`../Build-Launcher.ps1` compiles it and copies the exe to the repository root.

## Interface
- Executable `WorkplaceStudio_EnSonSurum.exe` (`WorkplaceStudioLauncher.csproj:8`), `net48`, x64, `TreatWarningsAsErrors`.
- `Program.Main(string[] args)` (`Program.cs:24`). Flags: `--no-build` (never offer a build, `:30`) and `--dry-run` (print `root=`, `latest=`, `changed=`, `stale=`, `canBuild=`, `problem=` and exit 0, `:44-52`). Exit code 0 on success or cancel, 1 on error.
- `BuildForm` (`Program.cs:236`): modal progress window that runs the build process and collects stderr.

## Invariants
- Project root is the first ancestor of the exe folder that contains `Assets/_Project` or `Builds` (`Program.cs:89-95`).
- A build counts only if `Builds/<dir>/WorkplaceStudio.exe` sits next to `WorkplaceStudio_Data/`. The newest is chosen by the latest write time of the exe, `Managed/*.dll`, `boot.config` and `README.txt` (`Program.cs:98-126`).
- "Stale" means the newest file in `Assets/_Project`, `desktop-content`, `desktop-tools/HotspotVideoHost`, `desktop-tools/PikoVoiceHost`, `Packages/manifest.json`, `desktop-tools/Build-Windows.ps1` or `desktop-tools/Prepare-DesktopContent.ps1` is newer than the build. Only the extensions in `SourceExtensions` count; paths with `\Tests\`, `\Source~\`, `\bin\` or `\obj\` are skipped (`Program.cs:20-21`, `:129-155`).
- A build is offered only if `Build-Windows.ps1` exists, Unity `6000.6.7f1` exists at the hard-coded default path, and `Temp/UnityLockfile` is not locked by an open Editor (`Program.cs:19`, `:157-173`).
- It will not build while a `WorkplaceStudio` process runs from the output folder (`Program.cs:196-198`, `:217-230`).

## Side Effects
- Launches `powershell.exe -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1 -OutputFolder WorkplaceStudio-Windows-Latest` with the working directory set to the repo root (`Program.cs:200-206`, `:274`). This produces `Builds/WorkplaceStudio-Windows-Latest/` and `Logs/desktop-build.log` (see [../README.md](../README.md)).
- Launches the chosen `WorkplaceStudio.exe` via the shell (`Program.cs:79`).
- Opens `Temp/UnityLockfile` with `FileShare.None` only to probe for a lock; it writes nothing (`Program.cs:168-172`).
- Enumerates `WorkplaceStudio` processes and reads their main-module paths (`Program.cs:219-224`).
- Recursively scans the source folders listed above (file metadata only).
- No direct file writes.

## Verification
- Run: `dotnet build desktop-tools/Launcher/WorkplaceStudioLauncher.csproj -c Release` (or `powershell -File desktop-tools/Build-Launcher.ps1`).
- Run: `WorkplaceStudio_EnSonSurum.exe --dry-run` for a read-only decision report.
