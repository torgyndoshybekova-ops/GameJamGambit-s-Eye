using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>Запись главы из campaign.json (PR #6): chapterId и стартовый узел entryNodeId.</summary>
    public sealed class CampaignChapterEntry
    {
        public string ChapterId { get; }
        public string EntryNodeId { get; }

        public CampaignChapterEntry(string chapterId, string entryNodeId)
        {
            ChapterId = chapterId ?? string.Empty;
            EntryNodeId = entryNodeId ?? string.Empty;
        }
    }

    /// <summary>Структурированный маршрут кампании из campaign.json (prologue → chapter1..chapter6).</summary>
    public sealed class CampaignManifest
    {
        public int SchemaVersion { get; }
        public string Locale { get; }
        public string EntryNodeId { get; }
        public IReadOnlyList<CampaignChapterEntry> Chapters { get; }

        public CampaignManifest(int schemaVersion, string locale, string entryNodeId, List<CampaignChapterEntry> chapters)
        {
            SchemaVersion = schemaVersion;
            Locale = locale ?? "ru";
            EntryNodeId = entryNodeId ?? string.Empty;
            Chapters = chapters ?? new List<CampaignChapterEntry>();
        }

        public int IndexOfChapter(string chapterId)
        {
            if (string.IsNullOrEmpty(chapterId)) return -1;
            for (int i = 0; i < Chapters.Count; i++)
                if (string.Equals(Chapters[i].ChapterId, chapterId, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        public CampaignChapterEntry GetNextChapter(string currentChapterId)
        {
            int idx = IndexOfChapter(currentChapterId);
            if (idx < 0 || idx + 1 >= Chapters.Count) return null;
            return Chapters[idx + 1];
        }
    }

    /// <summary>Один иллюстрированный слайд эпилога из endings.slides.json.</summary>
    public sealed class EndingSlideData
    {
        public string ImagePath { get; }
        public string Text { get; }
        public string Alt { get; }

        public EndingSlideData(string imagePath, string text, string alt)
        {
            ImagePath = imagePath ?? string.Empty;
            Text = text ?? string.Empty;
            Alt = alt ?? string.Empty;
        }
    }

    /// <summary>Набор слайдов для одного из 4 канонических финалов.</summary>
    public sealed class EndingSlideDeck
    {
        public string Id { get; }
        public StoryEnding Ending { get; }
        public string Title { get; }
        public IReadOnlyList<EndingSlideData> Slides { get; }

        public EndingSlideDeck(string id, StoryEnding ending, string title, List<EndingSlideData> slides)
        {
            Id = id ?? string.Empty;
            Ending = ending;
            Title = title ?? string.Empty;
            Slides = slides ?? new List<EndingSlideData>();
        }
    }

    /// <summary>Каталог всех 4 иллюстрированных финалов из endings.slides.json.</summary>
    public sealed class EndingSlidesCatalog
    {
        private readonly Dictionary<StoryEnding, EndingSlideDeck> _byEnding = new Dictionary<StoryEnding, EndingSlideDeck>();
        private readonly Dictionary<string, EndingSlideDeck> _byId = new Dictionary<string, EndingSlideDeck>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<EndingSlideDeck> All => _byEnding.Values;

        internal void Add(EndingSlideDeck deck)
        {
            if (deck == null) return;
            _byEnding[deck.Ending] = deck;
            if (!string.IsNullOrEmpty(deck.Id)) _byId[deck.Id] = deck;
        }

        public EndingSlideDeck Get(StoryEnding ending) => _byEnding.TryGetValue(ending, out EndingSlideDeck d) ? d : null;

        public EndingSlideDeck GetById(string endingId) => !string.IsNullOrEmpty(endingId) && _byId.TryGetValue(endingId, out EndingSlideDeck d) ? d : null;
    }

    /// <summary>
    /// Загрузка глав Story/*.json, campaign.json, endings.slides.json и иллюстраций Art/Story/*.png
    /// (приоритет: StreamingAssets/Story → Assets/_Project/Story → Resources/Story для Windows .exe),
    /// а также данных Auction/Alibi и атомарное сохранение StoryState.
    /// </summary>
    public static class StoryCatalogLoader
    {
        public const string DefaultExampleChapterId = "example_chapter";
        public const string CampaignManifestId = "campaign";
        public const string EndingSlidesFileId = "endings.slides";

        private static readonly string[] DefaultChapterIds =
        {
            "prologue", "chapter1", "chapter2", "chapter3", "chapter4", "chapter5", "chapter6"
        };

        private static readonly Dictionary<string, Sprite> SlideSpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Texture2D> RuntimeSlideTextures = new List<Texture2D>();
        private static MethodInfo _loadImageMethod;
        private static bool _loadImageResolved;

        [Serializable]
        private sealed class CampaignJsonDto
        {
            public int schemaVersion = 1;
            public string locale = "ru";
            public string entry = "prologue.wake";
            public string[] chapterEntries;
        }

        [Serializable]
        private sealed class EndingSlidesRootDto
        {
            public int schemaVersion = 1;
            public string locale = "ru";
            public EndingDeckDto[] endings;
        }

        [Serializable]
        private sealed class EndingDeckDto
        {
            public string id;
            public string title;
            public EndingSlideDto[] slides;
        }

        [Serializable]
        private sealed class EndingSlideDto
        {
            public string image;
            public string text;
            public string alt;
        }

        /// <summary>Читает сырой JSON-файл из Story (StreamingAssets/Story → Assets/_Project/Story → Resources/Story).</summary>
        public static string LoadRawStoryJson(string fileId)
        {
            if (string.IsNullOrWhiteSpace(fileId))
                throw new ArgumentException("Пустой fileId", nameof(fileId));

            string cleanId = fileId.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? fileId.Substring(0, fileId.Length - 5)
                : fileId.Trim();

            // 1. StreamingAssets/Story/{id}.json (внешнее переопределение без пересборки)
            string streamingPath = Path.Combine(Application.streamingAssetsPath, "Story", cleanId + ".json");
            if (File.Exists(streamingPath))
                return File.ReadAllText(streamingPath);

            // 2. Каноническая папка PR #6: Unity/Assets/_Project/Story/{id}.json (в редакторе)
            string projectStoryPath = Path.Combine(Application.dataPath, "_Project", "Story", cleanId + ".json");
            if (File.Exists(projectStoryPath))
                return File.ReadAllText(projectStoryPath);

            // 3. Встроенный Resources/Story/{id} (попадает в Windows .exe автоматически)
            TextAsset asset = Resources.Load<TextAsset>("Story/" + cleanId);
            if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
                return asset.text;

            throw new FileNotFoundException("Сюжетный JSON не найден (StreamingAssets/Story, Assets/_Project/Story, Resources/Story): " + cleanId);
        }

        /// <summary>Загружает и валидирует главу Story/{chapterId}.json (prologue, chapter1..6 и др.).</summary>
        public static StoryChapter LoadChapter(string chapterId)
        {
            string json = LoadRawStoryJson(chapterId);
            return StoryChapter.FromJson(json);
        }

        public static bool TryLoadChapter(string chapterId, out StoryChapter chapter, out string error)
        {
            chapter = null;
            error = string.Empty;
            try
            {
                chapter = LoadChapter(chapterId);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Читает маршрут глав из campaign.json (PR #6).</summary>
        public static CampaignManifest LoadCampaignManifest()
        {
            string json = LoadRawStoryJson(CampaignManifestId);
            CampaignJsonDto dto = JsonUtility.FromJson<CampaignJsonDto>(json);
            if (dto == null) throw new FormatException("campaign.json: не удалось разобрать JSON");

            var list = new List<CampaignChapterEntry>();
            if (dto.chapterEntries != null && dto.chapterEntries.Length > 0)
            {
                for (int i = 0; i < dto.chapterEntries.Length; i++)
                {
                    string raw = dto.chapterEntries[i];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string trimmed = raw.Trim();
                    int dot = trimmed.IndexOf('.');
                    string chapterId = dot > 0 ? trimmed.Substring(0, dot) : trimmed;
                    list.Add(new CampaignChapterEntry(chapterId, trimmed));
                }
            }

            if (list.Count == 0)
            {
                for (int i = 0; i < DefaultChapterIds.Length; i++)
                    list.Add(new CampaignChapterEntry(DefaultChapterIds[i], string.Empty));
            }

            return new CampaignManifest(dto.schemaVersion, dto.locale, dto.entry, list);
        }

        /// <summary>Читает слайды всех 4 финалов из endings.slides.json (PR #6).</summary>
        public static EndingSlidesCatalog LoadEndingSlides()
        {
            string json = LoadRawStoryJson(EndingSlidesFileId);
            EndingSlidesRootDto dto = JsonUtility.FromJson<EndingSlidesRootDto>(json);
            if (dto == null || dto.endings == null)
                throw new FormatException("endings.slides.json: не найден массив endings");

            var catalog = new EndingSlidesCatalog();
            for (int i = 0; i < dto.endings.Length; i++)
            {
                EndingDeckDto deckDto = dto.endings[i];
                if (deckDto == null || string.IsNullOrWhiteSpace(deckDto.id)) continue;
                if (!TryMapEndingId(deckDto.id, out StoryEnding ending)) continue;

                var slides = new List<EndingSlideData>();
                if (deckDto.slides != null)
                {
                    for (int s = 0; s < deckDto.slides.Length; s++)
                    {
                        EndingSlideDto sd = deckDto.slides[s];
                        if (sd == null) continue;
                        slides.Add(new EndingSlideData(sd.image, sd.text, sd.alt));
                    }
                }
                catalog.Add(new EndingSlideDeck(deckDto.id, ending, deckDto.title, slides));
            }
            return catalog;
        }

        /// <summary>Загружает JSON данных Аукциона/Алиби из PR #7 (StreamingAssets → Resources).</summary>
        public static string LoadMechanicsJson(string folder, string id)
        {
            string streamingPath = Path.Combine(Application.streamingAssetsPath, folder, id + ".json");
            if (File.Exists(streamingPath))
                return File.ReadAllText(streamingPath);

            TextAsset asset = Resources.Load<TextAsset>(folder + "/" + id);
            if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
                return asset.text;

            throw new FileNotFoundException("Данные механики не найдены: " + folder + "/" + id);
        }

        /// <summary>
        /// Загружает иллюстрацию финала (например "Art/Story/witness-01.png") из Resources/StoryEndings
        /// (для Windows .exe) или напрямую с диска из Art/Story/*.png, с процедурным фолбэком.
        /// </summary>
        public static Sprite LoadEndingSlideSprite(string imagePath, StoryEnding endingFallback = StoryEnding.SeventhTurn)
        {
            string key = string.IsNullOrWhiteSpace(imagePath) ? endingFallback.ToString() : Path.GetFileNameWithoutExtension(imagePath.Trim());
            if (SlideSpriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            // 1. Встроенные Resources/StoryEndings/{name} (Windows .exe и редактор)
            Sprite resSprite = Resources.Load<Sprite>("StoryEndings/" + key);
            if (resSprite != null)
            {
                SlideSpriteCache[key] = resSprite;
                return resSprite;
            }
            Texture2D resTex = Resources.Load<Texture2D>("StoryEndings/" + key);
            if (resTex != null)
            {
                Sprite sp = Sprite.Create(resTex, new Rect(0f, 0f, resTex.width, resTex.height), new Vector2(0.5f, 0.5f), 100f);
                SlideSpriteCache[key] = sp;
                return sp;
            }

            // 2. Прямое чтение Art/Story/*.png при наличии ImageConversion
            Texture2D diskTex = TryLoadSlideFromDisk(imagePath, key);
            if (diskTex != null)
            {
                Sprite sp = Sprite.Create(diskTex, new Rect(0f, 0f, diskTex.width, diskTex.height), new Vector2(0.5f, 0.5f), 100f);
                SlideSpriteCache[key] = sp;
                return sp;
            }

            // 3. Аккуратный градиентный фолбэк (никогда не возвращает null)
            Texture2D fallbackTex = BuildEndingFallbackTexture(256, 144, endingFallback);
            RuntimeSlideTextures.Add(fallbackTex);
            Sprite fallbackSp = Sprite.Create(fallbackTex, new Rect(0f, 0f, fallbackTex.width, fallbackTex.height), new Vector2(0.5f, 0.5f), 100f);
            SlideSpriteCache[key] = fallbackSp;
            return fallbackSp;
        }

        public static string EndingIdFor(StoryEnding ending)
        {
            switch (ending)
            {
                case StoryEnding.SeventhTurn: return "ending.seventh_loop";
                case StoryEnding.FreeFall: return "ending.free_fall";
                case StoryEnding.Witness: return "ending.witness";
                case StoryEnding.PerfectRoll: return "ending.perfect_roll";
                default: return "ending.seventh_loop";
            }
        }

        public static bool TryMapEndingId(string id, out StoryEnding ending)
        {
            ending = StoryEnding.SeventhTurn;
            if (string.IsNullOrWhiteSpace(id)) return false;
            switch (id.Trim().ToLowerInvariant())
            {
                case "ending.seventh_loop":
                case "seventh_loop":
                case "seventhturn":
                    ending = StoryEnding.SeventhTurn;
                    return true;
                case "ending.free_fall":
                case "free_fall":
                case "freefall":
                    ending = StoryEnding.FreeFall;
                    return true;
                case "ending.witness":
                case "witness":
                    ending = StoryEnding.Witness;
                    return true;
                case "ending.perfect_roll":
                case "perfect_roll":
                case "perfectroll":
                    ending = StoryEnding.PerfectRoll;
                    return true;
                default:
                    return false;
            }
        }

        private static MethodInfo ResolveLoadImageMethod()
        {
            if (!_loadImageResolved)
            {
                _loadImageResolved = true;
                Type icType = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                if (icType != null)
                    _loadImageMethod = icType.GetMethod("LoadImage", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Texture2D), typeof(byte[]) }, null);
            }
            return _loadImageMethod;
        }

        private static Texture2D TryLoadSlideFromDisk(string relativePath, string key)
        {
            MethodInfo loadImage = ResolveLoadImageMethod();
            if (loadImage == null) return null;

            string fileName = key + ".png";
            var candidates = new List<string>
            {
                Path.Combine(Application.streamingAssetsPath, "Story", fileName),
                Path.Combine(Application.streamingAssetsPath, "Art", "Story", fileName),
            };

            try
            {
                DirectoryInfo repoDir = Directory.GetParent(Directory.GetParent(Application.dataPath).FullName);
                if (repoDir != null)
                {
                    if (!string.IsNullOrWhiteSpace(relativePath))
                        candidates.Add(Path.Combine(repoDir.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));
                    candidates.Add(Path.Combine(repoDir.FullName, "Art", "Story", fileName));
                }
            }
            catch
            {
                // Игнорируем ограничение доступа к родительским папкам на закрытых платформах
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                string path = candidates[i];
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    {
                        name = "EndingSlide_" + key,
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                    };
                    if (loadImage.Invoke(null, new object[] { tex, bytes }) is bool ok && ok)
                    {
                        RuntimeSlideTextures.Add(tex);
                        return tex;
                    }
                    UnityEngine.Object.Destroy(tex);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("StoryCatalogLoader: failed to load slide " + path + ": " + ex.Message);
                }
            }
            return null;
        }

        private static Texture2D BuildEndingFallbackTexture(int w, int h, StoryEnding ending)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "EndingFallback_" + ending,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color top = ending == StoryEnding.Witness ? new Color(0.12f, 0.24f, 0.34f, 1f)
                      : ending == StoryEnding.PerfectRoll ? new Color(0.24f, 0.06f, 0.12f, 1f)
                      : ending == StoryEnding.FreeFall ? new Color(0.16f, 0.20f, 0.34f, 1f)
                      : new Color(0.10f, 0.14f, 0.26f, 1f);
            Color glow = ending == StoryEnding.Witness ? StoryUiStyle.PrimaryAccent
                       : ending == StoryEnding.PerfectRoll ? StoryUiStyle.DangerAccent
                       : StoryUiStyle.MintAccent;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ty = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float dx = (x / (float)(w - 1) - 0.5f) * 1.8f;
                    float dy = (ty - 0.5f) * 1.2f;
                    float radial = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    Color c = Color.Lerp(StoryUiStyle.CardInnerBg, top, ty);
                    c = Color.Lerp(c, glow, radial * radial * 0.35f);
                    c.a = 1f;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }

    /// <summary>Атомарное локальное сохранение StoryState на диск (по образцу ProgressStore).</summary>
    public sealed class StorySaveStore
    {
        private readonly string _path;
        public StoryState Data { get; private set; }

        public StorySaveStore(string directory = null, string fileName = "story-state.json")
        {
            string dir = string.IsNullOrEmpty(directory) ? Application.persistentDataPath : directory;
            _path = Path.Combine(dir, fileName);
            Data = Load();
        }

        public void Replace(StoryState state, bool saveNow = true)
        {
            Data = state ?? new StoryState();
            if (saveNow) Save();
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = _path + ".tmp";
                File.WriteAllText(tmp, Data.ToJson(pretty: true));
                if (File.Exists(_path)) File.Replace(tmp, _path, null);
                else File.Move(tmp, _path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("StorySaveStore: save failed: " + ex.Message);
            }
        }

        private StoryState Load()
        {
            try
            {
                if (File.Exists(_path))
                    return StoryState.FromJson(File.ReadAllText(_path));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("StorySaveStore: load failed, creating fresh StoryState: " + ex.Message);
            }
            return new StoryState();
        }
    }
}
