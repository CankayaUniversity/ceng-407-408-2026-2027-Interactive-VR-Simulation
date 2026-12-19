using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class PikoPortrait : MonoBehaviour
    {
        const string ExpectedHash = "fd2338c12af77d767f769fdf0c06beba1b3279df78ceb6c36dbda2c5f82383ac";
        static readonly HttpClient GeminiClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(90)
        };
        VisualElement container, portrait, chatPanel, practiceHelp;
        Image practicePortrait;
        PikoPracticeVoice practiceVoice;
        ScrollView messagesScroll;
        TextField inputField;
        Button chatToggle, sendButton;
        Label progressBadge, practiceHint;
        Camera portraitCamera;
        GameObject modelRoot, cameraRoot;
        Vector3 portraitCenter, portraitRestPosition;
        GltfImport importer;
        RenderTexture texture;
        Animation animationPlayer;
        CancellationTokenSource cancellation, requestCancellation;
        Action<string> statusMessage;
        Action releasePointer;
        Action<string> navigateHotspot;
        PikoAiConfig config;
        readonly PikoLearningState learningState = new PikoLearningState();
        readonly List<PikoChatMessage> history = new List<PikoChatMessage>();
        bool waving, minimized, chatOpen, sending;
        PikoLanguage language = PikoLanguage.English;
        Button minimizeButton, dismissButton, clearButton, closeButton;
        Label chatTitle, welcomeBubble;
        public event Action PracticeHintDismissed;

        public void Initialize(VisualElement anchor, Action<string> message, Action onReleasePointer = null, Action<string> onNavigateHotspot = null)
        {
            statusMessage = message;
            releasePointer = onReleasePointer;
            navigateHotspot = onNavigateHotspot;
            config = PikoAiConfig.Load();

            container = new VisualElement(); container.AddToClassList("piko");
            container.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            BuildChatPanel();
            container.Add(chatPanel);

            var avatarColumn = new VisualElement(); avatarColumn.AddToClassList("piko-avatar");
            var button = new Button(() =>
            {
                Wave();
                if (!chatOpen) ToggleChat(true);
            });
            button.AddToClassList("piko-button");
            portrait = button; avatarColumn.Add(button);

            var controls = new VisualElement(); controls.AddToClassList("piko-controls");
            controls.Add(new Label("Piko"));
            chatToggle = new Button(() => ToggleChat(!chatOpen));
            controls.Add(chatToggle);
            minimizeButton = new Button(() =>
            {
                minimized = !minimized;
                portrait.style.display = minimized ? DisplayStyle.None : DisplayStyle.Flex;
                UpdatePortraitPlayback();
            }) { text = "− / +" };
            controls.Add(minimizeButton);
            avatarColumn.Add(controls);
            container.Add(avatarColumn);
            BuildPracticeHelp();
            var voice = new GameObject("Piko practice voice");
            voice.transform.SetParent(transform, false);
            practiceVoice = voice.AddComponent<PikoPracticeVoice>();
            Attach(anchor);

            ApplyTexts();
            cancellation = new CancellationTokenSource();
            _ = Load(button, message, cancellation.Token);
        }

        void BuildPracticeHelp()
        {
            practiceHelp = new VisualElement { pickingMode = PickingMode.Ignore };
            practiceHelp.AddToClassList("piko-practice-help");

            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("piko-practice-card");
            card.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.AddToClassList("piko-practice-header");
            header.Add(new Label("Piko") { name = "piko-practice-title", pickingMode = PickingMode.Ignore });
            dismissButton = new Button(() => PracticeHintDismissed?.Invoke()) { text = "×" };
            dismissButton.AddToClassList("piko-practice-dismiss");
            header.Add(dismissButton);
            card.Add(header);

            practiceHint = new Label { pickingMode = PickingMode.Ignore };
            practiceHint.AddToClassList("piko-practice-message");
            card.Add(practiceHint);
            practiceHelp.Add(card);

            practicePortrait = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            practicePortrait.style.display = DisplayStyle.None;
            practicePortrait.AddToClassList("piko-practice-portrait");
            practiceHelp.Add(practicePortrait);
        }

        // Speaks the hint in the background now, so it plays at once if it is shown.
        public void PreparePracticeHint(string hint) => practiceVoice?.Prepare(hint);
        // Loads Piko's voice as the practice begins, so the first hint is not kept waiting.
        public void WarmPracticeVoice() => practiceVoice?.Warm();

        public void ShowPracticeHint(string hint, bool newArrival = false)
        {
            bool show = !string.IsNullOrWhiteSpace(hint);
            bool entering = show && (newArrival || !practiceHelp.ClassListContains("visible") || practiceHint.text != hint);
            if (show) practiceHint.text = hint;
            practiceHelp.EnableInClassList("visible", show);
            practiceVoice?.SetHint(show ? hint : null);
            ShowPracticeModel(show);
            if (!show) ClearPracticePresentation();
            else if (entering) BeginPracticeEntrance();
            UpdatePortraitPlayback();
        }

        // A training step in the scene: Piko arrives and says it. No bubble (it shows only in the practice room): the
        // step card has the words. Null stops the speech. The voice is English and makes nonsense of Turkish, so with
        // Piko in Turkish the card alone has the step.
        bool CanSay => language == PikoLanguage.English;
        public void Speak(string text) => ShowPracticeHint(CanSay ? text : null);
        public void PrepareToSpeak(string text) { if (CanSay) PreparePracticeHint(text); }

        bool PortraitActive => !minimized || practiceHelp.ClassListContains("visible");

        void UpdatePortraitPlayback()
        {
            if (portraitCamera != null) portraitCamera.enabled = PortraitActive;
            if (animationPlayer == null) return;
            if (!PortraitActive) animationPlayer.Stop();
            else if (!animationPlayer.isPlaying) Idle();
        }

        void BuildChatPanel()
        {
            chatPanel = new VisualElement();
            chatPanel.AddToClassList("piko-chat-panel");
            chatPanel.style.display = DisplayStyle.None;

            var header = new VisualElement(); header.AddToClassList("piko-chat-header");
            var titleGroup = new VisualElement(); titleGroup.AddToClassList("piko-chat-title-group");
            chatTitle = new Label(); chatTitle.AddToClassList("piko-chat-title");
            progressBadge = new Label(); progressBadge.AddToClassList("piko-progress-badge");
            titleGroup.Add(chatTitle); titleGroup.Add(progressBadge);
            header.Add(titleGroup);

            clearButton = new Button(ResetConversation);
            clearButton.AddToClassList("piko-header-btn");
            closeButton = new Button(() => ToggleChat(false)) { text = "×" };
            closeButton.AddToClassList("piko-header-btn");
            header.Add(clearButton); header.Add(closeButton);
            chatPanel.Add(header);

            messagesScroll = new ScrollView(); messagesScroll.AddToClassList("piko-messages");
            chatPanel.Add(messagesScroll);

            var inputRow = new VisualElement(); inputRow.AddToClassList("piko-input-row");
            inputField = new TextField { value = "" };
            inputField.AddToClassList("piko-input");
            ConfigureChatCaret(inputField);
            inputField.RegisterCallback<FocusInEvent>(_ => releasePointer?.Invoke());
            inputField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if ((evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) && !evt.shiftKey)
                {
                    evt.StopPropagation();
                    SendFromInput();
                }
            }, TrickleDown.TrickleDown);
            sendButton = new Button(SendFromInput);
            sendButton.AddToClassList("primary"); sendButton.AddToClassList("piko-send");
            inputRow.Add(inputField); inputRow.Add(sendButton);
            chatPanel.Add(inputRow);

            AddWelcomeMessage();
        }

        static void ConfigureChatCaret(TextField field)
        {
            const long blinkInterval = 500;
            var selection = field.textSelection;
            Color visibleColor = new Color32(234, 239, 248, 255);
            selection.selectAllOnFocus = false;
            selection.selectAllOnMouseUp = false;

            var blink = field.schedule.Execute(() =>
                selection.cursorColor = selection.cursorColor.a > 0f ? Color.clear : visibleColor)
                .Every(blinkInterval);
            blink.Pause();

            void RestartBlink()
            {
                selection.cursorColor = visibleColor;
                blink.ExecuteLater(blinkInterval);
            }

            void RestartWhileFocused()
            {
                if (blink.isActive) RestartBlink();
            }

            field.RegisterCallback<FocusInEvent>(_ => RestartBlink());
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                blink.Pause();
                selection.cursorColor = Color.clear;
            });
            field.RegisterCallback<KeyDownEvent>(_ => RestartWhileFocused(), TrickleDown.TrickleDown);
            field.RegisterCallback<PointerDownEvent>(_ => RestartWhileFocused(), TrickleDown.TrickleDown);
            field.RegisterValueChangedCallback(_ => RestartWhileFocused());
        }

        void AddWelcomeMessage()
        {
            welcomeBubble = AddBubble("assistant", T("welcome"));
        }

        void ResetConversation()
        {
            requestCancellation?.Cancel();
            sending = false;
            sendButton?.SetEnabled(true);
            history.Clear();
            messagesScroll.Clear();
            AddWelcomeMessage();
            statusMessage?.Invoke(T("cleared"));
        }

        // Piko speaks the language chosen in Settings; a conversation already under way stays as it was written.
        // The Gemini key was saved or removed in Settings: read it again.
        public void ReloadKey() => config = PikoAiConfig.Load();

        public void SetLanguage(PikoLanguage value)
        {
            language = value;
            ApplyTexts();
        }

        string T(string key, params object[] args) => args.Length == 0 ? PikoText.Get(language, key) : PikoText.Format(language, key, args);

        void ApplyTexts()
        {
            if (container == null) return;
            portrait.tooltip = T("talk");
            chatToggle.text = T("chat"); chatToggle.tooltip = T("toggleChat");
            minimizeButton.tooltip = T("minimize");
            dismissButton.tooltip = T("dismissHint");
            chatTitle.text = T("chatTitle");
            clearButton.text = T("clear"); clearButton.tooltip = T("clearTip");
            closeButton.tooltip = T("closeChat");
            inputField.tooltip = T("inputTip");
            sendButton.text = T("send");
            if (welcomeBubble != null && history.Count == 0) welcomeBubble.text = T("welcome");
            UpdateProgressBadge();
        }

        void ToggleChat(bool open)
        {
            chatOpen = open;
            if (chatPanel != null) chatPanel.style.display = chatOpen ? DisplayStyle.Flex : DisplayStyle.None;
            chatToggle?.EnableInClassList("selected", chatOpen);
            if (chatOpen)
            {
                releasePointer?.Invoke();
                inputField?.Focus();
            }
        }

        public void SetProject(TrainingProject project)
        {
            learningState.SetProject(project);
            UpdateProgressBadge();
        }

        public void SetActiveArea(string areaId)
        {
            learningState.SetActiveArea(areaId);
            UpdateProgressBadge();
        }

        public void NotifyHotspotVisited(string hotspotId)
        {
            bool newlyVisited = learningState.RecordHotspotVisit(hotspotId);
            UpdateProgressBadge();
            if (newlyVisited && learningState.VisitedHotspotCount == learningState.RequiredHotspotsForQuiz)
            {
                AddBubble("assistant", T("quizReady", learningState.RequiredHotspotsForQuiz));
                Wave();
            }
        }

        void UpdateProgressBadge()
        {
            if (progressBadge == null) return;
            if (learningState.Project == null)
            {
                progressBadge.text = T("home");
                progressBadge.EnableInClassList("ready", false);
                return;
            }
            int visited = learningState.VisitedHotspotCount;
            int required = learningState.RequiredHotspotsForQuiz;
            int total = learningState.TotalHotspots;
            bool unlocked = learningState.IsQuizUnlocked;
            progressBadge.text = unlocked
                ? T("progressReady", visited, total)
                : T("progress", visited, required, Math.Max(0, required - visited));
            progressBadge.EnableInClassList("ready", unlocked);
        }

        Label AddBubble(string type, string text)
        {
            var bubble = new Label(text);
            bubble.AddToClassList("piko-msg");
            bubble.AddToClassList("piko-msg-" + type);
            messagesScroll.Add(bubble);
            messagesScroll.schedule.Execute(() =>
            {
                if (messagesScroll.verticalScroller != null)
                    messagesScroll.verticalScroller.value = messagesScroll.verticalScroller.highValue;
            }).ExecuteLater(25);
            return bubble;
        }

        // Opens the chat and asks about a point as if the user had typed it (a point card's "Ask Piko about this" on the
        // home screen). Nothing is sent while an answer is still on its way.
        public void AskAbout(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return;
            if (!chatOpen) ToggleChat(true);
            if (sending) return;
            _ = ProcessUserMessageAsync(T("askAbout", title.Trim()));
        }

        void SendFromInput()
        {
            if (sending || inputField == null) return;
            string userText = inputField.value?.Trim() ?? "";
            if (userText.Length == 0) return;
            inputField.value = "";
            _ = ProcessUserMessageAsync(userText);
        }

        async Task ProcessUserMessageAsync(string userText)
        {
            AddBubble("user", userText);
            history.Add(new PikoChatMessage { role = "user", text = userText });

            // Deterministic 5-hotspot check when the user asks for a quiz before exploring enough points.
            if (PikoGeminiPayload.IsQuizIntent(userText) && !learningState.IsQuizUnlocked)
            {
                string lockReply = BuildQuizLockedReply();
                history.Add(new PikoChatMessage { role = "model", text = lockReply });
                AddBubble("assistant", lockReply);
                Wave();
                return;
            }

            // Direct C# hotspot navigation matching (random or title/alias match without calling Gemini).
            if (learningState.TryMatchNavigationCommand(userText, out var matchedSpot, out bool isRandomSpot) && matchedSpot != null)
            {
                string navReply = isRandomSpot
                    ? T("tookRandom", matchedSpot.title, matchedSpot.description)
                    : T("took", matchedSpot.title, matchedSpot.description);
                history.Add(new PikoChatMessage { role = "model", text = navReply });
                AddBubble("assistant", navReply);
                NotifyHotspotVisited(matchedSpot.id);
                navigateHotspot?.Invoke(matchedSpot.id);
                Wave();
                return;
            }

            if (string.IsNullOrWhiteSpace(config.apiKey))
            {
                config = PikoAiConfig.Load();
                if (string.IsNullOrWhiteSpace(config.apiKey))
                {
                    AddBubble("system", T("noKey"));
                    return;
                }
            }

            sending = true;
            sendButton?.SetEnabled(false);
            var thinkingBubble = AddBubble("assistant", T("thinking"));

            requestCancellation?.Cancel();
            requestCancellation?.Dispose();
            requestCancellation = new CancellationTokenSource();
            var token = requestCancellation.Token;

            try
            {
                string payloadJson = PikoGeminiPayload.BuildRequestJson(learningState, history, language);
                string rawReply = await SendGeminiWithFallbackAsync(payloadJson, token);
                if (token.IsCancellationRequested) return;
                string cleanReply = PikoGeminiPayload.ExtractGotoHotspot(rawReply, out string gotoTarget);
                if (string.IsNullOrWhiteSpace(cleanReply)) cleanReply = T("taking");
                thinkingBubble.text = cleanReply;
                history.Add(new PikoChatMessage { role = "model", text = cleanReply });
                Wave();

                if (!string.IsNullOrWhiteSpace(gotoTarget))
                {
                    string resolvedHotspotId = learningState.ResolveHotspotId(gotoTarget);
                    if (!string.IsNullOrWhiteSpace(resolvedHotspotId))
                    {
                        NotifyHotspotVisited(resolvedHotspotId);
                        navigateHotspot?.Invoke(resolvedHotspotId);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (thinkingBubble.parent == messagesScroll) messagesScroll.Remove(thinkingBubble);
            }
            catch (Exception error)
            {
                if (history.Count > 0 && history[history.Count - 1].role == "user")
                    history.RemoveAt(history.Count - 1);
                thinkingBubble.text = T("noReply", error.Message);
                thinkingBubble.RemoveFromClassList("piko-msg-assistant");
                thinkingBubble.AddToClassList("piko-msg-system");
            }
            finally
            {
                sending = false;
                sendButton?.SetEnabled(true);
                messagesScroll?.schedule.Execute(() =>
                {
                    if (messagesScroll.verticalScroller != null)
                        messagesScroll.verticalScroller.value = messagesScroll.verticalScroller.highValue;
                }).ExecuteLater(25);
            }
        }

        string BuildQuizLockedReply()
        {
            if (learningState.Project == null)
                return T("lockedNoScene", PikoLearningState.DefaultRequiredHotspots);

            int visited = learningState.VisitedHotspotCount;
            int required = learningState.RequiredHotspotsForQuiz;
            int remaining = Math.Max(1, required - visited);
            var unvisited = learningState.UnvisitedHotspots().Take(3).Select(h => "'" + h.title + "'").ToList();
            string suggestions = unvisited.Count > 0 ? T("lockedSuggest", string.Join(", ", unvisited)) : "";
            return T("locked", visited, required, remaining, suggestions);
        }

        async Task<string> SendGeminiWithFallbackAsync(string payloadJson, CancellationToken token)
        {
            string primaryModel = string.IsNullOrWhiteSpace(config.model) ? PikoAiConfig.DefaultModel : config.model;
            try
            {
                return await PostGeminiWithRetryAsync(primaryModel, payloadJson, token);
            }
            catch (GeminiHttpException primaryError) when (
                primaryModel != PikoAiConfig.FallbackModel &&
                IsTransientOrQuotaError(primaryError.StatusCode))
            {
                statusMessage?.Invoke(T("fallbackModel", primaryModel, primaryError.StatusCode, PikoAiConfig.FallbackModel));
                await Task.Delay(1200, token);
                return await PostGeminiWithRetryAsync(PikoAiConfig.FallbackModel, payloadJson, token);
            }
        }

        static bool IsTransientOrQuotaError(long statusCode) =>
            statusCode == 429 || statusCode == 500 || statusCode == 502 || statusCode == 503 || statusCode == 504 || statusCode == 404;

        async Task<string> PostGeminiWithRetryAsync(string modelName, string payloadJson, CancellationToken token)
        {
            try
            {
                return await PostGeminiRequestAsync(modelName, payloadJson, token);
            }
            catch (GeminiHttpException firstError) when (
                firstError.StatusCode == 503 || firstError.StatusCode == 429 || firstError.StatusCode == 500)
            {
                statusMessage?.Invoke(T("retrying", firstError.StatusCode));
                await Task.Delay(1300, token);
                return await PostGeminiRequestAsync(modelName, payloadJson, token);
            }
        }

        async Task<string> PostGeminiRequestAsync(string modelName, string payloadJson, CancellationToken token)
        {
            string url = "https://generativelanguage.googleapis.com/v1beta/models/" + modelName + ":generateContent";
            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
                request.Headers.Add("x-goog-api-key", config.apiKey.Trim());
                try
                {
                    using (var response = await GeminiClient.SendAsync(request, token))
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        token.ThrowIfCancellationRequested();
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = (int)response.StatusCode;
                            var detail = PikoGeminiPayload.ReadErrorMessage(body) ?? response.ReasonPhrase;
                            throw new GeminiHttpException(status, $"Gemini HTTP {status}: {detail}");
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

        sealed class GeminiHttpException : Exception
        {
            public long StatusCode { get; }
            public GeminiHttpException(long statusCode, string message) : base(message) => StatusCode = statusCode;
        }

        public void Attach(VisualElement anchor)
        {
            if (container != null && container.parent != anchor)
            {
                container.RemoveFromHierarchy();
                anchor.Add(container);
                practiceHelp.RemoveFromHierarchy();
                anchor.Add(practiceHelp);
            }
        }

        async Task Load(Button button, Action<string> message, CancellationToken token)
        {
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "WorkplaceStudio", "guides", "piko.glb");
                if (!File.Exists(path)) { container.style.display = DisplayStyle.None; return; }
                GlbFiles.Verify(path, ExpectedHash);
                modelRoot = new GameObject("Piko portrait"); modelRoot.transform.SetParent(transform); modelRoot.transform.position = new Vector3(1000, 0, 0);
                importer = new GltfImport(downloadProvider: new NoExternalDownloads());
                if (!await importer.LoadFile(path, importSettings: new ImportSettings { AnimationMethod = AnimationMethod.Legacy }, cancellationToken: token) ||
                    !await importer.InstantiateMainSceneAsync(new GameObjectInstantiator(importer, modelRoot.transform, settings: new InstantiationSettings { Mask = ComponentType.Mesh | ComponentType.Animation, Layer = 30 }), token)) throw new InvalidDataException("Piko could not be loaded.");
                token.ThrowIfCancellationRequested();
                foreach (var child in modelRoot.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                animationPlayer = modelRoot.GetComponentInChildren<Animation>(true);
                if (animationPlayer == null || animationPlayer["Idle"] == null || animationPlayer["Wave"] == null) throw new InvalidDataException("Piko Idle/Wave animation clips were not found.");
                animationPlayer.Play("Idle"); animationPlayer["Idle"].time = 0; animationPlayer.Sample();
                Bounds bounds = BoundsOfModel();
                animationPlayer.Play("Wave");
                for (int i = 0; i <= 10; i++)
                {
                    animationPlayer["Wave"].time = animationPlayer["Wave"].length * i / 10;
                    animationPlayer.Sample();
                    bounds.Encapsulate(BoundsOfModel());
                }
                Idle();
                texture = new RenderTexture(256, 320, 24, RenderTextureFormat.ARGB32); texture.Create();
                var image = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore }; image.AddToClassList("piko-image"); button.Add(image);
                practicePortrait.image = texture;
                cameraRoot = new GameObject("Piko portrait camera"); cameraRoot.transform.SetParent(transform);
                portraitCamera = cameraRoot.AddComponent<Camera>(); portraitCamera.cullingMask = 1 << 30; portraitCamera.clearFlags = CameraClearFlags.SolidColor;
                portraitCamera.backgroundColor = Color.clear; portraitCamera.targetTexture = texture; portraitCamera.nearClipPlane = .01f; portraitCamera.farClipPlane = 100;
                portraitCamera.fieldOfView = 38;
                float horizontalSpan = new Vector2(bounds.size.x, bounds.size.z).magnitude;
                float distance = Mathf.Max(bounds.size.y, horizontalSpan / .8f) / (2 * Mathf.Tan(portraitCamera.fieldOfView * Mathf.Deg2Rad / 2)) * 1.12f + bounds.size.z / 2;
                portraitCenter = bounds.center;
                portraitHeight = bounds.size.y;
                portraitRestPosition = modelRoot.transform.position;
                cameraRoot.transform.position = bounds.center + new Vector3(.08f, .03f, 1).normalized * distance;
                cameraRoot.transform.LookAt(bounds.center);
                var lightRoot = new GameObject("Piko key light"); lightRoot.transform.SetParent(cameraRoot.transform);
                var light = lightRoot.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2; light.cullingMask = 1 << 30; lightRoot.transform.rotation = Quaternion.Euler(30, 150, 0);
                bool showingHint = practiceHelp.ClassListContains("visible");
                ShowPracticeModel(showingHint);
                if (showingHint) BeginPracticeEntrance();
                UpdatePortraitPlayback();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!token.IsCancellationRequested) { container.style.display = DisplayStyle.None; message(T("loadFailed", error.Message)); } }
        }
        Bounds BoundsOfModel()
        {
            var renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidDataException("Piko geometry is missing.");
            var bounds = renderers[0].bounds; foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds); return bounds;
        }
        void Idle()
        {
            waving = false; if (animationPlayer == null) return;
            animationPlayer["Idle"].wrapMode = WrapMode.Loop; animationPlayer.Play("Idle");
        }
        void Wave()
        {
            if (animationPlayer == null || waving || !PortraitActive) return;
            waving = true; animationPlayer["Wave"].wrapMode = WrapMode.Once; animationPlayer.Play("Wave");
        }
        void OnDestroy()
        {
            requestCancellation?.Cancel(); requestCancellation?.Dispose();
            cancellation?.Cancel(); cancellation?.Dispose(); importer?.Dispose();
            if (texture != null) { texture.Release(); Destroy(texture); }
            if (modelRoot != null) Destroy(modelRoot); if (cameraRoot != null) Destroy(cameraRoot);
        }
    }
}

