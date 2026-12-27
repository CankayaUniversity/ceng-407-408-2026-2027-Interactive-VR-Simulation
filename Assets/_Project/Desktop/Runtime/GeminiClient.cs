using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public enum GeminiKeyCheck { Works, Rejected, Unknown }

    // One Gemini generateContent call at a time: a retry after 1300 ms on 503/429/500, then the fallback model after 1200 ms.
    // The key and the model come from the config at the start of each call; the key is sent only in a header and never written to a text.
    public sealed class GeminiClient
    {
        static readonly HttpClient Shared = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90) };
        readonly HttpClient http;
        readonly Func<PikoAiConfig> config;
        readonly Func<PikoLanguage> language;
        readonly Action<string> status;
        readonly TimeSpan? limit;
        int busy;

        // A handler is for tests; without one every client shares one connection pool that does not follow redirects.
        // limit is the longest a whole call may take, its retries included.
        public GeminiClient(Func<PikoAiConfig> config, Func<PikoLanguage> language, Action<string> status = null, HttpMessageHandler handler = null, TimeSpan? limit = null)
        {
            this.config = config; this.language = language; this.status = status; this.limit = limit;
            http = handler == null ? Shared : new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90) };
        }

        public bool Busy => Volatile.Read(ref busy) != 0;

        // Asks Google for one model name, which costs nothing. Rejected: Google refuses this key. Unknown: no connection, a limit or a server error.
        public static async Task<GeminiKeyCheck> CheckKey(string key, HttpMessageHandler handler = null)
        {
            foreach (char c in key) if (c <= ' ' || c > '~') return GeminiKeyCheck.Rejected;
            var http = handler == null ? Shared : new HttpClient(handler);
            using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using (var request = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1"))
            {
                request.Headers.Add("x-goog-api-key", key);
                try
                {
                    using (var response = await http.SendAsync(request, limit.Token))
                    {
                        int code = (int)response.StatusCode;
                        return response.IsSuccessStatusCode ? GeminiKeyCheck.Works
                            : code == 400 || code == 401 || code == 403 ? GeminiKeyCheck.Rejected : GeminiKeyCheck.Unknown;
                    }
                }
                catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException) { return GeminiKeyCheck.Unknown; }
            }
        }

        // Throws at once, not through the task, when a call is running or there is no key.
        public Task<string> Generate(string requestJson, CancellationToken token)
        {
            var settings = config();
            if (string.IsNullOrWhiteSpace(settings?.apiKey)) throw new InvalidOperationException(T("noKey"));
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) throw new InvalidOperationException("A Gemini request is already running.");
            return Run(settings, requestJson, token);
        }

        async Task<string> Run(PikoAiConfig settings, string requestJson, CancellationToken token)
        {
            using (var timed = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                if (limit.HasValue) timed.CancelAfter(limit.Value);
                try { return await WithFallback(settings, requestJson, timed.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException(T("slow")); }
                finally { Volatile.Write(ref busy, 0); }
            }
        }

        // What went wrong in words for the learner; the technical message goes to the log.
        public static string Explain(Exception error, PikoLanguage language)
        {
            if (error is TimeoutException) return error.Message;
            if (error is GeminiHttpException http)
            {
                long code = http.StatusCode;
                if (code == 429) return PikoText.Get(language, "quota");
                if (code == 401 || code == 403 || (code == 400 && http.Message.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0)) return PikoText.Get(language, "badKey");
                if (code >= 500) return PikoText.Get(language, "serverBusy");
            }
            return PikoText.Get(language, error is IOException && error.InnerException is HttpRequestException ? "offline" : "noReply");
        }

        async Task<string> WithFallback(PikoAiConfig settings, string requestJson, CancellationToken token)
        {
            string primary = string.IsNullOrWhiteSpace(settings.model) ? PikoAiConfig.DefaultModel : settings.model;
            try
            {
                return await WithRetry(settings, primary, requestJson, token);
            }
            catch (GeminiHttpException error) when (primary != PikoAiConfig.FallbackModel && IsTransientOrQuotaError(error.StatusCode))
            {
                status?.Invoke(T("fallbackModel", primary, error.StatusCode, PikoAiConfig.FallbackModel));
                await Task.Delay(1200, token);
                return await WithRetry(settings, PikoAiConfig.FallbackModel, requestJson, token);
            }
        }

        static bool IsTransientOrQuotaError(long statusCode) =>
            statusCode == 429 || statusCode == 500 || statusCode == 502 || statusCode == 503 || statusCode == 504 || statusCode == 404;

        async Task<string> WithRetry(PikoAiConfig settings, string model, string requestJson, CancellationToken token)
        {
            try
            {
                return await Post(settings, model, requestJson, token);
            }
            catch (GeminiHttpException error) when (error.StatusCode == 503 || error.StatusCode == 429 || error.StatusCode == 500)
            {
                status?.Invoke(T("retrying", error.StatusCode));
                await Task.Delay(1300, token);
                return await Post(settings, model, requestJson, token);
            }
        }

        async Task<string> Post(PikoAiConfig settings, string model, string requestJson, CancellationToken token)
        {
            string url = "https://generativelanguage.googleapis.com/v1beta/models/" + model + ":generateContent";
            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Content = new StringContent(requestJson, Encoding.UTF8, "application/json");
                request.Headers.Add("x-goog-api-key", settings.apiKey.Trim());
                try
                {
                    using (var response = await http.SendAsync(request, token))
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        token.ThrowIfCancellationRequested();
                        if (!response.IsSuccessStatusCode)
                        {
                            var code = (int)response.StatusCode;
                            var detail = PikoGeminiPayload.ReadErrorMessage(body) ?? response.ReasonPhrase;
                            throw new GeminiHttpException(code, $"Gemini HTTP {code}: {detail}");
                        }
                        return PikoGeminiPayload.ParseResponseText(body);
                    }
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    throw new TimeoutException(T("timeout"));
                }
                catch (HttpRequestException error)
                {
                    throw new IOException(T("noConnection", error.GetBaseException().Message), error);
                }
            }
        }

        string T(string key, params object[] args) => args.Length == 0 ? PikoText.Get(language(), key) : PikoText.Format(language(), key, args);

        sealed class GeminiHttpException : Exception
        {
            public long StatusCode { get; }
            public GeminiHttpException(long statusCode, string message) : base(message) => StatusCode = statusCode;
        }
    }
}
