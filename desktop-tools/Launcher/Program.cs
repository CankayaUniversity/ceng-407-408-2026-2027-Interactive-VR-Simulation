using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WorkplaceStudio.Launcher
{
    // Opens the newest Dryrun build under Builds/, whoever produced it.
    // If the project sources changed after that build, it offers to build first.
    static class Program
    {
        const string Caption = "Dryrun";
        const string AppExe = "Dryrun.exe";
        const string DataFolder = "Dryrun_Data";
        const string LauncherBuildFolder = "WorkplaceStudio-Windows-Latest";
        static readonly string DefaultUnity = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe");
        static readonly string[] SourceExtensions =
            { ".cs", ".csproj", ".uss", ".tss", ".uxml", ".json", ".unity", ".prefab", ".mat", ".shader", ".asmdef", ".glb", ".png", ".jpg" };

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                bool allowBuild = !args.Any(a => string.Equals(a, "--no-build", StringComparison.OrdinalIgnoreCase));
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                var linkedRoot = ReadRepoPath(baseDirectory);
                var root = linkedRoot ?? FindProjectRoot(baseDirectory);
                if (root == null)
                {
                    Error("Proje klasörü bulunamadı.\nBu dosyayı Dryrun proje klasörünün içinde çalıştırın.");
                    return 1;
                }

                var buildsDirectory = linkedRoot != null
                    ? Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    : Path.Combine(root, "Builds");
                var latest = FindLatestBuild(buildsDirectory);
                var changed = LatestSourceChange(root);
                bool stale = latest == null || (changed != null && changed.LastWriteTimeUtc > BuildTimeUtc(latest));
                string buildProblem = null;
                bool canBuild = stale && allowBuild && CanBuild(root, out buildProblem);

                if (args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase)))
                {
                    // Diagnostics only: report the decision without opening or building anything.
                    Console.WriteLine("root=" + root);
                    Console.WriteLine("builds=" + buildsDirectory);
                    Console.WriteLine("latest=" + (latest?.FullName ?? "(none)") + " " + (latest != null ? BuildTimeUtc(latest).ToLocalTime().ToString("s") : ""));
                    Console.WriteLine("changed=" + (changed?.FullName ?? "(none)") + " " + changed?.LastWriteTime.ToString("s"));
                    Console.WriteLine("stale=" + stale + " canBuild=" + canBuild + " problem=" + (buildProblem ?? "-"));
                    return 0;
                }

                if (canBuild)
                {
                    var answer = AskToBuild(root, latest, changed);
                    if (answer == DialogResult.Cancel) return 0;
                    if (answer == DialogResult.Yes)
                    {
                        var built = Build(root, buildsDirectory);
                        if (built != null) latest = built;
                        else if (latest == null) return 1;
                        else if (!Confirm("Derleme tamamlanamadı. Son derlenen sürüm açılsın mı?")) return 1;
                    }
                }
                else if (stale && allowBuild && latest != null && buildProblem != null && changed != null)
                {
                    if (!Confirm("Kaynak kodda son derlemeden sonra değişiklik var, ancak şu an derlenemiyor:\n" +
                                 buildProblem + "\n\nSon derlenen sürüm açılsın mı?")) return 0;
                }

                if (latest == null)
                {
                    Error("Builds klasöründe derlenmiş bir Dryrun bulunamadı.\n" +
                          (buildProblem ?? "Önce uygulamayı derleyin."));
                    return 1;
                }

                Process.Start(new ProcessStartInfo(latest.FullName) { WorkingDirectory = latest.DirectoryName, UseShellExecute = true });
                return 0;
            }
            catch (Exception error)
            {
                Error("Başlatılamadı: " + error.Message);
                return 1;
            }
        }

        static string ReadRepoPath(string baseDirectory)
        {
            var marker = Path.Combine(baseDirectory, "repo-path.txt");
            if (!File.Exists(marker)) return null;
            var candidate = File.ReadAllText(marker, Encoding.UTF8).Trim();
            if (string.IsNullOrEmpty(candidate)) return null;
            try
            {
                var full = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Directory.Exists(Path.Combine(full, "Assets", "_Project")) ? full : null;
            }
            catch { return null; }
        }

        static string FindProjectRoot(string start)
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Project")) || Directory.Exists(Path.Combine(dir.FullName, "Builds")))
                    return dir.FullName;
            return null;
        }

        // A complete build has the player exe next to its data folder.
        static FileInfo FindLatestBuild(string buildsDirectory)
        {
            if (!Directory.Exists(buildsDirectory)) return null;
            return Directory.GetDirectories(buildsDirectory)
                .Select(dir => new FileInfo(Path.Combine(dir, AppExe)))
                .Where(exe => exe.Exists && Directory.Exists(Path.Combine(exe.DirectoryName, DataFolder)))
                .OrderByDescending(BuildTimeUtc)
                .FirstOrDefault();
        }

        // Unity can reuse the player and managed DLLs on a rebuild. The packager
        // writes README.txt after copying the Windows helpers into the build.
        static DateTime BuildTimeUtc(FileInfo exe)
        {
            var newest = exe.LastWriteTimeUtc;
            var data = Path.Combine(exe.DirectoryName, DataFolder);
            var managed = Path.Combine(data, "Managed");
            var files = Directory.Exists(managed) ? Directory.GetFiles(managed, "*.dll") : new string[0];
            foreach (var file in files.Concat(new[]
            {
                Path.Combine(data, "boot.config"),
                Path.Combine(exe.DirectoryName, "README.txt")
            }))
            {
                var info = new FileInfo(file);
                if (info.Exists && info.LastWriteTimeUtc > newest) newest = info.LastWriteTimeUtc;
            }
            return newest;
        }

        // The newest file that ends up in the application. Tests and generated content are ignored.
        static FileInfo LatestSourceChange(string root)
        {
            var candidates = new List<FileInfo>();
            void Scan(string directory)
            {
                if (!Directory.Exists(directory)) return;
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    var path = file.FullName;
                    if (path.IndexOf(@"\Tests\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf(@"\Source~\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf(@"\bin\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf(@"\obj\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (SourceExtensions.Contains(file.Extension.ToLowerInvariant())) candidates.Add(file);
                }
            }
            Scan(Path.Combine(root, "Assets", "_Project"));
            Scan(Path.Combine(root, "desktop-content"));
            Scan(Path.Combine(root, "desktop-tools", "HotspotVideoHost"));
            Scan(Path.Combine(root, "desktop-tools", "PikoVoiceHost"));
            foreach (var relative in new[] { @"Packages\manifest.json", @"desktop-tools\Build-Windows.ps1", @"desktop-tools\Prepare-DesktopContent.ps1" })
            {
                var file = new FileInfo(Path.Combine(root, relative));
                if (file.Exists) candidates.Add(file);
            }
            return candidates.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        }

        static bool CanBuild(string root, out string problem)
        {
            problem = null;
            if (!File.Exists(Path.Combine(root, "desktop-tools", "Build-Windows.ps1"))) problem = "Derleme betiği bulunamadı (desktop-tools\\Build-Windows.ps1).";
            else if (!File.Exists(DefaultUnity)) problem = "Unity Editor 6000.6.7f1 bulunamadı.";
            else if (UnityEditorHasProjectOpen(root)) problem = "Proje şu anda Unity Editor'de açık. Derlemek için Unity Editor'ü kapatın.";
            return problem == null;
        }

        static bool UnityEditorHasProjectOpen(string root)
        {
            var lockFile = Path.Combine(root, "Temp", "UnityLockfile");
            if (!File.Exists(lockFile)) return false;
            try { using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        static DialogResult AskToBuild(string root, FileInfo latest, FileInfo changed)
        {
            if (latest == null)
                return Confirm("Henüz derlenmiş bir sürüm yok.\nŞimdi derlenip açılsın mı? (Birkaç dakika sürer.)") ? DialogResult.Yes : DialogResult.Cancel;
            string relative = changed.FullName.Substring(root.Length).TrimStart('\\');
            var message = new StringBuilder()
                .AppendLine("Kaynak kodda son derlenen sürümden sonra değişiklik var.")
                .AppendLine()
                .AppendLine("Son derleme:  " + latest.Directory.Name + "  (" + BuildTimeUtc(latest).ToLocalTime().ToString("dd.MM.yyyy HH:mm") + ")")
                .AppendLine("Son değişiklik:  " + relative + "  (" + changed.LastWriteTime.ToString("dd.MM.yyyy HH:mm") + ")")
                .AppendLine()
                .AppendLine("Evet: yeni sürümü şimdi derle ve aç (birkaç dakika sürer)")
                .AppendLine("Hayır: son derlenen sürümü aç")
                .ToString();
            return MessageBox.Show(message, Caption, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        }

        static FileInfo Build(string root, string buildsDirectory)
        {
            var output = Path.Combine(buildsDirectory, LauncherBuildFolder);
            // A running copy locks its files, so the build could not replace them.
            while (RunningFrom(output))
                if (MessageBox.Show("Bu klasördeki Dryrun şu anda açık:\n" + output + "\n\nDerlemeden önce kapatın, sonra Yeniden Dene'ye basın.",
                        Caption, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return null;

            var script = Path.Combine(root, "desktop-tools", "Build-Windows.ps1");
            var start = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -OutputFolder " + LauncherBuildFolder)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var form = new BuildForm(start))
            {
                Application.Run(form);
                var exe = new FileInfo(Path.Combine(output, AppExe));
                if (form.ExitCode == 0 && exe.Exists) return exe;
                Error("Derleme başarısız oldu.\n\n" + form.Errors.Trim() + "\n\nAyrıntılar: " + Path.Combine(root, "Logs", "desktop-build.log"));
                return null;
            }
        }

        static bool RunningFrom(string directory)
        {
            foreach (var process in Process.GetProcessesByName("Dryrun"))
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (path != null && path.StartsWith(directory + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { }
                finally { process.Dispose(); }
            }
            return false;
        }

        static bool Confirm(string text) => MessageBox.Show(text, Caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        static void Error(string text) => MessageBox.Show(text, Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    sealed class BuildForm : Form
    {
        readonly ProcessStartInfo start;
        readonly Label elapsed = new Label { AutoSize = true, Location = new Point(20, 86) };
        readonly Timer timer = new Timer { Interval = 1000 };
        readonly StringBuilder errors = new StringBuilder();
        readonly DateTime started = DateTime.Now;
        Process process;

        public int ExitCode { get; private set; } = -1;
        public string Errors { get { lock (errors) return errors.ToString(); } }

        public BuildForm(ProcessStartInfo start)
        {
            this.start = start;
            Text = "Dryrun";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 120);
            Font = SystemFonts.MessageBoxFont;
            Controls.Add(new Label { AutoSize = true, Location = new Point(20, 18), Text = "Yeni sürüm derleniyor. Bitince uygulama açılacak." });
            Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Location = new Point(20, 48), Size = new Size(380, 22) });
            Controls.Add(elapsed);
            timer.Tick += (_, __) => elapsed.Text = "Geçen süre: " + (DateTime.Now - started).ToString(@"mm\:ss");
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            timer.Start();
            try
            {
                process = new Process { StartInfo = start, EnableRaisingEvents = true };
                process.OutputDataReceived += (_, __) => { };
                process.ErrorDataReceived += (_, line) => { if (line.Data != null) lock (errors) errors.AppendLine(line.Data); };
                process.Exited += (_, __) => BeginInvoke(new Action(Finish));
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Exception error)
            {
                lock (errors) errors.AppendLine(error.Message);
                Close();
            }
        }

        void Finish()
        {
            process.WaitForExit();
            ExitCode = process.ExitCode;
            timer.Stop();
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); process?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
