using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>
    /// Реплики Глаза по триггерам. Источник — eye_lines.json (файл Роли 5, формат в Eye/README.md):
    /// StreamingAssets/Story/eye_lines.json → Assets/_Project/Story/eye_lines.json (редактор) → Resources/Story/eye_lines.
    /// Триггер, которого нет в файле (или файла нет, или он битый), берёт встроенные запасные реплики: забег не падает.
    /// </summary>
    public sealed class EyeLineBook
    {
        public const string FileId = "eye_lines";
        public const int SchemaVersion = 1;

        [Serializable]
        sealed class FileDto
        {
            public int schemaVersion;
            public int formatVersion;
            public LineDto[] lines;
        }

        [Serializable]
        sealed class LineDto
        {
            public string trigger;
            public string text;
            public string chapter;
            public int minChapter, maxChapter, weight;
        }

        static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["run.start"] = EyeTrigger.RunStart,
            ["run.start.boss"] = EyeTrigger.BossStart,
            ["fork.confident"] = EyeTrigger.Confidence,
            ["read.streak3"] = EyeTrigger.ReadStreak,
            ["fooled.streak3"] = EyeTrigger.BluffStreak,
            ["repeat.pattern"] = EyeTrigger.RepeatMove,
            ["madness.high"] = EyeTrigger.HighMadness,
            ["boss.crack"] = EyeTrigger.LensCrack,
            ["boss.shatter"] = EyeTrigger.LensShattered,
            [EyeTrigger.RunWon] = EyeTrigger.RunEnd,
            [EyeTrigger.RunLost] = EyeTrigger.RunEnd,
        };

        readonly struct Line
        {
            public readonly string Text, Chapter, Outcome;
            public readonly int MinChapter, MaxChapter, Weight;

            public Line(string text, string chapter, string outcome = null, int minChapter = 0, int maxChapter = 6, int weight = 1)
            {
                Text = text;
                Chapter = chapter ?? string.Empty;
                Outcome = outcome;
                MinChapter = minChapter;
                MaxChapter = maxChapter;
                Weight = weight;
            }
        }

        readonly Dictionary<string, List<Line>> authored = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, long> cursor = new(StringComparer.OrdinalIgnoreCase);
        readonly List<string> problems = new();

        /// <summary>Откуда прочитан файл, или пусто, если работают только запасные реплики.</summary>
        public string Source { get; private set; } = string.Empty;
        /// <summary>Что не так с файлом: неизвестные триггеры, пустые строки, ошибка разбора.</summary>
        public IReadOnlyList<string> Problems => problems;
        /// <summary>Сколько реплик пришло из файла.</summary>
        public int AuthoredCount { get; private set; }

        /// <summary>Есть ли в файле хотя бы одна реплика на этот триггер.</summary>
        public bool IsAuthored(string trigger, string chapterId = null)
        {
            if (string.IsNullOrWhiteSpace(trigger)) return false;
            trigger = trigger.Trim();
            if (chapterId != null) return AuthoredPool(trigger, chapterId).Count > 0;
            return HasAuthored(Normalize(trigger), Outcome(trigger)) ||
                (Same(trigger, EyeTrigger.RunLost) && HasAuthored(EyeTrigger.BossWins, EyeTrigger.RunLost));
        }

        bool HasAuthored(string key, string outcome) =>
            authored.TryGetValue(key, out var lines) && lines.Exists(line => MatchesOutcome(line, outcome));

        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static string Normalize(string trigger, int chapter = -1)
        {
            trigger = trigger.Trim();
            if (chapter == 6 && Same(trigger, EyeTrigger.RunLost)) return EyeTrigger.BossWins;
            return Aliases.TryGetValue(trigger, out string key) ? key : trigger;
        }

        static string Outcome(string trigger) =>
            Same(trigger, EyeTrigger.RunWon) ? EyeTrigger.RunWon : Same(trigger, EyeTrigger.RunLost) ? EyeTrigger.RunLost : null;

        static bool MatchesOutcome(Line line, string outcome) =>
            line.Outcome == null || outcome == null || Same(line.Outcome, outcome);

        static int ChapterNumber(string chapter)
        {
            if (Same(chapter, "prologue")) return 0;
            if (chapter != null && chapter.StartsWith("chapter", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(chapter.Substring(7), out int number)) return number;
            return -1;
        }

        /// <summary>Читает eye_lines.json из стандартных мест; при любой ошибке остаются запасные реплики.</summary>
        public static EyeLineBook Load()
        {
            string json = null, source = string.Empty;
            try
            {
                string streaming = Path.Combine(Application.streamingAssetsPath, "Story", FileId + ".json");
                string project = Path.Combine(Application.dataPath, "_Project", "Story", FileId + ".json");
                if (File.Exists(streaming)) { json = File.ReadAllText(streaming); source = streaming; }
                else if (Application.isEditor && File.Exists(project)) { json = File.ReadAllText(project); source = project; }
                else
                {
                    TextAsset asset = Resources.Load<TextAsset>("Story/" + FileId);
                    if (asset != null) { json = asset.text; source = "Resources/Story/" + FileId; }
                }
            }
            catch (Exception ex)
            {
                var failed = new EyeLineBook();
                failed.problems.Add("eye_lines.json не прочитан: " + ex.Message);
                return failed;
            }
            return FromJson(json, source);
        }

        /// <summary>Разбирает текст eye_lines.json. null или пустая строка — только запасные реплики.</summary>
        public static EyeLineBook FromJson(string json, string source = "")
        {
            var book = new EyeLineBook();
            if (string.IsNullOrWhiteSpace(json)) return book;

            FileDto dto;
            try { dto = JsonUtility.FromJson<FileDto>(json); }
            catch (Exception ex)
            {
                book.problems.Add("eye_lines.json не разобран: " + ex.Message);
                return book;
            }
            if (dto == null || dto.lines == null)
            {
                book.problems.Add("eye_lines.json: нет массива lines");
                return book;
            }
            int version = Math.Max(dto.schemaVersion, dto.formatVersion);
            if (version > SchemaVersion)
                book.problems.Add("eye_lines.json: версия " + version + " новее поддерживаемой " + SchemaVersion);

            var known = new HashSet<string>(EyeTrigger.All, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dto.lines.Length; i++)
            {
                LineDto line = dto.lines[i];
                if (line == null || string.IsNullOrWhiteSpace(line.trigger) || string.IsNullOrWhiteSpace(line.text))
                {
                    book.problems.Add("lines[" + i + "]: пустой trigger или text");
                    continue;
                }
                string rawTrigger = line.trigger.Trim();
                string trigger = Normalize(rawTrigger);
                if (!known.Contains(trigger))
                {
                    book.problems.Add("lines[" + i + "]: неизвестный trigger '" + rawTrigger + "'");
                    continue;
                }

                int min = line.minChapter;
                int max = line.maxChapter;
                // JsonUtility leaves omitted integers at zero. In the legacy schema they are unrestricted.
                if (dto.formatVersion == 0 && max == 0) max = 6;
                if (min < 0 || max > 6 || min > max || line.weight < 0)
                {
                    book.problems.Add("lines[" + i + "]: неверный диапазон глав или weight");
                    continue;
                }

                string chapter = line.chapter?.Trim();
                string outcome = Outcome(rawTrigger);
                int weight = Math.Max(1, line.weight);
                if (Same(rawTrigger, EyeTrigger.RunLost))
                {
                    if (min <= 5) book.Add(EyeTrigger.RunEnd, new Line(line.text.Trim(), chapter, outcome, min, Math.Min(max, 5), weight));
                    if (max == 6) book.Add(EyeTrigger.BossWins, new Line(line.text.Trim(), chapter, outcome, 6, 6, weight));
                }
                else
                    book.Add(trigger, new Line(line.text.Trim(), chapter, outcome, min, max, weight));
                book.AuthoredCount++;
            }
            book.Source = source ?? string.Empty;
            return book;
        }

        void Add(string key, Line line)
        {
            if (!authored.TryGetValue(key, out var list)) authored[key] = list = new List<Line>();
            list.Add(line);
        }

        /// <summary>Выбирает реплику для главы. Если авторской нет, использует встроенную.</summary>
        public string Next(string trigger, string chapterId = null, IReadOnlyDictionary<string, string> values = null)
        {
            if (string.IsNullOrWhiteSpace(trigger)) return string.Empty;
            trigger = trigger.Trim();
            string key = Normalize(trigger, ChapterNumber(chapterId));
            List<Line> pool = AuthoredPool(trigger, chapterId);
            if (pool.Count == 0 && Fallback.TryGetValue(key, out string[] texts))
                foreach (string text in texts) pool.Add(new Line(text, null));
            if (pool.Count == 0) return string.Empty;

            string cursorKey = key + "|" + Outcome(trigger);
            cursor.TryGetValue(cursorKey, out long index);
            long totalWeight = 0;
            foreach (Line line in pool) totalWeight += line.Weight;
            index %= totalWeight;
            cursor[cursorKey] = index + 1;
            foreach (Line line in pool)
            {
                if (index < line.Weight) return Fill(line.Text, values);
                index -= line.Weight;
            }
            return string.Empty;
        }

        List<Line> AuthoredPool(string trigger, string chapterId)
        {
            trigger = trigger.Trim();
            int chapter = ChapterNumber(chapterId);
            string key = Normalize(trigger, chapter);
            string outcome = Outcome(trigger);
            var pool = new List<Line>();
            if (!authored.TryGetValue(key, out var lines)) return pool;

            int best = -1;
            foreach (Line line in lines)
            {
                if (!MatchesOutcome(line, outcome) ||
                    (chapter >= 0 && (chapter < line.MinChapter || chapter > line.MaxChapter))) continue;
                bool exactChapter = !string.IsNullOrEmpty(line.Chapter);
                if (exactChapter && !Same(line.Chapter, chapterId)) continue;
                int score = (exactChapter ? 2 : 0) + (outcome != null && line.Outcome == outcome ? 1 : 0);
                if (score < best) continue;
                if (score > best) { pool.Clear(); best = score; }
                pool.Add(line);
            }
            return pool;
        }

        static string Fill(string text, IReadOnlyDictionary<string, string> values)
        {
            if (values == null || text.IndexOf('{') < 0) return text;
            foreach (KeyValuePair<string, string> pair in values)
                text = text.Replace("{" + pair.Key + "}", pair.Value ?? string.Empty);
            return text;
        }

        /// <summary>Встроенные реплики: работают, пока Роль 5 не положила eye_lines.json или если в нём нет триггера.</summary>
        internal static readonly Dictionary<string, string[]> Fallback = new(StringComparer.OrdinalIgnoreCase)
        {
            [EyeTrigger.RunStart] = new[]
            {
                "Я уже видел этот спуск, {captain}. Ходите. Я запишу.",
                "Алгоритм открыт. Каждый ваш прыжок — строка в моём досье.",
            },
            [EyeTrigger.Confidence] = new[]
            {
                "Уверенность {confidence}%. Я знаю, куда вы прыгнете.",
                "{confidence}%. Попробуйте меня удивить.",
                "Мой прогноз запечатан. {confidence}% за то, что вы предсказуемы.",
            },
            [EyeTrigger.Unsure] = new[] { "Позвольте пересчитать. Вы редко так колеблетесь." },
            [EyeTrigger.LowEnergy] = new[] { "Поберегите силы. Я знаю, когда вы замедляетесь." },
            [EyeTrigger.EnemyHit] = new[] { "Прошу осторожнее. Оно ждало на этой плите." },
            [EyeTrigger.HeroCaptured] = new[] { "Спасибо, {hero}. Дальше я отвечу вашим голосом." },
            [EyeTrigger.AuctionPredicted] = new[] { "Благодарю. На эту сумму вы рассчитывали и прежде." },
            [EyeTrigger.AuctionLostToPlayer] = new[] { "Прошу, забирайте лот. Вы оценили его иначе." },
            [EyeTrigger.AlibiWrong] = new[] { "Вы взяли знакомую карту. Вопрос был о другом." },
            [EyeTrigger.AlibiContradiction] = new[] { "Да. Эта деталь есть и в моей памяти." },
            [EyeTrigger.Read] = new[]
            {
                "Прочитан. Как и в прошлый раз.",
                "Я видел этот прыжок до того, как вы его задумали.",
                "Ещё одна строка в досье. Ваша рука повторяется.",
            },
            [EyeTrigger.ReadStreak] = new[]
            {
                "Три хода подряд — мои. Зачем вам кость, капитан, если есть я?",
                "{streak} прыжка подряд я назвал заранее. Вы уже не бросаете — вы повторяете.",
            },
            [EyeTrigger.Fooled] = new[]
            {
                "...Трещина. Этого хода не было в досье.",
                "Не туда. Линза мутнеет.",
                "Вы прыгнули иначе. Я запомню и это.",
            },
            [EyeTrigger.Bluff] = new[]
            {
                "Я был уверен! Вы солгали своей же привычке.",
                "Блеф? Против меня? Ещё раз — и я перестану вам верить.",
                "Хватит ломать прогноз! Это мой Алгоритм!",
            },
            [EyeTrigger.BluffStreak] = new[]
            {
                "Я не вижу вас. Я... не вижу, куда вы прыгнете.",
                "Опять мимо. Кто из вас бросает на самом деле?",
                "Прогноз пуст. Так не бросал ни один капитан.",
            },
            [EyeTrigger.RepeatMove] = new[]
            {
                "Тот же прыжок, что и сейчас. Вы облегчаете мне работу.",
                "Повтор. Седьмой виток начинается именно так.",
            },
            [EyeTrigger.LowMadness] = new[]
            {
                "Вы слишком спокойны, {captain}. Спокойных труднее читать — пока.",
                "Ясная голова? Посмотрим, сколько она продержится у Сердца.",
            },
            [EyeTrigger.HighMadness] = new[]
            {
                "Я слышу ваши мысли громче ваших шагов, {captain}.",
                "Безумие делает вас прозрачным. Прыгайте.",
            },
            [EyeTrigger.RunEnd] = new[]
            {
                "Досье пополнено. Встретимся ниже.",
                "Я сохранил каждый ваш ход. Внизу они пригодятся.",
            },
            [EyeTrigger.BossStart] = new[]
            {
                "Последний бросок. Я помню все ваши {memory} ходов за этот спуск.",
                "Вы не сможете бросить иначе, {captain}. Я помню каждый ваш прыжок.",
            },
            [EyeTrigger.LensCrack] = new[]
            {
                "Трещина {cracks} из 5. Линза ещё держит.",
                "Ещё одна трещина. Осталось {left}.",
            },
            [EyeTrigger.LensShattered] = new[]
            {
                "Линза... разбита. Говорите, капитан. Теперь я должен слушать.",
            },
            [EyeTrigger.BossWins] = new[]
            {
                "Идеальный бросок. Всё повторится, как я и предсказал.",
            },
        };
    }
}
