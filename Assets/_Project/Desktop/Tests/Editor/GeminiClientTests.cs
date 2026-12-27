#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The Gemini HTTP part that Piko's chat and the training request box share (GeminiClient). No test reaches the network.
    public sealed class GeminiClientTests
    {
        const string TestKey = "test-key-123";

        sealed class StubHandler : HttpMessageHandler
        {
            public readonly Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>();
            public readonly List<string> Urls = new List<string>(), Keys = new List<string>();
            // When set, a request waits for it (or for its own cancellation) before it answers.
            public TaskCompletionSource<bool> Gate;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Urls.Add(request.RequestUri.ToString());
                Keys.Add(request.Headers.TryGetValues("x-goog-api-key", out var values) ? string.Join(",", values) : null);
                if (Gate != null) using (token.Register(() => Gate.TrySetCanceled())) await Gate.Task;
                return Replies.Dequeue();
            }
        }

        static HttpResponseMessage Reply(HttpStatusCode status, string body) => new HttpResponseMessage(status) { Content = new StringContent(body) };
        static HttpResponseMessage Ok(string text) => Reply(HttpStatusCode.OK, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"" + text + "\"}]}}]}");
        static HttpResponseMessage Busy() => Reply(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"message\":\"overloaded\"}}");

        static GeminiClient Client(StubHandler handler, List<string> notices = null, string key = TestKey) =>
            new GeminiClient(() => new PikoAiConfig { apiKey = key }, () => PikoLanguage.English, notices == null ? (Action<string>)null : notices.Add, handler);

        // A UnityTest cannot block on a task: the editor must keep running so the continuations can come back.
        static IEnumerator Finish(Task task)
        {
            var end = DateTime.UtcNow.AddSeconds(20);
            while (!task.IsCompleted && DateTime.UtcNow < end) yield return null;
            Assert.IsTrue(task.IsCompleted, "The Gemini call did not finish.");
        }

        [UnityTest] public IEnumerator PikoStillRetriesThroughClient()
        {
            var handler = new StubHandler();
            handler.Replies.Enqueue(Busy()); handler.Replies.Enqueue(Ok("hello"));
            var notices = new List<string>();
            var started = DateTime.UtcNow;
            var task = Client(handler, notices).Generate("{}", CancellationToken.None);
            yield return Finish(task);
            Assert.AreEqual("hello", task.Result);
            Assert.AreEqual(2, handler.Urls.Count);
            Assert.AreEqual(handler.Urls[0], handler.Urls[1], "The retry went to another model.");
            StringAssert.Contains(PikoAiConfig.DefaultModel + ":generateContent", handler.Urls[0]);
            Assert.AreEqual(new[] { TestKey, TestKey }, handler.Keys.ToArray());
            Assert.GreaterOrEqual((DateTime.UtcNow - started).TotalMilliseconds, 1250, "The retry did not wait.");
            Assert.AreEqual(new[] { PikoText.Format(PikoLanguage.English, "retrying", 503) }, notices.ToArray());
        }

        sealed class OfflineHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                Task.FromException<HttpResponseMessage>(new HttpRequestException("no network"));
        }

        [UnityTest] public IEnumerator KeyCheckRejectsOnlyWhatGoogleRefuses()
        {
            foreach (var (status, expected) in new[] { (200, GeminiKeyCheck.Works), (400, GeminiKeyCheck.Rejected), (401, GeminiKeyCheck.Rejected),
                (403, GeminiKeyCheck.Rejected), (429, GeminiKeyCheck.Unknown), (500, GeminiKeyCheck.Unknown), (503, GeminiKeyCheck.Unknown) })
            {
                var handler = new StubHandler(); handler.Replies.Enqueue(Reply((HttpStatusCode)status, "{}"));
                var check = GeminiClient.CheckKey(TestKey, handler);
                yield return Finish(check);
                Assert.AreEqual(expected, check.Result, "HTTP " + status);
                Assert.AreEqual(new[] { TestKey }, handler.Keys.ToArray());
                StringAssert.DoesNotContain(TestKey, handler.Urls[0]);
            }
            var offline = GeminiClient.CheckKey(TestKey, new OfflineHandler());
            yield return Finish(offline);
            Assert.AreEqual(GeminiKeyCheck.Unknown, offline.Result);
            var unused = new StubHandler();
            var broken = GeminiClient.CheckKey("AIza half\nkey", unused);
            yield return Finish(broken);
            Assert.AreEqual(GeminiKeyCheck.Rejected, broken.Result);
            Assert.IsEmpty(unused.Urls, "A key with a blank or a line break was sent.");
        }

        [UnityTest] public IEnumerator FallbackModelAnswersAfterTwoBusyReplies()
        {
            var handler = new StubHandler();
            handler.Replies.Enqueue(Busy()); handler.Replies.Enqueue(Busy()); handler.Replies.Enqueue(Ok("backup"));
            var task = Client(handler).Generate("{}", CancellationToken.None);
            yield return Finish(task);
            Assert.AreEqual("backup", task.Result);
            Assert.AreEqual(3, handler.Urls.Count);
            StringAssert.Contains(PikoAiConfig.DefaultModel + ":", handler.Urls[1]);
            StringAssert.Contains(PikoAiConfig.FallbackModel + ":", handler.Urls[2]);
        }

        [UnityTest] public IEnumerator SecondRequestWhileOneRunsIsRefused()
        {
            var handler = new StubHandler { Gate = new TaskCompletionSource<bool>() };
            handler.Replies.Enqueue(Ok("first")); handler.Replies.Enqueue(Ok("second"));
            var client = Client(handler);
            var first = client.Generate("{}", CancellationToken.None);
            Assert.IsTrue(client.Busy);
            for (var wait = DateTime.UtcNow.AddSeconds(5); handler.Urls.Count < 1 && DateTime.UtcNow < wait;) yield return null;
            Assert.Throws<InvalidOperationException>(() => client.Generate("{}", CancellationToken.None));
            Assert.AreEqual(1, handler.Urls.Count, "The refused call reached the network.");
            handler.Gate.SetResult(true);
            yield return Finish(first);
            Assert.AreEqual("first", first.Result);
            Assert.IsFalse(client.Busy);
            var second = client.Generate("{}", CancellationToken.None);
            yield return Finish(second);
            Assert.AreEqual("second", second.Result);
        }

        [UnityTest] public IEnumerator CancellingFreesTheClient()
        {
            var handler = new StubHandler { Gate = new TaskCompletionSource<bool>() };
            var client = Client(handler);
            using (var cancel = new CancellationTokenSource())
            {
                var task = client.Generate("{}", cancel.Token);
                cancel.Cancel();
                yield return Finish(task);
                Assert.IsTrue(task.IsCanceled || task.IsFaulted);
            }
            Assert.IsFalse(client.Busy);
            handler.Gate = null;
            handler.Replies.Enqueue(Ok("again"));
            var next = client.Generate("{}", CancellationToken.None);
            yield return Finish(next);
            Assert.AreEqual("again", next.Result);
        }

        [UnityTest] public IEnumerator ALimitedCallEndsWithAPlainMessage()
        {
            var handler = new StubHandler { Gate = new TaskCompletionSource<bool>() };
            var client = new GeminiClient(() => new PikoAiConfig { apiKey = TestKey }, () => PikoLanguage.English, null, handler, TimeSpan.FromMilliseconds(200));
            var task = client.Generate("{}", CancellationToken.None);
            yield return Finish(task);
            Assert.IsInstanceOf<TimeoutException>(task.Exception.GetBaseException());
            Assert.AreEqual(PikoText.Get(PikoLanguage.English, "slow"), GeminiClient.Explain(task.Exception.GetBaseException(), PikoLanguage.English));
            Assert.IsFalse(client.Busy);
        }

        [UnityTest] public IEnumerator ProblemsAreExplainedWithoutTechnicalWords()
        {
            foreach (var (status, body, expected) in new[] { (429, "Quota exceeded", "quota"), (403, "Forbidden", "badKey"), (400, "API key not valid.", "badKey"),
                (503, "overloaded", "serverBusy"), (400, "Bad field", "noReply") })
            {
                var handler = new StubHandler();
                for (int i = 0; i < 4; i++) handler.Replies.Enqueue(Reply((HttpStatusCode)status, "{\"error\":{\"message\":\"" + body + "\"}}"));
                var task = Client(handler).Generate("{}", CancellationToken.None);
                yield return Finish(task);
                Assert.AreEqual(PikoText.Get(PikoLanguage.Turkish, expected), GeminiClient.Explain(task.Exception.GetBaseException(), PikoLanguage.Turkish), "HTTP " + status);
            }
            var offline = new GeminiClient(() => new PikoAiConfig { apiKey = TestKey }, () => PikoLanguage.English, null, new OfflineHandler()).Generate("{}", CancellationToken.None);
            yield return Finish(offline);
            Assert.AreEqual(PikoText.Get(PikoLanguage.English, "offline"), GeminiClient.Explain(offline.Exception.InnerException, PikoLanguage.English));
        }

        [UnityTest] public IEnumerator ErrorsNeverCarryTheKey()
        {
            var handler = new StubHandler();
            handler.Replies.Enqueue(Reply(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"API key not valid.\"}}"));
            var client = Client(handler);
            var task = client.Generate("{}", CancellationToken.None);
            yield return Finish(task);
            Assert.IsTrue(task.IsFaulted);
            var message = task.Exception.GetBaseException().Message;
            StringAssert.StartsWith("Gemini HTTP 400", message);
            StringAssert.DoesNotContain(TestKey, message);
            Assert.IsFalse(client.Busy, "A failed call left the client busy.");
            Assert.Throws<InvalidOperationException>(() => Client(handler, null, "  ").Generate("{}", CancellationToken.None));
        }
    }
}
#endif
