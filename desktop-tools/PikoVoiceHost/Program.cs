using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.PikoVoiceHost
{
    static class Program
    {
        static readonly Regex SentenceBoundary = new Regex(@"(?<=[.!?])\s+");

        const int WindowsRate = 22050;

        // Normal use: a base64 UTF-8 line on standard input, a WAV file (16-bit mono) on standard output.
        // Piko speaks with the natural Kokoro voice when its files ship with the application, and
        // otherwise with the installed Windows voice.
        // Preview: PikoVoiceHost.exe --wav <file> <text> writes the WAV file to listen to.
        // Server: PikoVoiceHost.exe --serve keeps the voice loaded and answers one base64 line at a
        // time with a 4-byte length and the WAV file (length 0 when nothing could be spoken).
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--serve") return Serve();
            try
            {
                string preview = args.Length >= 3 && args[0] == "--wav" ? args[1] : null;
                string text;
                if (preview != null) text = string.Join(" ", args.Skip(2));
                else
                {
                    var payload = Console.ReadLine();
                    if (string.IsNullOrEmpty(payload)) return 1;
                    text = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                }
                var wav = Speak(text, KokoroVoice.Find());
                if (preview != null) { File.WriteAllBytes(preview, wav); return 0; }
                using var output = Console.OpenStandardOutput();
                output.Write(wav, 0, wav.Length);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.GetBaseException().Message);
                return 1;
            }
        }

        static byte[] Speak(string text, KokoroVoice kokoro)
        {
            var spoken = Spoken(text);
            if (kokoro != null)
            {
                try { return kokoro.Speak(spoken); }
                catch (Exception error) { Console.Error.WriteLine("Natural voice unavailable, using the Windows voice: " + error.GetBaseException().Message); }
            }
            return WindowsVoice(spoken);
        }

        static int Serve()
        {
            var kokoro = KokoroVoice.Find();
            try { kokoro?.LoadEngine(); }
            catch (Exception error)
            {
                // The sherpa-onnx program still speaks, a little more slowly.
                Console.Error.WriteLine("Could not keep the natural voice loaded: " + error.GetBaseException().Message);
                kokoro?.UnloadEngine();
            }
            using var output = Console.OpenStandardOutput();
            string line;
            // The application closing its end of the pipe ends the server.
            while ((line = Console.ReadLine()) != null)
            {
                byte[] wav;
                try { wav = Speak(Encoding.UTF8.GetString(Convert.FromBase64String(line)), kokoro); }
                catch (Exception error) { Console.Error.WriteLine(error.GetBaseException().Message); wav = new byte[0]; }
                output.Write(BitConverter.GetBytes(wav.Length), 0, 4);
                output.Write(wav, 0, wav.Length);
                output.Flush();
            }
            kokoro?.UnloadEngine();
            return 0;
        }

        // Units and symbols the way they are said aloud.
        static string Spoken(string text) => text.Replace("mL/h", "milliliters per hour").Replace("L/min", "liters per minute")
            .Replace("SYS and DIA", "systolic and diastolic").Replace("+ or −", "plus or minus")
            .Replace("▲ ▼", "up and down").Replace("▲", "up").Replace("▼", "down").Replace("°", " degrees").Trim();

        static byte[] WindowsVoice(string spoken)
        {
            using var speech = new SpeechSynthesizer();
            var voice = speech.GetInstalledVoices()
                .Where(item => item.Enabled && item.VoiceInfo.Culture.TwoLetterISOLanguageName == "en")
                .Select(item => item.VoiceInfo)
                .OrderByDescending(item => item.Gender == VoiceGender.Female)
                .ThenByDescending(item => item.Culture.Name == "en-US")
                .FirstOrDefault();
            if (voice == null) throw new InvalidOperationException("Windows has no installed English text-to-speech voice.");
            speech.SelectVoice(voice.Name);
            speech.Rate = 1;
            using var pcm = new MemoryStream();
            speech.SetOutputToAudioStream(pcm, new SpeechAudioFormatInfo(WindowsRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            var phrases = SentenceBoundary.Split(spoken, 2);
            // A natural, warm delivery: the first sentence (usually praise) a touch brighter, the rest calm.
            var delivery = "<prosody pitch=\"+1st\" rate=\"100%\">" + SecurityElement.Escape(phrases[0]) + "</prosody>";
            if (phrases.Length == 2)
                delivery += " <prosody rate=\"95%\">" + SecurityElement.Escape(phrases[1]) + "</prosody>";
            speech.SpeakSsml($"<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"{voice.Culture.Name}\">" +
                delivery + "</speak>");
            speech.SetOutputToNull();
            return Wav(pcm.ToArray(), WindowsRate);
        }

        internal static byte[] Wav(byte[] pcm, int rate)
        {
            using var stream = new MemoryStream();
            using (var file = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                file.Write(Encoding.ASCII.GetBytes("RIFF")); file.Write(36 + pcm.Length); file.Write(Encoding.ASCII.GetBytes("WAVE"));
                file.Write(Encoding.ASCII.GetBytes("fmt ")); file.Write(16); file.Write((short)1); file.Write((short)1);
                file.Write(rate); file.Write(rate * 2); file.Write((short)2); file.Write((short)16);
                file.Write(Encoding.ASCII.GetBytes("data")); file.Write(pcm.Length); file.Write(pcm);
            }
            return stream.ToArray();
        }
    }
}
