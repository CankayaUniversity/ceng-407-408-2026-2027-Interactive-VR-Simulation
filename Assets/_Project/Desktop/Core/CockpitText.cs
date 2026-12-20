using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Every text of the takeoff lesson and exam, in both languages. The runtime looks texts up by key.
    public static class CockpitText
    {
        static readonly (string key, string tr, string en)[] Texts =
        {
            ("startTitle", "Kalkış eğitimi", "Takeoff training"),
            ("examTitle", "Kalkış sınavı", "Takeoff exam"),
            ("startSubtitle", "12 adım · yaklaşık 4 dakika", "12 steps · about 4 minutes"),
            ("begin", "Eğitime başla", "Start training"),
            ("exam", "Sınava gir", "Take exam"),
            ("menuTraining", "Kalkış eğitimi", "Takeoff training"),
            ("menuExam", "Kalkış sınavı", "Takeoff exam"),
            ("progress", "{0}/{1}", "{0}/{1}"),
            ("mistakes", "Hata: {0}", "Mistakes: {0}"),
            ("leaveTraining", "Eğitimden çık", "Leave training"),
            ("leaveExam", "Sınavdan çık", "Leave exam"),
            ("wrongTraining", "Bu {0}. Sıradaki: {1}.", "That is {0}. Next: {1}."),
            ("wrongExam", "Yanlış kumanda.", "Wrong control."),
            ("doneTraining", "Bu zaten yapıldı. Sıradaki: {0}.", "Already done. Next: {0}."),
            ("earlyTraining", "Henüz erken: 55 knot'u bekle.", "Too early: wait for 55 knots."),
            ("earlyExam", "Henüz erken.", "Too early."),
            ("pullNow", "Şimdi çek!", "Pull now!"),
            ("lateTraining", "Geç çekildi: 55 knot'ta çek.", "Pulled late: pull at 55 knots."),
            ("readout", "Hız {0} kt · İrtifa {1} ft", "Speed {0} kt · Altitude {1} ft"),
            ("flightLine", "Kalkış · {0} kt · {1} ft", "Takeoff · {0} kt · {1} ft"),
            ("resultTraining", "Kalkış tamam", "Takeoff complete"),
            ("resultPassed", "Sınav · Geçti", "Exam · Passed"),
            ("resultFailed", "Sınav · Kaldı", "Exam · Not passed"),
            ("resultTime", "Süre {0}", "Time {0}"),
            ("resultStep", "Adım {0} · {1}", "Step {0} · {1}"),
            ("resultClean", "Hatasız", "No mistakes"),
            ("again", "Tekrar", "Again"),
            ("finish", "Bitir", "Finish"),
        };

        static readonly (string tr, string en, string hintTr, string hintEn)[] StepTexts =
        {
            ("Park frenini çek", "Set the parking brake", "Piko · Panelin altındaki T kolu kendine doğru çek.", "Piko · Pull the T-handle under the panel toward you."),
            ("Master şalterini aç", "Switch the master on", "Piko · İki yarılı master şalterine bas.", "Piko · Press the split master switch on."),
            ("Yakıt seçiciyi BOTH yap", "Set the fuel selector to BOTH", "Piko · Koltukların arasındaki yakıt kolunu BOTH'a çevir.", "Piko · Turn the fuel handle between the seats to BOTH."),
            ("Karışımı tam zengin yap", "Set the mixture to full rich", "Piko · Karışım düğmesini sonuna kadar içeri it.", "Piko · Push the mixture knob all the way in."),
            ("Karbüratör ısıtmayı soğuk yap", "Set the carb heat to cold", "Piko · Karbüratör ısıtma düğmesini içeri it.", "Piko · Push the carb heat knob in."),
            ("Motoru çalıştır: anahtarı START'a çevir", "Start the engine: turn the key to START", "Piko · Anahtarı sağa, START'a çevir.", "Piko · Turn the key right to START."),
            ("Flapı 10°'ye indir", "Set the flaps to 10°", "Piko · Flap kolunu bir çentik aşağı indir.", "Piko · Move the flap lever down one notch."),
            ("Trimi kalkış konumuna getir", "Set the trim for takeoff", "Piko · Koltukların arasındaki trim tekerleğini çevir.", "Piko · Roll the trim wheel between the seats."),
            ("Lövyenin serbest olduğunu kontrol et", "Check the yoke moves freely", "Piko · Lövyenin ileri, geri ve iki yana tam gittiğine bak.", "Piko · Check the yoke moves fully forward, back and to both sides."),
            ("Gazı tam ver", "Apply full throttle", "Piko · Büyük gaz düğmesini sonuna kadar it.", "Piko · Push the large throttle knob all the way in."),
            ("Park frenini bırak", "Release the parking brake", "Piko · T kolu panele geri it; uçak yuvarlanmaya başlar.", "Piko · Push the T-handle back in; the aircraft starts to roll."),
            ("55 knot'ta lövyeyi çek", "At 55 knots, pull the yoke", "Piko · Hız ibresini izle; 55 knot'ta lövyeyi kendine çek.", "Piko · Watch the airspeed; at 55 knots pull the yoke toward you."),
        };

        static readonly Dictionary<string, (string tr, string en)> Controls = new Dictionary<string, (string, string)>
        {
            ["ParkingBrake"] = ("park freni", "the parking brake"),
            ["MasterSwitch"] = ("master şalteri", "the master switch"),
            ["FuelSelector"] = ("yakıt seçici", "the fuel selector"),
            ["Mixture"] = ("karışım", "the mixture"),
            ["CarbHeat"] = ("karbüratör ısıtma", "the carb heat"),
            ["IgnitionKey"] = ("marş anahtarı", "the ignition key"),
            ["FlapSwitch"] = ("flap kolu", "the flap lever"),
            ["TrimWheel"] = ("trim tekerleği", "the trim wheel"),
            ["Yoke_Left"] = ("lövye", "the yoke"),
            ["Throttle"] = ("gaz", "the throttle"),
        };

        static readonly Dictionary<string, (string tr, string en)> ByKey = Texts.ToDictionary(t => t.key, t => (t.tr, t.en));

        public static IReadOnlyList<string> Keys { get; } = Texts.Select(t => t.key).ToArray();

        public static string Get(PikoLanguage language, string key)
        {
            var pair = ByKey[key];
            return language == PikoLanguage.Turkish ? pair.tr : pair.en;
        }

        public static string Format(PikoLanguage language, string key, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(language, key), args);

        public static string Step(PikoLanguage language, int index) =>
            language == PikoLanguage.Turkish ? StepTexts[index].tr : StepTexts[index].en;

        public static string Hint(PikoLanguage language, int index) =>
            language == PikoLanguage.Turkish ? StepTexts[index].hintTr : StepTexts[index].hintEn;

        public static string ControlName(PikoLanguage language, string control)
        {
            var pair = Controls[control];
            return language == PikoLanguage.Turkish ? pair.tr : pair.en;
        }

        // Minutes and seconds, rounded down: 61.9 s reads 1:01.
        public static string Duration(double seconds)
        {
            var total = (int)Math.Floor(Math.Max(0, seconds));
            return (total / 60).ToString(CultureInfo.InvariantCulture) + ":" + (total % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
