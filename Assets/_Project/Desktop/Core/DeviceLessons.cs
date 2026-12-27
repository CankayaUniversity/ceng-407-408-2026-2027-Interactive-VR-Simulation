using System.Collections.Generic;

namespace WorkplaceStudio.Core
{
    // What practice teaches about a device before the learner uses it.
    public sealed class DeviceLesson
    {
        public LocalText Purpose { get; }
        public LocalText Working { get; }
        public LocalText Use { get; }
        internal DeviceLesson(LocalText purpose, LocalText working, LocalText use) { Purpose = purpose; Working = working; Use = use; }

        public static readonly LocalText PurposeTitle = new LocalText { en = "What it is for", tr = "Ne işe yarar" },
            WorkingTitle = new LocalText { en = "How it works", tr = "Nasıl çalışır" },
            UseTitle = new LocalText { en = "How to use it", tr = "Nasıl kullanılır" };

        public IEnumerable<(LocalText Title, LocalText Text)> Parts
        {
            get { yield return (PurposeTitle, Purpose); yield return (WorkingTitle, Working); yield return (UseTitle, Use); }
        }

        // The whole lesson as the text of one step.
        public LocalText AsText()
        {
            string In(PikoLanguage language)
            {
                var parts = new List<string>();
                foreach (var (title, text) in Parts) parts.Add(title.In(language) + ": " + text.In(language));
                return string.Join("\n\n", parts);
            }
            return new LocalText { en = In(PikoLanguage.English), tr = In(PikoLanguage.Turkish) };
        }
    }

    // The teaching texts of practice, by equipment kind: the device's lesson, why each action is done, and what the
    // learner reads where the exam asks a question. An exam shows none of them.
    public static class DeviceLessons
    {
        static LocalText T(string en, string tr) => new LocalText { en = en, tr = tr };

