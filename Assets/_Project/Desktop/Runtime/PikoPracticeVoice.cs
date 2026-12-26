using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WorkplaceStudio.Core;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace WorkplaceStudio.Desktop
{
    sealed class PikoPracticeVoice : MonoBehaviour
    {
        AudioSource speaker;
        CancellationTokenSource pending;
        string currentHint;
        bool reportedError;

        void Awake()
        {
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.loop = false;
            speaker.spatialBlend = 0;
            // Keep narration a little quieter than the equipment.
            speaker.volume = .7f;
            outputRate = AudioSettings.outputSampleRate;
        }

        // The sound card's rate. Clips are converted to it here with a clean (windowed-sinc) filter:
        // Unity's own conversion of a 24 kHz clip leaves a faint metallic hiss behind the voice.
        int outputRate;

        // Set for Piko in a scene: a sentence is made by this (Gemini's voice) instead of the local English voice.
        internal Func<string, CancellationToken, Task<byte[]>> Remote;
        // Whether a sentence is being said now.
        public bool Talking => streaming || (speaker != null && speaker.isPlaying);
        bool streaming;
        public bool Busy => pending != null || Talking;
        public string Current => currentHint;
        // Whether the local (English) voice program is installed.
        public static bool LocalAvailable
        {
            get { try { return File.Exists(FindVoiceHost()); } catch (PlatformNotSupportedException) { return false; } }
        }

        public void SetHint(string hint)
        {
            if (string.Equals(hint, currentHint, StringComparison.Ordinal)) return;
            StopSpeech();
            if (string.IsNullOrWhiteSpace(hint)) return;
            currentHint = hint;
            pending = new CancellationTokenSource();
            _ = SpeakAsync(hint, pending);
        }

        // A new sentence takes the natural voice a few seconds; hints that are likely to be shown are
        // spoken in the background first and kept here, so they play as soon as they appear.
        readonly Dictionary<string, Task<(float[] Samples, int Rate)>> prepared = new Dictionary<string, Task<(float[], int)>>(StringComparer.Ordinal);

        public void Prepare(string hint)
        {
            if (string.IsNullOrWhiteSpace(hint) || prepared.ContainsKey(hint)) return;
            try
            {
                if (prepared.Count >= 16) prepared.Clear();
                int rate = outputRate;
                var remote = Remote;
                if (remote != null) { prepared[hint] = Task.Run(() => FromRemote(remote, hint, CancellationToken.None, rate)); return; }
                var host = FindVoiceHost();
                var voice = Server(host);
                prepared[hint] = Task.Run(() => Synthesize(host, voice, hint, CancellationToken.None, rate));
            }
            catch (PlatformNotSupportedException) { }
        }

        // Piko's voice stays loaded in one background program while the application runs, so a new
        // sentence does not wait for the voice model to load. Started when a practice begins.
        VoiceServer server;
        bool serverFailed;

        public void Warm()
        {
            try { Server(FindVoiceHost()); }
            catch (PlatformNotSupportedException) { }
        }

        VoiceServer Server(string host)
        {
            if (server != null && !server.Broken) return server;
            if (server != null && !serverFailed)
            {
                serverFailed = true;
                Debug.LogWarning("Piko's voice server stopped; each sentence now starts its own voice program. " + server.Problem);
            }
            if (serverFailed || !File.Exists(host)) return null;
            try { server = VoiceServer.Start(host); }
            catch (Exception error) when (error is Win32Exception || error is InvalidOperationException || error is IOException)
            {
                serverFailed = true;
                Debug.LogWarning("Piko's voice server could not start: " + error.Message);
                server = null;
            }
            return server;
        }

        void OnDestroy() { server?.Dispose(); server = null; }
        void OnApplicationQuit() { server?.Dispose(); server = null; }

        async Task SpeakAsync(string hint, CancellationTokenSource request)
        {
            var token = request.Token;
            try
            {
                float started = Time.realtimeSinceStartup;
                var parts = Remote != null && !prepared.ContainsKey(hint) ? Sentences(hint) : null;
                if (parts != null && parts.Count > 1) { await SpeakInParts(parts, token, started); return; }
                if (!prepared.TryGetValue(hint, out var speech) || speech.IsFaulted || speech.IsCanceled)
                {
                    var remote = Remote;
                    int remoteRate = outputRate;
                    if (remote != null) speech = Task.Run(() => FromRemote(remote, hint, token, remoteRate), token);
                }
                if (speech == null || speech.IsFaulted || speech.IsCanceled)
                {
                    var host = FindVoiceHost();
                    var voice = Server(host);
                    int target = outputRate;
                    speech = Task.Run(() => Synthesize(host, voice, hint, token, target), token);
                }
                // Stop waiting when the hint goes away; a prepared sentence keeps being made for later.
                var stopped = new TaskCompletionSource<bool>();
                using (token.Register(() => stopped.TrySetResult(true)))
                    await Task.WhenAny(speech, stopped.Task);
                if (token.IsCancellationRequested || this == null) return;
                var (samples, rate) = await speech;
                Debug.Log("Piko voice: " + (Time.realtimeSinceStartup - started).ToString("0.0") + " s to start speaking.");
                speaker.clip = AudioClip.Create("Piko practice hint", samples.Length, 1, rate, false);
                speaker.clip.SetData(samples, 0);
                speaker.Play();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested && !reportedError)
                {
                    reportedError = true;
                    Debug.LogWarning("Piko's practice voice is unavailable: " + error.GetBaseException().Message);
                }
            }
            finally
            {
                if (pending == request) pending = null;
                request.Dispose();
            }
        }

        // A long answer is said sentence by sentence: the first plays while the next ones are made, so Piko starts
        // talking after one sentence's wait instead of the whole answer's.
        async Task SpeakInParts(List<string> parts, CancellationToken token, float started)
        {
            var remote = Remote;
            int rate = outputRate;
            var made = new Task<(float[] Samples, int Rate)>[parts.Count];
            void Make(int i) { if (i < parts.Count && made[i] == null) made[i] = Task.Run(() => FromRemote(remote, parts[i], token, rate), token); }
            streaming = true;
            try
            {
                Make(0); Make(1);
                for (int i = 0; i < parts.Count; i++)
                {
                    var (samples, sampleRate) = await made[i];
                    if (token.IsCancellationRequested || this == null) return;
                    if (i == 0) Debug.Log("Piko voice: " + (Time.realtimeSinceStartup - started).ToString("0.0") + " s to start speaking.");
                    Make(i + 2);
                    while (speaker.isPlaying) { await Task.Yield(); if (token.IsCancellationRequested || this == null) return; }
                    var old = speaker.clip;
                    speaker.clip = AudioClip.Create("Piko sentence", samples.Length, 1, sampleRate, false);
                    speaker.clip.SetData(samples, 0);
                    speaker.Play();
                    if (old != null) Destroy(old);
                }
                while (speaker != null && speaker.isPlaying) { await Task.Yield(); if (token.IsCancellationRequested || this == null) return; }
            }
            finally { if (!token.IsCancellationRequested) streaming = false; }
        }

        // Sentences of at least a few words; a short one joins the next.
        internal static List<string> Sentences(string text)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                current.Append(c);
                bool end = (c == '.' || c == '!' || c == '?' || c == '\n' || c == ';' || c == ':') && (i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1]));
                if (end && current.ToString().Trim().Length >= 25) { result.Add(current.ToString().Trim()); current.Clear(); }
            }
            if (current.ToString().Trim().Length > 0)
            {
                if (result.Count > 0 && current.ToString().Trim().Length < 25) result[result.Count - 1] += " " + current.ToString().Trim();
                else result.Add(current.ToString().Trim());
            }
            return result;
        }

        void StopSpeech()
        {
            currentHint = null;
            pending?.Cancel();
            pending = null;
            streaming = false;
            if (speaker == null) return;
            speaker.Stop();
            var clip = speaker.clip;
            speaker.clip = null;
            if (clip != null) Destroy(clip);
        }

        void OnDisable() => StopSpeech();

        static string FindVoiceHost()
        {
#if UNITY_EDITOR_WIN
            var ws = StudioPaths.Workspace;
            if (ws != null)
                return Path.Combine(ws, "builds", "hosts", "PikoVoiceHost", "PikoVoiceHost.exe");
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds", "PikoVoiceHost", "PikoVoiceHost.exe");
#elif UNITY_STANDALONE_WIN
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), "PikoVoiceHost.exe");
#else
            throw new PlatformNotSupportedException("Piko's practice voice uses Windows speech synthesis.");
