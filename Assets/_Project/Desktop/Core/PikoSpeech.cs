using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    // What Piko says aloud in a scene, and the Gemini speech request that says it in any language (the local voice is
    // English only). Engine-free, so the core tests check it.
    public static class PikoSpeech
    {
        // Gemini's speech models, best first; the lite one is the cheaper fallback.
        public static readonly string[] Models = { "gemini-3.8-flash-tts", "gemini-3.8-flash-lite-tts" };
        public const string Voice = "Achird";
        // Changes when the speaking style does, so lines kept from the old style are not reused.
        public const string StyleVersion = "3";
        public const int SampleRate = 24000;
        // A spoken sentence costs a few seconds and some quota: long answers are cut at a sentence end.
        public const int MaxSpokenCharacters = 600;

        // A point's card read aloud: its title, then its description.
        public static string PointWords(string title, string description)
        {
            title = (title ?? "").Trim(); description = (description ?? "").Trim();
            if (title.Length == 0) return description;
            if (description.Length == 0) return title;
            return title + (char.IsPunctuation(title[title.Length - 1]) ? " " : ". ") + description;
        }

        // Plain text for the voice: no markdown marks, links read as their text, one line, cut at a sentence end.
        public static string ForVoice(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var plain = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
            plain = Regex.Replace(plain, @"[*_`#>]+", "");
            plain = Regex.Replace(plain, @"^\s*[-•]\s+", "", RegexOptions.Multiline);
            plain = Regex.Replace(plain, @"\s+", " ").Trim();
            if (plain.Length <= MaxSpokenCharacters) return plain;
            var cut = plain.Substring(0, MaxSpokenCharacters);
            int end = cut.LastIndexOfAny(new[] { '.', '!', '?' });
            return end > MaxSpokenCharacters / 3 ? cut.Substring(0, end + 1) : cut.TrimEnd() + "…";
        }

        // Text for Piko's bubble: the lines kept, markdown marks (**bold**, # headings, `code`, links) gone.
        public static string ForBubble(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var plain = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
            plain = Regex.Replace(plain, @"\*\*|__|`", "");
            plain = Regex.Replace(plain, @"(?<!\w)\*(?=\S)|(?<=\S)\*(?!\w)", "");
            plain = Regex.Replace(plain, @"^[ \t]{0,3}#+[ \t]*", "", RegexOptions.Multiline);
            plain = Regex.Replace(plain, @"^[ \t]*[-*][ \t]+", "• ", RegexOptions.Multiline);
            return Regex.Replace(plain, @"\n{3,}", "\n\n").Trim();
        }

        public static bool LooksTurkish(string text) => !string.IsNullOrEmpty(text) && text.IndexOfAny("çğıöşüÇĞİÖŞÜ".ToCharArray()) >= 0;

        // Keep the original labels in cards and chat. Only the Turkish voice gets these spoken equivalents.
        static readonly Dictionary<string, string> TurkishTerms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Nursing Skills Room"] = "Hemşirelik beceri odası",
            ["Bed controls"] = "Yatak kumandası",
            ["Adjustable patient bed"] = "Ayarlanabilir hasta yatağı",
            ["Patient monitor"] = "Hasta monitörü",
            ["Infusion pump"] = "İnfüzyon pompası",
            ["Nurse call"] = "Hemşire çağrı düğmesi",
            ["Oxygen flowmeter"] = "Oksijen akış ölçeri",
            ["Waste containers"] = "Atık kutuları",
            ["Blood pressure monitor"] = "Tansiyon aleti",
            ["Hand-rub dispenser"] = "El antiseptiği dağıtıcısı",
            ["SpO2"] = "Oksijen satürasyonu",
            ["ECG"] = "EKG",
            ["IV"] = "İ ve",
            ["VR"] = "Sanal gerçeklik",
            ["hotspot"] = "Bilgi noktası"
        };

        static readonly Regex TurkishTermPattern = new Regex(
            @"(?<![\p{L}\p{N}])(?:" + string.Join("|", TurkishTerms.Keys.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string TurkishVoiceText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return TurkishTermPattern.Replace(text, match => TurkishTerms[match.Value]);
        }

        // generateContent with the learner's recording: only the words come back.
        public static string BuildTranscribeJson(byte[] wav)
        {
            var body = new JObject
            {
                ["contents"] = new JArray(new JObject
                {
                    ["role"] = "user",
                    ["parts"] = new JArray(
                        new JObject { ["inline_data"] = new JObject { ["mime_type"] = "audio/wav", ["data"] = Convert.ToBase64String(wav) } },
                        new JObject { ["text"] = "Write down exactly what is said in this recording, in the language it is spoken in (usually Turkish or English). Reply with the words only. If nothing is said, reply with nothing." })
                }),
                ["generationConfig"] = new JObject { ["temperature"] = 0 }
            };
            return body.ToString(Newtonsoft.Json.Formatting.None);
        }

        public static string ExtractText(string json)
        {
            var root = JObject.Parse(json);
            var parts = root.SelectTokens("$.candidates[0].content.parts[*].text").Select(t => (string)t);
            return string.Join(" ", parts).Trim();
        }

        // One sentence for the Interactions API: a single speaker, WAV out.
        public static string BuildRequestJson(string model, string text, PikoLanguage language)
        {
            // Turkish words are spoken as Turkish whatever the setting (an answer can be in either language).
            bool turkish = language == PikoLanguage.Turkish || LooksTurkish(text);
            var style = "natural, warm and relaxed, like a friendly nurse educator talking to a student face to face; "
                + "conversational pace with natural pauses and intonation, never robotic" + (turkish ? "; native Turkish speaker, in Turkish" : "");
            var body = new JObject
            {
                ["model"] = model,
                ["input"] = new JArray(new JObject
                {
                    ["type"] = "user_input",
                    ["content"] = new JArray(new JObject
                    {
                        ["type"] = "text",
                        ["text"] = turkish ? TurkishVoiceText(text) : text,
                        ["annotations"] = new JArray(new JObject { ["type"] = "speech_metadata", ["style"] = style })
                    })
                }),
                ["response_format"] = new JObject { ["type"] = "audio" },
                ["generation_config"] = new JObject { ["speech_config"] = new JArray(new JObject { ["voice"] = Voice }) }
            };
            return body.ToString(Newtonsoft.Json.Formatting.None);
        }

        // The audio of a reply as a WAV file. The reply keeps it base64 under some "data" next to an audio type or
        // mime type; raw 16-bit PCM (audio/l16) is given a WAV header.
        public static byte[] ExtractWav(string responseJson)
        {
            if (string.IsNullOrWhiteSpace(responseJson)) throw new InvalidDataException("Gemini sent no speech.");
            var root = JToken.Parse(responseJson);
            var error = root["error"]?["message"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(error)) throw new InvalidDataException(error);
            var audio = root.SelectTokens("$..data").OfType<JValue>()
                .Where(value => value.Type == JTokenType.String && IsAudioHolder(value.Parent?.Parent as JObject))
                .Select(value => (string)value).LastOrDefault(value => !string.IsNullOrEmpty(value));
            if (audio == null) throw new InvalidDataException("Gemini's reply has no audio.");
            var bytes = Convert.FromBase64String(audio);
            return IsWav(bytes) ? bytes : Wav(bytes, SampleRate);
        }

        static bool IsAudioHolder(JObject holder)
        {
            if (holder == null) return false;
            var type = (holder["type"] as JValue)?.Value as string;
            var mime = ((holder["mime_type"] ?? holder["mimeType"]) as JValue)?.Value as string;
            return string.Equals(type, "audio", StringComparison.OrdinalIgnoreCase)
                || (mime != null && mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase));
        }

        static bool IsWav(byte[] bytes) =>
            bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WAVE";

        // 16-bit mono little-endian PCM in a WAV file.
        public static byte[] Wav(byte[] pcm, int rate)
        {
            using (var stream = new MemoryStream(44 + pcm.Length))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + pcm.Length); writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(pcm.Length); writer.Write(pcm);
                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