        static readonly Dictionary<string, DeviceLesson> Lessons = new Dictionary<string, DeviceLesson>
        {
            ["bed"] = new DeviceLesson(
                T("An adjustable bed puts the patient in a safe and comfortable position and brings them to a working height for the carer.",
                    "Ayarlanabilir yatak, hastayı güvenli ve rahat bir konuma getirir ve bakım veren için uygun çalışma yüksekliği sağlar."),
                T("The handset moves the height and the backrest separately. The brake pedal locks the wheels, and the side rail lowers the risk of a fall.",
                    "El kumandası yüksekliği ve sırt kısmını ayrı ayrı hareket ettirir. Fren pedalı tekerlekleri kilitler, yan korkuluk düşme riskini azaltır."),
                T("Clean your hands, lock the brake and close the curtain. Then set the height and the backrest with the arrows. Leave the bed low when you finish.",
                    "Ellerini temizle, freni kilitle ve perdeyi kapat. Sonra oklarla yüksekliği ve sırt açısını ayarla. İşin bitince yatağı alçak konumda bırak.")),
            ["monitor"] = new DeviceLesson(
                T("The monitor follows the patient's vital signs all the time and warns the staff when a value leaves its limits.",
                    "Hasta monitörü yaşamsal bulguları sürekli izler ve bir değer sınırın dışına çıkınca personeli uyarır."),
                T("Sensors on the patient send heart rate, oxygen saturation (SpO2) and breathing rate to the screen. A value outside its limits flashes red and sounds the alarm.",
                    "Hastadaki sensörler kalp hızını, oksijen satürasyonunu (SpO2) ve solunum sayısını ekrana gönderir. Sınırın dışındaki değer kırmızı yanıp söner ve alarm çalar."),
                T("In an alarm, first find the red value and look at the patient. Then silence the sound. Silencing does not solve the cause.",
                    "Alarmda önce kırmızı değeri bul ve hastaya bak. Sonra sesi sustur. Sesi susturmak sorunun nedenini çözmez.")),
            ["pump"] = new DeviceLesson(
                T("An infusion pump gives fluid or medicine into a vein at a steady, set rate.",
                    "İnfüzyon pompası, sıvıyı ya da ilacı damar yoluna sabit ve ayarlanmış bir hızda verir."),
                T("The infusion set sits behind the door. The pump pushes the fluid through its tube at the rate on the screen, in millilitres per hour (mL/h).",
                    "İnfüzyon seti kapağın arkasına yerleşir. Pompa, sıvıyı setin hortumundan ekrandaki hızla iter. Birim saatte mililitredir (mL/sa)."),
                T("Switch it on, open the door, load the set and close the door. Set the rate, check it on the screen and only then press start.",
                    "Cihazı aç, kapağı aç, seti yerleştir ve kapağı kapat. Hızı ayarla, ekrandan kontrol et ve ancak ondan sonra başlat.")),
            ["call"] = new DeviceLesson(
                T("The nurse call lets a patient ask for help from the bed.",
                    "Hemşire çağrı sistemi, hastanın yatağından yardım istemesini sağlar."),
                T("When the patient presses the button, the light flashes until someone answers at the unit.",
                    "Hasta düğmeye basınca ışık, biri üniteden yanıt verene kadar yanıp söner."),
                T("Watch for the light, press the unit to answer, then go to the patient. The time until you answer is measured here.",
                    "Işığı izle, yanıtlamak için üniteye bas, sonra hastanın yanına git. Burada yanıtlama süren ölçülür.")),
            ["oxygen"] = new DeviceLesson(
                T("The flowmeter sets how much oxygen reaches the patient from the wall outlet.",
                    "Akış ölçer, duvar çıkışından hastaya ne kadar oksijen gideceğini ayarlar."),
                T("The knob opens a valve. The gas lifts a ball in the clear tube, and the scale beside the ball shows litres per minute (L/min).",
                    "Düğme bir valfi açar. Gaz, şeffaf tüpteki bilyeyi yukarı kaldırır. Bilyenin yanındaki skala dakikada litreyi (L/dk) gösterir."),
                T("Plug the flowmeter in, connect the nasal cannula and then open the flow. Read the scale at the centre of the ball, at eye level.",
                    "Akış ölçeri prize tak, nazal kanülü bağla ve sonra akışı aç. Skalayı bilyenin ortasından, göz hizasında oku.")),
            ["hygiene"] = new DeviceLesson(
                T("Hand rub stops germs from passing between patients, staff and equipment.",
                    "El antiseptiği, mikropların hastalar, personel ve ekipman arasında taşınmasını önler."),
                T("The lever gives one dose. The alcohol in it kills most germs while you rub your hands until they are dry.",
                    "Kol her basışta bir doz verir. İçindeki alkol, ellerini kuruyana kadar ovalarken mikropların çoğunu öldürür."),
                T("Take a palmful and rub the palms, the backs, between the fingers, the thumbs and the fingertips for 20 to 30 seconds.",
                    "Avucunu dolduracak kadar al. Avuç içlerini, el sırtını, parmak aralarını, başparmakları ve parmak uçlarını 20-30 saniye ov.")),
            ["waste"] = new DeviceLesson(
                T("Separate containers protect staff and cleaners from cuts and infection.",
                    "Ayrı atık kutuları, personeli ve temizlik çalışanlarını kesiklerden ve enfeksiyondan korur."),
                T("Each container takes one kind of waste. In this exercise yellow is for sharps, red for medical waste and black for general waste. Colours differ between hospitals.",
                    "Her kutu tek tür atık alır. Bu uygulamada sarı kutu kesici ve delici atık, kırmızı kutu tıbbi atık, siyah kutu evsel atık içindir. Renkler hastaneye göre değişebilir."),
                T("Look at the item first: if it can cut or pierce, it is sharps. If it carries blood, it is medical. Otherwise it is general waste.",
                    "Önce atığa bak: kesebiliyor ya da delebiliyorsa sarı kutuya, üzerinde kan varsa tıbbi atığa, ikisi de değilse evsel atığa gider.")),
            ["bp"] = new DeviceLesson(
                T("The blood pressure monitor measures how strongly the blood presses on the artery walls.",
                    "Tansiyon aleti, kanın atardamar duvarına yaptığı basıncı ölçer."),
                T("The cuff inflates and stops the flow in the arm, then deflates slowly. The unit senses the pulse and shows the higher pressure (SYS), the lower pressure (DIA) and the pulse.",
                    "Manşon şişip koldaki akımı durdurur, sonra yavaşça iner. Cihaz nabzı algılar ve büyük tansiyonu (SYS), küçük tansiyonu (DIA) ve nabzı gösterir."),
                T("Clean your hands, wrap the cuff around the upper arm and press start. The arm stays still at heart level. Read SYS and DIA together.",
                    "Ellerini temizle, manşonu üst kola sar ve başlat tuşuna bas. Kol kalp hizasında ve hareketsiz durur. SYS ve DIA değerlerini birlikte oku.")),
            [BenchDevices.Supply] = new DeviceLesson(
                T("A DC power supply feeds a circuit with a voltage you choose and protects it with a current limit.",
                    "DC güç kaynağı, devreyi seçtiğin gerilimle besler ve akım sınırıyla korur."),
                T("It holds the set voltage while the circuit draws less than the limit. At the limit it lowers the voltage to hold the current, and the C.C. light turns on.",
                    "Devre sınırdan az akım çektiği sürece ayarlanan gerilimi korur. Akım sınıra ulaşınca gerilimi düşürür ve C.C. ışığı yanar."),
                T("Switch it on, set the voltage and the current limit, check the display and connect the circuit last. Switch it off before you change the circuit.",
                    "Cihazı aç, gerilimi ve akım sınırını ayarla, göstergeyi kontrol et ve devreyi en son bağla. Devreyi değiştirmeden önce cihazı kapat.")),
            [BenchDevices.Scope] = new DeviceLesson(
                T("An oscilloscope draws how a voltage changes over time, so you can see a signal and measure it.",
                    "Osiloskop, gerilimin zamanla nasıl değiştiğini çizer. Böylece sinyali görür ve ölçersin."),
                T("The probe brings the signal in. VOLTS/DIV sets the height of a division, SEC/DIV sets its width in time, and the trigger level starts every drawing at the same point.",
                    "Prob sinyali cihaza taşır. VOLTS/DIV bir bölmenin kaç volt, SEC/DIV kaç saniye olduğunu belirler. Tetikleme seviyesi her çizimi aynı noktadan başlatır."),
                T("Switch it on, connect the probe to CH 1 and press AUTOSET for a first picture. Then adjust the two scales and count the divisions.",
                    "Cihazı aç, probu CH 1 girişine tak ve ilk görüntü için AUTOSET tuşuna bas. Sonra iki ölçeği ayarla ve bölmeleri say.")),
        };

