using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Piko in the room of every scene: he glides beside the learner, flies to an information point that is opened and
    // reads it aloud with the words in a bubble over his head, flies ahead to the place of each training step, and
    // answers questions from the ask bar in the same way. It reads only the session's scene, the project's points and
    // the runner, so a shipped room, a generated one and a splat room all get him. Quiet and further back in an exam.
    public sealed class PikoSceneGuide : ISceneComponent
    {
        const float BubbleWidth = 340f, LingerSeconds = 2.5f;
        readonly PikoPortrait portrait;
        readonly TrainingRunner runner;
        readonly Func<VisualElement> stageOf;
        readonly Func<Hotspot, Vector3> pointPosition;
        readonly Func<PikoLanguage> language;
        readonly Func<bool> suppressed;
        SceneContext context;
        GameObject body;
        PikoCompanion companion;
        PikoPracticeVoice voice;
        VisualElement stage, sceneTitle, bubble, ask, arrow, chat;
        Label bubbleTitle, bubbleText, arrowLabel, chatTitle, chatEmpty;
        TextField askField;
        Button askSend, chatToggle, chatClose, micToggle, roomIntro, dismissHint;
        string guidance;
        bool readingPoint;
        public bool Speaking => voice?.Busy == true;
        readonly PikoMicrophone mic = new PikoMicrophone();
        bool hearing, warmed;
        System.Threading.CancellationTokenSource hearingCancel;
        ScrollView chatList;
        Label pendingAnswer;
        const string ChatOpenKey = "WorkplaceStudio.PikoSceneChat";
        const int ChatLimit = 80;
        bool chatOpen = PlayerPrefs.GetInt(ChatOpenKey, 0) == 1;
        IVisualElementScheduledItem ticker;
        TrainingRun run;
        bool shown, waitingAnswer, wasTalking;
        bool? applied;
        float bubbleUntil;

        public PikoSceneGuide(PikoPortrait portrait, TrainingRunner runner, Func<VisualElement> stage, Func<Hotspot, Vector3> pointPosition,
            Func<PikoLanguage> language, Func<bool> suppressed)
        {
            this.portrait = portrait; this.runner = runner; stageOf = stage; this.pointPosition = pointPosition;
            this.language = language; this.suppressed = suppressed;
        }

        public bool Present => companion != null;
        bool Exam => (runner != null && runner.Active && runner.Mode == TrainingMode.Exam) || (practice && practiceExam);
        bool practice, practiceExam;
        Vector3 practiceRest;
        void PracticeRest() { if (practice) companion.Return(practiceRest); else companion.Follow(); }
        string T(string key) => PikoText.Get(language(), key);

        public void Attach(SceneContext context)
        {
            this.context = context;
            if (context.Scene == null || context.Navigation?.View == null) return;
            body = new GameObject("Piko in the scene");
            companion = body.AddComponent<PikoCompanion>();
            companion.Initialize(context.Navigation.View, context.Scene.Bounds);
            var voiceObject = new GameObject("Piko scene voice"); voiceObject.transform.SetParent(body.transform, false);
            voice = voiceObject.AddComponent<PikoPracticeVoice>();
            if (portrait != null)
            {
                portrait.ModelLoaded += Dress; portrait.Asked += OnAsked; portrait.Answered += OnAnswered;
                if (portrait.ModelReady) Dress();
            }
            if (runner != null) { runner.Started += OnRunStarted; runner.Ended += OnRunEnded; }
            BuildUi();
            Apply();
        }

        public void Detach()
        {
            if (portrait != null) { portrait.ModelLoaded -= Dress; portrait.Asked -= OnAsked; portrait.Answered -= OnAnswered; portrait.SetInScene(false); }
            if (runner != null) { runner.Started -= OnRunStarted; runner.Ended -= OnRunEnded; }
            ReleaseRun();
            SetMic(false);
            StopNarration();
            ticker?.Pause(); ticker = null;
            bubble?.RemoveFromHierarchy(); ask?.RemoveFromHierarchy(); arrow?.RemoveFromHierarchy(); chat?.RemoveFromHierarchy();
            bubble = ask = arrow = chat = null; chatList = null; pendingAnswer = null;
            if (body != null) UnityEngine.Object.Destroy(body);
            body = null; companion = null; voice = null; context = null; shown = false; applied = null;
        }

        // The scene is on screen (not the home screen's backdrop): Piko comes into the room.
        public void SetShown(bool value)
        {
            if (shown == value) return;
            shown = value;
            if (value) companion?.Place();
            Apply();
        }

        // Descriptions and step hints are read only on request.
        void ToggleRoomIntro()
        {
            if (Speaking) { StopNarration(); return; }
            readingPoint = false;
            var project = context?.Project;
            if (project == null || companion == null || !shown || suppressed() || Exam || waitingAnswer) return;
            if (!string.IsNullOrWhiteSpace(guidance)) { SayAloud(guidance); return; }
            var spots = project.editor?.hotspots;
            var overview = spots?.FirstOrDefault(h => h != null && ((h.id ?? "").IndexOf("overview", StringComparison.OrdinalIgnoreCase) >= 0
                || (h.title ?? "").IndexOf("overview", StringComparison.OrdinalIgnoreCase) >= 0 || (h.title ?? "").IndexOf("genel bak", StringComparison.OrdinalIgnoreCase) >= 0));
            var words = PikoText.Format(language(), "sceneHello", project.title);
            var summary = overview?.DescriptionIn(language());
            if (!string.IsNullOrWhiteSpace(summary)) words += " " + summary.Trim();
            int count = spots?.Count ?? 0;
            var names = spots?.Where(h => h != null && !string.IsNullOrWhiteSpace(h.title)).Select(h => h.title.Trim()).Distinct().Take(8).ToList();
            if (names != null && names.Count > 0) words += " " + PikoText.Format(language(), "scenePoints", count, string.Join(", ", names));
            companion.Play(PikoCompanion.Pose.Wave);
            ShowBubble(null, words);
            AddChat(false, null, words);
            SayAloud(words);
        }

        void Apply()
        {
            bool on = shown && !suppressed();
            if (body != null && body.activeSelf != on) body.SetActive(on);
            if (applied == on) return;
            applied = on;
            if (ask != null) ask.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            ShowChat(on && chatOpen && !Exam);
            if (!on) { StopNarration(); if (arrow != null) arrow.style.display = DisplayStyle.None; }
            portrait?.SetInScene(on);
            if (askField != null) askField.textEdition.placeholder = T("sceneAsk");
        }

        void Dress()
        {
            if (companion == null || portrait == null) return;
            companion.Dress(portrait.CreateSceneModel(body.transform));
        }

        public void StopPoint()
        {
            if (readingPoint) StopNarration();
        }

        void StopNarration()
        {
            voice?.SetHint(null);
            if (readingPoint && companion != null) companion.Follow();
            readingPoint = false;
            HideBubble();
        }

        public void TogglePoint(Hotspot spot)
        {
            if (Speaking) { StopNarration(); return; }
            if (spot == null || companion == null || !shown || suppressed() || Exam || waitingAnswer) return;
            readingPoint = true;
            var position = pointPosition(spot);
            companion.Visit(position, position);
            companion.Play(PikoCompanion.Pose.Point);
            var description = spot.DescriptionIn(language());
            ShowBubble(spot.title, description);
            AddChat(false, spot.title, description);
            SayAloud(PikoSpeech.PointWords(spot.title, description));
        }

        // A device's training room: Piko flies along into it, says each hint beside the part to use, and keeps quiet
        // and further back in its exam.
        public void EnterPractice(Bounds room, Bounds device, Vector3 viewForward, bool exam)
        {
            if (companion == null) return;
            StopNarration();
            guidance = null;
            practice = true; practiceExam = exam;
            companion.UseRoom(room);
            companion.Reserved = exam;
            // He waits beside the equipment, on the side away from the hand-rub stand, not in front of the view.
            // The room's view, not the camera now: it is still flying there.
            var away = Vector3.ProjectOnPlane(viewForward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, away);
            float reach = Mathf.Abs(device.extents.x * right.x) + Mathf.Abs(device.extents.z * right.z);
            float depth = Mathf.Abs(device.extents.x * away.x) + Mathf.Abs(device.extents.z * away.z);
            // A little behind the equipment, so in a close view he is beside it and not filling the screen.
            var rest = device.center + right * (reach + (exam ? .55f : .35f)) + away * (depth + .5f);
            // Level with the lower half of the equipment: the task list is in the top right of the view.
            rest.y = Mathf.Clamp(device.min.y + .3f, room.min.y + .45f, room.min.y + 1.5f);
            practiceRest = rest;
            companion.Park(rest);
            HideBubble(); voice?.SetHint(null);
            applied = null;
        }

        public void LeavePractice()
        {
            if (!practice) return;
            practice = false; practiceExam = false;
            guidance = null;
            if (companion == null) return;
            companion.UseRoom(null);
            companion.Reserved = runner != null && runner.Active && runner.Mode == TrainingMode.Exam;
            companion.Follow();
            HideBubble(); voice?.SetHint(null);
            applied = null;
        }

        // A practice hint points to the part to use. The learner can listen from the chat.
        public void PracticeHint(string text, Bounds? part)
        {
            if (companion == null) return;
            StopNarration();
            guidance = text;
            if (string.IsNullOrWhiteSpace(text)) { PracticeRest(); return; }
            if (!shown || Exam) return;
            if (part is Bounds b)
            {
                // Beside the part at its own height: in a close view a spot above the device is out of the picture.
                companion.Visit(b.center, b.center - Vector3.up * .1f);
                companion.Play(PikoCompanion.Pose.Point);
            }
            ShowBubble(null, text);
            AddChat(false, null, text);
        }

        // A training step's words (PikoGuide); null stops Piko.
        public void Say(string text)
        {
            if (companion == null) return;
            StopNarration();
            guidance = text;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (!shown || Exam) return;
            ShowBubble(null, text);
            AddChat(false, null, text);
        }

        public void Prepare(string text)
        {
            if (voice == null || string.IsNullOrWhiteSpace(text) || Exam) return;
            ChooseVoice();
            voice.Prepare(PikoSpeech.ForVoice(text));
        }

        void SayAloud(string text)
        {
            if (voice == null) return;
            ChooseVoice();
            voice.SetHint(null);
            voice.SetHint(PikoSpeech.ForVoice(text));
        }

        // Piper speaks every line when it is installed; else the local English voice or Gemini; else the bubble alone.
        void ChooseVoice()
        {
            // One voice for everything Piko says: Piper on this computer (PikoLocalVoice.VoiceFor).
            voice.Remote = PikoLocalVoice.VoiceFor(language());
            if (!warmed) { warmed = true; PikoLocalVoice.Warm(); }
        }

        void OnRunStarted(TrainingRun started)
        {
            ReleaseRun();
            StopNarration();
            guidance = null;
            if (companion == null) return;
            companion.Reserved = runner.Mode == TrainingMode.Exam;
            if (companion.Reserved) { companion.Follow(); HideBubble(); voice?.SetHint(null); return; }
            run = started;
            run.StepStarted += GoToStep;
            GoToStep(run.Current);
        }

        void OnRunEnded(TrainingRun ended)
        {
            ReleaseRun();
            if (companion == null) return;
            companion.Reserved = false;
            companion.Follow();
        }

        void ReleaseRun()
        {
            if (run != null) run.StepStarted -= GoToStep;
            run = null;
        }

        // Flies ahead to where the step happens and waits there; a step with no place keeps Piko beside the learner.
        void GoToStep(TrainingStep step)
        {
            if (companion == null || step == null) return;
            if (TryPlaceOf(step, out var point, out var top))
            {
                companion.Visit(point, top);
                companion.Play(PikoCompanion.Pose.Point);
            }
            else companion.Follow();
        }

        bool TryPlaceOf(TrainingStep step, out Vector3 point, out Vector3 top)
        {
            point = top = default;
            if (step.kind == StepKinds.Visit)
            {
                var spot = context?.Project?.editor?.hotspots?.FirstOrDefault(s => s?.id == step.target);
                if (spot == null) return false;
                point = top = pointPosition(spot);
                return true;
            }
            if (step.kind != StepKinds.Device || context?.Scene == null) return false;
            var definition = context.Scene.Equipment?.Definitions?.FirstOrDefault(d => d.id == step.target);
            Transform node = null;
            if (definition?.nodeName != null) context.Scene.Nodes.TryGetValue(definition.nodeName, out node);
            if (node == null && step.target != null) context.Scene.Nodes.TryGetValue(step.target, out node);
            if (node == null) return false;
            var renderers = node.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) { point = top = node.position; return true; }
            var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            point = bounds.center; top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            return true;
        }

        void OnAsked(string question)
        {
            if (companion == null || !shown) return;
            StopNarration();
            waitingAnswer = true;
            PracticeRest();
            ShowBubble(null, T("sceneThinking"));
            AddChat(true, null, question);
            pendingAnswer = AddChat(false, null, T("sceneThinking"));
            askSend?.SetEnabled(false);
        }

        void OnAnswered(string answer, bool problem)
        {
            if (companion == null || !shown) return;
            waitingAnswer = false;
            askSend?.SetEnabled(true);
            ShowBubble(null, answer);
            if (pendingAnswer != null && pendingAnswer.parent != null) { pendingAnswer.text = PikoSpeech.ForBubble(answer); ScrollChatToEnd(); }
            else AddChat(false, null, answer);
            pendingAnswer = null;
            companion.Play(PikoCompanion.Pose.Wave);
            if (!problem) SayAloud(answer);
        }

        // The bubble, the ask bar and the arrow that points to Piko when he is out of view.
        void BuildUi()
        {
            stage = stageOf?.Invoke();
            if (stage == null) return;
            sceneTitle = stage.Q(className: "scene-screen-title");
            bubble = new VisualElement { pickingMode = PickingMode.Ignore }; bubble.AddToClassList("piko-scene-bubble");
            bubbleTitle = new Label { pickingMode = PickingMode.Ignore }; bubbleTitle.AddToClassList("piko-scene-bubble-title");
            bubbleText = new Label { pickingMode = PickingMode.Ignore }; bubbleText.AddToClassList("piko-scene-bubble-text");
            bubble.Add(bubbleTitle); bubble.Add(bubbleText);
            dismissHint = new Button(() => portrait?.DismissPracticeHint()) { text = "×", name = "piko-scene-dismiss" };
            dismissHint.AddToClassList("piko-scene-dismiss");
            dismissHint.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            bubble.Add(dismissHint);
            var tail = new VisualElement { pickingMode = PickingMode.Ignore }; tail.AddToClassList("piko-scene-bubble-tail"); bubble.Add(tail);
            bubble.style.display = DisplayStyle.None;
            stage.Add(bubble);

            arrow = new VisualElement { pickingMode = PickingMode.Ignore }; arrow.AddToClassList("piko-scene-arrow");
            arrowLabel = new Label { pickingMode = PickingMode.Ignore }; arrowLabel.AddToClassList("piko-scene-arrow-label");
            arrow.Add(arrowLabel); arrow.style.display = DisplayStyle.None;
            stage.Add(arrow);

            ask = new VisualElement(); ask.AddToClassList("piko-scene-ask");
            ask.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            askField = new TextField { maxLength = 500 }; askField.AddToClassList("piko-scene-ask-field");
            askField.tooltip = T("sceneAskTip");
            askField.RegisterCallback<FocusInEvent>(_ => context?.Navigation?.ReleasePointer());
            askField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) { evt.StopPropagation(); Send(); }
                else if (evt.keyCode == KeyCode.Escape) { evt.StopPropagation(); askField.Blur(); }
            }, TrickleDown.TrickleDown);
            askSend = new Button(Send) { text = "➤" }; askSend.AddToClassList("primary"); askSend.AddToClassList("piko-scene-ask-send");
            chatToggle = new Button(() => SetChatOpen(!chatOpen)) { text = T("sceneChat"), tooltip = T("sceneChatTip") };
            chatToggle.AddToClassList("piko-scene-chat-toggle");
            micToggle = new Button(() => SetMic(!mic.On)) { tooltip = T("sceneMicTip") };
            micToggle.AddToClassList("piko-scene-mic");
            // A microphone built of shapes: a capsule in a cradle, on a stand.
            var micIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            micIcon.AddToClassList("piko-scene-mic-icon");
            foreach (var part in new[] { "piko-scene-mic-head", "piko-scene-mic-cradle", "piko-scene-mic-stem", "piko-scene-mic-base" })
            {
                var piece = new VisualElement { pickingMode = PickingMode.Ignore };
                piece.AddToClassList(part);
                micIcon.Add(piece);
            }
            micToggle.Add(micIcon);
            ask.Add(chatToggle); ask.Add(micToggle); ask.Add(askField); ask.Add(askSend);
            stage.Add(ask);

            // The written chat above the ask bar: every question, answer and point Piko read stays here until closed.
            chat = new VisualElement(); chat.AddToClassList("piko-scene-chat");
            chat.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            chat.RegisterCallback<WheelEvent>(evt => evt.StopPropagation());
            var header = new VisualElement(); header.AddToClassList("piko-scene-chat-header");
            chatTitle = new Label(T("sceneChatTitle")); chatTitle.AddToClassList("piko-scene-chat-title");
            chatClose = new Button(() => SetChatOpen(false)) { text = "×", tooltip = T("sceneChatClose") }; chatClose.AddToClassList("piko-scene-chat-close");
            header.Add(chatTitle); header.Add(chatClose);
            chatList = new ScrollView(ScrollViewMode.Vertical); chatList.AddToClassList("piko-scene-chat-list");
            chatEmpty = new Label(T("sceneChatEmpty")); chatEmpty.AddToClassList("piko-scene-chat-empty");
            chatList.Add(chatEmpty);
            roomIntro = new Button(ToggleRoomIntro) { name = "piko-room-intro" };
            roomIntro.AddToClassList("piko-narrate");
            chat.Add(header); chat.Add(roomIntro); chat.Add(chatList);
            chat.style.display = DisplayStyle.None;
            stage.Add(chat);
            ticker = stage.schedule.Execute(Tick).Every(16);
        }

        void Send()
        {
            if (askField == null || portrait == null) return;
            if (Exam) { ShowBubble(null, T("sceneExam")); return; }
            var text = askField.value?.Trim();
            if (string.IsNullOrEmpty(text) || waitingAnswer) return;
            if (portrait.Ask(text)) askField.value = "";
        }

        // The microphone button: on, Piko listens and answers aloud each thing said; off, he stops listening.
        void SetMic(bool on)
        {
            if (!on)
            {
                mic.Stop(); hearingCancel?.Cancel(); hearingCancel = null; hearing = false;
                micToggle?.RemoveFromClassList("piko-scene-mic--on"); micToggle?.RemoveFromClassList("piko-scene-mic--speaking");
                return;
            }
            if (Exam) { ShowBubble(null, T("sceneExam")); return; }
            if (!mic.Start()) { ShowBubble(null, T("sceneMicNone")); AddChat(false, null, T("sceneMicNone")); return; }
            micToggle?.AddToClassList("piko-scene-mic--on");
            PikoLocalVoice.ForgetSpokenLanguage();
            if (PikoLocalVoice.CanListen) PikoLocalVoice.WarmListening();
            ShowBubble(null, T("sceneMicOn"));
        }

        void ListenTick()
        {
            if (!mic.On) return;
            if (Exam || !shown || suppressed()) { SetMic(false); return; }
            mic.Held = hearing || waitingAnswer || (voice != null && voice.Talking);
            micToggle.EnableInClassList("piko-scene-mic--speaking", mic.Speaking);
            if (mic.Speaking && bubbleText.text != T("sceneListening")) ShowBubble(null, T("sceneListening"));
            var heard = mic.Poll();
            if (heard != null) _ = Hear(heard);
        }

        async System.Threading.Tasks.Task Hear(byte[] wav)
        {
            hearing = true;
            float heardAt = Time.realtimeSinceStartup;
            ShowBubble(null, T("sceneHearing"));
            hearingCancel?.Cancel();
            var cancel = hearingCancel = new System.Threading.CancellationTokenSource();
            string text = null;
            try
            {
                text = PikoLocalVoice.CanListen
                    ? await PikoLocalVoice.Transcribe(wav, language(), cancel.Token)
                    : await GeminiSpeech.Transcribe(wav, cancel.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { Debug.LogWarning("Piko could not hear: " + error.Message); }
            finally { if (hearingCancel == cancel) { hearing = false; hearingCancel = null; } }
            if (cancel.IsCancellationRequested || companion == null || !mic.On) return;
            text = text?.Trim();
            Debug.Log("Piko heard: \"" + text + "\" (" + (Time.realtimeSinceStartup - heardAt).ToString("0.0") + " s)");
            // Room noise heard as speech comes back as nothing: Piko just goes on listening.
            if (string.IsNullOrEmpty(text) || text.Count(char.IsLetter) < 3) { HideBubble(); return; }
            if (portrait == null || waitingAnswer || !portrait.Ask(text)) ShowBubble(null, T("sceneMicMissed"));
        }

        void SetChatOpen(bool open)
        {
            if (!open && !readingPoint && Speaking) StopNarration();
            chatOpen = open;
            PlayerPrefs.SetInt(ChatOpenKey, open ? 1 : 0);
            ShowChat(open && shown && !suppressed() && !Exam);
            if (open) ScrollChatToEnd();
        }

        void ShowChat(bool show)
        {
            if (chat == null) return;
            chat.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            chatToggle?.EnableInClassList("piko-scene-chat-toggle--on", show);
        }

        Label AddChat(bool mine, string title, string text)
        {
            if (chatList == null || string.IsNullOrWhiteSpace(text)) return null;
            chatEmpty.style.display = DisplayStyle.None;
            var row = new VisualElement(); row.AddToClassList("piko-scene-chat-msg");
            row.AddToClassList(mine ? "piko-scene-chat-msg--me" : "piko-scene-chat-msg--piko");
            var who = new Label(mine ? T("sceneYou") : "Piko"); who.AddToClassList("piko-scene-chat-who");
            row.Add(who);
            if (!string.IsNullOrWhiteSpace(title)) { var head = new Label(title); head.AddToClassList("piko-scene-chat-head"); row.Add(head); }
            var body = new Label(mine ? text : PikoSpeech.ForBubble(text)); body.AddToClassList("piko-scene-chat-text");
            body.selection.isSelectable = true;
            row.Add(body);
            chatList.Add(row);
            while (chatList.contentContainer.childCount > ChatLimit + 1) chatList.contentContainer.RemoveAt(1);
            ScrollChatToEnd();
            return body;
        }

        void ScrollChatToEnd()
        {
            chatList?.schedule.Execute(() => { if (chatList != null) chatList.scrollOffset = new Vector2(0, float.MaxValue); }).StartingIn(30);
        }

        void ShowBubble(string title, string text)
        {
            if (bubble == null) return;
            bubbleTitle.text = title ?? "";
            bubbleTitle.style.display = string.IsNullOrWhiteSpace(title) ? DisplayStyle.None : DisplayStyle.Flex;
            bool hint = practice && !string.IsNullOrWhiteSpace(guidance) && text == guidance;
            dismissHint.style.display = hint ? DisplayStyle.Flex : DisplayStyle.None;
            dismissHint.tooltip = T("dismissHint");
            bubbleText.style.marginRight = hint ? 24 : 0;
            bubbleText.text = PikoSpeech.ForBubble(text);
            bubble.style.display = DisplayStyle.Flex;
            // Long enough to read; kept while Piko is still speaking (Tick).
            int length = (title?.Length ?? 0) + (text?.Length ?? 0);
            bubbleUntil = Time.unscaledTime + 4f + length * .06f;
        }

        void HideBubble()
        {
            if (bubble != null) bubble.style.display = DisplayStyle.None;
        }

        void Tick()
        {
            if (companion == null || stage == null) return;
            Apply();
            if (!shown || suppressed()) return;
            // Enter while walking opens the ask bar.
            if (context?.Navigation != null && context.Navigation.Captured && Keyboard.current != null
                && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame) && !Exam)
            {
                context.Navigation.ReleasePointer();
                askField?.Focus();
            }
            // No help in an exam: the ask bar goes, and comes back when it ends.
            ask.style.display = Exam ? DisplayStyle.None : DisplayStyle.Flex;
            ListenTick();
            bool chatShown = chatOpen && !Exam;
            if ((chat.style.display == DisplayStyle.Flex) != chatShown) ShowChat(chatShown);
            var chatWord = T("sceneChat");
            if (chatToggle.text != chatWord) { chatToggle.text = chatWord; chatToggle.tooltip = T("sceneChatTip"); micToggle.tooltip = T("sceneMicTip"); chatTitle.text = T("sceneChatTitle"); chatClose.tooltip = T("sceneChatClose"); chatEmpty.text = T("sceneChatEmpty"); }
            var introLabel = T(Speaking ? "stop" : string.IsNullOrWhiteSpace(guidance) ? "listenRoom" : "listenHint");
            if (roomIntro.text != introLabel) roomIntro.text = introLabel;
            if (roomIntro.enabledSelf == waitingAnswer) roomIntro.SetEnabled(!waitingAnswer);
            var placeholder = T("sceneAsk");
            if (askField.textEdition.placeholder != placeholder) askField.textEdition.placeholder = placeholder;
            bool talking = voice != null && voice.Talking;
            if (talking) { companion.Play(PikoCompanion.Pose.Talk); bubbleUntil = Mathf.Max(bubbleUntil, Time.unscaledTime + LingerSeconds); }
            else if (wasTalking) companion.Play(PikoCompanion.Pose.Idle);
            wasTalking = talking;
            if (bubble.style.display == DisplayStyle.Flex && !waitingAnswer && Time.unscaledTime > bubbleUntil) HideBubble();
            Place();
        }

        // The ask bar and the open chat, in stage coordinates: the bubble keeps clear of them.
        Rect KeepOut()
        {
            Rect area = default; bool any = false;
            foreach (var part in new[] { ask, chat })
            {
                if (part == null || part.resolvedStyle.display == DisplayStyle.None) continue;
                var box = part.layout;
                if (box.width <= 0 || box.height <= 0) continue;
                area = any ? Rect.MinMaxRect(Mathf.Min(area.xMin, box.xMin), Mathf.Min(area.yMin, box.yMin), Mathf.Max(area.xMax, box.xMax), Mathf.Max(area.yMax, box.yMax)) : box;
                any = true;
            }
            return area;
        }

        // The bubble over Piko's head when he is in view; else docked above the ask bar with an arrow at the edge
        // pointing to where Piko is.
        void Place()
        {
            var camera = context.Navigation.View;
            var size = stage.contentRect.size;
            if (size.x <= 0 || size.y <= 0 || stage.panel == null) return;
            var viewport = camera.WorldToViewportPoint(companion.Head);
            bool inView = viewport.z > camera.nearClipPlane && viewport.x > .02f && viewport.x < .98f && viewport.y > .02f && viewport.y < .98f;
            // The scene fills the stage. Use the same projection as the point markers, including in editor panels.
            var local = new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y);
            bool bubbleOn = bubble.style.display == DisplayStyle.Flex;
            if (bubbleOn)
            {
                float width = Mathf.Min(BubbleWidth, size.x - 24);
                bubble.style.width = width;
                float height = bubble.resolvedStyle.height > 0 ? bubble.resolvedStyle.height : 80;
                Vector2 at = inView
                    ? new Vector2(local.x - width / 2, local.y - height - 14)
                    : new Vector2(size.x - width - 16, size.y - height - 84);
                // Docked: above the chat or the ask bar, whichever is higher.
                var keepOut = KeepOut();
                if (!inView && keepOut.height > 0) at.y = keepOut.yMin - height - 10;
                float left = Mathf.Clamp(at.x, 8, Mathf.Max(8, size.x - width - 8));
                float top = Mathf.Clamp(at.y, 8, Mathf.Max(8, size.y - height - 8));
                // Over Piko: never over the ask bar or the chat; it moves to their left.
                if (inView && keepOut.Overlaps(new Rect(left, top, width, height)))
                    left = Mathf.Max(8, keepOut.xMin - width - 12);
                // The scene name fades in the top left when a room opens.
                if (sceneTitle != null && sceneTitle.resolvedStyle.opacity > 0 &&
                    sceneTitle.layout.Overlaps(new Rect(left, top, width, height)))
                {
                    var title = sceneTitle.layout;
                    if (title.xMax + 12 + width <= size.x - 8)
                        left = title.xMax + 12;
                    else
                        top = Mathf.Min(title.yMax + 12, size.y - height - 8);
                }
                bubble.style.left = left;
                bubble.style.top = top;
                // With the chat open, the words are already there: no second copy docked above it.
                bool chatShown = chat != null && chat.style.display == DisplayStyle.Flex;
                bubble.style.visibility = !inView && chatShown ? Visibility.Hidden : Visibility.Visible;
                bubble.EnableInClassList("piko-scene-bubble--docked", !inView);
            }
            bool showArrow = !inView && (bubbleOn || !companion.Following);
            arrow.style.display = showArrow ? DisplayStyle.Flex : DisplayStyle.None;
            if (!showArrow) return;
            // Direction to Piko on the screen, also when he is behind the learner.
            var direction = new Vector2(viewport.x - .5f, viewport.y - .5f);
            if (viewport.z < 0) direction = -direction;
            if (direction.sqrMagnitude < 1e-6f) direction = Vector2.right;
            direction.Normalize();
            float halfX = size.x / 2 - 40, halfY = size.y / 2 - 30;
            float scale = Mathf.Min(halfX / Mathf.Max(1e-4f, Mathf.Abs(direction.x)), halfY / Mathf.Max(1e-4f, Mathf.Abs(direction.y)));
            var edge = new Vector2(size.x / 2 + direction.x * scale, size.y / 2 - direction.y * scale);
            arrowLabel.text = (direction.x >= 0 ? T("sceneHere") + " →" : "← " + T("sceneHere"));
            if (Mathf.Abs(direction.y) > Mathf.Abs(direction.x)) arrowLabel.text = direction.y > 0 ? "↑ " + T("sceneHere") : "↓ " + T("sceneHere");
            arrow.style.left = edge.x - 36; arrow.style.top = edge.y - 14;
        }
    }
}
