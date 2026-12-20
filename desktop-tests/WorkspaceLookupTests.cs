using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static readonly string[] WorkspaceEnvVars =
    {
        StudioPaths.WorkspaceVariable, StudioPaths.DataVariable, StudioPaths.ProjectsVariable
    };

    static void WorkspaceLookupTests()
    {
        Test("workspace lookup skips markers until configured and resets on Configure(null)", () =>
        {
            var box = Path.Combine(temporary, "unconfigured");
            var sub = Path.Combine(box, "repo", "sub");
            Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(box, ".bitirme-workspace"), "");
            var oldCwd = Directory.GetCurrentDirectory();
            WithCleanWorkspaceEnv(() =>
            {
                try
                {
                    Directory.SetCurrentDirectory(sub);
                    Check(StudioPaths.Workspace == null && StudioPaths.WorkspaceRule == "none");
                    StudioPaths.Configure(sub);
                    CheckPath(StudioPaths.Workspace, box, "workspace after Configure");
                    Check(StudioPaths.WorkspaceRule == "marker");
                    StudioPaths.Configure(null);
                    Check(StudioPaths.Workspace == null && StudioPaths.WorkspaceRule == "none");
                }
                finally { Directory.SetCurrentDirectory(oldCwd); }
            });
        });

        var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "desktop-tests", "workspace-lookup-cases.json")));
        var defaultData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "WorkplaceStudio");
        foreach (JObject entry in (JArray)fixture["cases"])
        {
            var caseEntry = entry;
            Test("workspace lookup: " + (string)caseEntry["name"], () =>
            {
                // In the system temp folder: beside the repository the owner's real workspace marker would be found.
                var caseRoot = Path.Combine(Path.GetTempPath(), "workplace-lookup-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(caseRoot);
                foreach (string item in (JArray)caseEntry["tree"])
                {
                    var rel = item.Replace('/', Path.DirectorySeparatorChar);
                    if (item.EndsWith("/")) Directory.CreateDirectory(Path.Combine(caseRoot, rel.TrimEnd(Path.DirectorySeparatorChar)));
                    else
                    {
                        var file = Path.Combine(caseRoot, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(file));
                        File.WriteAllText(file, "");
                    }
                }
                string Expand(string text) => text?.Replace("{root}", caseRoot).Replace("{default}", defaultData);
                WithCleanWorkspaceEnv(() =>
                {
                    foreach (var prop in ((JObject)caseEntry["env"]).Properties())
                        Environment.SetEnvironmentVariable(prop.Name, Expand((string)prop.Value));
                    StudioPaths.Configure(Expand((string)caseEntry["start"]));
                    var expect = (JObject)caseEntry["expect"];
                    CheckPath(StudioPaths.Workspace, Expand((string)expect["workspace"]), "workspace");
                    CheckPath(StudioPaths.DataRoot, Expand((string)expect["studioData"]), "studioData");
                    CheckPath(StudioPaths.Projects, Expand((string)expect["studioProjects"]), "studioProjects");
                    Check(StudioPaths.WorkspaceRule == (string)expect["rule"], "rule: " + StudioPaths.WorkspaceRule);
                });
                Directory.Delete(caseRoot, true);
            });
        }

        Test("EngineDir and Describe reflect workspace state", () =>
        {
            var ws = Path.Combine(temporary, "engine-ws");
            WithCleanWorkspaceEnv(() =>
            {
                Check(StudioPaths.EngineDir("scenes") == null && StudioPaths.EngineDir("jobs") == null);
                Check(StudioPaths.Describe() == "Workspace: none, current locations");
                Environment.SetEnvironmentVariable(StudioPaths.WorkspaceVariable, ws);
                foreach (var kind in new[] { "scenes", "jobs", "uploads", "generated", "blender" })
                    CheckPath(StudioPaths.EngineDir(kind), Path.Combine(ws, "engine", kind), "EngineDir " + kind);
                Check(StudioPaths.Describe() == "Workspace: " + Path.GetFullPath(ws) + " (rule env)");
            });
        });

        Test("PikoAiConfig.ConfigFilePath sits under StudioPaths.DataRoot", () =>
        {
            var ws = Path.Combine(temporary, "piko-ws");
            WithCleanWorkspaceEnv(() =>
            {
                Environment.SetEnvironmentVariable(StudioPaths.WorkspaceVariable, ws);
                Check(Path.GetFileName(PikoAiConfig.ConfigFilePath) == "piko-ai.json");
                CheckPath(Path.GetDirectoryName(PikoAiConfig.ConfigFilePath), StudioPaths.DataRoot, "ConfigFilePath dir");
            });
        });

        Test("SourceLocator prefers workspace engine jobs and falls back to output/_atelier", () =>
        {
            var area = Path.Combine(temporary, "locator-ws");
            var ws = Path.Combine(area, "ws");
            var engine = Path.Combine(area, "engine");
            var staging = Path.Combine(area, "staging");
            var newJob = AtelierJob(staging, "40d1ab000002", model, "From workspace");
            var movedJob = Path.Combine(ws, "engine", "jobs", "40d1ab000002");
            Directory.CreateDirectory(Path.GetDirectoryName(movedJob));
            Directory.Move(newJob, movedJob);
            AtelierJob(engine, "40d1ab000001", model, "From old");
            AtelierJob(engine, "99aa00000001", model, "Only old");
            WithCleanWorkspaceEnv(() =>
            {
                Environment.SetEnvironmentVariable(StudioPaths.WorkspaceVariable, ws);
                var fromWs = SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-40d1ab", GlbFiles.Sha256(model)));
                Check(fromWs != null && fromWs.JobId == "40d1ab000002" && fromWs.Request == "From workspace");
                CheckPath(fromWs.JobFolder, movedJob, "workspace job folder");
                var fallback = SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-99aa00", GlbFiles.Sha256(model)));
                Check(fallback != null && fallback.JobId == "99aa00000001" && fallback.Request == "Only old");
                CheckPath(fallback.JobFolder, Path.Combine(engine, "output", "_atelier", "99aa00000001"), "fallback job folder");
            });
        });
    }

    static void WithCleanWorkspaceEnv(Action body)
    {
        var saved = WorkspaceEnvVars.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (var name in WorkspaceEnvVars) Environment.SetEnvironmentVariable(name, null);
            StudioPaths.Configure(null);
            body();
        }
        finally
        {
            for (int i = 0; i < WorkspaceEnvVars.Length; i++) Environment.SetEnvironmentVariable(WorkspaceEnvVars[i], saved[i]);
            StudioPaths.Configure(null);
        }
    }

    static string NormLookupPath(string path)
    {
        if (path == null) return null;
        var full = Path.GetFullPath(path.Replace('/', Path.DirectorySeparatorChar));
        var rootPart = Path.GetPathRoot(full);
        return full.Length > rootPart.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    static void CheckPath(string actual, string expected, string label) =>
        Check(string.Equals(NormLookupPath(actual), NormLookupPath(expected), StringComparison.OrdinalIgnoreCase),
            $"{label}: expected '{expected}', got '{actual}'");
}