        // Why a step is done, by action name. Action names are unique across the kinds that share this table.
        static readonly Dictionary<string, LocalText> Notes = new Dictionary<string, LocalText>
        {
            [PracticeTasks.CleanHands] = T("Clean hands keep germs away from the patient and the equipment.", "Temiz eller, mikropları hastadan ve ekipmandan uzak tutar."),
            // Bed
            [BedTask.LockBrake] = T("A locked bed cannot roll away while you work or while the patient moves.", "Kilitli yatak, sen çalışırken ya da hasta hareket ederken kaymaz."),
            [BedTask.ReleaseBrake] = T("The wheels only turn with the brake released. Do this only to move the bed.", "Tekerlekler yalnızca fren açıkken döner. Freni sadece yatağı taşımak için aç."),
            [BedTask.CloseCurtain] = T("The curtain protects the patient's privacy.", "Perde hastanın mahremiyetini korur."),
            [BedTask.OpenCurtain] = T("With the curtain open the staff can see the patient again.", "Perde açılınca personel hastayı yeniden görebilir."),
            [BedTask.BedHeight] = T("A raised bed protects your back while you work. A low bed is safer for the patient afterwards.", "Yüksek yatak çalışırken belini korur. İş bitince alçak yatak hasta için daha güvenlidir."),
            [BedTask.Backrest] = T("The backrest angle changes how upright the patient sits.", "Sırt açısı, hastanın ne kadar dik oturacağını belirler."),
            [BedTask.LowerRail] = T("Lowering the rail lets you reach the patient. Raise it again afterwards.", "Korkuluğu indirmek hastaya ulaşmanı sağlar. İşin bitince yeniden kaldır."),
            [BedTask.RaiseRail] = T("A raised rail lowers the risk of a fall.", "Kaldırılmış korkuluk düşme riskini azaltır."),
            // Pump
            [PracticeTasks.PowerOn] = T("The screen shows the rate and the state of the pump once it is on.", "Pompa açılınca ekranda hız ve cihazın durumu görünür."),
            [PracticeTasks.OpenDoor] = T("The infusion set goes behind the door.", "İnfüzyon seti kapağın arkasına yerleştirilir."),
            [PracticeTasks.LoadSet] = T("The set carries the fluid. The pump cannot push anything without it.", "Sıvıyı set taşır. Set olmadan pompa sıvı veremez."),
            [PracticeTasks.CloseDoor] = T("The closed door holds the set in place. The pump does not start with the door open.", "Kapalı kapak seti yerinde tutar. Kapak açıkken pompa çalışmaz."),
            [PracticeTasks.SetRate] = T("The rate is how much fluid flows in one hour. Check the number before you start.", "Hız, bir saatte ne kadar sıvı verileceğidir. Başlatmadan önce sayıyı kontrol et."),
            [PracticeTasks.StartInfusion] = T("Start comes last, when the set, the door and the rate are right.", "Başlatma en son gelir. Önce set, kapak ve hız doğru olmalıdır."),
            [PracticeTasks.PauseInfusion] = T("Pause stops the flow so you can change the rate or open the door.", "Duraklatmak akışı keser. Böylece hızı değiştirebilir ya da kapağı açabilirsin."),
            [PracticeTasks.RemoveSet] = T("The used set comes out before the next use.", "Kullanılan set, sonraki kullanımdan önce çıkarılır."),
            [PracticeTasks.PowerOff] = T("Switch the pump off only when the infusion is finished.", "Pompayı yalnızca infüzyon bittiğinde kapat."),
            // Monitor
            [PracticeTasks.MonitorOn] = T("A dark screen gives no values and no alarms.", "Kapalı ekran değer göstermez ve alarm vermez."),
            [PracticeTasks.StartAlarm] = T("This key starts a demo alarm, so you can see what a real one looks like.", "Bu tuş deneme alarmını başlatır. Böylece gerçek alarmın nasıl göründüğünü görürsün."),
            [PracticeTasks.SilenceAlarm] = T("Silencing stops the sound only. The value stays marked until it is normal again.", "Susturmak yalnızca sesi keser. Değer normale dönene kadar işaretli kalır."),
            [PracticeTasks.ResetMonitor] = T("Reset ends the demo and brings the normal values back.", "Sıfırlama denemeyi bitirir ve normal değerleri geri getirir."),
            [PracticeTasks.MonitorOff] = T("Without the monitor nobody is warned, so switch it off only when it is not needed.", "Monitör kapalıyken kimse uyarılmaz. Yalnızca gerekmediğinde kapat."),
            // Nurse call
            [PracticeTasks.WaitForCall] = T("The light flashes when the patient presses the call button.", "Hasta çağrı düğmesine basınca ışık yanıp söner."),
            [PracticeTasks.AnswerCall] = T("A quick answer tells the patient that help is coming.", "Hızlı yanıt, hastaya yardımın geldiğini gösterir."),
            // Oxygen
            [PracticeTasks.PlugIn] = T("The flowmeter takes its oxygen from the wall outlet.", "Akış ölçer oksijeni duvardaki çıkıştan alır."),
            [PracticeTasks.ConnectCannula] = T("The cannula carries the oxygen to the patient's nose, so it is connected before the flow opens.", "Kanül oksijeni hastanın burnuna taşır. Bu yüzden akış açılmadan önce takılır."),
            [PracticeTasks.SetFlow] = T("The knob opens the valve. The higher the ball, the more oxygen flows each minute.", "Düğme valfi açar. Bilye ne kadar yüksekteyse dakikada o kadar çok oksijen geçer."),
            [PracticeTasks.CheckFlow] = T("Read the scale at the centre of the ball to be sure of the real flow.", "Gerçek akıştan emin olmak için skalayı bilyenin ortasından oku."),
            [PracticeTasks.FlowOff] = T("Close the flow before you disconnect anything.", "Parçaları ayırmadan önce akışı kapat."),
            [PracticeTasks.DisconnectCannula] = T("The cannula comes off after the flow is closed.", "Kanül, akış kapandıktan sonra çıkarılır."),
            [PracticeTasks.Unplug] = T("An unused flowmeter does not stay under pressure on the wall.", "Kullanılmayan akış ölçer duvarda basınç altında bırakılmaz."),
            // Hand rub and waste
            [PracticeTasks.TakeDose] = T("One dose has to wet both hands completely to work.", "Bir doz, işe yaraması için iki eli de tamamen ıslatmalıdır."),
            [PracticeTasks.SortItems] = T("Yellow: anything that cuts or pierces. Red: items with blood. Black: clean, harmless waste.", "Sarı: kesen ya da delen her şey. Kırmızı: kanlı atık. Siyah: temiz ve zararsız atık."),
            // Blood pressure
            [PracticeTasks.ApplyCuff] = T("The cuff has to sit snugly on the upper arm, or the reading is wrong.", "Manşon üst kola tam oturmalıdır. Yoksa ölçüm yanlış çıkar."),
            [PracticeTasks.Measure] = T("The unit inflates the cuff, then finds both pressures while the air goes out.", "Cihaz manşonu şişirir, hava boşalırken iki basıncı da bulur."),
            [PracticeTasks.RemoveCuff] = T("The cuff comes off after the reading, so the arm is not left under pressure.", "Ölçüm bitince manşon çıkarılır. Böylece kol baskı altında kalmaz."),
            // Electronics bench
            ["supplyOn"] = T("The display lights up. Set everything before you connect the circuit.", "Gösterge yanar. Devreyi bağlamadan önce bütün ayarları yap."),
            ["setVoltage"] = T("The circuit needs the voltage it was designed for. Too much can damage it.", "Devre, tasarlandığı gerilimle beslenmelidir. Fazlası devreye zarar verebilir."),
            ["setLimit"] = T("The limit is the most current the supply lets through. It protects the circuit in a short.", "Sınır, kaynağın izin verdiği en yüksek akımdır. Kısa devrede devreyi korur."),
            ["connectLoad"] = T("The circuit starts to draw current now, and the display shows how much.", "Devre şimdi akım çekmeye başlar. Ne kadar çektiğini göstergede görürsün."),
            ["scopeOn"] = T("The screen shows a line even without a signal.", "Sinyal olmasa da ekranda bir çizgi görünür."),
            ["connectProbe"] = T("The probe brings the signal from the circuit to the screen.", "Prob, sinyali devreden ekrana taşır."),
            ["autoset"] = T("AUTOSET picks the two scales and the trigger from the signal itself.", "AUTOSET iki ölçeği ve tetiklemeyi sinyale bakarak kendisi seçer."),
            ["setVoltsDiv"] = T("Fewer volts in a division make the signal taller, so the height is easier to read.", "Bir bölme daha az volt olunca sinyal büyür ve yüksekliği daha kolay okunur."),
            ["setSecDiv"] = T("More time in a division puts more periods on the screen.", "Bir bölme daha uzun süre olunca ekrana daha çok periyot sığar."),
            // Cockpit
            [nameof(EquipmentAction.SetParkingBrake)] = T("The brake holds the wheels, so the aircraft stays still while the engine starts.", "Fren tekerlekleri tutar. Motor çalışırken uçak yerinde kalır."),
            [nameof(EquipmentAction.MasterOn)] = T("The master switch connects the battery. The electrical instruments and the starter need it.", "Master şalteri aküyü devreye alır. Elektrikli göstergeler ve marş motoru için gereklidir."),
            [nameof(EquipmentAction.FuelBoth)] = T("BOTH feeds the engine from the left and the right tank together.", "BOTH konumunda motor, sol ve sağ depodan birlikte beslenir."),
            [nameof(EquipmentAction.MixtureRich)] = T("The mixture is the amount of fuel in the air. A rich mixture has more fuel for the start and the takeoff.", "Karışım, havaya katılan yakıt oranıdır. Zengin karışım çalıştırma ve kalkış için daha çok yakıt verir."),
            [nameof(EquipmentAction.CarbHeatCold)] = T("Carburettor heat melts ice but costs power, so it is off for the takeoff.", "Karbüratör ısıtma buzu eritir ama gücü azaltır. Bu yüzden kalkışta kapalıdır."),
            [nameof(EquipmentAction.StartEngine)] = T("START turns the engine over until it runs by itself.", "START konumu, motor kendi kendine çalışana kadar onu döndürür."),
            [nameof(EquipmentAction.FlapsTakeoff)] = T("A little flap gives more lift at low speed and shortens the takeoff run.", "Az miktarda flap, düşük hızda daha çok taşıma sağlar ve kalkış mesafesini kısaltır."),
            [nameof(EquipmentAction.TrimTakeoff)] = T("Trim balances the force on the yoke, so the pull at takeoff is light.", "Trim, lövyedeki kuvveti dengeler. Böylece kalkışta lövye kolay çekilir."),
            [nameof(EquipmentAction.CheckControls)] = T("The yoke moves the control surfaces. Free movement shows that nothing is stuck.", "Lövye kumanda yüzeylerini hareket ettirir. Serbest hareket, hiçbir şeyin takılmadığını gösterir."),
            [nameof(EquipmentAction.FullThrottle)] = T("The throttle sets the engine power. A takeoff needs all of it.", "Gaz kolu motor gücünü ayarlar. Kalkış için tam güç gerekir."),
            [nameof(EquipmentAction.ReleaseParkingBrake)] = T("With the brake off, the power moves the aircraft down the runway.", "Fren bırakılınca motor gücü uçağı pistte ilerletir."),
            [nameof(EquipmentAction.PullYoke)] = T("Pulling raises the nose. The wings then make enough lift to leave the ground.", "Lövyeyi çekmek burnu kaldırır. Kanatlar uçağı yerden kesecek taşımayı üretir."),
        };

