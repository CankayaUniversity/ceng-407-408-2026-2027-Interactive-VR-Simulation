# WorkplaceStudio.Desktop.Editor

## Overview
Editor-only tooling for the Dryrun Windows desktop app (`WorkplaceStudio.Desktop.Editor.asmdef`,
`includePlatforms: ["Editor"]`, references `WorkplaceStudio.Core` and `WorkplaceStudio.Desktop`).
`DesktopBuild` copies the verified GLB content into StreamingAssets, opens the desktop scene, and builds
the standalone Windows player together with its helper programs (HotspotVideoHost, PikoVoiceHost) and
Piko's offline voice files.

## Interface
- `DesktopBuild.OpenScene()`: menu `Dryrun/Open Desktop Application Scene` (`DesktopBuild.cs`).
- `DesktopBuild.PrepareContent()`: copies every catalogue model and `piko.glb` into StreamingAssets (`DesktopBuild.cs`).
- `DesktopBuild.BuildWindows()`: menu `Dryrun/Build Windows Application`; batch-mode arguments `-workplaceOutputFolder <name-or-full-path>` (default `WorkplaceStudio-Windows`, built under `<root>\Builds\`) and `-workplaceHostsFolder <path>` (default `<root>\Builds\`), builds `Dryrun.exe`, sets `PlayerSettings.productName = "Dryrun"` and Standalone `IconKind.Application` icons from `Editor/Icons/dryrun-{256,128,64,48,32,16}.png` (`DesktopBuild.cs`).
- Scene built: `Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity` (`DesktopBuild.cs:19`).
- Content catalogue read: `Assets/_Project/Desktop/Resources/DesktopCatalogue.json` (`DesktopBuild.cs:37`).

## Invariants
- Every source GLB is verified against its SHA-256 (`GlbFiles.Verify`) before copying; an existing non-generated target is verified instead of overwritten (`DesktopBuild.cs:54-61`). Only models under `desktop-content/` are refreshed in place (`DesktopBuild.cs:45`, `:58`).
- `piko.glb` must hash to `fd2338c12af77d767f769fdf0c06beba1b3279df78ceb6c36dbda2c5f82383ac` (`DesktopBuild.cs:50-51`).
- `BuildWindows` requires Windows build support and the scripting defines `GLTFAST_KEEP_MESH_DATA` and `GLTFAST_SAFE` (`DesktopBuild.cs:67-71`).
- The output folder name (or the last path segment when `-workplaceOutputFolder` is rooted) must match `\A[A-Za-z0-9_-]+\z` (`DesktopBuild.cs:76-80`).
- Render pipeline, quality pipeline, player settings (product/company name, window settings, and Standalone `IconKind.Application` icons) and always-included shaders are changed only for the build and restored in `finally` (`DesktopBuild.cs`).
- Only one Kokoro model file ships: the other variant is deleted from the output (`DesktopBuild.cs:202-204`).

## Side Effects
`<root>` = the Unity project root (`Directory.GetParent(Application.dataPath)`).
StreamingAssets = `<root>\Assets\StreamingAssets`.

- WRITE: `DesktopBuild.cs:57` | creates the target folder for each copied GLB | `<root>\Assets\StreamingAssets\WorkplaceStudio\<dir of project.modelFile>\`
- WRITE: `DesktopBuild.cs:58` | overwrites a generated (`desktop-content/`) model | `<root>\Assets\StreamingAssets\WorkplaceStudio\<project.modelFile>` (source `<root>\desktop-content\...`)
- WRITE: `DesktopBuild.cs:60` | copies a catalogue model that is not there yet | `<root>\Assets\StreamingAssets\WorkplaceStudio\<project.modelFile>` (source `<root>\desktop-content\...` or `<root>\web-editor\public\...`)
- WRITE: `DesktopBuild.cs:50-51` | copies Piko's model (through `CopyVerified`) | `<root>\Assets\StreamingAssets\WorkplaceStudio\guides\piko.glb` (source `<root>\web-editor\public\guides\piko\piko.glb`)
- WRITE: `DesktopBuild.cs:52` | `AssetDatabase.Refresh` imports the new files and creates their `.meta` files | `<root>\Assets\StreamingAssets\WorkplaceStudio\...`
- WRITE: `DesktopBuild.cs:28` | `OpenScene` builds PikoVoiceHost (Windows editor only) through `BuildHost` | `<root>\Builds\PikoVoiceHost\`
- WRITE: `DesktopBuild.cs:81-83` | creates the player output folder | `<outputDirectory>` (`<root>\Builds\<outputFolder>\` by default, or full path given to `-workplaceOutputFolder`)
- WRITE: `DesktopBuild.cs:84-90`, `:226-232` | `dotnet build ... --output` of the helper projects | `<hostsFolder>\HotspotVideoHost\`, `<hostsFolder>\PikoVoiceHost\` (`<root>\Builds\...` unless `-workplaceHostsFolder` is set; plus MSBuild `obj\` under `<root>\desktop-tools\<name>\`)
- WRITE: `DesktopBuild.cs:106`, `:114`, `:135` | appends always-included shaders and saves | `<root>\ProjectSettings\GraphicsSettings.asset` (restored and saved again at `:163-165`)
- WRITE: `DesktopBuild.cs` | temporary render pipeline, product/company name, Standalone application icons (`PlayerSettings.SetIcons`), window mode and size; saved by `AssetDatabase.SaveAssets` | `<root>\ProjectSettings\GraphicsSettings.asset`, `QualitySettings.asset`, `ProjectSettings.asset` (restored in `finally`)
- WRITE: `DesktopBuild.cs` | sets `TextureImporter.isReadable = true` and `textureCompression = Uncompressed` (when differing) and reimports | `<root>\Assets\_Project\Desktop\Editor\Icons\dryrun-{256,128,64,48,32,16}.png`
- WRITE: `DesktopBuild.cs:126` | creates the clear-plastic shader-variant material if it is missing | `<root>\Assets\_Project\Desktop\Resources\ClearPlasticVariant.mat`
- WRITE: `DesktopBuild.cs:133`, `:135` | resets and saves the existing clear-plastic material | `<root>\Assets\_Project\Desktop\Resources\ClearPlasticVariant.mat`
- WRITE: `DesktopBuild.cs` | `BuildPipeline.BuildPlayer` (StandaloneWindows64) | `<outputDirectory>\Dryrun.exe` and the player's data folders
- WRITE: `DesktopBuild.cs:154-155` | copies the HotspotVideoHost build tree | `<outputDirectory>\HotspotVideoHost\...`
- WRITE: `DesktopBuild.cs:158` | copies `PikoVoiceHost.exe` and `PikoVoiceHost.exe.config` | `<outputDirectory>\`
- WRITE: `DesktopBuild.cs:198`, `:202` | copies sherpa-onnx binaries (`sherpa-onnx-offline-tts.exe`, `onnxruntime.dll`, `onnxruntime_providers_shared.dll`, `sherpa-onnx-c-api.dll`) when newer or a different size | `<outputDirectory>\PikoVoice\` (source `%WORKPLACE_PIKO_VOICE_SOURCE%` or `..\.tools\sherpa-onnx\sherpa-onnx-*-win-x64-shared-MT-Release\{bin,lib}`)
- WRITE: `DesktopBuild.cs:208-209` | copies the Kokoro model (`model.onnx` or `model.int8.onnx`), `voices.bin`, `tokens.txt`, `lexicon-us-en.txt`, `LICENSE` | `<outputDirectory>\PikoVoice\kokoro\`
- WRITE: `DesktopBuild.cs:212` | deletes the model variant that is not shipped | `<outputDirectory>\PikoVoice\kokoro\model.onnx` or `model.int8.onnx`
- WRITE: `DesktopBuild.cs:213-215` | copies `espeak-ng-data` and `dict` trees | `<outputDirectory>\PikoVoice\kokoro\{espeak-ng-data,dict}\...`
- WRITE: `DesktopBuild.cs:216` | voice licence note | `<outputDirectory>\PikoVoice\README.txt`
- WRITE: `DesktopBuild.cs:160` | usage note for the build | `<outputDirectory>\README.txt`
- Process launch: Unity's bundled `<EditorContents>\DotNetSdk\dotnet.exe build "<root>\desktop-tools\<name>\<name>.csproj" --configuration Release --output "<hostsFolder>\<name>"`, hidden window, output captured (`DesktopBuild.cs:221-238`).
- Scene: `OpenScene` may prompt to save modified scenes, then opens `WorkplaceDesktop.unity` (`DesktopBuild.cs:25`, `:31`).
- Environment reads: `WORKPLACE_PIKO_VOICE_SOURCE` (`DesktopBuild.cs:182`); command-line `-workplaceOutputFolder`, `-workplaceHostsFolder` (`DesktopBuild.cs:74-75`, `:84-85`).
- Logging: `Debug.Log` / `Debug.LogWarning` to the Unity Editor log (`DesktopBuild.cs:29`, `:32`, `:154`, `:185`).
- No network, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests)
- Core logic used here (`GlbFiles`, `LocalPaths`, `TrainingValidation`): `powershell -File desktop-tools/Test-Core.ps1`
