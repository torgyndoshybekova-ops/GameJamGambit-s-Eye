using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Horse.Gameplay.Gambit
{
    public sealed partial class GambitCutscene : MonoBehaviour
    {
        public enum Chapter { Prologue, Heart }

        [SerializeField] Chapter chapter;
        [SerializeField] Shader surface;
        [SerializeField] TextAsset captionChapter;
        [SerializeField] GameObject eyeModel, heartModel;
        [SerializeField] bool continueExpedition = true;
        [SerializeField] UnityEvent onCutsceneFinished = new();

        [SerializeField, HideInInspector] public GameObject[] DiceModels;
        [SerializeField, HideInInspector] public AnimationClip[] DiceClips;
        public static readonly string[] Classes = { "Fighter", "Bard", "Wizard", "Druid", "Warlock", "Ranger", "Sorcerer" };
        public static event Action<Chapter> CutsceneFinished;
        public float Duration => chapter == Chapter.Prologue ? CutsceneCaptionTrack.PrologueDuration : CutsceneCaptionTrack.HeartDuration;

        readonly Dictionary<Material, Material> diceMaterials = new();
        readonly Transform[] dice = new Transform[7];
        readonly Transform[] heroes = new Transform[7];
        readonly Transform[] rings = new Transform[7];
        readonly Transform[] echoes = new Transform[7];
        readonly PlayableGraph[] transforms = new PlayableGraph[7];
        readonly TextMesh[] ranks = new TextMesh[7];
        readonly Vector3[] seats = new Vector3[7];
        readonly Vector3[] entrances = new Vector3[7];

        GambitStage stage;
        Camera view;
        Transform leftGate, rightGate, eye, heart, lens, memory, pavilion;
        TextMesh inscription;
        Material oath, warning;
        RectTransform captionBand, progress;
        Text captionText;
        Image fade;
        CutsceneCaptionTrack captions;
        float elapsed;
        bool finished;

        public CutsceneCaptionTrack LoadCaptionTrack()
        {
            if (!captionChapter) throw new InvalidOperationException("Missing authored caption chapter: " + chapter);
            var source = StoryChapter.FromJson(captionChapter.text);
            return chapter == Chapter.Prologue ? CutsceneCaptionTrack.Prologue(source) : CutsceneCaptionTrack.Heart(source);
        }

        void Start()
        {
            captions = LoadCaptionTrack();
#if UNITY_EDITOR
            if (chapter == Chapter.Prologue && (DiceModels == null || DiceModels.Length == 0))
                GambitDiceBindings.Resolve(this);
#endif
            stage = new GambitStage(surface);
            view = GambitStage.Camera(transform);
            GambitStage.Light(transform, GambitStage.Hex("#ffd3a1"), 1.25f, new Vector3(36, 31, 16)); // warm key, as in the torch-lit shaft
            if (chapter == Chapter.Prologue) BuildGate();
            else BuildHeart();
            CreateInterface();
            RenderFrame(0f);
        }

        void Update()
        {
            if (finished) return;
            if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                Skip();
                return;
            }
            // The first frame after loading the scene is long: clamp it so the fade from black is not skipped.
            elapsed = Mathf.Min(Duration, elapsed + Mathf.Min(Time.unscaledDeltaTime, 1f / 20f));
            RenderFrame(elapsed);
            if (elapsed >= Duration) Finish();
        }

        void RenderFrame(float t)
        {
            if (chapter == Chapter.Prologue) PlayGate(t);
            else PlayHeart(t);
            string caption = captions.At(t);
            captionText.text = caption;
            captionBand.gameObject.SetActive(!string.IsNullOrEmpty(caption));
            progress.anchorMax = new Vector2(t / Duration, 0f);
            fade.color = new Color(0f, 0f, 0f, FadeAt(t));
        }

        // Out of black at the start, a dip to black at each cut into and out of the vision, into black at the end.
        float FadeAt(float t)
        {
            float a = 1f - Ease(.1f, 1.8f, t);
            if (chapter == Chapter.Heart) a = Mathf.Max(a, Mathf.Max(Dip(t, 9f), Dip(t, 25.4f)));
            return Mathf.Max(a, Ease(Duration - 1f, Duration, t));
        }

        static float Dip(float t, float at) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(t - at) / .5f);

        /// <summary>Capture only: jump the cutscene to a moment.</summary>
        public void CaptureSeek(float seconds)
        {
            elapsed = Mathf.Clamp(seconds, 0f, Duration - .05f);
            RenderFrame(elapsed);
        }

        public void Skip() => Finish();

        void Finish()
        {
            if (finished) return;
            finished = true;
            var ownScene = gameObject.scene;
            onCutsceneFinished.Invoke();
            CutsceneFinished?.Invoke(chapter);
            if (!continueExpedition || SceneManager.GetActiveScene() != ownScene) return;
            ExpeditionRoute.Reviewing = chapter == Chapter.Heart;
            if (chapter == Chapter.Prologue) ExpeditionRoute.Witnesses = 0;
            ExpeditionRoute.GoTo(ExpeditionRoute.TrialScene);
        }

        void BuildGate()
        {
            var stone = stage.Surface("#4b3a2d");
            var masonry = stage.Surface("#5e4835");
            var mortar = stage.Surface("#140d09");
            var edge = stage.Surface("#55412f");
            var bronze = stage.Surface("#b48548", .10f, .48f);
            var socket = stage.Surface("#2a1a10", .06f);
            oath = stage.Surface("#c9a76b", .58f, .3f);
            pavilion = GambitStage.Group(transform, "The gate", Vector3.zero);
            leftGate = GambitStage.Group(pavilion, "Left gate leaf", new Vector3(-1.98f, 0, .14f));
            rightGate = GambitStage.Group(pavilion, "Right gate leaf", new Vector3(1.98f, 0, .14f));
            Box(leftGate, "Left slab", new Vector3(0, 2.14f, 0), new Vector3(3.95f, 4.38f, .39f), mortar);
            Box(rightGate, "Right slab", new Vector3(0, 2.14f, 0), new Vector3(3.95f, 4.38f, .39f), mortar);
            for (int side = -1; side <= 1; side += 2)
            {
                Transform leaf = side < 0 ? leftGate : rightGate;
                for (int row = 0; row < 5; ++row)
                for (int col = 0; col < 3; ++col)
                    Box(leaf, "Dressed stone", new Vector3(-1.29f + 1.29f * col, .45f + .86f * row, -.22f),
                        new Vector3(1.25f, .82f, .115f), (col + row) % 4 == 0 ? masonry : stone);
                Box(pavilion, "Gate jamb", new Vector3(4.19f * side, 2.28f, 0f), new Vector3(.65f, 4.58f, .86f), masonry);
                for (int i = 0; i < 5; ++i)
                    Box(pavilion, "Jamb course", new Vector3(4.19f * side, .12f + .9f * i, -.075f),
                        new Vector3(.76f, .13f, .90f), stone);
                Box(pavilion, "Blade of light", new Vector3(4.17f * side, 2.55f, -.46f),
                    new Vector3(.026f, 1.55f, .027f), oath);
                Box(pavilion, "Door post bevel", new Vector3(3.87f * side, 2.17f, -.29f),
                    new Vector3(.13f, 4.33f, .38f), edge);
                Box(transform, "Gallery sidewall", new Vector3(side * 5.83f, 2.35f, -4.3f),
                    new Vector3(.44f, 4.6f, 11.1f), mortar);
                for (int i = 0; i < 6; ++i)
                {
                    float x = side * (4.46f + .18f * i);
                    float z = -1.72f * i;
                    Box(transform, "Ribbed gallery", new Vector3(x, 2.33f, z), new Vector3(.41f, 4.65f, .38f), stone);
                    Box(transform, "Column plinth", new Vector3(x, .20f, z), new Vector3(.67f, .38f, .63f), edge);
                    Box(transform, "Column capital", new Vector3(x, 4.30f, z), new Vector3(.62f, .29f, .64f), edge);
                }
            }
            Box(pavilion, "Inscription lintel", new Vector3(0, 4.63f, -.22f), new Vector3(8.99f, .67f, .72f), masonry);
            Box(pavilion, "Carved lintel inset", new Vector3(0, 4.63f, -.594f), new Vector3(7.77f, .43f, .029f), mortar);
            inscription = WorldText(pavilion, "В этот раз бросьте иначе", new Vector3(0, 4.64f, -.618f), .058f);
            inscription.color = Color.clear;
            Box(transform, "Threshold", new Vector3(0, -.10f, -3), new Vector3(16, .20f, 21), mortar);
            for (int row = 0; row < 13; ++row)
            for (int col = -3; col <= 3; ++col)
                Box(transform, "Flagstone", new Vector3(col * 1.32f, .01f, -1.02f * row), new Vector3(1.29f, .055f, .98f),
                    (row + col + 4) % 3 == 0 ? masonry : stone);
            Box(transform, "Corridor beyond", new Vector3(0, 2.40f, 5.2f), new Vector3(7.88f, 4.85f, .3f), mortar);
            for (int i = 0; i < 5; ++i)
                Box(transform, "Depth marker", new Vector3(0, .08f, .65f + .85f * i),
                    new Vector3(1.75f - .18f * i, .035f, .047f), oath);

            for (int i = 0; i < 7; ++i)
            {
                float x = (i - 3) * 1.04f;
                float y = 1.96f + .30f * (1 - Mathf.Abs(i - 3) / 3f);
                var leaf = x < 0 ? leftGate : rightGate;
                var local = new Vector3(x - leaf.localPosition.x, y, -.294f);
                var niche = GambitStage.Group(leaf, "D20 niche " + (i + 1), local);
                var socketShape = Icosa(niche, "Recess", new Vector3(0, 0, -.02f), .44f, socket);
                socketShape.localScale = Vector3.Scale(socketShape.localScale, new Vector3(1, .94f, .22f));
                var frame = Icosa(niche, "Beveled bronze border", new Vector3(0, 0, .03f), .49f, bronze);
                frame.localScale = Vector3.Scale(frame.localScale, new Vector3(1, .94f, .15f));
                ranks[i] = WorldText(niche, (i + 1).ToString("00"), new Vector3(0, -.51f, -.097f), .031f);
                ranks[i].color = GambitStage.Hex("#ba986c");
                seats[i] = new Vector3(x, y, -.72f);
                entrances[i] = new Vector3(.76f * (i - 3), .34f, -4.85f - .46f * (i % 3));
                dice[i] = Icosa(transform, "D20 " + Classes[i], entrances[i], .28f, oath);
                WorldText(dice[i], (20 - i).ToString(), new Vector3(0, 0, -.93f), .24f);
                heroes[i] = GambitStage.Group(transform, Classes[i], seats[i] + Vector3.down * .26f);
                if (DiceModels != null && i < DiceModels.Length && DiceModels[i])
                    AttachTransformation(i);
                else
                    Icosa(heroes[i], Classes[i] + " silhouette", Vector3.up * .25f, .29f, bronze);
                heroes[i].gameObject.SetActive(false);
            }
        }

        void AttachTransformation(int i)
        {
            var animated = Instantiate(DiceModels[i], heroes[i], false);
            if (!animated.TryGetComponent(out Animator animator)) animator = animated.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var renderers = animated.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length != 0)
            {
                Bounds bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                    var slots = renderer.sharedMaterials;
                    for (int index = 0; index < slots.Length; ++index)
                    {
                        var original = slots[index];
                        if (!original || original.shader.name != "Standard") continue;
                        if (!diceMaterials.TryGetValue(original, out var converted))
                        {
                            float glow = original.name.Contains("Skin") ? .20f : 0f;
                            converted = stage.Surface(original.color, glow);
                            diceMaterials.Add(original, converted);
                        }
                        slots[index] = converted;
                    }
                    renderer.sharedMaterials = slots;
                }
                float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (size > .001f)
                {
                    float scale = .78f / size;
                    var offset = animated.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                    animated.transform.localScale = Vector3.one * scale;
                    animated.transform.localPosition = -offset * scale;
                }
            }
            if (DiceClips == null || i >= DiceClips.Length || !DiceClips[i]) return;
            var graph = PlayableGraph.Create(Classes[i] + " transformation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clip = AnimationClipPlayable.Create(graph, DiceClips[i]);
            clip.SetApplyFootIK(false);
            var output = AnimationPlayableOutput.Create(graph, "Hero", animator);
            output.SetSourcePlayable(clip);
            graph.Play();
            transforms[i] = graph;
        }

        void PlayGate(float t)
        {
            float approach = Ease(0, 10, t);
            float opening = Ease(27, 33, t);
            Vector3 wide = new Vector3(-2.18f, 2.95f, -12.6f);
            Vector3 centre = new Vector3(.35f, 2.78f, -10.7f);
            Vector3 final = new Vector3(0, 2.91f, -9.95f);
            GambitStage.Aim(view, Vector3.Lerp(Vector3.Lerp(wide, centre, approach), final, opening),
                new Vector3(0, 2.63f, -.10f));
            leftGate.localPosition = new Vector3(-1.98f - 3.26f * opening, 0, .14f);
            rightGate.localPosition = new Vector3(1.98f + 3.26f * opening, 0, .14f);
            for (int i = 0; i < 7; ++i)
            {
                float rollout = 3.2f + i * 1.55f;
                float travel = Ease(rollout, rollout + 6.1f, t);
                var end = seats[i];
                end.x += (i < 3 ? -1f : 1f) * 3.26f * opening;
                dice[i].position = Vector3.Lerp(entrances[i], end, travel) + Vector3.up * (.47f * Mathf.Sin(travel * Mathf.PI));
                dice[i].rotation = Quaternion.Euler(travel * 732f, 18f * i + travel * 394f, 11f * i);
                float morphAt = rollout + 6.2f;
                bool transforming = t >= morphAt;
                dice[i].gameObject.SetActive(!transforming);
                heroes[i].gameObject.SetActive(transforming);
                heroes[i].position = end + Vector3.down * .34f;
                if (transforming && transforms[i].IsValid())
                {
                    var clip = transforms[i].GetRootPlayable(0);
                    clip.SetTime(Mathf.Min(t - morphAt, 95f / DiceClips[i].frameRate));
                    transforms[i].Evaluate(0f);
                }
                ranks[i].color = Color.Lerp(GambitStage.Hex("#ba986c"), GambitStage.Hex("#eaffc7"), travel);
            }
            var ink = GambitStage.Hex("#fff0ad");
            ink.a = Ease(24, 28, t);
            inscription.color = ink;
        }

        void BuildHeart()
        {
            HeartPalette();
            oath = stage.Surface("#e6b478", .34f); // the seven echoes glow like warm bone, not ice
            warning = stage.Surface("#e58b5b", .44f);
            pavilion = GambitStage.Group(transform, "Heart chamber", Vector3.zero);
            BuildChamber(pavilion);
            heart = GambitStage.Group(pavilion, "Heart mechanism", new Vector3(0, 2.62f, -.15f));
            heart.localScale = Vector3.one * 1.44f;
            heart.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Instantiate(heartModel, heart, false);
            eye = GambitStage.Group(pavilion, "Eye housing", new Vector3(0, 4.95f, 1.1f));
            eye.localScale = Vector3.one * .94f;
            Instantiate(eyeModel, eye, false);
            for (int i = 0; i < 7; ++i) rings[i] = Find(heart, $"Ring_{i + 1:00}");
            lens = Find(heart, "Lens");
            BuildPaintedLens();

            memory = GambitStage.Group(transform, "First expedition reconstruction", Vector3.zero);
            BuildVision(memory);
            Box(memory, "Seal feature", new Vector3(0, 1.22f, 1.17f), new Vector3(.1f, 1.0f, .03f), warning);
            var captain = stage.Surface("#c29763", .31f);
            var plinths = GambitStage.Group(memory, "Pedestals", Vector3.zero);
            for (int i = 0; i < 7; ++i)
            {
                float angle = i * 2f * Mathf.PI / 7f;
                var p = new Vector3(3f * Mathf.Sin(angle), .35f, -2.2f * Mathf.Cos(angle));
                Pedestal(plinths, new Vector3(p.x, .3f, p.z));
                echoes[i] = Icosa(memory, "Expedition member " + (i + 1), p + Vector3.up * .3f, i == 0 ? .3f : .25f, i == 0 ? captain : oath);
            }
            Bake(plinths);
            BuildDust();
            memory.gameObject.SetActive(false);
        }

        void PlayHeart(float t)
        {
            bool vision = t >= 9f && t < 25.4f;
            pavilion.gameObject.SetActive(!vision);
            memory.gameObject.SetActive(vision);
            if (vision)
            {
                float choice = Ease(12, 17, t);
                float last = Ease(21, 25.4f, t);
                GambitStage.Aim(view, new Vector3(3.2f * (1f - choice), 5.9f + last * .9f, -7.7f - last),
                    new Vector3(0, .61f, .04f));
                for (int i = 0; i < 7; ++i)
                {
                    float collapse = Ease(17.7f + (i == 0 ? 6.3f : .77f * i),
                        18.3f + (i == 0 ? 6.3f : .77f * i), t);
                    var position = echoes[i].localPosition;
                    float hover = .06f * Mathf.Sin(t * 1.7f + i * .9f) * (1f - collapse);
                    position.y = Mathf.Lerp(.68f + hover, .36f, collapse);
                    echoes[i].localPosition = position;
                    echoes[i].localRotation = Quaternion.Euler(52f * collapse + 8f * Mathf.Sin(t + i), i * 10f + t * 24f * (1f - collapse), 0);
                    echoes[i].localScale = Vector3.one * (i == 0 ? .3f : .25f) * (1f - .6f * collapse);
                    echoes[i].gameObject.SetActive(collapse < .999f);
                }
                warning.SetColor("_EmissionColor", GambitStage.Hex("#e57e42") * Mathf.Lerp(.42f, 1.85f, choice - .7f * last));
                AnimateVision(t);
            }
            else
            {
                float close = Ease(1.2f, 9f, t) - .75f * Ease(25.4f, 30, t);
                GambitStage.Aim(view, new Vector3(Mathf.Lerp(-1.24f, .04f, close), 3.28f, Mathf.Lerp(-9.8f, -4.3f, close)),
                    new Vector3(0, Mathf.Lerp(3.17f, 2.64f, close), 0));
                for (int i = 0; i < 7; ++i)
                {
                    float wave = Mathf.Sin(.57f * t + .77f * i);
                    if (rings[i]) rings[i].localRotation = Quaternion.Euler(23f * wave, t * (i % 2 == 0 ? 14f : -11f), -23f + 7f * i);
                }
                if (lens) lens.localRotation = Quaternion.Euler(0f, 0f, 12f * Mathf.Sin(t * 1.8f));
                eye.localRotation = Quaternion.Euler(0, 180f + Mathf.Lerp(-16f, 11f, close), 0);
                AnimatePaintedLens(t);
                heart.localPosition = new Vector3(0, 2.62f + .06f * Mathf.Sin(t * 1.3f), -.15f);
            }
            AnimateFire(t);
        }

        void CreateInterface()
        {
            var root = GambitHud.Create(transform);
            var topLeft = new Vector2(0, 1);
            GambitHud.Label(root, "Chapter", chapter == Chapter.Prologue ? "Пролог" : "Сердце Глаза",
                topLeft, new Vector2(28, -24), new Vector2(370, 42), 19, GambitHud.Brass);
            var skipButton = GambitHud.Action(root, "Пропустить", Vector2.one, new Vector2(-28, -24), new Vector2(170, 48), Skip);
            Horse.Gameplay.Story.StoneSkin.Button(skipButton, skipButton.GetComponentInChildren<UnityEngine.UI.Text>());
            fade = GambitHud.Box(root, "Fade", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.black)
                .GetComponent<Image>();
            var black = new Color(.045f, .03f, .022f, .9f); // warm soot, like the stone windows
            captionBand = GambitHud.Box(root, "Subtitles", Vector2.zero, Vector2.right, Vector2.zero,
                Vector2.zero, new Vector2(0, 140), black);
            captionText = GambitHud.Label(captionBand, "Subtitle", "", new Vector2(.5f, .5f), Vector2.zero,
                new Vector2(1030, 120), 23, GambitHud.Paper, TextAnchor.MiddleCenter);
            progress = GambitHud.Box(root, "Playback progress", Vector2.zero, Vector2.zero, Vector2.zero,
                Vector2.zero, new Vector2(0f, 3f), GambitHud.Brass);
        }

        Transform Icosa(Transform parent, string name, Vector3 position, float scale, Material material)
        {
            // Reuse the dice mesh across all seven recesses and the expedition memory.
            var item = GambitStage.Group(parent, name, position);
            item.localScale = Vector3.one * scale;
            item.gameObject.AddComponent<MeshFilter>().sharedMesh = GambitD20.Mesh;
            var renderer = item.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return item;
        }

        static Transform Box(Transform parent, string name, Vector3 centre, Vector3 size, Material material) =>
            GambitStage.Shape(parent, name, PrimitiveType.Cube, centre, size, material);

        static float Ease(float start, float end, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        static TextMesh WorldText(Transform parent, string text, Vector3 pos, float size)
        {
            var label = GambitStage.Group(parent, text, pos).gameObject.AddComponent<TextMesh>();
            label.text = text;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.font = Horse.Gameplay.Story.StoryUiStyle.TitleFont; // carved-stone title face, like the story screens
            label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.fontSize = 64;
            label.characterSize = size;
            label.color = GambitStage.Hex("#fff0ac");
            return label;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var item in root.GetComponentsInChildren<Transform>(true))
                if (item.name == name) return item;
            return null;
        }

        void OnDestroy()
        {
            foreach (var graph in transforms)
                if (graph.IsValid()) graph.Destroy();
            stage?.Release();
            ReleaseBaked();
        }
    }
}
