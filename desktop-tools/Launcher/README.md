# Launcher (WorkplaceStudio_EnSonSurum)

## Overview
A .NET Framework 4.8 WinForms launcher that opens the newest Dryrun Windows
build found under `Builds/` (or the exe's own folder when `repo-path.txt` is present). If project sources changed after that build, it offers to
rebuild first by running `desktop-tools/Build-Windows.ps1`. Messages are in Turkish.
`../Build-Launcher.ps1` compiles it and copies the exe to `$LauncherDir` (`<workspace>\builds\` or the repository root).

## Interface
- Executable `WorkplaceStudio_EnSonSurum.exe` (`WorkplaceStudioLauncher.csproj:8`), `net48`, x64, `TreatWarningsAsErrors`.
- `Program.Main(string[] args)` (`Program.cs:25`). Flags: `--no-build` (never offer a build, `:31`) and `--dry-run` (print `root=`, `builds=`, `latest=`, `changed=`, `stale=`, `canBuild=`, `problem=` and exit 0, `:50-58`). Exit code 0 on success or cancel, 1 on error.
- `BuildForm` (`Program.cs:256`): modal progress window that runs the build process and collects stderr.

## Invariants
- Project root is read from `repo-path.txt` beside the exe (must contain `Assets\_Project`), else the first ancestor of the exe folder that contains `Assets/_Project` or `Builds` (`Program.cs:33-34`, `:96-114`).
- Builds folder is the exe's own folder when `repo-path.txt` is present, else `<root>\Builds` (`Program.cs:41-43`). A build counts only if `<buildsDir>/<dir>/Dryrun.exe` sits next to `Dryrun_Data/`. The newest is chosen by the latest write time of the exe, `Managed/*.dll`, `boot.config` and `README.txt` (`Program.cs:117-145`).
- "Stale" means the newest file in `Assets/_Project`, `desktop-content`, `desktop-tools/HotspotVideoHost`, `desktop-tools/PikoVoiceHost`, `Packages/manifest.json`, `desktop-tools/Build-Windows.ps1` or `desktop-tools/Prepare-DesktopContent.ps1` is newer than the build. Only the extensions in `SourceExtensions` count; paths with `\Tests\`, `\Source~\`, `\bin\` or `\obj\` are skipped (`Program.cs`, `SourceExtensions` and `Scan`).
- A build is offered only if `Build-Windows.ps1` exists, Unity `6000.6.7f1` exists at `%ProgramFiles%\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe`, and `Temp/UnityLockfile` is not locked by an open Editor (`Program.cs:20`, `:176-192`).
- It will not build while a `Dryrun` process runs from the output folder (`Program.cs`).

## Side Effects
- Launches `powershell.exe -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1 -OutputFolder WorkplaceStudio-Windows-Latest` with the working directory set to the repo root (`Program.cs:213-226`, `:294`). This produces `WorkplaceStudio-Windows-Latest/` in `<buildsDirectory>` (`<exe folder>` or `<root>\Builds\`) and `Logs/desktop-build.log` (see [../README.md](../README.md)).
- Launches the chosen `Dryrun.exe` via the shell (`Program.cs`).
- Reads optional `repo-path.txt` beside the exe (`Program.cs:96-108`). Opens `Temp/UnityLockfile` with `FileShare.None` only to probe for a lock; it writes nothing (`Program.cs:187-191`).
- Enumerates `Dryrun` processes and reads their main-module paths (`Program.cs`).
- Recursively scans the source folders listed above (file metadata only).
- No direct file writes.

## Verification
- Run: `dotnet build desktop-tools/Launcher/WorkplaceStudioLauncher.csproj -c Release` (or `powershell -File desktop-tools/Build-Launcher.ps1`).
- Run: `WorkplaceStudio_EnSonSurum.exe --dry-run` for a read-only decision report.
