#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    public sealed class SecretStoreTests
    {
        string tempFolder;

        [SetUp]
        public void SetUp()
        {
            tempFolder = Path.Combine(Path.GetTempPath(), "WorkplaceSecretStoreTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFolder);
        }

        [TearDown]
        public void TearDown()
        {
            if (tempFolder == null) return;
            try { if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Test]
        public void RoundTripEncryptsDeletesAndValidatesProvider()
        {
            var store = new DpapiSecretStore(tempFolder);
            Assert.That(store.Read("gemini"), Is.Null);
            store.Delete("gemini");

            store.Write("gemini", "  fake-gemini-key  ");
            Assert.That(store.Read("gemini"), Is.EqualTo("fake-gemini-key"));

            var keyFile = Path.Combine(tempFolder, "gemini.key");
            Assert.That(File.Exists(keyFile), Is.True);
            var cipherBytes = File.ReadAllBytes(keyFile);
            Assert.That(cipherBytes.Length, Is.GreaterThan(0));
            Assert.That(cipherBytes.SequenceEqual(Encoding.UTF8.GetBytes("fake-gemini-key")), Is.False);

            store.Write("claude", "fake-claude-key");
            Assert.That(store.Read("claude"), Is.EqualTo("fake-claude-key"));

            store.Delete("gemini");
            Assert.That(store.Read("gemini"), Is.Null);
            Assert.That(File.Exists(keyFile), Is.False);

            store.Write("claude", "   ");
            Assert.That(store.Read("claude"), Is.Null);

            File.WriteAllBytes(keyFile, Array.Empty<byte>());
            Assert.That(store.Read("gemini"), Is.Null);
            File.WriteAllBytes(keyFile, new byte[] { 1, 2, 3, 4 });
            Assert.That(store.Read("gemini"), Is.Null);

            Assert.Throws<ArgumentException>(() => store.Read("openai"));
            Assert.Throws<ArgumentException>(() => store.Write("openai", "k"));
            Assert.Throws<ArgumentException>(() => store.Delete("openai"));
            Assert.Throws<ArgumentException>(() => store.Read(null));
        }

        [Test]
        public void TestRunsNeverPointAtTheOwnersRealFolders()
        {
            var temp = Path.GetFullPath(Path.GetTempPath());
            Assert.That(StudioPaths.DataRoot, Does.StartWith(temp));
            Assert.That(PikoAiConfig.ConfigFilePath, Does.StartWith(temp));
            Assert.That(Path.GetFullPath(Environment.GetEnvironmentVariable("WORKPLACE_SECRETS_DIR") ?? "none"), Does.StartWith(temp));
        }

        [Test]
        public void PythonAndCSharpShareEncryptedKeys()
        {
            var projectFolder = Directory.GetParent(Application.dataPath)?.FullName;
            var engineRoot = SceneEngine.Locate(Environment.GetEnvironmentVariable(SceneEngine.Variable), null, new[] { projectFolder });  // a test copy without a .venv names the real engine
            if (engineRoot == null) Assert.Ignore("No scene engine found.");
            var python = SceneEngine.Python(engineRoot);
            var workDir = Path.Combine(projectFolder, "ai-scene-generator");
            if (!Directory.Exists(workDir)) Assert.Ignore("ai-scene-generator folder not found.");

            var localAppData = Path.Combine(tempFolder, "localappdata");
            Directory.CreateDirectory(localAppData);
            var store = new DpapiSecretStore(Path.Combine(localAppData, "Cengaverler", "Secrets"));

            RunPython(python, workDir, localAppData,
                "import sys; sys.path.insert(0, '.'); from web import keystore; keystore.save('gemini', 'fake-key-1')");
            Assert.That(store.Read("gemini"), Is.EqualTo("fake-key-1"));

            store.Write("gemini", "fake-key-2");
            var output = RunPython(python, workDir, localAppData,
                "import sys; sys.path.insert(0, '.'); from web import keystore; print(keystore.load('gemini'))");
            Assert.That(output.Trim(), Is.EqualTo("fake-key-2"));
        }

        static string RunPython(string python, string workDir, string localAppData, string code)
        {
            var info = new ProcessStartInfo
            {
                FileName = python,
                Arguments = "-c " + SceneEngine.Quote(code),
                WorkingDirectory = workDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["LOCALAPPDATA"] = localAppData;
            info.EnvironmentVariables.Remove(StudioPaths.WorkspaceVariable);
            info.EnvironmentVariables.Remove(StudioPaths.DataVariable);
            info.EnvironmentVariables.Remove(StudioPaths.ProjectsVariable);

            using (var process = Process.Start(info))
            {
                Assert.That(process, Is.Not.Null);
                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                Assert.That(process.WaitForExit(15000), Is.True, "Python process timed out.");
                Assert.That(process.ExitCode, Is.EqualTo(0), stderr);
                return stdout;
            }
        }
    }
}
#endif
