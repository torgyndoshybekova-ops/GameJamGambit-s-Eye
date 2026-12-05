using System;
using Horse.Core;
using Horse.Gameplay.Descent;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Opening of the campaign, about 11 s, skippable with any key or click. The Eye opens in the fog,
    /// the camera falls down the shaft with the seven dice heroes, and the title lands.
    /// Built in code on the descent stage, no scene of its own.
    /// </summary>
    public sealed class GambitIntro : MonoBehaviour
    {
        public const float Duration = 11f;
        public event Action Finished;

        DescentStage stage;
        Canvas canvas;
        Image shade;
        Text lead, title, skip;
        readonly Transform[] dice = new Transform[HeroCatalog.Count];
        readonly Light[] lamps = new Light[HeroCatalog.Count];
        readonly Vector3[] spin = new Vector3[HeroCatalog.Count];
        AudioSource voice;
        float clock;
        bool done;

        public static GambitIntro Play(Transform host, DescentStage stage, Action finished)
        {
            var intro = host.gameObject.AddComponent<GambitIntro>();
            intro.stage = stage;
            intro.Finished += finished;
            intro.Build();
            return intro;
        }

        void Build()
        {
            stage.SetBoardMode(false, instant: true);
            stage.SetHudVisible(false);
            stage.Backdrop.SetChapter(DescentChapter.Prologue, animate: false);
            canvas = StoryUiStyle.CreateOverlayCanvas(transform, "Gambit intro", 400);
            shade = StoryUiStyle.CreatePanel(canvas.transform, "Shade", Color.black, true);
            StoryUiStyle.Stretch(shade.rectTransform);
            lead = Line("Lead", "Семеро героев спускаются к Глазу,\nкоторый учится предугадывать их решения.", 30,
                StoryUiStyle.IvoryText, .1f, .12f, .9f, .30f);
            var leadShade = lead.gameObject.AddComponent<Shadow>(); // below the Eye, never over its fire
            leadShade.effectColor = new Color(0f, 0f, 0f, .9f);
            leadShade.effectDistance = new Vector2(2f, -2f);
            title = Line("Title", "GAMBIT’S EYE", 104, StoryUiStyle.PrimaryAccent, .05f, .50f, .95f, .72f);
            skip = Line("Skip", "Любая клавиша — пропустить", 16, StoryUiStyle.MutedText, .6f, .02f, .98f, .07f);
            skip.alignment = TextAnchor.MiddleRight;
            var hardShadow = title.gameObject.AddComponent<Shadow>(); // a hard shadow, no glow
            hardShadow.effectColor = new Color(0f, 0f, 0f, .8f);
            hardShadow.effectDistance = new Vector2(2f, -2f);
            BuildDice();
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = DescentAudio.IntroScore(Duration);
            voice.volume = .75f;
            voice.Play();
        }

        Text Line(string name, string text, int size, Color color, float x0, float y0, float x1, float y1)
        {
            Text label = StoryUiStyle.CreateText(canvas.transform, name, text, size, color, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(label.rectTransform, x0, y0, x1, y1);
            label.color = new Color(color.r, color.g, color.b, 0f);
            return label;
        }

        void BuildDice()
        {
            var catalog = Resources.Load<DiceHeroCatalog>("DiceHeroes");
            var random = new System.Random(20);
            int i = 0;
            foreach (HeroDefinition hero in HeroCatalog.All)
            {
                var entry = catalog ? catalog.Find(hero.Id) : null;
                Transform die;
                if (entry != null)
                {
                    die = Instantiate(entry.model, transform).transform;
                    var animator = die.GetComponent<Animator>();
                    if (animator) animator.enabled = false;
                    die.localScale = Vector3.one * .55f;
                }
                else
                {
                    die = new GameObject(hero.Id).transform;
                    die.SetParent(transform, false);
                }
                // A ring of falling dice around the camera's line of sight.
                float angle = i * Mathf.PI * 2f / HeroCatalog.Count;
                die.localPosition = new Vector3(Mathf.Cos(angle) * 3.4f, 16f + i * 2.2f, 4f + Mathf.Sin(angle) * 2.2f);
                spin[i] = new Vector3((float)random.NextDouble() * 300f - 150f, (float)random.NextDouble() * 300f - 150f, 90f);
                // A warm light rides with each die on the camera's side: without it the heroes fall as black shapes.
                var lamp = new GameObject("Die light").AddComponent<Light>();
                lamp.transform.SetParent(transform, false);
                lamp.type = LightType.Point;
                lamp.color = new Color(1f, .7f, .42f);
                lamp.range = 4.5f;
                lamp.intensity = 3.2f;
                lamp.shadows = LightShadows.None;
                lamps[i] = lamp;
                dice[i++] = die;
            }
        }

        void Update()
        {
            if (done) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            clock += dt;
            if (clock > .4f && SkipPressed()) clock = Mathf.Max(clock, Duration - .6f);

            // 0-3 s: the Eye opens out of black fog.
            float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.2f, 2.6f, clock));
            // 3-7 s: the fall down the shaft with the seven dice.
            float fall = Mathf.InverseLerp(3f, 7.2f, clock);
            float falling = clock > 3f && clock < 7.2f ? Mathf.Sin(Mathf.PI * fall) : 0f;
            stage.Backdrop.SetFallBoost(10f * falling);
            if (clock > 3f && clock < 3.1f) stage.Shake(.25f, .4f);
            if (clock > 7.2f && clock < 7.3f) { stage.Backdrop.Predict(); stage.Punch(1f); stage.Shake(.3f, .35f); }

            float black = 1f - open;
            float end = Mathf.InverseLerp(Duration - .9f, Duration, clock);
            shade.color = new Color(0f, 0f, 0f, Mathf.Max(black, end));
            Fade(lead, Mathf.InverseLerp(.8f, 1.6f, clock) * (1f - Mathf.InverseLerp(2.9f, 3.4f, clock)));
            Fade(title, Mathf.InverseLerp(7.2f, 7.7f, clock));
            title.transform.localScale = Vector3.one * (1f + .35f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7.2f, 7.9f, clock))));
            Fade(skip, .7f * (1f - end));

            for (int i = 0; i < dice.Length; i++)
            {
                Transform die = dice[i];
                if (!die) continue;
                float t = Mathf.InverseLerp(3.2f + i * .22f, 6.6f + i * .22f, clock);
                Vector3 p = die.localPosition;
                p.y = Mathf.Lerp(14f + i * 1.5f, -26f, t * t);
                die.localPosition = p;
                die.Rotate(spin[i] * dt, Space.Self);
                die.gameObject.SetActive(t > 0f && t < 1f);
                if (lamps[i])
                {
                    Vector3 eye = stage.View ? stage.View.transform.position : die.position + Vector3.up;
                    lamps[i].transform.position = die.position + (eye - die.position).normalized * 1.6f;
                    lamps[i].enabled = die.gameObject.activeSelf;
                }
            }
            if (clock >= Duration) Finish();
        }

        static bool SkipPressed()
        {
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            return (keys != null && keys.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        }

        static void Fade(Text label, float alpha)
        {
            Color c = label.color;
            label.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha));
        }

        void Finish()
        {
            done = true;
            stage.Backdrop.SetFallBoost(0f);
            stage.SetHudVisible(true);
            stage.ShowDepthFor(2.5f);
            foreach (Transform die in dice) if (die) Destroy(die.gameObject);
            foreach (Light lamp in lamps) if (lamp) Destroy(lamp.gameObject);
            Destroy(canvas.gameObject);
            if (voice) voice.Stop();
            Finished?.Invoke();
            Destroy(this);
        }
    }
}
