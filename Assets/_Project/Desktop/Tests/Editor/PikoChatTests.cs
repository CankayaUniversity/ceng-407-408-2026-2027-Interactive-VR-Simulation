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
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class PikoChatTests
    {
        sealed class StubHandler : HttpMessageHandler
        {
            public readonly Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>();
            public readonly List<string> Urls = new List<string>();
            public TaskCompletionSource<bool> Gate;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Urls.Add(request.RequestUri.ToString());
                if (Gate != null) using (token.Register(() => Gate.TrySetCanceled())) await Gate.Task;
                return Replies.Dequeue();
            }
        }

        InputGateTestWindow window;
        GameObject host;

        [TearDown] public void TearDown()
        {
            if (host != null) Object.DestroyImmediate(host);
            host = null;
            if (window != null) window.Close();
            window = null;
        }

        static HttpResponseMessage Ok(string text) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"" + text + "\"}]}}]}")
            };

        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            button.Focus();
            using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
        }

        // Piko loads its model with glTFast, which needs play mode.
        [UnityTest] public IEnumerator StopCancelsTheWaitAndKeepsTheQuestion()
        {
            yield return new EnterPlayMode();
            yield return StopCancelsTheWaitAndKeepsTheQuestionInPlayMode();
        }

        IEnumerator StopCancelsTheWaitAndKeepsTheQuestionInPlayMode()
        {
            window = ScriptableObject.CreateInstance<InputGateTestWindow>();
            window.ShowUtility();
            window.position = new Rect(50, 50, 1200, 800);
            var ui = window.rootVisualElement;
            host = new GameObject("PikoChatTest");
            var piko = host.AddComponent<PikoPortrait>();
            var notices = new List<string>();
            piko.Initialize(ui, notices.Add);

            var handler = new StubHandler { Gate = new TaskCompletionSource<bool>() };
            handler.Replies.Enqueue(Ok("unused"));
            var testConfig = new PikoAiConfig { apiKey = "test-key" };
            piko.UseConfig(testConfig);
            piko.UseClient(new GeminiClient(() => testConfig, () => PikoLanguage.English, notices.Add, handler));
            piko.OpenChat();
            yield return null;

            var input = ui.Q<TextField>(className: "piko-input");
            var send = ui.Q<Button>(className: "piko-send");
            var messages = ui.Q<ScrollView>(className: "piko-messages").contentContainer;

            input.value = "What is this room?";
            Press(send);

            for (var end = DateTime.UtcNow.AddSeconds(5); handler.Urls.Count < 1 && DateTime.UtcNow < end;)
                yield return null;
            Assert.That(handler.Urls.Count, Is.EqualTo(1));

            Assert.That(send.text, Is.EqualTo("Stop"));
            Assert.That(send.ClassListContains("btn--secondary"), Is.True);
            Assert.That(send.ClassListContains("primary"), Is.False);
            Assert.That(send.enabledSelf, Is.True);
            Assert.That(send.Q(className: "piko-stop-square"), Is.Not.Null);
            Assert.That(messages.Query<Label>(className: "piko-msg").ToList()
                .Any(l => l.text == PikoText.Get(PikoLanguage.English, "thinking")), Is.True);

            Press(send);
            for (int i = 0; i < 5; i++) yield return null;

            var labels = messages.Query<Label>(className: "piko-msg").ToList();
            Assert.That(labels.Any(l => l.text == PikoText.Get(PikoLanguage.English, "thinking")), Is.False);
            Assert.That(messages.Query<Label>(className: "piko-msg-user").ToList()
                .Any(l => l.text == "What is this room?"), Is.True);
            Assert.That(messages.Query<Label>(className: "piko-msg-system").ToList(), Is.Empty);
            Assert.That(notices, Is.Empty);
            Assert.That(send.text, Is.EqualTo("Send"));
            Assert.That(send.ClassListContains("primary"), Is.True);
            Assert.That(send.ClassListContains("btn--secondary"), Is.False);
            Assert.That(send.Q(className: "piko-stop-square"), Is.Null);
            Assert.That(input.enabledSelf, Is.True);
        }
    }
}
#endif
