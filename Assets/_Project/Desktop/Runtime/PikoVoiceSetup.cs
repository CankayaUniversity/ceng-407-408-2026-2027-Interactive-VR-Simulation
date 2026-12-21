using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Piko's free voice tools are too large for the repository (the speech model alone is about 470 MB), so the
    // application fetches what is missing at its first start, from the projects' own release pages, into the
    // LocalVoice folder. A card in the corner shows the progress; without a connection it says so and tries again at
    // the next start. Files already there are not fetched again.
    static class PikoVoiceSetup
    {
        sealed class Item
        {
            public string Title, Url, Target;   // Target: a path under LocalVoice
            public long Size;
            public bool Unzip;                   // a zip unpacked into Target's folder; Target is a file it contains
            public bool PatchVoice;              // a Piper voice's settings, adjusted for this Piper build
        }

        const string Piper = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";
        const string Voices = "https://huggingface.co/rhasspy/piper-voices/resolve/main/";
        const string Whisper = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip";
        const string WhisperModel = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin";

        static readonly Item[] Items =
        {
            new Item { Title = "voice program", Url = Piper, Target = "piper/piper/piper.exe", Size = 22477236, Unzip = true },
            new Item { Title = "Turkish voice", Url = Voices + "tr/tr_TR/dfki/medium/tr_TR-dfki-medium.onnx", Target = "piper/tr_TR-dfki-medium.onnx", Size = 63221984 },
            new Item { Title = "Turkish voice", Url = Voices + "tr/tr_TR/dfki/medium/tr_TR-dfki-medium.onnx.json", Target = "piper/tr_TR-dfki-medium.onnx.json", Size = 6240, PatchVoice = true },
            new Item { Title = "English voice", Url = Voices + "en/en_US/ryan/medium/en_US-ryan-medium.onnx", Target = "piper/en_US-ryan-medium.onnx", Size = 63221984 },
            new Item { Title = "English voice", Url = Voices + "en/en_US/ryan/medium/en_US-ryan-medium.onnx.json", Target = "piper/en_US-ryan-medium.onnx.json", Size = 6382, PatchVoice = true },
            new Item { Title = "listening program", Url = Whisper, Target = "whisper/Release/whisper-server.exe", Size = 9168428, Unzip = true },
            new Item { Title = "speech model", Url = WhisperModel, Target = "whisper/ggml-small.bin", Size = 487601967 },
        };

        static readonly HttpClient Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        static Task running;
        static CancellationTokenSource stop;

        // What the card shows; written by the download, read on the main thread.
        static volatile string status;
        static long done, total;
        static volatile bool finished, failed;

        // Called once the window's layers exist.
        public static void Begin(VisualElement overlay)
        {
            if (running != null || overlay == null) return;
            var root = PikoLocalVoice.InstallRoot();
            if (root == null) return;
            var missing = Items.Where(i => !Present(root, i)).ToArray();
            if (missing.Length == 0) return;
            total = missing.Sum(i => i.Size); done = 0; finished = failed = false;
            status = "Getting Piko's voice ready";
            stop = new CancellationTokenSource();
            Application.quitting += () => stop?.Cancel();
            var token = stop.Token;
            running = Task.Run(() => Fetch(root, missing, token));
            ShowCard(overlay);
        }

        static bool Present(string root, Item item)
        {
            var path = Path.Combine(root, item.Target);
            if (!File.Exists(path)) return false;
            return item.Unzip || item.PatchVoice || new FileInfo(path).Length == item.Size;
        }

        static async Task Fetch(string root, Item[] missing, CancellationToken token)
        {
            try
            {
                foreach (var item in missing)
                {
                    status = "Downloading Piko's " + item.Title;
                    var target = Path.Combine(root, item.Target);
                    var folder = item.Unzip ? Path.Combine(root, item.Target.Split('/')[0]) : Path.GetDirectoryName(target);
                    Directory.CreateDirectory(folder);
                    var part = Path.Combine(folder, Path.GetFileName(new Uri(item.Url).LocalPath) + ".part");
                    await Download(item.Url, part, token).ConfigureAwait(false);
                    if (item.Unzip)
                    {
                        status = "Unpacking Piko's " + item.Title;
                        using (var zip = ZipFile.OpenRead(part))
                            foreach (var entry in zip.Entries)
                            {
                                var path = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                                if (!path.StartsWith(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) continue;
                                if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(path); continue; }
                                Directory.CreateDirectory(Path.GetDirectoryName(path));
                                entry.ExtractToFile(path, true);
                            }
                        File.Delete(part);
                        if (!File.Exists(target)) throw new IOException("The " + item.Title + " did not contain " + Path.GetFileName(target) + ".");
                    }
                    else
                    {
                        if (item.PatchVoice) PatchVoiceSettings(part);
                        if (File.Exists(target)) File.Delete(target);
                        File.Move(part, target);
                    }
                }
                status = "Piko's voice is ready";
                finished = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Piko's voice could not be downloaded: " + error.GetBaseException().Message);
                status = error.GetBaseException() is HttpRequestException || error.GetBaseException() is System.Net.Sockets.SocketException
                    ? "No connection: Piko's voice will be downloaded at the next start"
                    : "Piko's voice could not be downloaded; it will try again at the next start";
                failed = true;
            }
        }

        static async Task Download(string url, string path, CancellationToken token)
        {
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = File.Create(path))
                {
                    var buffer = new byte[1 << 16];
                    int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                        Interlocked.Add(ref done, read);
                    }
                }
            }
        }

        // This Piper build reads one character per sound; the newer voice settings also list some two-letter sounds,
        // which it refuses. They are left out (Turkish and English do not need them).
        internal static void PatchVoiceSettings(string path)
        {
            var settings = JObject.Parse(File.ReadAllText(path));
            if (settings["phoneme_id_map"] is JObject map)
                foreach (var key in map.Properties().Where(p => p.Name.Length > 1).Select(p => p.Name).ToList()) map.Remove(key);
            File.WriteAllText(path, settings.ToString(Newtonsoft.Json.Formatting.Indented));
        }

        static void ShowCard(VisualElement overlay)
        {
            var card = new VisualElement { pickingMode = PickingMode.Position };
            card.AddToClassList("voice-setup");
            var title = new Label(status) { pickingMode = PickingMode.Ignore };
            title.AddToClassList("voice-setup-title");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("voice-setup-bar");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("voice-setup-fill");
            bar.Add(fill);
            var note = new Label { pickingMode = PickingMode.Ignore };
            note.AddToClassList("voice-setup-note");
            var hide = new Button(() => card.RemoveFromHierarchy()) { text = "×", tooltip = "Hide (the download goes on)" };
            hide.AddToClassList("voice-setup-hide");
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("voice-setup-head");
            head.Add(title); head.Add(hide);
            card.Add(head); card.Add(bar); card.Add(note);
            overlay.Add(card);
            IVisualElementScheduledItem tick = null;
            tick = card.schedule.Execute(() =>
            {
                long now = Interlocked.Read(ref done);
                float share = total > 0 ? Mathf.Clamp01((float)now / total) : 0;
                title.text = status;
                fill.style.width = Length.Percent(share * 100);
                note.text = failed ? "Piko keeps using his other voice until then."
                    : finished ? "Piko speaks and listens with it from now on."
                    : (now / 1048576) + " of " + (total / 1048576) + " MB  ·  " + Mathf.RoundToInt(share * 100) + "%  ·  once, then never again";
                if (finished || failed)
                {
                    tick.Pause();
                    card.schedule.Execute(() => card.RemoveFromHierarchy()).ExecuteLater(finished ? 6000 : 12000);
                }
            }).Every(250);
        }
    }
}
