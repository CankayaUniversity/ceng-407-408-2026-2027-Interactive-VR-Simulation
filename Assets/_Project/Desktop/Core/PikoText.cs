using System;
using System.Collections.Generic;
using System.Globalization;

namespace WorkplaceStudio.Core
{
    public enum PikoLanguage { English, Turkish }

    // Everything Piko shows or says on screen, in English and Turkish. The Turkish texts are the ones Piko
    // always used; Settings picks the language ("en" or "tr").
    public static class PikoText
    {
        static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // key: { English, Turkish }
            ["talk"] = new[] { "Talk to Piko / Wave", "Piko ile konuş / El salla" },
            ["ask"] = new[] { "Ask Piko", "Piko'ya sor" },
            ["sceneAsk"] = new[] { "Ask Piko… (Enter)", "Piko'ya sor… (Enter)" },
            ["sceneAskTip"] = new[] { "Piko answers here in the room, aloud and in a bubble", "Piko burada, odanın içinde sesli ve yazılı cevap verir" },
            ["sceneThinking"] = new[] { "Let me think…", "Bir düşüneyim…" },
            ["sceneHere"] = new[] { "Piko", "Piko" },
            ["sceneExam"] = new[] { "Piko stays quiet during an exam.", "Sınav sırasında Piko sessiz kalır." },
            ["sceneChat"] = new[] { "Chat", "Sohbet" },
            ["sceneChatTip"] = new[] { "Show or hide the written chat with Piko", "Piko ile yazılı sohbeti göster veya gizle" },
            ["sceneChatTitle"] = new[] { "Chat with Piko", "Piko ile sohbet" },
            ["sceneChatEmpty"] = new[] { "Ask Piko something. Your questions and his answers stay here.", "Piko'ya bir şey sorun. Sorularınız ve onun cevapları burada kalır." },
            ["sceneChatClose"] = new[] { "Hide the chat", "Sohbeti gizle" },
            ["sceneYou"] = new[] { "You", "Siz" },
            ["listenHome"] = new[] { "Explain home", "Ana sayfayı anlat" },
            ["listenRoom"] = new[] { "Explain room", "Odayı anlat" },
            ["listenPoint"] = new[] { "Listen", "Dinle" },
            ["listenHint"] = new[] { "Read hint", "İpucunu oku" },
            ["homeHello"] = new[] { "Welcome to Dryrun. Choose a scene to explore or use Create to make a new one. Open a point and press Listen to hear about it. You can also ask me a question here.",
                "Dryrun’a hoş geldin. Keşfetmek için bir sahne seçebilir veya Create ile yeni bir ortam oluşturabilirsin. Bir bilgi noktasını açıp Dinle’ye basarsan sana o noktayı anlatırım. Buradan bana soru da sorabilirsin." },
            ["sceneHello"] = new[] { "Hello again! We're in {0}.", "Tekrar merhaba! {0} içindeyiz." },
            ["scenePoints"] = new[] { "There are {0} information points here: {1}. Open a point and press Listen to hear about it.",
                "Burada {0} bilgi noktası var: {1}. Bir noktayı açıp Dinle’ye basarak anlatımı başlatabilirsin." },
            ["sceneMicTip"] = new[] { "Talk with Piko: turn the microphone on or off", "Piko ile sesli konuş: mikrofonu aç veya kapat" },
            ["sceneMicOn"] = new[] { "I'm listening. Speak whenever you like.", "Dinliyorum, istediğin zaman konuşabilirsin." },
            ["sceneListening"] = new[] { "Listening…", "Dinliyorum…" },
            ["sceneHearing"] = new[] { "Let me catch that…", "Anlamaya çalışıyorum…" },
            ["sceneMicNone"] = new[] { "No microphone was found.", "Mikrofon bulunamadı." },
            ["sceneMicMissed"] = new[] { "I couldn't make that out. Could you say it again?", "Tam anlayamadım, tekrar söyler misin?" },
            ["pikoSend"] = new[] { "Send Piko away", "Piko'yu gönder" },
            ["pikoCall"] = new[] { "Call Piko", "Piko'yu çağır" },
            ["pikoCallTip"] = new[] { "Bring Piko into the room or send him away. The chat works either way.", "Piko'yu odaya çağır veya gönder. Sohbet iki durumda da çalışır." },
            ["pikoWindowTip"] = new[] { "Drag to move this window", "Pencereyi taşımak için sürükle" },
            ["pikoMinimise"] = new[] { "Minimise", "Küçült" },
            ["pikoRestore"] = new[] { "Open the window", "Pencereyi aç" },
            ["pikoCalled"] = new[] { "I'm here. Click me and I'll stay where I am.", "Buradayım. Bana tıklarsan olduğum yerde dururum." },
            ["pikoPinned"] = new[] { "I'll stay here. Click me again to let me go.", "Burada duruyorum. Beni serbest bırakmak için tekrar tıkla." },
            ["toggleChat"] = new[] { "Open or close the Piko AI chat", "Piko AI sohbetini aç/kapat" },
            ["dismissHint"] = new[] { "Dismiss Piko's hint", "Piko'nun ipucunu kapat" },
            ["chatTitle"] = new[] { "Piko AI Assistant", "Piko AI Asistan" },
            ["clear"] = new[] { "Clear", "Temizle" },
            ["clearTip"] = new[] { "Start the conversation over", "Konuşma geçmişini sıfırla" },
            ["closeChat"] = new[] { "Close the chat", "Sohbeti kapat" },
            ["inputTip"] = new[] { "Type a question, or say 'quiz me' to test yourself", "Sorunuzu yazın veya 'bana quiz yap' diyerek kendinizi test edin" },
            ["send"] = new[] { "Send", "Gönder" },
            ["stop"] = new[] { "Stop", "Durdur" },
            ["home"] = new[] { "Home", "Ana Menü (Dashboard)" },
            ["progress"] = new[] { "Explored: {0}/{1} points ({2} more for the quiz)", "Keşif: {0}/{1} nokta (Quiz için {2} kaldı)" },
            ["progressReady"] = new[] { "Explored: {0}/{1} points · Quiz ready ✓", "Keşif: {0}/{1} nokta · Quiz Hazır ✓" },
            ["welcome"] = new[] { "Hi! I'm Piko. Ask me anything about the areas and equipment here.", "Merhaba! Ben Piko. Ortamdaki bölgeler ve ekipmanlar hakkında bana soru sorabilirsin." },
            ["cleared"] = new[] { "Piko's chat history was cleared.", "Piko sohbet geçmişi temizlendi." },
            ["quizReady"] = new[] { "Well done! You've looked at {0} points. If you like, I can quiz you on them.", "Tebrikler! {0} hotspotu inceledin, istersen bu hotspotlarla ilgili sana quiz yapabilirim." },
            ["tookRandom"] = new[] { "I picked '{0}' at random and took you there. {1}", "Seni rastgele seçtiğim '{0}' bilgi noktasına götürdüm. {1}" },
            ["took"] = new[] { "I took you to '{0}'. {1}", "Seni '{0}' bilgi noktasına götürdüm. {1}" },
            ["taking"] = new[] { "Taking you to that point.", "Seni ilgili bilgi noktasına yönlendiriyorum." },
            ["askAbout"] = new[] { "Tell me about {0}.", "Bana {0} hakkında bilgi ver." },
            ["noKey"] = new[] { "Piko AI has no API key. Add a Gemini key in Settings, or set GEMINI_API_KEY.", "Serbest sorulara cevap verebilmem için Ayarlar'dan bir Gemini anahtarı eklenmeli." },
            ["thinking"] = new[] { "Piko is thinking…", "Piko düşünüyor…" },
            ["noReply"] = new[] { "I couldn't answer that just now. Please try again.", "Şu an cevap veremedim. Tekrar dener misin?" },
            ["quota"] = new[] { "I've used up my Gemini limit for now. Please try again later.", "Gemini kullanım sınırım şimdilik doldu. Biraz sonra tekrar dene." },
            ["badKey"] = new[] { "Google did not accept the Gemini key. Check it in Settings.", "Google, Gemini anahtarını kabul etmedi. Ayarlar'dan kontrol et." },
            ["serverBusy"] = new[] { "Gemini is very busy right now. Please try again in a moment.", "Gemini şu an çok yoğun. Birazdan tekrar dene." },
            ["offline"] = new[] { "I can't reach the internet, so I can't answer free questions now.", "İnternete ulaşamıyorum, bu yüzden şu an serbest sorulara cevap veremiyorum." },
            ["slow"] = new[] { "Gemini took too long to answer. You can try again.", "Gemini'nin cevabı çok uzun sürdü. Tekrar deneyebilirsin." },
            ["savedNote"] = new[] { "{0} Here is the saved note on '{1}': {2}", "{0} '{1}' için hazır açıklama şöyle: {2}" },
            ["lockedNoScene"] = new[] { "You haven't opened a training scene yet! Open a scene (for example the Charité Operating Room) and look at at least {0} points, then I can quiz you.", "Henüz bir eğitim ortamı açmadın! Quiz yapabilmem için önce Dashboard'dan bir ortam (örneğin Charité Operating Room) açıp en az {0} bilgi noktasını incelemen gerekiyor." },
            ["locked"] = new[] { "You've looked at {0}/{1} points so far. Look at {2} more and learn a little more, then I can quiz you!{3}", "Şu ana kadar {0}/{1} bilgi noktasını inceledin. Quiz yapabilmem için biraz daha öğrenmen ve en az {2} bilgi noktasını daha incelemen gerekiyor!{3}" },
            ["lockedSuggest"] = new[] { " You could look at these points next: {0}.", " Örneğin henüz bakmadığın şu noktalara göz atabilirsin: {0}." },
            ["fallbackModel"] = new[] { "Piko: {0} is busy ({1}), switching to the backup model {2}…", "Piko: {0} yoğun ({1}), {2} yedek modeline geçiliyor…" },
            ["retrying"] = new[] { "Piko: the server is busy ({0}), trying again…", "Piko: Sunucu yoğun ({0}), yeniden deneniyor…" },
            ["timeout"] = new[] { "Gemini did not answer within 90 seconds. You can try again.", "Gemini 90 saniye içinde yanıt vermedi. Tekrar deneyebilirsin." },
            ["noConnection"] = new[] { "Could not reach Gemini: {0}", "Gemini bağlantısı kurulamadı: {0}" },
            ["loadFailed"] = new[] { "Could not open Piko: {0}", "Piko açılamadı: {0}" },
        };

        public static IReadOnlyCollection<string> Keys => Table.Keys;

        public static PikoLanguage Parse(string code) =>
            string.Equals(code?.Trim(), "tr", StringComparison.OrdinalIgnoreCase) ? PikoLanguage.Turkish : PikoLanguage.English;

        public static string Code(PikoLanguage language) => language == PikoLanguage.Turkish ? "tr" : "en";

        public static string Get(PikoLanguage language, string key)
        {
            if (key == null || !Table.TryGetValue(key, out var texts)) throw new KeyNotFoundException("Unknown Piko text: " + key);
            return texts[language == PikoLanguage.Turkish ? 1 : 0];
        }

        public static string Format(PikoLanguage language, string key, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(language, key), args ?? new object[0]);
    }
}