#endif
        }

        static (float[] Samples, int Rate) Synthesize(string host, VoiceServer voice, string hint, CancellationToken token, int outputRate)
        {
            token.ThrowIfCancellationRequested();
            if (voice != null)
            {
                // A sentence asked of the server finishes even if the hint goes away: it is kept for later.
                var spoken = voice.Speak(hint);
                if (spoken != null) return ToOutputRate(DecodeSpeech(spoken), outputRate);
            }
            return ToOutputRate(SpeakOnce(host, hint, token), outputRate);
        }

        static async Task<(float[] Samples, int Rate)> FromRemote(Func<string, CancellationToken, Task<byte[]>> remote, string hint, CancellationToken token, int outputRate)
        {
            var wav = await remote(hint, token).ConfigureAwait(false);
            return ToOutputRate(DecodeSpeech(wav), outputRate);
        }

        static (float[] Samples, int Rate) ToOutputRate((float[] Samples, int Rate) speech, int outputRate) =>
            outputRate <= 0 || outputRate == speech.Rate ? speech : (Resample(speech.Samples, speech.Rate, outputRate), outputRate);

        // One voice program for one sentence: used when the voice server is not running.
        static (float[] Samples, int Rate) SpeakOnce(string host, string hint, CancellationToken token)
        {
            var start = new ProcessStartInfo(host)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            StudioPaths.PassTo(start);
            using var process = Process.Start(start);
            using var cancellation = token.Register(() =>
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            });
            var errors = process.StandardError.ReadToEndAsync();
            process.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(hint)));
            process.StandardInput.Close();
            using var wav = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(wav);
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || wav.Length <= 44)
                throw new InvalidOperationException("No speech audio was produced. " + errors.GetAwaiter().GetResult().Trim());
            return DecodeSpeech(wav.ToArray());
        }

        sealed class VoiceServer : IDisposable
        {
            readonly Process process;
            readonly object gate = new object();
            readonly StringBuilder errors = new StringBuilder();
            public bool Broken { get; private set; }
            public string Problem { get { lock (errors) return errors.ToString().Trim(); } }

            VoiceServer(Process process) { this.process = process; }

            public static VoiceServer Start(string host)
            {
                var start = new ProcessStartInfo(host, "--serve")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                StudioPaths.PassTo(start);
                var process = Process.Start(start);
                var server = new VoiceServer(process);
                process.ErrorDataReceived += (_, line) =>
                {
                    if (line.Data == null) return;
                    lock (server.errors) if (server.errors.Length < 2000) server.errors.AppendLine(line.Data);
                };
                process.BeginErrorReadLine();
                return server;
            }

            // The WAV file of the sentence, or null when the server could not speak it.
            public byte[] Speak(string text)
            {
                lock (gate)
                {
                    if (Broken) return null;
                    try
                    {
                        process.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
                        process.StandardInput.Flush();
                        var output = process.StandardOutput.BaseStream;
                        int length = BitConverter.ToInt32(ReadExactly(output, 4), 0);
                        if (length < 0 || length > 64 << 20) throw new InvalidDataException("Piko's voice server sent an invalid reply.");
                        return length == 0 ? null : ReadExactly(output, length);
                    }
                    catch (Exception error) when (error is IOException || error is InvalidDataException || error is InvalidOperationException || error is ObjectDisposedException)
                    {
                        Broken = true;
                        lock (errors) errors.AppendLine(error.Message);
                        return null;
                    }
                }
            }

            static byte[] ReadExactly(Stream stream, int count)
            {
                var buffer = new byte[count];
                for (int read = 0; read < count;)
                {
                    int got = stream.Read(buffer, read, count - read);
                    if (got <= 0) throw new EndOfStreamException("Piko's voice server closed.");
                    read += got;
                }
                return buffer;
            }

            public void Dispose()
            {
                Broken = true;
                // Closing its input ends the server; it is stopped if it does not.
                try { process.StandardInput.Close(); } catch (Exception) { }
                try { if (!process.WaitForExit(1500)) process.Kill(); } catch (Exception) { }
                process.Dispose();
            }
        }

        // Windowed-sinc (Blackman) conversion between sample rates, with the cut-off just below the
        // lower Nyquist frequency so no images or aliases are left in the audible range.
        internal static float[] Resample(float[] input, int from, int to)
        {
            if (from == to || from <= 0 || to <= 0 || input.Length == 0) return input;
            double ratio = (double)to / from;
            double cutoff = Math.Min(1.0, ratio) * .94;
            const int Taps = 24, Phases = 1024;
            int reach = (int)Math.Ceiling(Taps / Math.Min(1.0, ratio));
            int width = 2 * reach;
            // The filter is worked out once for 1024 positions between two input samples, not for every output sample:
            // a sentence is converted in a few milliseconds instead of a second or more.
            var table = new float[(Phases + 1) * width];
            for (int p = 0; p <= Phases; p++)
            {
                double fraction = (double)p / Phases;
                double total = 0;
                for (int k = 0; k < width; k++)
                {
                    double distance = fraction + reach - 1 - k, x = distance * cutoff, t = distance / reach;
                    double weight = 0;
                    if (Math.Abs(t) < 1)
                    {
                        double sinc = Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
                        weight = sinc * (.42 + .5 * Math.Cos(Math.PI * t) + .08 * Math.Cos(2 * Math.PI * t));
                    }
                    table[p * width + k] = (float)weight; total += weight;
                }
                if (Math.Abs(total) > 1e-9) for (int k = 0; k < width; k++) table[p * width + k] = (float)(table[p * width + k] / total);
            }
            var output = new float[(int)Math.Round(input.Length * ratio)];
            for (int i = 0; i < output.Length; i++)
            {
                double centre = i / ratio;
                int middle = (int)Math.Floor(centre);
                int row = (int)Math.Round((centre - middle) * Phases) * width;
                int first = middle - reach + 1;
                double sum = 0, weights = 0;
                for (int k = 0; k < width; k++)
                {
                    int j = first + k;
                    if (j < 0 || j >= input.Length) continue;
                    float weight = table[row + k];
                    sum += input[j] * weight; weights += weight;
                }
                output[i] = (float)(Math.Abs(weights) > 1e-9 ? sum / weights : 0);
            }
            return output;
        }

        // The host sends a WAV file: 16-bit mono at 24 kHz (natural voice) or 22.05 kHz (Windows voice).
        static (float[] Samples, int Rate) DecodeSpeech(byte[] wav)
        {
            if (wav.Length < 44 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE")
                throw new InvalidDataException("Piko's voice did not arrive as a WAV file.");
            int rate = 0, bits = 0, channels = 0, at = 12;
            while (at + 8 <= wav.Length)
            {
                string chunk = Encoding.ASCII.GetString(wav, at, 4);
                int size = BitConverter.ToInt32(wav, at + 4);
                if (size < 0) break;
                if (chunk == "fmt ")
                {
                    channels = BitConverter.ToInt16(wav, at + 10);
                    rate = BitConverter.ToInt32(wav, at + 12);
                    bits = BitConverter.ToInt16(wav, at + 22);
                }
                else if (chunk == "data")
                {
                    if (bits != 16 || channels != 1 || rate <= 0) throw new InvalidDataException("Piko's voice must be 16-bit mono.");
                    int length = Math.Min(size, wav.Length - at - 8) / sizeof(short);
                    // Soften the very ends so a clip never starts or stops with a click.
                    int fadeSamples = rate / 100;
                    var samples = new float[length];
                    for (int i = 0; i < length; i++)
                    {
                        float sample = BitConverter.ToInt16(wav, at + 8 + i * 2) / 32768f;
                        samples[i] = sample * Math.Min(1f, Math.Min(i, length - 1 - i) / (float)fadeSamples);
                    }
                    return (samples, rate);
                }
                at += 8 + size + (size & 1);
            }
            throw new InvalidDataException("Piko's voice has no audio.");
        }    }
}
