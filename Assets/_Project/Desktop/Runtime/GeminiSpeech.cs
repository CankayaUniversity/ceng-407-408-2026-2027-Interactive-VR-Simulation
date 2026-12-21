using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Piko's voice from Gemini (Interactions API, v1beta): any language, the Settings key, an internet connection.
    // The key goes only in a header. A model Google refuses (404, 429, 5xx) gives way to the next one.
    static class GeminiSpeech
    {
        static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(45) };
        const string Url = "https://generativelanguage.googleapis.com/v1beta/interactions";

        public static bool HasKey => !string.IsNullOrWhiteSpace(PikoAiConfig.Load().apiKey);

        // The free tier allows only a few spoken lines a day. Once Google says the quota is used up, Piko stops asking
        // for an hour (the daily quota resets at midnight Pacific time) and uses the free local voice meanwhile.
        static DateTime restingUntil = DateTime.MinValue;
        public static bool Resting => DateTime.UtcNow < restingUntil;

        // Piko's voice for a line: a line said before comes from the cache; else Gemini while its quota lasts; else the
        // free local voice (Piper) when it is installed.
        public static async Task<byte[]> Natural(string text, PikoLanguage language, CancellationToken token)
        {
            var kept = PikoLocalVoice.Cached(text, language);
            if (kept != null) return kept;
            if (HasKey && !Resting)
            {
                try
                {
                    var wav = await Wav(text, language, token).ConfigureAwait(false);
                    PikoLocalVoice.Keep(text, language, wav);
                    return wav;
                }
                catch (Exception error) when (!(error is OperationCanceledException) && PikoLocalVoice.CanSpeak(language))
                {
                    UnityEngine.Debug.Log("Piko voice: Gemini unavailable (" + error.Message + "); using the free local voice.");
                }
            }
            return await PikoLocalVoice.Speak(text, language, token).ConfigureAwait(false);
        }

        // What the learner said, as text, from Gemini (when speech recognition is not installed on this computer).
        public static async Task<string> Transcribe(byte[] wav, CancellationToken token)
        {
            var key = PikoAiConfig.Load().apiKey?.Trim();
            if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("Voice chat needs speech recognition or a Gemini key.");
            Exception last = null;
            foreach (var model in new[] { PikoAiConfig.FallbackModel, PikoAiConfig.DefaultModel })
            {
                using (var request = new HttpRequestMessage(HttpMethod.Post, "https://generativelanguage.googleapis.com/v1beta/models/" + model + ":generateContent"))
                {
                    request.Content = new StringContent(PikoSpeech.BuildTranscribeJson(wav), Encoding.UTF8, "application/json");
                    request.Headers.Add("x-goog-api-key", key);
                    using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
                    {
                        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (response.IsSuccessStatusCode) return PikoSpeech.ExtractText(body);
                        int code = (int)response.StatusCode;
                        last = new IOException("Gemini HTTP " + code + ": " + (PikoGeminiPayload.ReadErrorMessage(body) ?? response.ReasonPhrase));
                        if (code != 404 && code != 429 && code < 500) throw last;
                    }
                }
            }
            throw last ?? new IOException("Speech recognition is unavailable.");
        }

        public static async Task<byte[]> Wav(string text, PikoLanguage language, CancellationToken token)
        {
            var key = PikoAiConfig.Load().apiKey?.Trim();
            if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("Piko's voice needs a Gemini key in Settings.");
            Exception last = null;
            foreach (var model in PikoSpeech.Models)
            {
                using (var request = new HttpRequestMessage(HttpMethod.Post, Url))
                {
                    request.Content = new StringContent(PikoSpeech.BuildRequestJson(model, text, language), Encoding.UTF8, "application/json");
                    request.Headers.Add("x-goog-api-key", key);
                    try
                    {
                        using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
                        {
                            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            int code = (int)response.StatusCode;
                            if (response.IsSuccessStatusCode) return PikoSpeech.ExtractWav(body);
                            if (code == 429 && model == PikoSpeech.Models[PikoSpeech.Models.Length - 1]) restingUntil = DateTime.UtcNow.AddHours(1);
                            last = new IOException("Gemini speech HTTP " + code + ": " + (PikoGeminiPayload.ReadErrorMessage(body) ?? response.ReasonPhrase));
                            if (code != 404 && code != 429 && code < 500) throw last;
                        }
                    }
                    catch (HttpRequestException error) { throw new IOException("No connection for Piko's voice: " + error.GetBaseException().Message, error); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { last = new TimeoutException("Piko's voice took too long."); }
                }
            }
            throw last ?? new IOException("Piko's voice is unavailable.");
        }
    }
}
