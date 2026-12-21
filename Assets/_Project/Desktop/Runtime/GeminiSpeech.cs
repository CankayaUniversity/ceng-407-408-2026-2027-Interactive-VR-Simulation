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
