using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        GeminiClient gemini;
        VisualElement container, avatar, chatPanel, practiceHelp, stopSquare;
        Button capsule;
        Image face;
        Label capsuleText;
        Image practicePortrait;
        PikoPracticeVoice practiceVoice;
        ScrollView messagesScroll;
        TextField inputField;
        Button sendButton;
        Label progressBadge, practiceHint;
        Camera portraitCamera;
        GameObject modelRoot, cameraRoot;
        Vector3 portraitCenter, portraitRestPosition;
        GltfImport importer;
        bool importing;
        RenderTexture texture;
        Animation animationPlayer;
        CancellationTokenSource cancellation, requestCancellation;
        Action<string> statusMessage;
        Action releasePointer;
        Action<string> navigateHotspot;
        PikoAiConfig config;
        readonly PikoLearningState learningState = new PikoLearningState();
        readonly List<PikoChatMessage> history = new List<PikoChatMessage>();
        // As long as the closing transition in DesktopControls.uss.
        const int CloseMilliseconds = 220;
        bool waving, chatOpen, sending;
        PikoLanguage language = PikoLanguage.English;
        Button dismissButton, clearButton, closeButton;
        Label chatTitle, welcomeBubble, activeThinkingBubble;
        public event Action PracticeHintDismissed;
        internal void DismissPracticeHint() => PracticeHintDismissed?.Invoke();
        // For Piko in the scene (PikoSceneGuide): a question was sent, and its answer or a problem came back.
        public event Action<string> Asked;
        public event Action<string, bool> Answered;
        // The model is ready for a copy in the scene.
        public event Action ModelLoaded;
        public bool ModelReady => portraitCamera != null;
        bool inScene;
        // What is on screen now and its controls (DesktopBootstrap.DescribeScreen): read before each answer.
        public Func<string> DescribeScreen;

        public void Initialize(VisualElement anchor, Action<string> message, Action onReleasePointer = null, Action<string> onNavigateHotspot = null)
        {
            statusMessage = message;
            releasePointer = onReleasePointer;
            navigateHotspot = onNavigateHotspot;
            config = PikoAiConfig.Load();
            gemini = new GeminiClient(() => config, () => language, text => statusMessage?.Invoke(text), limit: TimeSpan.FromSeconds(30));

            container = new VisualElement(); container.AddToClassList("piko");
            container.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            BuildChatPanel();
            container.Add(chatPanel);

            // Closed, Piko is a capsule with his face; opened, he comes out of it and the chat opens beside him.
            avatar = new VisualElement(); avatar.AddToClassList("piko-avatar"); avatar.style.display = DisplayStyle.None;
            var button = new Button(() =>
            {
                Wave();
                if (!chatOpen) ToggleChat(true);
            });
            button.AddToClassList("piko-button");
            avatar.Add(button);

            container.Add(avatar);
            capsule = new Button(() => { ToggleChat(true); Wave(); }) { name = "piko-capsule" };
            capsule.AddToClassList("piko-capsule");
            face = new Image { scaleMode = ScaleMode.StretchToFill, uv = new Rect(.17f, .44f, .66f, .53f), pickingMode = PickingMode.Ignore };
            face.AddToClassList("piko-face"); capsule.Add(face);
            capsuleText = new Label { pickingMode = PickingMode.Ignore }; capsuleText.AddToClassList("piko-capsule-text"); capsule.Add(capsuleText);
            container.Add(capsule);
            BuildPracticeHelp();
            var voice = new GameObject("Piko practice voice");
            voice.transform.SetParent(transform, false);
            practiceVoice = voice.AddComponent<PikoPracticeVoice>();
            Attach(anchor);

            ApplyTexts();
            BuildHome();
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
            dismissButton = new Button(DismissPracticeHint) { text = "×" };
            dismissButton.AddToClassList("piko-practice-dismiss");
            var listen = new Button(() =>
            {
                if (practiceVoice?.Busy == true) { practiceVoice.SetHint(null); return; }
                UseNaturalVoice();
                practiceVoice?.SetHint(null);
                practiceVoice?.SetHint(PikoSpeech.ForVoice(practiceHint.text));
            }) { name = "piko-practice-listen" };
            listen.AddToClassList("piko-narrate");
            listen.schedule.Execute(() =>
            {
                var label = T(practiceVoice?.Busy == true ? "stop" : "listenHint");
                if (listen.text != label) listen.text = label;
            }).Every(100);
            header.Add(listen);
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
        public void PreparePracticeHint(string hint) { UseNaturalVoice(); practiceVoice?.Prepare(hint); }

        // Piko's one voice (Piper when installed), the same as in the room.
        void UseNaturalVoice()
        {
            if (practiceVoice == null) return;
            practiceVoice.Remote = PikoLocalVoice.VoiceFor(language);
        }
        // Loads Piko's voice as the practice begins, so the first hint is not kept waiting.
        public void WarmPracticeVoice() => practiceVoice?.Warm();

        public void ShowPracticeHint(string hint, bool newArrival = false)
        {
            if (practiceHelp == null) return;
            bool show = !string.IsNullOrWhiteSpace(hint);
            bool entering = show && (newArrival || !practiceHelp.ClassListContains("visible") || practiceHint.text != hint);
            if (show) practiceHint.text = hint;
            practiceHelp.EnableInClassList("visible", show);
            if (entering || !show) practiceVoice?.SetHint(null);
            ShowPracticeModel(show);
            if (!show) ClearPracticePresentation();
            else if (entering) BeginPracticeEntrance();
            UpdatePortraitPlayback();
        }

        // A training step in the scene: Piko arrives and says it. No bubble (it shows only in the practice room): the
        // step card has the words. Null stops the speech. Turkish needs Gemini's voice (the local one is English
        // only), so without a key Piko in Turkish leaves the step to the card.
        bool CanSay => language == PikoLanguage.English || PikoLocalVoice.CanSpeak(PikoLanguage.Turkish) || GeminiSpeech.HasKey;
        public void Speak(string text) => ShowPracticeHint(CanSay ? text : null);
        public void PrepareToSpeak(string text) { if (CanSay) PreparePracticeHint(text); }

        void UpdatePortraitPlayback()
        {
            if (portraitCamera != null) portraitCamera.enabled = true;
            if (animationPlayer != null && !animationPlayer.isPlaying) Idle();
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
            homeIntro = new Button(ToggleHomeIntro) { name = "piko-home-intro" };
            homeIntro.AddToClassList("piko-narrate");
            chatPanel.Add(homeIntro);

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
            stopSquare = new VisualElement { pickingMode = PickingMode.Ignore };
            stopSquare.AddToClassList("piko-stop-square");
            sendButton = new Button(OnSendButtonPressed);
            sendButton.AddToClassList("primary"); sendButton.AddToClassList("piko-send");
            inputRow.Add(inputField); inputRow.Add(sendButton);
            chatPanel.Add(inputRow);

            AddWelcomeMessage();
        }

        static void ConfigureChatCaret(TextField field)
        {
            const long blinkInterval = 500;
            var selection = field.textSelection;
            selection.selectAllOnFocus = false;
            selection.selectAllOnMouseUp = false;

            var blink = field.schedule.Execute(() =>
                selection.cursorColor = selection.cursorColor.a > 0f ? Color.clear : StudioTheme.Text)
                .Every(blinkInterval);
            blink.Pause();

            void RestartBlink()
            {
                selection.cursorColor = StudioTheme.Text;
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

        internal void UseClient(GeminiClient client) => gemini = client;
        internal void UseConfig(PikoAiConfig value) => config = value;

        internal void OpenChat()
        {
            if (container != null) container.style.display = DisplayStyle.Flex;
            if (!chatOpen) ToggleChat(true);
        }

        void OnSendButtonPressed()
        {
            if (sending) StopRequest();
            else SendFromInput();
        }

        void ShowSending(bool active)
        {
            sending = active;
            if (sendButton == null) return;
            sendButton.EnableInClassList("primary", !active);
            sendButton.EnableInClassList("btn--secondary", active);
            sendButton.SetEnabled(true);
            sendButton.text = T(active ? "stop" : "send");
            sendButton.style.minWidth = active && language == PikoLanguage.Turkish ? 92f : StyleKeyword.Null;
            if (stopSquare == null) return;
            if (active)
            {
                if (stopSquare.parent != sendButton) sendButton.Insert(0, stopSquare);
            }
            else if (stopSquare.parent == sendButton)
            {
                stopSquare.RemoveFromHierarchy();
            }
        }

        void StopRequest()
        {
            var cts = requestCancellation;
            requestCancellation = null;
            cts?.Cancel();
            if (activeThinkingBubble != null && activeThinkingBubble.parent == messagesScroll)
                messagesScroll.Remove(activeThinkingBubble);
            activeThinkingBubble = null;
            ShowSending(false);
            inputField?.Focus();
        }

        void ResetConversation()
        {
            var cts = requestCancellation;
            requestCancellation = null;
            cts?.Cancel();
            activeThinkingBubble = null;
            ShowSending(false);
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
            capsuleText.text = T("ask"); capsule.tooltip = T("toggleChat");
            ApplyHomeTexts();
            dismissButton.tooltip = T("dismissHint");
            chatTitle.text = T("chatTitle");
            clearButton.text = T("clear"); clearButton.tooltip = T("clearTip");
            closeButton.tooltip = T("closeChat");
            inputField.tooltip = T("inputTip");
            ShowSending(sending);
            if (welcomeBubble != null && history.Count == 0) welcomeBubble.text = T("welcome");
            UpdateProgressBadge();
        }

        void ToggleChat(bool open)
        {
            chatOpen = open;
            if (chatOpen)
            {
                capsule.style.display = DisplayStyle.None;
                chatPanel.style.display = avatar.style.display = DisplayStyle.Flex;
                if (homeBubble != null) homeBubble.style.display = DisplayStyle.None;
                // A frame in the capsule's place first, so the change to the open state is animated.
                container.schedule.Execute(() => { if (chatOpen) container.AddToClassList("piko--open"); }).ExecuteLater(20);
            }
            else
            {
                practiceVoice?.SetHint(null);
                container.RemoveFromClassList("piko--open");
                container.schedule.Execute(() =>
                {
                    if (chatOpen) return;
                    chatPanel.style.display = DisplayStyle.None;
                }).ExecuteLater(CloseMilliseconds);
            }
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

        // A question asked in the scene: the same conversation as the chat, which stays closed.
        public bool Ask(string text)
        {
            if (sending || string.IsNullOrWhiteSpace(text)) return false;
            _ = ProcessUserMessageAsync(text.Trim());
            return true;
        }

        public bool Sending => sending;

        // In a scene Piko lives in the room (PikoSceneGuide), so the corner capsule and its chat are hidden.
        public void SetInScene(bool value)
        {
            inScene = value;
            if (container == null) return;
            if (value && chatOpen) ToggleChat(false);
            if (value) { SetHomeMic(false); practiceVoice?.SetHint(null); if (homeBubble != null) homeBubble.style.display = DisplayStyle.None; }
            container.style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // A copy of Piko for the room, sharing the imported meshes and clips; null until the model has loaded.
        internal GameObject CreateSceneModel(Transform parent)
        {
            if (modelRoot == null || !ModelReady) return null;
            var copy = Instantiate(modelRoot, parent, false);
            copy.name = "Piko in the scene";
            copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity;
            foreach (var child in copy.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = parent.gameObject.layer;
            copy.SetActive(true);
            return copy;
        }

        async Task ProcessUserMessageAsync(string userText)
        {
            Asked?.Invoke(userText);
            AddBubble("user", userText);
            history.Add(new PikoChatMessage { role = "user", text = userText });

            // Deterministic 5-hotspot check when the user asks for a quiz before exploring enough points.
            if (PikoGeminiPayload.IsQuizIntent(userText) && !learningState.IsQuizUnlocked)
            {
                string lockReply = BuildQuizLockedReply();
                history.Add(new PikoChatMessage { role = "model", text = lockReply });
                AddBubble("assistant", lockReply);
                Answered?.Invoke(lockReply, false);
                Wave();
                return;
            }

            // Direct C# hotspot navigation matching (random or title/alias match without calling Gemini).
            if (learningState.TryMatchNavigationCommand(userText, out var matchedSpot, out bool isRandomSpot) && matchedSpot != null)
            {
                var description = matchedSpot.DescriptionIn(language);
                string navReply = isRandomSpot
                    ? T("tookRandom", matchedSpot.title, description)
                    : T("took", matchedSpot.title, description);
                history.Add(new PikoChatMessage { role = "model", text = navReply });
                AddBubble("assistant", navReply);
                Answered?.Invoke(navReply, false);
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
                    var noKey = WithSavedNote(T("noKey"), userText);
                    AddBubble("system", noKey);
                    Answered?.Invoke(noKey, true);
                    return;
                }
            }

            ShowSending(true);
            var thinkingBubble = activeThinkingBubble = AddBubble("assistant", T("thinking"));

            requestCancellation?.Cancel();
            var cts = requestCancellation = new CancellationTokenSource();
            var token = cts.Token;

            try
            {
                learningState.Screen = DescribeScreen?.Invoke();
                string payloadJson = PikoGeminiPayload.BuildRequestJson(learningState, history, language);
                string rawReply = await gemini.Generate(payloadJson, token);
                token.ThrowIfCancellationRequested();
                string cleanReply = PikoGeminiPayload.ExtractGotoHotspot(rawReply, out string gotoTarget);
                if (string.IsNullOrWhiteSpace(cleanReply)) cleanReply = T("taking");
                thinkingBubble.text = cleanReply;
                history.Add(new PikoChatMessage { role = "model", text = cleanReply });
                Answered?.Invoke(cleanReply, false);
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
            catch (Exception error) when (error is OperationCanceledException || token.IsCancellationRequested)
            {
                if (thinkingBubble.parent == messagesScroll) messagesScroll.Remove(thinkingBubble);
            }
            catch (Exception error)
            {
                if (history.Count > 0 && history[history.Count - 1].role == "user")
                    history.RemoveAt(history.Count - 1);
                Debug.LogWarning("Piko: no answer from Gemini: " + error.Message);
                thinkingBubble.text = WithSavedNote(GeminiClient.Explain(error, language), userText);
                Answered?.Invoke(thinkingBubble.text, true);
                thinkingBubble.RemoveFromClassList("piko-msg-assistant");
                thinkingBubble.AddToClassList("piko-msg-system");
            }
            finally
            {
                if (requestCancellation == cts)
                {
                    requestCancellation = null;
                    if (activeThinkingBubble == thinkingBubble) activeThinkingBubble = null;
                    ShowSending(false);
                }
                cts.Dispose();
                messagesScroll?.schedule.Execute(() =>
                {
                    if (messagesScroll.verticalScroller != null)
                        messagesScroll.verticalScroller.value = messagesScroll.verticalScroller.highValue;
                }).ExecuteLater(25);
            }
        }

        // Without Gemini, the scene's own words on the point the question is about.
        string WithSavedNote(string problem, string question)
        {
            var spot = learningState.PointAbout(question);
            var note = spot?.DescriptionIn(language);
            return string.IsNullOrWhiteSpace(note) ? problem : T("savedNote", problem, spot.title, note);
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
                importing = true;
                try
                {
                    if (!await importer.LoadFile(path, importSettings: new ImportSettings { AnimationMethod = AnimationMethod.Legacy }, cancellationToken: token) ||
                        !await importer.InstantiateMainSceneAsync(new GameObjectInstantiator(importer, modelRoot.transform, settings: new InstantiationSettings { Mask = ComponentType.Mesh | ComponentType.Animation, Layer = 30 }), token)) throw new InvalidDataException("Piko could not be loaded.");
                }
                finally { importing = false; if (this == null) importer.Dispose(); }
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
                var image = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore }; image.AddToClassList("piko-image"); button.Add(image); face.image = texture;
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
                ModelLoaded?.Invoke();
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
            if (animationPlayer == null || waving) return;
            waving = true; animationPlayer["Wave"].wrapMode = WrapMode.Once; animationPlayer.Play("Wave");
        }
        void OnDestroy()
        {
            var cts = requestCancellation;
            requestCancellation = null;
            cts?.Cancel();
            cancellation?.Cancel(); cancellation?.Dispose();
            // Its import jobs still write while it loads: the loader throws it away then.
            if (!importing) importer?.Dispose();
            if (texture != null) { texture.Release(); Destroy(texture); }
            if (modelRoot != null) Destroy(modelRoot); if (cameraRoot != null) Destroy(cameraRoot);
        }
    }
}

