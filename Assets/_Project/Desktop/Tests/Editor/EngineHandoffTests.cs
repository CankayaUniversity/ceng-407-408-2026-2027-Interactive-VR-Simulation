#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class EngineHandoffTests
    {
        const string ScenePath = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";

        const string StatusScript = @"import json, os
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
keys = ('BITIRME_WORKSPACE', 'WORKPLACE_STUDIO_DATA', 'WORKPLACE_STUDIO_PROJECTS')
with open(os.path.join(root, 'env.json'), 'w', encoding='utf-8') as f:
    json.dump({k: os.environ.get(k, '') for k in keys}, f)
print(json.dumps({'atelier': {'state': 'ready'}, 'ai': 'ready', 'model': 'stub'}), flush=True)
";

        [Serializable]
        struct RecordedEnv
        {
            public string BITIRME_WORKSPACE;
            public string WORKPLACE_STUDIO_DATA;
            public string WORKPLACE_STUDIO_PROJECTS;
        }

        GameObject player;
        string tempFolder, savedWorkspace, savedData, savedProjects, savedEngine, savedTestEngine;
        bool envSaved;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (player != null) Object.Destroy(player);
            yield return null;
            if (envSaved)
            {
                Environment.SetEnvironmentVariable(StudioPaths.WorkspaceVariable, savedWorkspace);
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
                Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, savedProjects);
                Environment.SetEnvironmentVariable(SceneEngine.Variable, savedEngine);
                Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", savedTestEngine);
                StudioPaths.Configure(null);
            }
            if (tempFolder != null)
            {
                try { if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true); }
                catch (IOException) { }
            }
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StatusCommandReceivesResolvedPathsFromStudio()
        {
            yield return new EnterPlayMode();
            yield return StatusCommandReceivesResolvedPathsFromStudioInPlayMode();
        }

        IEnumerator StatusCommandReceivesResolvedPathsFromStudioInPlayMode()
        {
            savedWorkspace = Environment.GetEnvironmentVariable(StudioPaths.WorkspaceVariable);
            savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            savedEngine = Environment.GetEnvironmentVariable(SceneEngine.Variable);
            savedTestEngine = Environment.GetEnvironmentVariable("WORKPLACE_TEST_ENGINE");
            envSaved = true;

            var venv = StudioShellTests.EngineVenv();
            tempFolder = Path.Combine(Path.GetTempPath(), "WorkplaceEngineHandoffTest-" + Guid.NewGuid().ToString("N"));
            var wsFolder = Path.Combine(tempFolder, "workspace");
            var dataFolder = Path.Combine(tempFolder, "studio-data");
            var projectsFolder = Path.Combine(tempFolder, "studio-projects");
            var engineFolder = Path.Combine(tempFolder, "engine");
            Directory.CreateDirectory(wsFolder);
            Directory.CreateDirectory(dataFolder);
            Directory.CreateDirectory(projectsFolder);

            Environment.SetEnvironmentVariable(StudioPaths.WorkspaceVariable, wsFolder);
            Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
            Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, projectsFolder);
            Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", null);
            StudioShellTests.WriteStubEngine(engineFolder, venv, StatusScript);

            var opening = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!opening.isDone) yield return null;
            player = SceneManager.GetSceneByPath(ScenePath).GetRootGameObjects().First(o => o.GetComponent<DesktopBootstrap>() != null);
            var bootstrap = player.GetComponent<DesktopBootstrap>();

            bool done = false;
            bootstrap.RefreshEngine(() => done = true);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!done && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done, Is.True, "Scene engine status check did not finish.");

            var envFile = Path.Combine(engineFolder, "env.json");
            Assert.That(File.Exists(envFile), Is.True, "Stub status script did not record environment variables.");
            var recorded = JsonUtility.FromJson<RecordedEnv>(File.ReadAllText(envFile));
            Assert.That(recorded.BITIRME_WORKSPACE, Is.EqualTo(StudioPaths.Workspace));
            Assert.That(recorded.WORKPLACE_STUDIO_DATA, Is.EqualTo(StudioPaths.DataRoot));
            Assert.That(recorded.WORKPLACE_STUDIO_PROJECTS, Is.EqualTo(StudioPaths.Projects));
        }
    }
}
#endif
