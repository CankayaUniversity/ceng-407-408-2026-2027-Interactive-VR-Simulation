using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Piko on the home screen (and every screen without a room): he floats in the bottom-right corner, greets the
    // learner when the app opens, says aloud what he answers, and has the same chat and microphone buttons as in a
    // scene. The chat panel opens beside him.
    public sealed partial class PikoPortrait
    {
        VisualElement homeDock, homeBubble, homeMicIcon;
        Label homeBubbleText;
        Button homeChat, homeMic;
        readonly PikoMicrophone homeMicrophone = new PikoMicrophone();
        CancellationTokenSource homeHearing;
        bool homeListening, greeted, homeWaiting;
        float homeBubbleUntil, homeBob;

        void BuildHome()
        {
            container.AddToClassList("piko--home");
            capsule.style.display = DisplayStyle.None;
            avatar.style.display = DisplayStyle.Flex;

            homeBubble = new VisualElement { pickingMode = PickingMode.Ignore };
            homeBubble.AddToClassList("piko-home-bubble");
            homeBubbleText = new Label { pickingMode = PickingMode.Ignore };
            homeBubbleText.AddToClassList("piko-home-bubble-text");
            homeBubble.Add(homeBubbleText);
            homeBubble.style.display = DisplayStyle.None;
            avatar.Insert(0, homeBubble);

            homeDock = new VisualElement();
            homeDock.AddToClassList("piko-home-dock");
            homeChat = new Button(() => ToggleChat(!chatOpen));
            homeChat.AddToClassList("piko-scene-chat-toggle");
            homeMic = new Button(() => SetHomeMic(!homeMicrophone.On));
            homeMic.AddToClassList("piko-scene-mic");
            homeMicIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            homeMicIcon.AddToClassList("piko-scene-mic-icon");
            foreach (var part in new[] { "piko-scene-mic-head", "piko-scene-mic-cradle", "piko-scene-mic-stem", "piko-scene-mic-base" })
            {
                var piece = new VisualElement { pickingMode = PickingMode.Ignore };
                piece.AddToClassList(part);
                homeMicIcon.Add(piece);
            }
            homeMic.Add(homeMicIcon);
            homeDock.Add(homeChat); homeDock.Add(homeMic);
            avatar.Add(homeDock);

            Asked += OnHomeAsked;
            Answered += OnHomeAnswered;
            ApplyHomeTexts();
            container.schedule.Execute(HomeTick).Every(16);
        }

        void ApplyHomeTexts()
        {
            if (homeChat == null) return;
            homeChat.text = T("sceneChat"); homeChat.tooltip = T("sceneChatTip");
            homeMic.tooltip = T("sceneMicTip");
        }

        bool HomeShown => !inScene && container != null && container.resolvedStyle.display != DisplayStyle.None && container.panel != null;

        // The first time Piko is on screen: hello, and that he is there for questions.
        void GreetOnce()
        {
            if (greeted || inScene || container == null || container.parent == null) return;
            greeted = true;
            Wave();
            SayHome(T("homeHello"));
        }

        void SayHome(string text, bool aloud = true)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            homeBubbleText.text = PikoSpeech.ForBubble(text);
            homeBubble.style.display = chatOpen ? DisplayStyle.None : DisplayStyle.Flex;
            homeBubbleUntil = Time.unscaledTime + 4f + text.Length * .06f;
            if (!aloud || practiceVoice == null) return;
            UseNaturalVoice();
            practiceVoice.SetHint(PikoSpeech.ForVoice(text));
        }

        void OnHomeAsked(string question)
        {
            if (inScene) return;
            homeWaiting = true;
            SayHome(T("sceneThinking"), false);
        }

        void OnHomeAnswered(string answer, bool problem)
        {
            homeWaiting = false;
            if (inScene) return;
            Wave();
            SayHome(answer, !problem);
        }

        void SetHomeMic(bool on)
        {
            if (!on)
            {
                homeMicrophone.Stop(); homeHearing?.Cancel(); homeHearing = null; homeListening = false;
                homeMic?.RemoveFromClassList("piko-scene-mic--on"); homeMic?.RemoveFromClassList("piko-scene-mic--speaking");
                return;
            }
            if (!homeMicrophone.Start()) { SayHome(T("sceneMicNone"), false); return; }
            homeMic.AddToClassList("piko-scene-mic--on");
            PikoLocalVoice.ForgetSpokenLanguage();
            if (PikoLocalVoice.CanListen) PikoLocalVoice.WarmListening();
            SayHome(T("sceneMicOn"), false);
        }

        void HomeTick()
        {
            if (homeDock == null) return;
            bool shown = HomeShown;
            if (!shown) { if (homeMicrophone.On) SetHomeMic(false); return; }
            if (portraitCamera != null) GreetOnce();
            // He floats: a slow bob and sway, as in the room.
            homeBob += Time.unscaledDeltaTime;
            avatar.style.translate = new Translate(Mathf.Sin(homeBob * .7f) * 4f, Mathf.Sin(homeBob * 1.6f) * 6f);
            avatar.style.rotate = new Rotate(Mathf.Sin(homeBob * .9f) * 2.5f);
            bool talking = practiceVoice != null && practiceVoice.Talking;
            if (homeBubble.style.display == DisplayStyle.Flex && (chatOpen || (!talking && !homeWaiting && Time.unscaledTime > homeBubbleUntil)))
                homeBubble.style.display = DisplayStyle.None;
            homeChat.EnableInClassList("piko-scene-chat-toggle--on", chatOpen);
            if (homeChat.text != T("sceneChat")) ApplyHomeTexts();
            if (!homeMicrophone.On) return;
            homeMicrophone.Held = homeListening || sending || talking;
            homeMic.EnableInClassList("piko-scene-mic--speaking", homeMicrophone.Speaking);
            if (homeMicrophone.Speaking && homeBubbleText.text != T("sceneListening")) SayHome(T("sceneListening"), false);
            var heard = homeMicrophone.Poll();
            if (heard != null) _ = HomeHear(heard);
        }

        async Task HomeHear(byte[] wav)
        {
            homeListening = true;
            SayHome(T("sceneHearing"), false);
            homeHearing?.Cancel();
            var cancel = homeHearing = new CancellationTokenSource();
            string text = null;
            try
            {
                text = PikoLocalVoice.CanListen
                    ? await PikoLocalVoice.Transcribe(wav, language, cancel.Token)
                    : await GeminiSpeech.Transcribe(wav, cancel.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { Debug.LogWarning("Piko could not hear: " + error.Message); }
            finally { if (homeHearing == cancel) { homeListening = false; homeHearing = null; } }
            if (cancel.IsCancellationRequested || !homeMicrophone.On) return;
            text = text?.Trim();
            Debug.Log("Piko heard on the home screen: \"" + text + "\"");
            if (string.IsNullOrEmpty(text) || text.Count(char.IsLetter) < 3) { homeBubble.style.display = DisplayStyle.None; return; }
            if (!Ask(text)) SayHome(T("sceneMicMissed"), false);
        }
    }
}
