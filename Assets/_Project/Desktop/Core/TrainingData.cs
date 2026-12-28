using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    // File coordinates stay right-handed/Y-up, as in the existing web editor.
    // Only Unity's presentation adapter mirrors X; saved data is engine-independent.
    [Serializable] public sealed class Pose
    {
        public float[] position = { 0, 1.65f, 4.5f };
        public float[] target = { 0, 1.65f, 0 };
        public float fovDegrees = 70;
    }
    [Serializable] public sealed class ModelTransform
    {
        public float[] position = { 0, 0, 0 };
        public float[] rotation = { 0, 0, 0 };
        public float[] scale = { 1, 1, 1 };
    }
    [Serializable] public sealed class Area
    {
        public string id, title, environmentId, parentZoneId;
        public int? order;
        public string calibration = "reviewed";
        public Pose camera = new Pose();
    }
    [Serializable] public sealed class Hotspot
    {
        public string id, title, description = "", zoneId, targetNode;
        public string descriptionTr;
        public string DescriptionIn(PikoLanguage language) =>
            language == PikoLanguage.Turkish && !string.IsNullOrWhiteSpace(descriptionTr) ? descriptionTr : description;
        public float[] position = { 0, 0, 0 };
        public float[] targetPosition;
        public HotspotVideo video;
    }
    [Serializable] public sealed class EditorDocument
    {
        public int schemaVersion = 1;
        public int? hierarchyVersion;
        public string environmentId, modelUrl;
        public ModelTransform modelTransform = new ModelTransform();
        public List<Area> zones = new List<Area>();
        public List<Hotspot> hotspots = new List<Hotspot>();
    }
    [Serializable] public sealed class Attribution
    {
        public string author, sourceUrl, license, licenseUrl;
    }
    [Serializable] public sealed class BedTraining
    {
        public string title, patientRequest, equipmentId;
        public int targetDegrees;
        public BedTraining Copy() => (BedTraining)MemberwiseClone();
    }
    // A thing in a captured room: the splats inside its box light up and open its explanation when it is clicked.
    // Box and turn are in the model's coordinates, like hotspot positions; its clean 3D model, if any, is assets/<sha>.glb.
    [Serializable] public sealed class ScenePart
    {
        public const string NodePrefix = "PART_";
        public const int Maximum = 64;
        public string id, modelSha256;
        public LocalText title, description;
        public float[] center, size;
        public float yawDegrees;
        public DeviceMount mount;
    }

    [Serializable] public sealed class TrainingProject
    {
        public int formatVersion = 2;
        public string id, title, environmentId, modelFile, modelSha256;
        public string splatFile, splatSha256;
        public string navigationMode = "walking";
        public Pose overview = new Pose();
        public EditorDocument editor = new EditorDocument();
        public Attribution attribution;
        public List<EquipmentDefinition> equipment = new List<EquipmentDefinition>();
        public List<BedTraining> bedTrainings = new List<BedTraining>();
        public List<BedTraining> bedExams = new List<BedTraining>();
        // Read from formatVersion 1 files and migrated by TrainingMigration; never written again.
        public bool ShouldSerializebedTrainings() => false;
        public bool ShouldSerializebedExams() => false;
        public List<Training> trainings = new List<Training>();
        public string defaultTrainingId;
        public List<ScenePart> parts;

        // Older projects used their training list for both menus. An explicit
        // empty exam list in a newer save means the author deleted every exam.
        [OnDeserializing] void BeforeRead(StreamingContext _) => bedExams = null;
        [OnDeserialized] void AfterRead(StreamingContext _)
        {
            bedTrainings ??= new List<BedTraining>();
            bedExams ??= bedTrainings.Select(lesson => lesson?.Copy()).ToList();
            if (formatVersion != 1 || equipment == null) return;

            // Older saves may have an antiseptic step in a task that no longer offers a stand.
            foreach (var device in equipment)
            {
                if (device?.task == null || PracticeTasks.For(device.kind) is not PracticeTaskCatalogue catalogue ||
                    catalogue.Type(PracticeTasks.CleanHands) != null) continue;
                if (device.task.RemoveAll(step => step?.action == PracticeTasks.CleanHands) > 0 && device.task.Count == 0)
                    device.task = null;
            }

            NursingProjectFixes.Apply(this);
        }
    }
    [Serializable] public sealed class Catalogue
    {
        public int formatVersion = 1;
        public string sourceCommit;
        public List<TrainingProject> environments = new List<TrainingProject>();
    }

    // Device adapters call the same operations; a future XR adapter does not own training state.
    public interface ITrainingActions
    {
        void OpenArea(string id);
        void ActivateHotspot(string id);
        void ReturnToOverview();
    }

    [Serializable] public sealed class PikoAiConfig
    {
        public const string DefaultModel = "gemini-3.5-flash";
        public const string FallbackModel = "gemini-3.5-flash-lite";
        public static readonly string[] SupportedModels = { DefaultModel, FallbackModel };
        const string Provider = "gemini";

        public static ISecretStore Secrets;

        public string apiKey = "";
        public string model = DefaultModel;

        public static string ConfigFilePath => Path.Combine(StudioPaths.DataRoot, "piko-ai.json");

        public static string NormalizeModel(string value, out bool migrated)
        {
            migrated = false;
            if (value == "gemini-2.5-flash") { migrated = true; return DefaultModel; }
            if (value == "gemini-2.5-flash-lite") { migrated = true; return FallbackModel; }
            if (string.IsNullOrWhiteSpace(value) || !SupportedModels.Contains(value)) return DefaultModel;
            return value;
        }

        public static PikoAiConfig Load() => Load(ConfigFilePath);

        // The key in the secret store wins; otherwise GEMINI_API_KEY or PIKO_API_KEY is used. A key from the
        // environment is only held in memory and never written anywhere.
        public static PikoAiConfig Load(string file)
        {
            var config = ReadModel(file, out bool hadFile);
            config.model = NormalizeModel(config.model, out bool migrated);
            if (hadFile && migrated)
            {
                try { WriteModel(file, config.model); } catch { }
            }
            var key = StoredKey();
            if (string.IsNullOrEmpty(key))
            {
                var envKey = EnvironmentKey();
                if (!string.IsNullOrWhiteSpace(envKey)) key = envKey.Trim();
            }
            config.apiKey = key;
            return config;
        }

        public static bool HasStoredKey() => StoredKey().Length > 0;

        public static string StoredKey() => Secrets?.Read(Provider)?.Trim() ?? "";

        // Saves the key typed in Settings; an empty key removes it, and with it the plain copies older builds left
        // (piko-ai.json.bak and an apiKey still in piko-ai.json). Returns false when such a copy could not be removed.
        public static bool StoreKey(string key)
        {
            if (Secrets == null) throw new InvalidOperationException("No secret store is configured.");
            var trimmed = key?.Trim() ?? "";
            if (trimmed.Length > 0) { Secrets.Write(Provider, trimmed); return true; }
            Secrets.Delete(Provider);
            return ForgetPlainCopies(ConfigFilePath);
        }

        static bool ForgetPlainCopies(string file)
        {
            try
            {
                File.Delete(file + ".bak"); // no error when it is not there
                if (File.Exists(file) && new FileInfo(file).Length <= 64 * 1024)
                {
                    var loaded = JsonConvert.DeserializeObject<PikoAiConfig>(File.ReadAllText(file, Encoding.UTF8));
                    if (!string.IsNullOrWhiteSpace(loaded?.apiKey)) WriteModel(file, loaded.model);
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        public static bool KeyFromEnvironment() => !string.IsNullOrWhiteSpace(EnvironmentKey());

        static string EnvironmentKey()
        {
            var key = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            return string.IsNullOrWhiteSpace(key) ? Environment.GetEnvironmentVariable("PIKO_API_KEY") : key;
        }

        static PikoAiConfig ReadModel(string file, out bool found)
        {
            found = false;
            try
            {
                if (!string.IsNullOrWhiteSpace(file) && File.Exists(file) && new FileInfo(file).Length <= 64 * 1024)
                {
                    var loaded = JsonConvert.DeserializeObject<PikoAiConfig>(File.ReadAllText(file, Encoding.UTF8));
                    if (loaded != null) { found = true; return new PikoAiConfig { model = loaded.model }; }
                }
            }
            catch { }
            return new PikoAiConfig();
        }

        static void WriteModel(string file, string model)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            var stored = new { model = NormalizeModel(model, out _) };
            AtomicFile.WriteAllText(file, JsonConvert.SerializeObject(stored, Formatting.Indented));
        }
    }

    [Serializable] public sealed class PikoChatMessage
    {
        public string role;
        public string text;
    }

    public sealed class PikoLearningState
    {
        public const int DefaultRequiredHotspots = 5;
        public TrainingProject Project { get; private set; }
        public string ActiveAreaId { get; private set; }
        public string SelectedHotspotId { get; private set; }
        // What the user sees now and the controls on it, in plain words (the home screen, a scene, a practice room):
        // Piko explains a button or a step of the app from this.
        public string Screen { get; set; }
        readonly HashSet<string> visitedHotspotIds = new HashSet<string>(StringComparer.Ordinal);

        public int TotalHotspots => Project?.editor?.hotspots?.Count ?? 0;
        public int RequiredHotspotsForQuiz => TotalHotspots <= 0
            ? DefaultRequiredHotspots
            : Math.Min(DefaultRequiredHotspots, TotalHotspots);
        public int VisitedHotspotCount => Project?.editor?.hotspots == null
            ? 0
            : Project.editor.hotspots.Count(h => visitedHotspotIds.Contains(h.id));
        public bool IsQuizUnlocked => TotalHotspots > 0 && VisitedHotspotCount >= RequiredHotspotsForQuiz;

        public void SetProject(TrainingProject project)
        {
            if (Project?.id != project?.id || project == null) visitedHotspotIds.Clear();
            Project = project;
            ActiveAreaId = null;
            SelectedHotspotId = null;
        }

        public void SetActiveArea(string areaId)
        {
            ActiveAreaId = areaId;
        }

        public bool RecordHotspotVisit(string hotspotId)
        {
            SelectedHotspotId = hotspotId;
            if (string.IsNullOrWhiteSpace(hotspotId) || Project?.editor?.hotspots == null) return false;
            if (!Project.editor.hotspots.Any(h => h.id == hotspotId)) return false;
            return visitedHotspotIds.Add(hotspotId);
        }

        public List<Hotspot> VisitedHotspots() => Project?.editor?.hotspots == null
            ? new List<Hotspot>()
            : Project.editor.hotspots.Where(h => visitedHotspotIds.Contains(h.id)).ToList();

        public List<Hotspot> UnvisitedHotspots() => Project?.editor?.hotspots == null
            ? new List<Hotspot>()
            : Project.editor.hotspots.Where(h => !visitedHotspotIds.Contains(h.id)).ToList();

        static readonly Random RandomGenerator = new Random();

        static readonly Dictionary<string, string[]> HotspotTurkishAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Patient bed socket"] = new[] { "hasta yatagi soketi", "yatak soketi", "hasta yatagi", "yatak prizi", "bed socket", "patient bed" },
            ["Anesthesiological tower"] = new[] { "anestezi kulesi", "anestezi cihazi", "anestezi", "anesthesiological tower", "anesthesia tower" },
            ["Main lock"] = new[] { "ana kilit", "giris kilidi", "hazirlik odasi", "ana giris", "main lock" },
            ["Room controls"] = new[] { "oda kontrolleri", "oda kontrol", "kontrol paneli", "isik kontrol", "room controls", "room control" },
            ["Disinfactant supplies"] = new[] { "dezenfektan malzemeleri", "dezenfektan", "sterilizasyon", "disinfactant", "disinfectant" },
            ["Main PC"] = new[] { "ana bilgisayar", "bilgisayar", "main pc" },
            ["Main display"] = new[] { "ana ekran", "buyuk ekran", "monitor", "main display", "ekran" },
            ["Patient air conditioner"] = new[] { "hasta klimasi", "hasta isiticisi", "klima", "air conditioner" },
            ["Anesthesiological supplies"] = new[] { "anestezi malzemeleri", "anestezi dolabi", "ilac dolabi", "malzeme dolabi", "anesthesiological supplies" },
            ["Cauter & Suction tower"] = new[] { "koter ve aspirasyon", "koter", "aspirasyon", "vakum kulesi", "cauter", "suction" },
            ["Bed controls"] = new[] { "yatak kumandasi", "yatak", "yataga", "yatagi", "yatagin", "hasta yatagi" },
            ["Infusion pump"] = new[] { "infuzyon pompasi", "infuzyon", "pompa" },
            ["Nurse call"] = new[] { "hemsire cagri", "cagri dugmesi", "cagri butonu" },
            ["Oxygen flowmeter"] = new[] { "oksijen akis olcer", "akis olcer", "oksijen" },
            ["Waste containers"] = new[] { "atik kutulari", "atik kutusu", "atik" },
            ["Blood pressure monitor"] = new[] { "tansiyon aleti", "tansiyon" }
        };

        // Whole words, on normalized text: "yaklasik" (about) and "digital" are not commands.
        static readonly System.Text.RegularExpressions.Regex NavigationCommand = new System.Text.RegularExpressions.Regex(
            @"\b(?:gotur\w*|git|gitmek|gidelim|gidebilir|odakla\w*|yaklas|yaklasalim|yaklastir\w*|kamerayi|go to|take me|focus on)\b");

        static readonly string[] RandomKeywords =
        {
            "rastgele", "random", "herhangi bir", "baska bir hotspot", "baska bir nokta", "incelemedigim bir", "bakmadigim bir"
        };

        static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "beni", "bir", "hotspota", "hotspotuna", "hotspot", "noktasina", "noktaya", "nokta",
            "gotur", "git", "gidelim", "odakla", "odaklan", "goster", "bakalim", "lutfen", "piko", "alanina", "bolgesine",
            "ve", "ile", "and", "the", "to", "of", "me"
        };

        public static string NormalizeForMatch(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var sb = new StringBuilder(text.Length);
            foreach (char raw in text.ToLowerInvariant())
            {
                char c = raw switch
                {
                    'ı' or 'İ' => 'i',
                    'ğ' or 'Ğ' => 'g',
                    'ü' or 'Ü' => 'u',
                    'ş' or 'Ş' => 's',
                    'ö' or 'Ö' => 'o',
                    'ç' or 'Ç' => 'c',
                    _ => raw
                };
                if (char.IsLetterOrDigit(c) || c == ' ') sb.Append(c);
                else sb.Append(' ');
            }
            return string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public Hotspot PickRandomHotspot()
        {
            var spots = Project?.editor?.hotspots;
            if (spots == null || spots.Count == 0) return null;
            var pool = UnvisitedHotspots();
            if (pool.Count == 0)
            {
                pool = spots.Where(h => h.id != SelectedHotspotId).ToList();
                if (pool.Count == 0) pool = spots;
            }
            lock (RandomGenerator)
            {
                return pool[RandomGenerator.Next(pool.Count)];
            }
        }

        public bool TryMatchNavigationCommand(string userMessage, out Hotspot targetSpot, out bool isRandom)
        {
            targetSpot = null;
            isRandom = false;
            var spots = Project?.editor?.hotspots;
            if (spots == null || spots.Count == 0 || string.IsNullOrWhiteSpace(userMessage)) return false;

            string norm = NormalizeForMatch(userMessage);
            if (norm.Length == 0) return false;

            bool hasNavVerb = NavigationCommand.IsMatch(norm);
            bool hasRandomWord = RandomKeywords.Any(k => norm.Contains(k));

            if (hasRandomWord && (hasNavVerb || norm.Contains("hotspot") || norm.Contains("nokta")))
            {
                isRandom = true;
                targetSpot = PickRandomHotspot();
                return targetSpot != null;
            }

            if (!hasNavVerb) return false;

            targetSpot = MatchHotspotByText(norm, spots);
            return targetSpot != null;
        }

        static Hotspot MatchHotspotByText(string normalizedText, List<Hotspot> spots)
        {
            // 1. Direct normalized title or exact ID match
            Hotspot best = null;
            int bestLen = 0;
            foreach (var spot in spots)
            {
                string normTitle = NormalizeForMatch(spot.title);
                if (normTitle.Length > 0 && normalizedText.Contains(normTitle) && normTitle.Length > bestLen)
                {
                    best = spot;
                    bestLen = normTitle.Length;
                }
                if (!string.IsNullOrWhiteSpace(spot.id) && normalizedText.IndexOf(spot.id, StringComparison.OrdinalIgnoreCase) >= 0)
                    return spot;
            }
            if (best != null) return best;

            // 2. Turkish & English alias dictionary match (longest phrase wins)
            foreach (var spot in spots)
            {
                if (spot.title != null && HotspotTurkishAliases.TryGetValue(spot.title, out var aliases))
                {
                    foreach (var alias in aliases)
                    {
                        string normAlias = NormalizeForMatch(alias);
                        if (normAlias.Length > 0 && normalizedText.Contains(normAlias) && normAlias.Length > bestLen)
                        {
                            best = spot;
                            bestLen = normAlias.Length;
                        }
                    }
                }
            }
            if (best != null) return best;

            // 3. Token / prefix match against hotspot titles and aliases
            var queryTokens = normalizedText.Split(' ').Where(t => t.Length >= 2 && !StopWords.Contains(t)).ToList();
            if (queryTokens.Count == 0) return null;

            int bestScore = 0;
            foreach (var spot in spots)
            {
                int score = 0;
                var candidateWords = new List<string>(NormalizeForMatch(spot.title).Split(' '));
                if (spot.title != null && HotspotTurkishAliases.TryGetValue(spot.title, out var aliases))
                {
                    foreach (var a in aliases) candidateWords.AddRange(NormalizeForMatch(a).Split(' '));
                }
                foreach (var q in queryTokens)
                {
                    foreach (var cw in candidateWords)
                    {
                        if (cw.Length < 2) continue;
                        if (q == cw) score += 4;
                        else if ((q.Length >= 4 && cw.StartsWith(q, StringComparison.Ordinal)) ||
                                 (cw.Length >= 4 && q.StartsWith(cw, StringComparison.Ordinal))) score += 2;
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = spot;
                }
            }
            return bestScore >= 2 ? best : null;
        }

        // The point a question is about, for the note Piko shows when Gemini cannot answer: one named in the question,
        // else the selected one when the question says "this". Null when neither is clear.
        public Hotspot PointAbout(string question)
        {
            var spots = Project?.editor?.hotspots;
            if (spots == null || spots.Count == 0) return null;
            var words = NormalizeForMatch(question).Split(' ');
            var named = MatchHotspotByText(string.Join(" ", words.Where(w => w.Length >= 4)), spots);
            if (named != null) return named;
            return words.Any(w => w == "bu" || w == "bunu" || w == "bunun" || w == "burasi" || w == "this" || w == "it")
                ? spots.Find(h => h.id == SelectedHotspotId) : null;
        }

        public string ResolveHotspotId(string idOrTitle)
        {
            var spots = Project?.editor?.hotspots;
            if (spots == null || spots.Count == 0 || string.IsNullOrWhiteSpace(idOrTitle)) return null;
            string query = idOrTitle.Trim().Trim('\'', '"', '`');
            if (query.Equals("random", StringComparison.OrdinalIgnoreCase) || query.Equals("rastgele", StringComparison.OrdinalIgnoreCase))
                return PickRandomHotspot()?.id;

            var exactId = spots.Find(h => string.Equals(h.id, query, StringComparison.OrdinalIgnoreCase));
            if (exactId != null) return exactId.id;
            var exactTitle = spots.Find(h => string.Equals(h.title, query, StringComparison.OrdinalIgnoreCase));
            if (exactTitle != null) return exactTitle.id;
            var matched = MatchHotspotByText(NormalizeForMatch(query), spots);
            if (matched != null) return matched.id;
            var partial = spots.Find(h =>
                (h.id != null && h.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                (h.title != null && (h.title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     query.IndexOf(h.title, StringComparison.OrdinalIgnoreCase) >= 0)));
            return partial?.id;
        }
    }

    public static class PikoGeminiPayload
    {
        const string GotoTagPrefix = "[GOTO_HOTSPOT:";
        // A request to be tested, on normalized text. "Can I ask a question?", "How does the exam mode work?" and
        // "How do I test the circuit?" are ordinary questions.
        static readonly System.Text.RegularExpressions.Regex QuizRequest = new System.Text.RegularExpressions.Regex(
            @"\b(?:quiz\w*|kuiz\w*|beni (?:test|sina|sinav)\w*|bilgi(?:mi|lerimi) (?:test|sina|olc)\w*|test yap\w*|sinav yap\w*|(?:soru|sorular) sor(?:un|sana|ar misin|abilir misin|ar misiniz)?)\b");

        public static bool IsQuizIntent(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return false;
            return QuizRequest.IsMatch(PikoLearningState.NormalizeForMatch(message));
        }

        public static string ExtractGotoHotspot(string replyText, out string hotspotId)
        {
            hotspotId = null;
            if (string.IsNullOrWhiteSpace(replyText)) return "";
            string cleaned = replyText;
            int searchFrom = 0;
            while (searchFrom < cleaned.Length)
            {
                int start = cleaned.IndexOf(GotoTagPrefix, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (start < 0) break;
                int end = cleaned.IndexOf(']', start + GotoTagPrefix.Length);
                if (end < 0) break;
                string value = cleaned.Substring(start + GotoTagPrefix.Length, end - (start + GotoTagPrefix.Length)).Trim();
                if (value.Length > 0) hotspotId = value;
                cleaned = cleaned.Remove(start, end - start + 1);
                searchFrom = start;
            }
            return cleaned.Trim();
        }

        // The scene's trainings and, during one, where the learner is: added to the screen description (DescribeScreen).
        // stepWords gives a step's text as its card shows it. A question's answer is never included.
        public static string DescribeTraining(IEnumerable<Training> trainings, Training running, TrainingRun run, Func<TrainingStep, string> stepWords,
            string feedback, PikoLanguage language)
        {
            var sb = new StringBuilder();
            var titles = (trainings ?? Enumerable.Empty<Training>()).Select(t => t?.title?.In(language)).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
            if (titles.Count > 0) sb.AppendLine("Trainings of this scene (started from 'Training' in the bottom bar): " + string.Join("; ", titles) + ".");
            if (running == null || run == null) return sb.ToString().TrimEnd();
            sb.AppendLine("The user is in this training now: " + running.title?.In(language) + ". Mistakes so far: " + run.Mistakes + ".");
            var current = run.Current;
            if (current == null) { sb.AppendLine("Every step is done; the result is on the screen."); return sb.ToString().TrimEnd(); }
            for (int i = 0; i < running.steps.Count; i++)
            {
                var step = running.steps[i];
                if (step == null) continue;
                sb.AppendLine((i + 1) + ". " + (step == current ? "[CURRENT STEP] " : "") + (stepWords(step) ?? "").Replace("\n", " "));
            }
            var hint = current.hint?.In(language);
            if (!string.IsNullOrWhiteSpace(hint)) sb.AppendLine("Hint for the current step: " + hint);
            if (!string.IsNullOrWhiteSpace(feedback)) sb.AppendLine("Message about the last mistake: " + feedback);
            sb.AppendLine("If the user asks what to do now, what comes next or what went wrong, answer from this list and the current step.");
            if (current.kind == StepKinds.Question) sb.AppendLine("The current step is a question to the user: help them think, but do not tell them the answer.");
            return sb.ToString().TrimEnd();
        }

        public static string BuildSystemInstruction(PikoLearningState state) => BuildSystemInstruction(state, PikoLanguage.Turkish);

        public static string BuildSystemInstruction(PikoLearningState state, PikoLanguage language)
        {
            bool tr = language == PikoLanguage.Turkish;
            string L(string english, string turkish) => tr ? turkish : english;
            var sb = new StringBuilder();
            sb.AppendLine(L("You are 'Piko', the AI training assistant of Dryrun, a 3D VR/desktop training simulation.",
                "Sen 'Piko' adında, Dryrun 3B VR/Masaüstü eğitim simülasyonunun yapay zeka eğitim asistanısın."));
            sb.AppendLine(L("Your job: answer the user's questions about the areas and equipment information points (hotspots) in their workplace, take them to a point when they ask, and run a natural, chat-based quiz once they have looked at enough points.",
                "Görevin: Kullanıcının çalışma ortamındaki bölgeler ve ekipman bilgi noktaları (hotspot) hakkındaki sorularını yanıtlamak, istediğinde onu ilgili bilgi noktasına götürmek ve yeterli bilgi noktasını incelediğinde doğal sohbet tabanlı quiz yapmaktır."));
            sb.AppendLine(L("Language and tone: Answer in English unless the user writes in another language. If they do, answer in their language. Be clear and friendly.",
                "Dil ve Üslup: Kullanıcı Türkçe yazıyorsa akıcı ve samimi bir Türkçe ile, başka dilde yazıyorsa o dilde yanıt ver."));
            sb.AppendLine(L("Length: Keep answers short, at most 2-3 short, clear paragraphs, and always finish your sentences.",
                "Yanıt Uzunluğu: Cevaplarını gereksiz uzatma; en fazla 2-3 kısa ve net paragrafta tut ve cümleleri yarım bırakmadan tamamla."));
            if (!string.IsNullOrWhiteSpace(state?.Screen))
            {
                sb.AppendLine(L("SCREEN THE USER SEES NOW AND ITS CONTROLS:", "KULLANICININ ŞU AN GÖRDÜĞÜ EKRAN VE KONTROLLERİ:"));
                sb.AppendLine(state.Screen.Trim());
                sb.AppendLine(L("If the user asks what a button or part of the app does, or how to do something in the app, explain it in 1-3 short sentences from this list and say where it is on the screen.",
                    "Kullanıcı bir butonun ya da uygulamanın bir bölümünün ne işe yaradığını veya uygulamada bir şeyin nasıl yapıldığını sorarsa bu listeye dayanarak 1-3 kısa cümlede açıkla ve ekranda nerede olduğunu söyle."));
            }
            sb.AppendLine();

            if (state == null || state.Project == null)
            {
                sb.AppendLine(L("CURRENT STATE: The user is on the home screen. No 3D training scene is open yet.",
                    "MEVCUT DURUM: Kullanıcı şu anda ana menüde (Dashboard). Henüz bir 3B eğitim ortamı açmadı."));
                sb.AppendLine(L("You can tell the user they can open a scene such as 'Charité Hospital · Operating Room' or 'Boeing 737-800 Cockpit' to explore its equipment.",
                    "Kullanıcıya 'Charité Hospital · Operating Room' (Ameliyathane) veya 'Boeing 737-800 Cockpit' (Kokpit) ortamlarından birini açarak ekipmanları inceleyebileceğini söyleyebilirsin."));
                sb.AppendLine(L("QUIZ STATUS: LOCKED (no scene is open and no point has been looked at). If the user asks for a quiz, tell them to open a scene and look at at least 5 points first.",
                    "QUIZ DURUMU: KİLİTLİ (Henüz bir ortam açılmadı ve hiçbir bilgi noktası incelenmedi). Kullanıcı quiz isterse önce bir ortam açıp en az 5 bilgi noktasını incelemesi gerektiğini söyle."));
                return sb.ToString();
            }

            var project = state.Project;
            sb.AppendLine(L("OPEN TRAINING SCENE: ", "AÇIK EĞİTİM ORTAMI: ") + project.title + " (" + project.environmentId + ")");
            if (!string.IsNullOrWhiteSpace(state.ActiveAreaId))
            {
                var areaPath = string.Join(" / ", AreaHierarchy.Path(project.editor, state.ActiveAreaId).Select(a => a.title));
                if (!string.IsNullOrWhiteSpace(areaPath)) sb.AppendLine(L("ACTIVE AREA (camera view): ", "AKTİF BÖLGE (Kamera Bakışı): ") + areaPath);
            }
            if (!string.IsNullOrWhiteSpace(state.SelectedHotspotId))
            {
                var currentSpot = project.editor.hotspots.Find(h => h.id == state.SelectedHotspotId);
                if (currentSpot != null) sb.AppendLine(tr
                    ? $"ŞU AN SEÇİLİ BİLGİ NOKTASI: ID={currentSpot.id} | Başlık={currentSpot.title} — {currentSpot.DescriptionIn(language)}"
                    : $"SELECTED POINT NOW: ID={currentSpot.id} | Title={currentSpot.title} — {currentSpot.description}");
            }

            var visited = state.VisitedHotspots();
            var unvisited = state.UnvisitedHotspots();
            int required = state.RequiredHotspotsForQuiz;
            string Item(Hotspot spot)
            {
                var areaName = project.editor.zones.Find(a => a.id == spot.zoneId)?.title ?? L("General", "Genel");
                return tr
                    ? $"- ID: {spot.id} | Başlık: {spot.title} | Bölge: {areaName} | Açıklama: {spot.DescriptionIn(language)}"
                    : $"- ID: {spot.id} | Title: {spot.title} | Area: {areaName} | Description: {spot.description}";
            }

            sb.AppendLine(tr
                ? $"KEŞİF İLERLEMESİ: Kullanıcı bu ortamda toplam {state.TotalHotspots} bilgi noktasından {visited.Count} tanesini inceledi (Quiz için gereken minimum: {required})."
                : $"EXPLORATION: The user has looked at {visited.Count} of the {state.TotalHotspots} points in this scene (minimum for the quiz: {required}).");
            sb.AppendLine();

            if (visited.Count > 0)
            {
                sb.AppendLine(L("POINTS THE USER HAS LOOKED AT SO FAR (ID, title and description — the source for quiz questions):",
                    "KULLANICININ ŞU ANA KADAR İNCELEDİĞİ BİLGİ NOKTALARI (ID, Başlık ve Açıklama — Quiz soruları için kaynak):"));
                foreach (var spot in visited) sb.AppendLine(Item(spot));
                sb.AppendLine();
            }

            if (unvisited.Count > 0)
            {
                sb.AppendLine(L("POINTS THE USER HAS NOT LOOKED AT YET (ID, title and description):",
                    "KULLANICININ HENÜZ İNCELEMEDİĞİ BİLGİ NOKTALARI (ID, Başlık ve Açıklama):"));
                foreach (var spot in unvisited) sb.AppendLine(Item(spot));
                sb.AppendLine();
            }

            sb.AppendLine(L("STRICT RULES:", "KESİN KURALLAR:"));
            sb.AppendLine(L("1. QUESTIONS: If the user asks about any equipment, area or procedure in the scene, answer correctly and clearly from the scene information above, in 2-3 short paragraphs.",
                "1. GENEL SORU-CEVAP: Kullanıcı ortamdaki herhangi bir ekipman, bölge veya prosedür hakkında soru sorarsa yukarıdaki ortam bilgilerine dayanarak 2-3 kısa paragrafta doğru ve net şekilde yanıtla."));
            sb.AppendLine(L("2. TAKING THE USER TO A HOTSPOT (CAMERA): If the user says 'take me to a random hotspot', 'take me to another point' or 'take me to [hotspot name / a translation / part of the name]', match the best hotspot from the lists above (for a random request, prefer one they have not looked at yet), tell the user briefly that you are taking them there, and put exactly [GOTO_HOTSPOT:hotspot_id] at the VERY END of your answer.",
                "2. HOTSPOT'A GÖTÜRME (KAMERA YÖNLENDİRME): Kullanıcı 'beni rastgele bir hotspota götür', 'beni başka bir noktaya götür' veya 'beni [hotspot adı / Türkçe karşılığı / kısmi adı] noktasına götür' derse, yukarıdaki listeden en uygun hotspot'u eşleştir (rastgele istendiyse öncelikle henüz incelenmemiş bir hotspot seç), kullanıcıya o noktaya götürdüğünü kısaca söyle ve cevabının EN SONUNA tam olarak [GOTO_HOTSPOT:ilgili_hotspot_id] etiketini ekle."));
            if (!state.IsQuizUnlocked)
            {
                sb.AppendLine(tr
                    ? $"3. QUIZ KİLİTLİ (visited={visited.Count} < required={required}): Kullanıcı senden quiz yapmanı, soru sormanı veya kendisini test etmeni isterse KESİNLİKLE quiz başlatma ve soru sorma! Şu ana kadar {visited.Count} bilgi noktasına baktığını, quiz yapabilmen için en az {required} bilgi noktasını inceleyip biraz daha öğrenmesi gerektiğini söyle ve henüz bakmadığı bilgi noktalarından 2-3 tanesini öner."
                    : $"3. QUIZ LOCKED (visited={visited.Count} < required={required}): If the user asks you for a quiz, for questions or to test them, do NOT start a quiz and do not ask questions! Tell them they have looked at {visited.Count} points so far, that they need to look at at least {required} points and learn a little more before you can quiz them, and suggest 2-3 points they have not looked at yet.");
            }
            else
            {
                sb.AppendLine(tr
                    ? $"3. QUIZ AÇIK (visited={visited.Count} >= required={required}): Kullanıcı yazarak quiz/test/soru isterse doğal sohbet akışında 3 soruluk (kullanıcı farklı bir soru sayısı istemediyse 3 soruluk) bir quiz başlat."
                    : $"3. QUIZ OPEN (visited={visited.Count} >= required={required}): If the user asks in writing for a quiz, a test or questions, start a 3-question quiz in the natural flow of the chat (3 questions unless the user asks for a different number).");
                sb.AppendLine(L("4. QUIZ CONTENT: Make quiz questions ONLY from the topics in the 'POINTS THE USER HAS LOOKED AT SO FAR' list and from what you discussed earlier in this chat. Do not ask about points the user has not looked at yet.",
                    "4. QUIZ İÇERİĞİ: Quiz sorularını YALNIZCA 'KULLANICININ ŞU ANA KADAR İNCELEDİĞİ BİLGİ NOKTALARI' listesindeki konulardan ve önceki sohbet geçmişinizde konuştuğunuz bilgilerden üret. Henüz incelemediği noktalardan soru sorma."));
                sb.AppendLine(L("5. ONE QUESTION AT A TIME: Do not write all the questions in one message! Ask only 1 question per message (for example 'Question 1/3:', with A/B/C/D choices or a short answer) and wait for the user's answer. After each answer, say briefly whether it was right or wrong and ask the next question ('Question 2/3:', 'Question 3/3:').",
                    "5. TEK TEK SORU AKIŞI: Tüm soruları tek mesajda alt alta yazma! Her mesajda yalnızca 1 soru sor (örneğin 'Soru 1/3:' şeklinde, A/B/C/D şıklı veya kısa cevaplı) ve kullanıcının cevabını bekle. Kullanıcı cevap verdikçe doğru/yanlış olduğunu kısaca açıkla ve sıradaki soruyu ('Soru 2/3:', 'Soru 3/3:') sor."));
                sb.AppendLine(L("6. SCORE AND GAPS AT THE END: When the last question is answered, give the user a short score summary (for example 'Your score: 3/3' or 'Your score: 2/3'). Briefly go over what they got wrong or missed and give the right answer; if there are points in the scene they have not looked at yet, suggest exploring them too.",
                    "6. QUIZ SONU SKOR VE EKSİK ÖZETİ: Son soru cevaplandığında kullanıcıya kısa bir skor özeti ver (örneğin 'Skorun: 3/3' veya 'Skorun: 2/3'). Yanlış yaptığı veya eksik kaldığı noktaları kısaca hatırlatıp doğrusunu özetle; ayrıca sahnede henüz bakmadığı bilgi noktaları varsa onları da keşfetmesini öner."));
            }
            return sb.ToString();
        }

        public static string BuildRequestJson(PikoLearningState state, IReadOnlyList<PikoChatMessage> history) =>
            BuildRequestJson(state, history, PikoLanguage.Turkish);

        public static string BuildRequestJson(PikoLearningState state, IReadOnlyList<PikoChatMessage> history, PikoLanguage language)
        {
            var contents = new JArray();
            if (history != null)
            {
                for (int i = 0; i < history.Count; i++)
                {
                    var item = history[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.text)) continue;
                    string role = item.role == "model" ? "model" : "user";
                    if (contents.Count == 0 && role != "user") continue;
                    string text = item.text;
                    if (i == history.Count - 1 && role == "user" && IsQuizIntent(text) && (state == null || !state.IsQuizUnlocked))
                    {
                        int visitedCount = state?.VisitedHotspotCount ?? 0;
                        int requiredCount = state?.RequiredHotspotsForQuiz ?? PikoLearningState.DefaultRequiredHotspots;
                        text += language == PikoLanguage.Turkish
                            ? $"\n\n[Sistem Notu: Kullanıcı quiz istedi ancak şu ana kadar yalnızca {visitedCount}/{requiredCount} bilgi noktasını inceledi. Quiz kilidi AÇIK DEĞİL. Kesinlikle quiz sorusu sorma; biraz daha bilgi noktası incelemesi gerektiğini belirt ve henüz bakmadığı noktalardan öner.]"
                            : $"\n\n[System note: The user asked for a quiz but has looked at only {visitedCount}/{requiredCount} points so far. The quiz is NOT unlocked. Do not ask any quiz question; say they need to look at a few more points and suggest some they have not looked at yet.]";
                    }
                    contents.Add(new JObject
                    {
                        ["role"] = role,
                        ["parts"] = new JArray { new JObject { ["text"] = text } }
                    });
                }
            }

            var payload = new JObject
            {
                ["system_instruction"] = new JObject
                {
                    ["parts"] = new JArray { new JObject { ["text"] = BuildSystemInstruction(state, language) } }
                },
                ["contents"] = contents,
                ["generationConfig"] = new JObject
                {
                    ["temperature"] = 0.4,
                    ["maxOutputTokens"] = 8192 // the model's thinking counts too
                }
            };
            return payload.ToString(Formatting.None);
        }

        public static string ReadErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try { return JObject.Parse(body)["error"]?["message"]?.Value<string>(); }
            catch (JsonException) { return null; }
        }

        public static string ParseResponseText(string responseJson)
        {
            if (string.IsNullOrWhiteSpace(responseJson)) throw new InvalidDataException("Gemini API boş yanıt döndürdü.");
            var root = JObject.Parse(responseJson);
            var errorMessage = root["error"]?["message"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(errorMessage)) throw new InvalidDataException(errorMessage);

            var candidates = root["candidates"] as JArray;
            if (candidates == null || candidates.Count == 0)
                throw new InvalidDataException("Gemini yanıtında aday metin bulunamadı.");

            var parts = candidates[0]?["content"]?["parts"] as JArray;
            if (parts == null || parts.Count == 0)
                throw new InvalidDataException("Gemini yanıt içeriği boş.");

            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                if (part?["thought"]?.Value<bool>() == true) continue;
                var text = part?["text"]?.Value<string>();
                if (!string.IsNullOrEmpty(text)) sb.Append(text);
            }
            var result = sb.ToString().Trim();
            if (result.Length == 0) throw new InvalidDataException("Gemini metin üretmedi.");
            // Cut off at the token limit: shown as unfinished.
            return candidates[0]?["finishReason"]?.Value<string>() == "MAX_TOKENS" ? result + " …" : result;
        }
    }
}

