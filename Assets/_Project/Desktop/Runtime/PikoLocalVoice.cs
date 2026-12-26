using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WorkplaceStudio.Core;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace WorkplaceStudio.Desktop
{
    // Free voice tools that run on this computer, kept out of the project in a "LocalVoice" folder beside it (beside
    // the program in a build): Piper speaks Turkish (LocalVoice/piper/piper.exe and a tr_TR model) and whisper.cpp
    // turns what the learner says into text (LocalVoice/whisper/whisper-cli.exe and a ggml model). Either may be
    // missing: Piko then uses Gemini alone.
    static class PikoLocalVoice
    {
        static string[] roots = Array.Empty<string>();
        static string cacheFolder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void FindFolders()
        {
            var beside = Path.GetDirectoryName(Application.dataPath);
            roots = new[] { Path.Combine(beside, "LocalVoice"), Path.Combine(Application.persistentDataPath, "LocalVoice") };
            cacheFolder = Path.Combine(Application.persistentDataPath, "PikoVoiceCache");
        }

        // Where missing tools are downloaded: beside the project (or the program) when that folder can be written,
        // else the user's own data folder.
        public static string InstallRoot()
        {
            foreach (var root in roots)
            {
                try
                {
                    Directory.CreateDirectory(root);
                    var probe = Path.Combine(root, ".write-test");
                    File.WriteAllText(probe, "");
                    File.Delete(probe);
                    // A folder that already holds some tools keeps the rest beside them.
                    return root;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> found = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

        static string Find(string folder, Func<string, bool> match, string name)
        {
            if (found.TryGetValue(name, out var known) && File.Exists(known)) return known;
            var file = Search(folder, match);
            if (file != null) found[name] = file;
            return file;
        }

        static string Search(string folder, Func<string, bool> match)
        {
            foreach (var root in roots)
            {
                var dir = Path.Combine(root, folder);
                if (!Directory.Exists(dir)) continue;
                var file = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).FirstOrDefault(f => match(Path.GetFileName(f).ToLowerInvariant()));
                if (file != null) return file;
            }
            return null;
        }

        public static string PiperExe => Find("piper", f => f == "piper.exe", "piper");
        public static string PiperModel(PikoLanguage language) =>
            Find("piper", f => f.EndsWith(".onnx") && f.StartsWith(language == PikoLanguage.Turkish ? "tr_" : "en_"), "voice-" + language);
        public static string WhisperModel => Find("whisper", f => f.StartsWith("ggml-") && f.EndsWith(".bin"), "whisper-model");

        // Piko's one voice: Piper whenever it is installed, for every line (Turkish words with the Turkish voice).
        // Without it: the local English voice for English, Gemini otherwise.
        public static Func<string, CancellationToken, Task<byte[]>> VoiceFor(PikoLanguage language)
        {
            if (PiperExe != null && (PiperModel(PikoLanguage.Turkish) != null || PiperModel(PikoLanguage.English) != null))
                return (text, token) =>
                {
                    var spoken = PikoSpeech.LooksTurkish(text) ? PikoLanguage.Turkish : language;
                    if (PiperModel(spoken) == null) spoken = spoken == PikoLanguage.Turkish ? PikoLanguage.English : PikoLanguage.Turkish;
                    return Speak(text, spoken, token);
                };
            if (language == PikoLanguage.English && PikoPracticeVoice.LocalAvailable) return null;
            return GeminiSpeech.HasKey ? (text, token) => GeminiSpeech.Natural(text, language, token) : (Func<string, CancellationToken, Task<byte[]>>)null;
        }

        public static bool CanSpeak(PikoLanguage language) => PiperExe != null && PiperModel(language) != null;

        // ---- The spoken-line cache: a line Gemini said once is not asked for again. ----

        static string CachePath(string text, PikoLanguage language)
        {
            if (cacheFolder == null) return null;
            using (var sha = SHA256.Create())
            {
                var key = PikoSpeech.Voice + "|" + PikoSpeech.StyleVersion + "|" + language + "|" + text;
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 32);
                return Path.Combine(cacheFolder, hash + ".wav");
            }
        }

        public static byte[] Cached(string text, PikoLanguage language)
        {
            var path = CachePath(text, language);
            try { return path != null && File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public static void Keep(string text, PikoLanguage language, byte[] wav)
        {
            var path = CachePath(text, language);
            if (path == null || wav == null || wav.Length <= 44) return;
            try { Directory.CreateDirectory(cacheFolder); File.WriteAllBytes(path, wav); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- Piper: one process per line, the text on standard input, a WAV file out. ----

        public static async Task<byte[]> Speak(string text, PikoLanguage language, CancellationToken token)
        {
            var exe = PiperExe; var model = PiperModel(language);
            if (exe == null || model == null) throw new InvalidOperationException("The free local voice is not installed.");
            var server = PiperServer.For(exe, model);
            if (language == PikoLanguage.Turkish) text = PikoSpeech.TurkishVoiceText(text);
            return await server.Say(text, token).ConfigureAwait(false);
        }

        // Loads Piper's voices in the background, so Piko's first sentence does not wait for them.
        public static void Warm()
        {
            var exe = PiperExe;
            if (exe == null) return;
            foreach (var language in new[] { PikoLanguage.Turkish, PikoLanguage.English })
            {
                var model = PiperModel(language);
                if (model == null) continue;
                var server = PiperServer.For(exe, model);
                Task.Run(() => server.Warm());
            }
        }

        // One Piper kept running per voice, so a sentence does not wait for the model to load (about 1.5 s): each line
        // on its input becomes a WAV file in a folder, whose path it writes back.
        sealed class PiperServer
        {
            static readonly System.Collections.Generic.Dictionary<string, PiperServer> running = new System.Collections.Generic.Dictionary<string, PiperServer>();
            readonly SemaphoreSlim turn = new SemaphoreSlim(1, 1);
            readonly string exe, model, folder;
            Process process;

            PiperServer(string exe, string model)
            {
                this.exe = exe; this.model = model;
                folder = Path.Combine(ShortName(Path.GetTempPath()), "piko-piper-" + Path.GetFileNameWithoutExtension(model));
            }

            public static PiperServer For(string exe, string model)
            {
                lock (running)
                {
                    if (!running.TryGetValue(model, out var server)) running[model] = server = new PiperServer(exe, model);
                    return server;
                }
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void StopAllOnReload()
            {
                lock (running) { foreach (var server in running.Values) server.Stop(); running.Clear(); }
                Application.quitting -= StopAll; Application.quitting += StopAll;
            }

            static void StopAll() { lock (running) { foreach (var server in running.Values) server.Stop(); running.Clear(); } }

            void Stop()
            {
                try { if (process != null && !process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { } catch (Win32Exception) { }
                process?.Dispose(); process = null;
            }

            void EnsureStarted()
            {
                if (process != null && !process.HasExited) return;
                process?.Dispose();
                Directory.CreateDirectory(folder);
                var data = Path.Combine(Path.GetDirectoryName(exe), "espeak-ng-data");
                // espeak-ng cannot open its data in a folder with a non-ASCII name (BitirmeGüncel): short names avoid it.
                var start = new ProcessStartInfo(exe, "--model \"" + Short(model) + "\" --config \"" + Short(model + ".json") + "\" --espeak_data \""
                    + Short(data) + "\" --output_dir \"" + folder + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Short(Path.GetDirectoryName(exe))
                };
                process = Process.Start(start);
                process.ErrorDataReceived += (_, __) => { };
                process.BeginErrorReadLine();
            }

            public void Warm()
            {
                if (!turn.Wait(0)) return;
                try { EnsureStarted(); }
                catch (Exception error) when (error is Win32Exception || error is IOException || error is InvalidOperationException) { }
                finally { turn.Release(); }
            }

            public async Task<byte[]> Say(string text, CancellationToken token)
            {
                await turn.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    return await Task.Run(() =>
                    {
                        for (int attempt = 0; ; attempt++)
                        {
                            EnsureStarted();
                            var line = new UTF8Encoding(false).GetBytes(text.Replace("\r", " ").Replace("\n", " ").Trim() + "\n");
                            try
                            {
                                process.StandardInput.BaseStream.Write(line, 0, line.Length);
                                process.StandardInput.BaseStream.Flush();
                                var reading = process.StandardOutput.ReadLineAsync();
                                if (!reading.Wait(60000, token)) throw new TimeoutException("The local voice took too long.");
                                var path = reading.Result?.Trim();
                                if (string.IsNullOrEmpty(path)) throw new IOException("The local voice stopped.");
                                var wav = File.ReadAllBytes(path);
                                try { File.Delete(path); } catch (IOException) { }
                                return wav;
                            }
                            catch (Exception error) when (attempt == 0 && (error is IOException || error is InvalidOperationException))
                            {
                                Stop();   // a Piper that went away is started again once
                            }
                        }
                    }, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { Stop(); throw; }   // a half-said line would come back to the next one
                finally { turn.Release(); }
            }
        }

        // ---- whisper.cpp: what was said, as text. ----

        public static string WhisperServerExe => Find("whisper", f => f == "whisper-server.exe", "whisper-server");
        public static bool CanListen => WhisperServerExe != null && WhisperModel != null;

        // The language the learner speaks: Piko's own when it is Turkish, else found by whisper from the first thing said
        // (finding it costs as much again as the words) and kept for the rest of the conversation.
        static string spoken;
        public static void ForgetSpokenLanguage() => spoken = null;

        // whisper.cpp's server, kept running with the model loaded while the application runs.
        static Process whisper;
        static int whisperPort;
        static readonly object whisperLock = new object();
        static readonly System.Net.Http.HttpClient Local = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        public static void WarmListening() => Task.Run(() => { try { EnsureWhisper(); } catch (Exception error) { Debug.LogWarning("Piko speech recognition could not start: " + error.Message); } });

        static void EnsureWhisper()
        {
            lock (whisperLock)
            {
                if (whisper != null && !whisper.HasExited) return;
                whisper?.Dispose();
                var exe = WhisperServerExe; var model = WhisperModel;
                if (exe == null || model == null) throw new InvalidOperationException("Speech recognition is not installed.");
                var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start(); whisperPort = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
                // A short audio window (about 15 s) is much faster than whisper's 30 s one for a spoken question.
                var start = new ProcessStartInfo(exe, "-m \"" + Short(model) + "\" -ac 768 -nt -t " + Math.Max(2, Environment.ProcessorCount - 2)
                    + " --host 127.0.0.1 --port " + whisperPort)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Short(Path.GetDirectoryName(exe))
                };
                whisper = Process.Start(start);
                whisper.OutputDataReceived += (_, __) => { }; whisper.ErrorDataReceived += (_, __) => { };
                whisper.BeginOutputReadLine(); whisper.BeginErrorReadLine();
                Application.quitting -= StopWhisper; Application.quitting += StopWhisper;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void StopWhisper()
        {
            lock (whisperLock)
            {
                try { if (whisper != null && !whisper.HasExited) whisper.Kill(); }
                catch (InvalidOperationException) { } catch (Win32Exception) { }
                whisper?.Dispose(); whisper = null;
            }
        }

        public static async Task<string> Transcribe(byte[] wav, PikoLanguage language, CancellationToken token)
        {
            await Task.Run(EnsureWhisper, token).ConfigureAwait(false);
            if (spoken == null && language == PikoLanguage.Turkish) spoken = "tr";
            var asked = spoken ?? "auto";
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var form = new System.Net.Http.MultipartFormDataContent())
                    {
                        var file = new System.Net.Http.ByteArrayContent(wav);
                        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
                        form.Add(file, "file", "heard.wav");
                        form.Add(new System.Net.Http.StringContent("verbose_json"), "response_format");
                        form.Add(new System.Net.Http.StringContent(asked), "language");
                        form.Add(new System.Net.Http.StringContent("0"), "temperature");
                        using (var response = await Local.PostAsync("http://127.0.0.1:" + whisperPort + "/inference", form, token).ConfigureAwait(false))
                        {
                            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (!response.IsSuccessStatusCode) throw new IOException("Speech recognition HTTP " + (int)response.StatusCode + ": " + body);
                            var reply = Newtonsoft.Json.Linq.JObject.Parse(body);
                            var found = ((string)reply["language"])?.ToLowerInvariant();
                            if (spoken == null && found != null) spoken = found.StartsWith("tur") || found == "tr" ? "tr" : found.StartsWith("eng") || found == "en" ? "en" : null;
                            return Clean((string)reply["text"]);
                        }
                    }
                }
                catch (System.Net.Http.HttpRequestException) when (attempt < 20)
                {
                    // The server is still loading its model (a few seconds after it starts).
                    await Task.Delay(500, token).ConfigureAwait(false);
                    await Task.Run(EnsureWhisper, token).ConfigureAwait(false);
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        // The path with its folders in 8.3 form (all ASCII) and the file name kept: Piper finds a voice's settings by
        // adding ".json" to the model's own name. The path itself where Windows keeps no short names.
        static string Short(string path)
        {
            var name = Path.GetFileName(path);
            if (File.Exists(path) && name.All(c => c < 128)) return Path.Combine(ShortName(Path.GetDirectoryName(path)), name);
            return ShortName(path);
        }

        static string ShortName(string path)
        {
            try
            {
                var buffer = new StringBuilder(1024);
                uint length = GetShortPathName(path, buffer, (uint)buffer.Capacity);
                return length > 0 && length < buffer.Capacity ? buffer.ToString() : path;
            }
            catch (Exception) { return path; }
        }

        // Whisper's own marks for silence and noise are not words.
        internal static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !(l.StartsWith("[") && l.EndsWith("]")) && !(l.StartsWith("(") && l.EndsWith(")")));
            var said = string.Join(" ", lines).Trim();
            // What whisper "hears" in noise or silence: well-known phrases from the subtitles it learned from.
            var plain = new string(said.ToLowerInvariant().Where(char.IsLetter).ToArray());
            foreach (var made in Hallucinations) if (plain == made) return "";
            if (!said.Any(c => char.IsLetter(c) && c < 0x250)) return "";   // only Turkish or English is expected
            if (plain.StartsWith("altyazı") || plain.Contains("aboneolmayıunutmayın")) return "";
            return said;
        }

        static readonly string[] Hallucinations =
        {
            "you", "thankyou", "thankyouforwatching", "thanksforwatching",
            "izlediğiniziçinteşekkürler", "izlediğiniziçinteşekkürederim", "hıhı", "müzik"
        };
    }
}
