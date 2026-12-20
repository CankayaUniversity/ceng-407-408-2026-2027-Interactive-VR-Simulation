using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WorkplaceStudio.PikoVoiceHost
{
    // Piko's natural voice: the Kokoro model (voice "af_heart") run by sherpa-onnx, both Apache 2.0.
    // The files sit in a PikoVoice folder next to the application. Each sentence is spoken once and
    // kept in a cache, so a repeated hint plays at once.
    sealed class KokoroVoice
    {
        const string Tool = "sherpa-onnx-offline-tts.exe";
        const int Heart = 3, CacheLimit = 400;
        // The full-quality model, or the smaller compressed one, whichever ships.
        static readonly string[] Models = { "model.onnx", "model.int8.onnx" };
        readonly string folder, modelFile;
        KokoroEngine engine;

        KokoroVoice(string folder, string modelFile) { this.folder = folder; this.modelFile = modelFile; }
        // Changing the model, voice or settings must not reuse clips spoken with the old ones.
        string CacheVersion => "kokoro-v1.0|" + modelFile + "|af_heart|1";

        public static KokoroVoice Find()
        {
            var here = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var candidate in new[] { Path.Combine(here, "PikoVoice"), Path.Combine(here, "..", "PikoVoice") })
                if (File.Exists(Path.Combine(candidate, Tool)))
                    foreach (var model in Models)
                        if (File.Exists(Path.Combine(candidate, "kokoro", model)))
                            return new KokoroVoice(Path.GetFullPath(candidate), model);
            return null;
        }

        // Keeps the model loaded for every later sentence (the voice server). Without it, each
        // sentence runs the sherpa-onnx program, which loads the model again.
        public void LoadEngine()
        {
            if (engine == null && KokoroEngine.Available(folder)) engine = new KokoroEngine(folder, modelFile, 4);
        }

        public void UnloadEngine() { engine?.Dispose(); engine = null; }

        // A WAV file (16-bit mono, 24 kHz) of the text.
        public byte[] Speak(string text)
        {
            // Studio passes its data folder; started alone, the host keeps the old default.
            var data = Environment.GetEnvironmentVariable("WORKPLACE_STUDIO_DATA");
            if (string.IsNullOrWhiteSpace(data)) data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "WorkplaceStudio");
            var cache = Path.Combine(data.Trim(), "PikoVoice");
            Directory.CreateDirectory(cache);
            string key;
            using (var sha = SHA256.Create())
                key = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(CacheVersion + "|" + text)).Select(b => b.ToString("x2")));
            var cached = Path.Combine(cache, key + ".wav");
            if (File.Exists(cached) && new FileInfo(cached).Length > 44)
            {
                File.SetLastWriteTimeUtc(cached, DateTime.UtcNow);
                return File.ReadAllBytes(cached);
            }

            if (engine != null)
            {
                var pcm = engine.Speak(text, Heart);
                var bytes = new byte[pcm.Length * 2];
                Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
                var made = Program.Wav(bytes, engine.SampleRate);
                var temporary = cached + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.WriteAllBytes(temporary, made); File.Copy(temporary, cached, true); }
                catch (IOException) { }
                finally { try { File.Delete(temporary); } catch (IOException) { } }
                Prune(cache);
                return made;
            }

            var spoken = Path.Combine(cache, key + "." + Guid.NewGuid().ToString("N") + ".tmp");
            var model = Path.Combine(folder, "kokoro");
            var arguments = new[]
            {
                "--kokoro-model=" + Path.Combine(model, modelFile),
                "--kokoro-voices=" + Path.Combine(model, "voices.bin"),
                "--kokoro-tokens=" + Path.Combine(model, "tokens.txt"),
                "--kokoro-data-dir=" + Path.Combine(model, "espeak-ng-data"),
                "--kokoro-lexicon=" + Path.Combine(model, "lexicon-us-en.txt"),
                "--kokoro-dict-dir=" + Path.Combine(model, "dict"),
                "--num-threads=4",
                "--sid=" + Heart,
                "--output-filename=" + spoken,
                // A sentence must not be read as an option.
                text.TrimStart('-', ' ')
            };
            var start = new ProcessStartInfo(Path.Combine(folder, Tool), string.Join(" ", arguments.Select(Quote)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = folder
            };
            var log = new StringBuilder();
            try
            {
                using (var process = System.Diagnostics.Process.Start(start))
                {
                    process.OutputDataReceived += (_, line) => { };
                    process.ErrorDataReceived += (_, line) => { if (line.Data != null && log.Length < 4000) log.AppendLine(line.Data); };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(60000))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        throw new TimeoutException("Kokoro took too long.");
                    }
                    process.WaitForExit();
                    if (process.ExitCode != 0 || !File.Exists(spoken) || new FileInfo(spoken).Length <= 44)
                        throw new InvalidOperationException("Kokoro did not speak (exit " + process.ExitCode + "). " + log.ToString().Trim().Split('\n').LastOrDefault());
                }
                var wav = File.ReadAllBytes(spoken);
                try { File.Copy(spoken, cached, true); } catch (IOException) { }
                Prune(cache);
                return wav;
            }
            finally { try { File.Delete(spoken); } catch (IOException) { } }
        }

        static void Prune(string cache)
        {
            var clips = new DirectoryInfo(cache).GetFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc).Skip(CacheLimit);
            foreach (var clip in clips) try { clip.Delete(); } catch (IOException) { }
        }

        // Windows command-line quoting, so paths with spaces and quotes in a sentence arrive whole.
        static string Quote(string argument)
        {
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { quoted.Append('\\', slashes * 2 + 1).Append('"'); slashes = 0; continue; }
                quoted.Append('\\', slashes).Append(c); slashes = 0;
            }
            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }
    }
}
