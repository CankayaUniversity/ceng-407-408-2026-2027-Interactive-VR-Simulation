using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WorkplaceStudio.PikoVoiceHost
{
    // The Kokoro model loaded once through sherpa-onnx's C library, so a new sentence is spoken
    // without loading the model again. Used while the host runs as Piko's voice server.
    sealed class KokoroEngine : IDisposable
    {
        const string Library = "sherpa-onnx-c-api.dll";
        readonly List<IntPtr> strings = new List<IntPtr>();
        IntPtr tts;

        public int SampleRate { get; }

        public static bool Available(string folder) => File.Exists(Path.Combine(folder, Library));

        public KokoroEngine(string folder, string modelFile, int threads)
        {
            // The library and the onnxruntime.dll it needs sit in the voice folder, not next to the host.
            if (LoadLibraryEx(Path.Combine(folder, Library), IntPtr.Zero, LoadWithAlteredSearchPath) == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not load " + Library + ".");
            var model = Path.Combine(folder, "kokoro");
            var config = new TtsConfig
            {
                model = new ModelConfig
                {
                    num_threads = threads,
                    provider = Ansi("cpu"),
                    kokoro = new KokoroConfig
                    {
                        model = Ansi(Path.Combine(model, modelFile)),
                        voices = Ansi(Path.Combine(model, "voices.bin")),
                        tokens = Ansi(Path.Combine(model, "tokens.txt")),
                        data_dir = Ansi(Path.Combine(model, "espeak-ng-data")),
                        dict_dir = Ansi(Path.Combine(model, "dict")),
                        lexicon = Ansi(Path.Combine(model, "lexicon-us-en.txt")),
                        length_scale = 1f
                    }
                },
                max_num_sentences = 1,
                silence_scale = .2f
            };
            tts = SherpaOnnxCreateOfflineTts(ref config);
            if (tts == IntPtr.Zero) throw new InvalidOperationException("Kokoro could not be loaded.");
            SampleRate = SherpaOnnxOfflineTtsSampleRate(tts);
        }

        // 16-bit samples of the text, spoken with the given voice.
        public short[] Speak(string text, int voice)
        {
            var generation = new GenerationConfig { silence_scale = .2f, speed = 1f, sid = voice };
            var utf8 = Encoding.UTF8.GetBytes(text + "\0");
            var audio = SherpaOnnxOfflineTtsGenerateWithConfig(tts, utf8, ref generation, IntPtr.Zero, IntPtr.Zero);
            if (audio == IntPtr.Zero) throw new InvalidOperationException("Kokoro did not speak.");
            try
            {
                var result = Marshal.PtrToStructure<GeneratedAudio>(audio);
                if (result.n <= 0 || result.samples == IntPtr.Zero) throw new InvalidOperationException("Kokoro produced no audio.");
                var samples = new float[result.n];
                Marshal.Copy(result.samples, samples, 0, result.n);
                var pcm = new short[samples.Length];
                for (int i = 0; i < samples.Length; i++)
                    pcm[i] = (short)Math.Round(Math.Max(-1f, Math.Min(1f, samples[i])) * 32767f);
                return pcm;
            }
            finally { SherpaOnnxDestroyOfflineTtsGeneratedAudio(audio); }
        }

        public void Dispose()
        {
            if (tts != IntPtr.Zero) { SherpaOnnxDestroyOfflineTts(tts); tts = IntPtr.Zero; }
            foreach (var pointer in strings) Marshal.FreeHGlobal(pointer);
            strings.Clear();
        }

        // Paths in the system code page, as the library opens them with narrow file names.
        IntPtr Ansi(string value)
        {
            var pointer = Marshal.StringToHGlobalAnsi(value);
            strings.Add(pointer);
            return pointer;
        }

        const uint LoadWithAlteredSearchPath = 0x00000008;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport(Library)] static extern IntPtr SherpaOnnxCreateOfflineTts(ref TtsConfig config);
        [DllImport(Library)] static extern void SherpaOnnxDestroyOfflineTts(IntPtr tts);
        [DllImport(Library)] static extern int SherpaOnnxOfflineTtsSampleRate(IntPtr tts);
        [DllImport(Library)] static extern IntPtr SherpaOnnxOfflineTtsGenerateWithConfig(IntPtr tts, byte[] text, ref GenerationConfig config, IntPtr callback, IntPtr arg);
        [DllImport(Library)] static extern void SherpaOnnxDestroyOfflineTtsGeneratedAudio(IntPtr audio);

        // The structures of sherpa-onnx v2.0.3's c-api.h, field for field.
#pragma warning disable 0649
        [StructLayout(LayoutKind.Sequential)]
        struct VitsConfig { public IntPtr model, lexicon, tokens, data_dir; public float noise_scale, noise_scale_w, length_scale; public IntPtr dict_dir; }
        [StructLayout(LayoutKind.Sequential)]
        struct MatchaConfig { public IntPtr acoustic_model, vocoder, lexicon, tokens, data_dir; public float noise_scale, length_scale; public IntPtr dict_dir; }
        [StructLayout(LayoutKind.Sequential)]
        struct KokoroConfig { public IntPtr model, voices, tokens, data_dir; public float length_scale; public IntPtr dict_dir, lexicon, lang; }
        [StructLayout(LayoutKind.Sequential)]
        struct KittenConfig { public IntPtr model, voices, tokens, data_dir; public float length_scale; public IntPtr lexicon; }
        [StructLayout(LayoutKind.Sequential)]
        struct ZipvoiceConfig { public IntPtr tokens, encoder, decoder, vocoder, data_dir, lexicon; public float feat_scale, t_shift, target_rms, guidance_scale; }
        [StructLayout(LayoutKind.Sequential)]
        struct PocketConfig { public IntPtr lm_flow, lm_main, encoder, decoder, text_conditioner, vocab_json, token_scores_json; public int voice_embedding_cache_capacity; }
        [StructLayout(LayoutKind.Sequential)]
        struct SupertonicConfig { public IntPtr duration_predictor, text_encoder, vector_estimator, vocoder, tts_json, unicode_indexer, voice_style; }
        [StructLayout(LayoutKind.Sequential)]
        struct ModelConfig
        {
            public VitsConfig vits;
            public int num_threads, debug;
            public IntPtr provider;
            public MatchaConfig matcha;
            public KokoroConfig kokoro;
            public KittenConfig kitten;
            public ZipvoiceConfig zipvoice;
            public PocketConfig pocket;
            public SupertonicConfig supertonic;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct TtsConfig { public ModelConfig model; public IntPtr rule_fsts; public int max_num_sentences; public IntPtr rule_fars; public float silence_scale; }
        [StructLayout(LayoutKind.Sequential)]
        struct GenerationConfig
        {
            public float silence_scale, speed;
            public int sid;
            public IntPtr reference_audio;
            public int reference_audio_len, reference_sample_rate;
            public IntPtr reference_text;
            public int num_steps;
            public IntPtr extra, phoneme_codepoints, phoneme_codepoints_lens;
            public int phoneme_codepoints_num_sentences;
            public IntPtr tokens, tokens_lens;
            public int tokens_num_sentences;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct GeneratedAudio { public IntPtr samples; public int n, sample_rate; }
#pragma warning restore 0649
    }
}
