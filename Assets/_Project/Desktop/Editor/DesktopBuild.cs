#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop.Editor
{
    public static class DesktopBuild
    {
        const string ScenePath = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";
        const string DefaultOutputFolder = "WorkplaceStudio-Windows";

        [MenuItem("Dryrun/Open Desktop Application Scene")]
        public static void OpenScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PrepareContent();
#if UNITY_EDITOR_WIN
            try { BuildHost(Directory.GetParent(Application.dataPath).FullName, "PikoVoiceHost"); }
            catch (Exception error) { Debug.LogWarning("Could not prepare Piko's practice voice: " + error.Message); }
#endif
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("Desktop scene ready. Enter Play mode to open Dryrun.");
        }

        public static void PrepareContent()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Desktop/Resources/DesktopCatalogue.json");
            if (text == null) throw new InvalidDataException("Desktop content catalogue is missing.");
            var catalogue = TrainingJson.Read<Catalogue>(text.text);
            var root = Directory.GetParent(Application.dataPath).FullName;
            var contentRoot = Path.Combine(Application.streamingAssetsPath, "WorkplaceStudio");
            foreach (var project in catalogue.environments)
            {
                TrainingValidation.Project(project);
                bool native = project.editor.modelUrl.StartsWith("desktop-content/", StringComparison.Ordinal);
                var source = native ? LocalPaths.Resolve(root, project.editor.modelUrl) : LocalPaths.Resolve(Path.Combine(root, "web-editor", "public"), project.editor.modelUrl.TrimStart('/'));
                var target = LocalPaths.Resolve(contentRoot, project.modelFile);
                CopyVerified(source, target, project.modelSha256, native);
            }
            CopyVerified(Path.Combine(root, "web-editor", "public", "guides", "piko", "piko.glb"),
                Path.Combine(contentRoot, "guides", "piko.glb"), "fd2338c12af77d767f769fdf0c06beba1b3279df78ceb6c36dbda2c5f82383ac");
            AssetDatabase.Refresh();
        }
        static void CopyVerified(string source, string target, string expected, bool refreshGenerated = false)
        {
            GlbFiles.Verify(source, expected);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (File.Exists(target) && refreshGenerated) File.Copy(source, target, true);
            else if (File.Exists(target)) GlbFiles.Verify(target, expected);
            else File.Copy(source, target);
        }

        [MenuItem("Dryrun/Build Windows Application")]
        public static void BuildWindows()
        {
            PrepareContent();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                throw new InvalidOperationException("Unity Windows build support is not installed.");
            var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone);
            if (!defines.Contains("GLTFAST_KEEP_MESH_DATA") || !defines.Contains("GLTFAST_SAFE"))
                throw new InvalidOperationException("Standalone must define GLTFAST_KEEP_MESH_DATA and GLTFAST_SAFE before compilation.");
            string root = Directory.GetParent(Application.dataPath).FullName;
            var arguments = Environment.GetCommandLineArgs();
            int outputArgument = Array.IndexOf(arguments, "-workplaceOutputFolder");
            string outputFolder = outputArgument < 0 ? DefaultOutputFolder : arguments.ElementAtOrDefault(outputArgument + 1);
            bool rooted = !string.IsNullOrWhiteSpace(outputFolder) && Path.IsPathRooted(outputFolder);
            string trimmedOutput = rooted ? outputFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : outputFolder;
            string folderName = rooted ? Path.GetFileName(trimmedOutput) : outputFolder;
            if (string.IsNullOrWhiteSpace(folderName) || !System.Text.RegularExpressions.Regex.IsMatch(folderName, @"\A[A-Za-z0-9_-]+\z"))
                throw new ArgumentException("Use a single Windows build folder name containing letters, numbers, hyphens or underscores.");
            string outputDirectory = rooted ? Path.GetFullPath(trimmedOutput) : Path.Combine(root, "Builds", folderName);
            string outputPath = Path.Combine(outputDirectory, "Dryrun.exe");
            Directory.CreateDirectory(outputDirectory);
            int hostsArgument = Array.IndexOf(arguments, "-workplaceHostsFolder");
            string hostsFolder = hostsArgument < 0 ? Path.Combine(root, "Builds") : arguments.ElementAtOrDefault(hostsArgument + 1);
            if (string.IsNullOrWhiteSpace(hostsFolder))
                throw new ArgumentException("Specify a folder after -workplaceHostsFolder.");
            hostsFolder = Path.GetFullPath(hostsFolder);
            string videoHost = BuildHost(root, "HotspotVideoHost", hostsFolder);
            string voiceHost = BuildHost(root, "PikoVoiceHost", hostsFolder);
            var oldPipeline = GraphicsSettings.defaultRenderPipeline;
            var oldQualityPipeline = QualitySettings.renderPipeline;
            var oldProduct = PlayerSettings.productName;
            var oldCompany = PlayerSettings.companyName;
            var oldIcons = PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application);
            var oldWindowMode = PlayerSettings.fullScreenMode;
            var oldResizable = PlayerSettings.resizableWindow;
            var oldNativeResolution = PlayerSettings.defaultIsNativeResolution;
            int oldWidth = PlayerSettings.defaultScreenWidth, oldHeight = PlayerSettings.defaultScreenHeight;
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var shaders = graphics.FindProperty("m_AlwaysIncludedShaders");
            var previousShaders = Enumerable.Range(0, shaders.arraySize).Select(i => shaders.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
            try
            {
                GraphicsSettings.defaultRenderPipeline = Resources.Load<RenderPipelineAsset>("DesktopPipeline");
                QualitySettings.renderPipeline = GraphicsSettings.defaultRenderPipeline;
                PlayerSettings.productName = "Dryrun"; PlayerSettings.companyName = "Cengaverler";
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone, LoadBuildIcons(), IconKind.Application);
                if (PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application).All(icon => icon == null))
                    throw new InvalidOperationException("Unity did not take the application icon. Read the Unity build log.");
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true;
                PlayerSettings.defaultIsNativeResolution = false; PlayerSettings.defaultScreenWidth = 1440; PlayerSettings.defaultScreenHeight = 900;
                // Keep glTF runtime shader variants in the standalone player. Editor play alone cannot verify stripping.
                var displayShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (displayShader == null) throw new InvalidOperationException("Equipment display shader is unavailable.");
                if (!previousShaders.Contains(displayShader))
                {
                    shaders.InsertArrayElementAtIndex(shaders.arraySize); shaders.GetArrayElementAtIndex(shaders.arraySize - 1).objectReferenceValue = displayShader;
                }
                foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Packages/com.unity.cloud.gltfast/Runtime/Shader" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.Contains("/HDRP/") || path.Contains("/Built-In/")) continue;
                    var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                    if (shader == null || previousShaders.Contains(shader)) continue;
                    shaders.InsertArrayElementAtIndex(shaders.arraySize); shaders.GetArrayElementAtIndex(shaders.arraySize - 1).objectReferenceValue = shader;
                }
                // Clear plastic made at runtime (DetailMaterials.Clear) needs the glTF shader's transparent
                // variant. Unused shader-feature variants are stripped, so a material in Resources keeps it.
                var gltfShader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.cloud.gltfast/Runtime/Shader/glTF-pbrMetallicRoughness.shadergraph");
                if (gltfShader == null) throw new InvalidOperationException("The glTF lit shader is unavailable.");
                const string clearVariant = "Assets/_Project/Desktop/Resources/ClearPlasticVariant.mat";
                var clear = AssetDatabase.LoadAssetAtPath<Material>(clearVariant);
                if (clear == null)
                {
                    clear = new Material(gltfShader) { name = "ClearPlasticVariant" };
                    DetailMaterials.ConfigureClear(clear);
                    AssetDatabase.CreateAsset(clear, clearVariant);
                }
                else
                {
                    clear.shader = gltfShader;
                    clear.shaderKeywords = new string[0];
                    DetailMaterials.ConfigureClear(clear);
                    EditorUtility.SetDirty(clear);
                }
                graphics.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath }, locationPathName = outputPath,
                    target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
                });
                if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed. Read the Unity build log.");
                var videoHostTarget = Path.Combine(outputDirectory, "HotspotVideoHost");
                foreach (var file in Directory.EnumerateFiles(videoHost, "*", SearchOption.AllDirectories))
                {
                    var destination = Path.Combine(videoHostTarget, file.Substring(videoHost.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(file, destination, true);
                }
                foreach (string fileName in new[] { "PikoVoiceHost.exe", "PikoVoiceHost.exe.config" })
                    File.Copy(Path.Combine(voiceHost, fileName), Path.Combine(outputDirectory, fileName), true);
                CopyPikoVoice(root, Path.Combine(outputDirectory, "PikoVoice"));
                File.WriteAllText(Path.Combine(outputDirectory, "README.txt"),
                    "Dryrun - Windows desktop\r\nRun Dryrun.exe. Keep the complete folder together.\r\nModels and runtime content are bundled; no Node.js or web server is required.\r\nRight mouse: capture, WASD: move, Esc: release.\r\nSpectator: Shift up, Ctrl down. Walking: Shift faster.\r\n");
                Debug.Log("Windows application built: " + outputPath);
            }
            finally
            {
                GraphicsSettings.defaultRenderPipeline = oldPipeline; QualitySettings.renderPipeline = oldQualityPipeline;
                PlayerSettings.productName = oldProduct; PlayerSettings.companyName = oldCompany;
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone, oldIcons, IconKind.Application);
                PlayerSettings.fullScreenMode = oldWindowMode; PlayerSettings.resizableWindow = oldResizable;
                PlayerSettings.defaultIsNativeResolution = oldNativeResolution;
                PlayerSettings.defaultScreenWidth = oldWidth; PlayerSettings.defaultScreenHeight = oldHeight;
                graphics.Update(); shaders = graphics.FindProperty("m_AlwaysIncludedShaders"); shaders.arraySize = previousShaders.Length;
                for (int i = 0; i < previousShaders.Length; i++) shaders.GetArrayElementAtIndex(i).objectReferenceValue = previousShaders[i];
                graphics.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
            }
        }

        // Unity takes one entry for each size it names and refuses the whole list otherwise. Windows uses nothing above 256.
        static Texture2D[] LoadBuildIcons() => PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application)
            .Select(size => size > 256 ? null : LoadBuildIcon("Assets/_Project/Desktop/Editor/Icons/dryrun-" + size + ".png")).ToArray();

        static Texture2D LoadBuildIcon(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (!importer.isReadable || importer.textureCompression != TextureImporterCompression.Uncompressed))
            {
                importer.isReadable = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path)
                ?? throw new InvalidOperationException("Application icon is missing: " + path);
        }

        // Piko's natural voice (Kokoro "af_heart" run by sherpa-onnx, Apache 2.0) ships in a PikoVoice folder.
        // Its files are large and not in the repository: desktop-tools/Get-PikoVoice.ps1 downloads them to
        // ../.tools/sherpa-onnx (or set WORKPLACE_PIKO_VOICE_SOURCE). Without them Piko uses the Windows voice.
        static void CopyPikoVoice(string root, string target)
        {
            var source = Environment.GetEnvironmentVariable("WORKPLACE_PIKO_VOICE_SOURCE");
            if (string.IsNullOrWhiteSpace(source)) source = Path.GetFullPath(Path.Combine(root, "..", ".tools", "sherpa-onnx"));
            var program = Directory.Exists(source)
                ? Directory.GetDirectories(source, "sherpa-onnx-*-win-x64-shared-MT-Release").OrderByDescending(d => d).FirstOrDefault()
                : null;
            // The full-quality model when it is there (a smoother voice), otherwise the compressed one.
            var model = Path.Combine(source, "kokoro-multi-lang-v1_0");
            string modelFile = "model.onnx";
            if (!File.Exists(Path.Combine(model, modelFile))) { model = Path.Combine(source, "kokoro-int8-multi-lang-v1_0"); modelFile = "model.int8.onnx"; }
            if (program == null || !File.Exists(Path.Combine(model, modelFile)))
            {
                Debug.LogWarning("Piko's natural voice files were not found in " + source + ". Piko will use the Windows voice. Run desktop-tools/Get-PikoVoice.ps1.");
                return;
            }
            void Copy(string from, string to)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                var existing = new FileInfo(to);
                var original = new FileInfo(from);
                if (existing.Exists && existing.Length == original.Length && existing.LastWriteTimeUtc >= original.LastWriteTimeUtc) return;
                File.Copy(from, to, true);
            }
            foreach (var file in new[] { "sherpa-onnx-offline-tts.exe", "onnxruntime.dll", "onnxruntime_providers_shared.dll" })
                Copy(Path.Combine(program, "bin", file), Path.Combine(target, file));
            // The same voice as a library, kept loaded by Piko's voice server.
            Copy(Path.Combine(program, "lib", "sherpa-onnx-c-api.dll"), Path.Combine(target, "sherpa-onnx-c-api.dll"));
            foreach (var file in new[] { modelFile, "voices.bin", "tokens.txt", "lexicon-us-en.txt", "LICENSE" })
                Copy(Path.Combine(model, file), Path.Combine(target, "kokoro", file));
            // Ship one model only.
            foreach (var other in new[] { "model.onnx", "model.int8.onnx" })
                if (other != modelFile && File.Exists(Path.Combine(target, "kokoro", other))) File.Delete(Path.Combine(target, "kokoro", other));
            foreach (var folder in new[] { "espeak-ng-data", "dict" })
                foreach (var file in Directory.EnumerateFiles(Path.Combine(model, folder), "*", SearchOption.AllDirectories))
                    Copy(file, Path.Combine(target, "kokoro", folder, file.Substring(Path.Combine(model, folder).Length + 1)));
            File.WriteAllText(Path.Combine(target, "README.txt"),
                "Piko's voice: Kokoro-82M v1.0 (" + modelFile + "), voice af_heart, run by sherpa-onnx. Both are Apache License 2.0.\r\n" +
                "https://github.com/k2-fsa/sherpa-onnx  https://huggingface.co/hexgrad/Kokoro-82M\r\n");
        }

        static string BuildHost(string root, string name, string hostsFolder = null)
        {
            var output = Path.Combine(hostsFolder ?? Path.Combine(root, "Builds"), name);
            var project = Path.Combine(root, "desktop-tools", name, name + ".csproj");
            var sdk = Path.Combine(EditorApplication.applicationContentsPath, "DotNetSdk", "dotnet.exe");
            var start = new ProcessStartInfo(sdk, $"build \"{project}\" --configuration Release --output \"{output}\"")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var process = Process.Start(start);
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException("Could not build " + name + ".\n" + stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
            return output;
        }
    }
}
#endif