        // Null for a kind without a lesson (the cockpit is taught by its checklist and notes).
        public static DeviceLesson For(string kind) => kind != null && Lessons.TryGetValue(kind, out var lesson) ? lesson : null;

        public static LocalText Note(string action) => action != null && Notes.TryGetValue(action, out var note) ? note : null;

        // The steps the exam asks as a question, as practice words them; null for every other action.
        internal static string ReadingInstruction(string action, int value)
        {
            switch (action)
            {
                case PracticeTasks.IdentifyAlarm: return "Find the value that flashes red and read what it means.";
                case PracticeTasks.ReadRange: return "Read the result and see which range it is in.";
                case PracticeTasks.MomentQuestion: return "When to clean your hands: " + HandHygieneMoments.Topic(value).ToLowerInvariant() + ".";
                default: return null;
            }
        }

        // What the learner reads at such a step, with the right answer explained. `correct` is the question's right choice.
        internal static LocalText Reading(string action, int value, string correct, EquipmentState state)
        {
            switch (action)
            {
                case PracticeTasks.IdentifyAlarm:
                    switch (correct)
                    {
                        case MonitorAlarms.SpO2:
                            return T("The alarm comes from SpO2. SpO2 shows how much oxygen the blood carries. It fell below its limit, so its number flashes red. Look at the patient and the finger sensor first, then silence the alarm.",
                                "Alarm SpO2 değerinden geliyor. SpO2, kanın ne kadar oksijen taşıdığını gösterir. Değer sınırın altına düştüğü için sayı kırmızı yanıp sönüyor. Önce hastaya ve parmak sensörüne bak, sonra alarmı sustur.");
                        case MonitorAlarms.HeartRate:
                            return T("The alarm comes from the heart rate. It shows how many times the heart beats in a minute. It rose above its limit, so its number flashes red. Look at the patient first, then silence the alarm.",
                                "Alarm kalp hızından geliyor. Kalp hızı, kalbin dakikada kaç kez attığını gösterir. Değer sınırın üstüne çıktığı için sayı kırmızı yanıp sönüyor. Önce hastaya bak, sonra alarmı sustur.");
                        case MonitorAlarms.Respiration:
                            return T("The alarm comes from the respiration. It shows how many breaths the patient takes in a minute. It rose above its limit, so its number flashes red. Look at the patient first, then silence the alarm.",
                                "Alarm solunum sayısından geliyor. Solunum sayısı, hastanın dakikada kaç nefes aldığını gösterir. Değer sınırın üstüne çıktığı için sayı kırmızı yanıp sönüyor. Önce hastaya bak, sonra alarmı sustur.");
                    }
                    return null;
                case PracticeTasks.ReadRange:
                    if (state == null) return null;
                    string reading = state.Systolic + "/" + state.Diastolic + " mmHg";
                    string en = correct == BloodPressureReadings.High ? "high" : correct == BloodPressureReadings.Low ? "low" : "in the normal range";
                    string tr = correct == BloodPressureReadings.High ? "yüksek" : correct == BloodPressureReadings.Low ? "düşük" : "normal aralıkta";
                    return T("The reading is " + reading + ", which is " + en + ". The first number is SYS, the pressure when the heart beats. The second is DIA, the pressure between beats. In this exercise 140/90 or above is high and below 90/60 is low. One of the two numbers is enough.",
                        "Ölçüm " + reading + ", yani " + tr + ". İlk sayı SYS, kalp attığı andaki basınçtır. İkincisi DIA, iki atım arasındaki basınçtır. Bu uygulamada 140/90 ve üstü yüksek, 90/60 altı düşük sayılır. İki sayıdan birinin sınırı geçmesi yeterlidir.");
                case PracticeTasks.MomentQuestion:
                    return value >= 0 && value < Moments.Length ? Moments[value] : null;
                default: return null;
            }
        }

