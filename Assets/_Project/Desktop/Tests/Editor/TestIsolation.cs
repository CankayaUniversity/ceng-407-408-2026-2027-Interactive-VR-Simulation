#if UNITY_EDITOR
using System;
using System.IO;
using NUnit.Framework;
using WorkplaceStudio.Core;

// Runs once around every test run of this assembly. No test may read, migrate or rewrite the owner's real Studio data
// or keys, so the data root and the secret folder point at a temporary folder (environment variables survive the
// domain reloads of play mode; DesktopBootstrap builds its DPAPI store from WORKPLACE_SECRETS_DIR).
[SetUpFixture]
public sealed class TestIsolation
{
    const string SecretsVariable = "WORKPLACE_SECRETS_DIR";
    string folder, savedData, savedSecrets;

    [OneTimeSetUp]
    public void Isolate()
    {
        savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
        savedSecrets = Environment.GetEnvironmentVariable(SecretsVariable);
        folder = Path.Combine(Path.GetTempPath(), "WorkplaceUnityTests-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(StudioPaths.DataVariable, Path.Combine(folder, "studio-data"));
        Environment.SetEnvironmentVariable(SecretsVariable, Path.Combine(folder, "secrets"));
        PikoAiConfig.Secrets = null;
    }

    [OneTimeTearDown]
    public void Restore()
    {
        Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
        Environment.SetEnvironmentVariable(SecretsVariable, savedSecrets);
        try { if (folder != null && Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
#endif
