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
            public string locale;
            public LineDto[] lines;
        }

        [Serializable]
        sealed class LineDto
        {
            public string trigger;
            public string text;
            public string chapter;
        }

        readonly struct Line
        {
            public readonly string Text;
            public readonly string Chapter;
            public Line(string text, string chapter) { Text = text; Chapter = chapter ?? string.Empty; }
        }

        readonly Dictionary<string, List<Line>> authored = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> cursor = new(StringComparer.OrdinalIgnoreCase);
        readonly List<string> problems = new();

        /// <summary>Откуда прочитан файл, или пусто, если работают только запасные реплики.</summary>
        public string Source { get; private set; } = string.Empty;
        /// <summary>Что не так с файлом: неизвестные триггеры, пустые строки, ошибка разбора.</summary>
        public IReadOnlyList<string> Problems => problems;
        /// <summary>Сколько реплик пришло из файла.</summary>
        public int AuthoredCount { get; private set; }

        /// <summary>Есть ли в файле хотя бы одна реплика на этот триггер.</summary>
        public bool IsAuthored(string trigger) => trigger != null && authored.ContainsKey(trigger);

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
            if (dto.schemaVersion > SchemaVersion)
                book.problems.Add("eye_lines.json: schemaVersion " + dto.schemaVersion + " новее поддерживаемой " + SchemaVersion);

            var known = new HashSet<string>(EyeTrigger.All, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dto.lines.Length; i++)
            {
                LineDto line = dto.lines[i];
                if (line == null || string.IsNullOrWhiteSpace(line.trigger) || string.IsNullOrWhiteSpace(line.text))
                {
                    book.problems.Add("lines[" + i + "]: пустой trigger или text");
                    continue;
                }
                string trigger = line.trigger.Trim();
                if (!known.Contains(trigger))
                {
                    book.problems.Add("lines[" + i + "]: неизвестный trigger '" + trigger + "'");
                    continue;
                }
                if (!book.authored.TryGetValue(trigger, out List<Line> list))
                    book.authored[trigger] = list = new List<Line>();
                list.Add(new Line(line.text.Trim(), line.chapter?.Trim()));
                book.AuthoredCount++;
            }
            book.Source = source ?? string.Empty;
            return book;
        }

        /// <summary>
        /// Следующая реплика на триггер (по кругу, без повторов подряд). Подстановки: {captain}, {confidence},
        /// {streak}, {cracks}, {left}, {memory}. Никогда не возвращает null для известного триггера.
        /// </summary>
        public string Next(string trigger, string chapterId = null, IReadOnlyDictionary<string, string> values = null)
        {
            if (string.IsNullOrEmpty(trigger)) return string.Empty;
            List<Line> pool = Pool(trigger, chapterId);
            if (pool.Count == 0) return string.Empty;
            cursor.TryGetValue(trigger, out int index);
            cursor[trigger] = index + 1;
            return Fill(pool[index % pool.Count].Text, values);
        }

        List<Line> Pool(string trigger, string chapterId)
        {
            var pool = new List<Line>();
            if (authored.TryGetValue(trigger, out List<Line> lines))
            {
                // Реплики конкретной главы важнее общих.
                foreach (Line line in lines)
                    if (!string.IsNullOrEmpty(chapterId) && string.Equals(line.Chapter, chapterId, StringComparison.OrdinalIgnoreCase))
                        pool.Add(line);
                if (pool.Count == 0)
                    foreach (Line line in lines)
                        if (string.IsNullOrEmpty(line.Chapter)) pool.Add(line);
                if (pool.Count > 0) return pool;
            }
            if (Fallback.TryGetValue(trigger, out string[] texts))
                foreach (string text in texts) pool.Add(new Line(text, null));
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