        // In the order of HandHygieneMoments.All.
        static readonly LocalText[] Moments =
        {
            T("Clean your hands before you touch a patient, for example before you measure blood pressure. This keeps the germs on your hands away from the patient. Hands that look clean can still carry germs.",
                "Hastaya dokunmadan önce, örneğin tansiyon ölçmeden önce ellerini temizle. Böylece elindeki mikroplar hastaya geçmez. Temiz görünen eller de mikrop taşıyabilir."),
            T("Clean your hands straight away after a risk of contact with body fluids, for example after you empty a urine bag. Take the gloves off first. Gloves do not replace hand hygiene.",
                "Vücut sıvısıyla temas riskinden sonra, örneğin idrar torbasını boşalttıktan sonra ellerini hemen temizle. Önce eldiveni çıkar. Eldiven el hijyeninin yerini tutmaz."),
            T("Clean your hands after you touch things around the patient, such as the pump or the bed, even if you did not touch the patient. Germs also live on these surfaces.",
                "Hastaya dokunmasan bile pompa ya da yatak gibi çevresindeki eşyalara dokunduktan sonra ellerini temizle. Mikroplar bu yüzeylerde de bulunur."),
            T("Clean your hands right before a clean procedure, such as changing a sterile dressing, even if you cleaned them a moment ago. You may have touched other things since then.",
                "Steril pansuman değiştirmek gibi temiz bir işlemden hemen önce, az önce temizlemiş olsan bile ellerini yeniden temizle. Arada başka yerlere dokunmuş olabilirsin."),
            T("Clean your hands after you touch a patient, for example after you help them sit up. This protects you, the next patient and the room.",
                "Hastaya dokunduktan sonra, örneğin oturmasına yardım ettikten sonra ellerini temizle. Bu seni, sonraki hastayı ve odayı korur."),
        };
    }
}
