using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// The cave around the dialogue, synthesised at runtime (no recorded audio, nothing to license): a low hum of the
    /// shaft, water dripping somewhere with its echo, a far rumble now and then, pebbles settling. Everything goes
    /// through Unity's Cave reverb. Also the stone click of the buttons and the short murmur a speaker makes when a
    /// new line starts, pitched per speaker, so the people in the dialogue sound present.
    /// </summary>
    public sealed class StoryAmbience : MonoBehaviour
    {
        const int Rate = 22050;
        const float LoopSeconds = 12f;

        static StoryAmbience instance;
        static AudioClip hum, rumble, tick, pebbles;
        static AudioClip[] drips;
        static readonly System.Collections.Generic.Dictionary<string, AudioClip> voices = new();

        AudioSource bed, room, ui;
        float bedTarget, nextDrip, nextRumble, nextPebbles;
        System.Random random = new(1717);

        /// <summary>Cave sound on (dialogue and story screens) or off (board run, menus that have their own sound).</summary>
        public static void SetDialogue(bool on)
        {
            if (!Application.isPlaying) return;
            Ensure();
            instance.bedTarget = on ? 1f : 0f;
            if (on && instance.nextDrip <= Time.unscaledTime) instance.Schedule();
        }

        /// <summary>A stone click for buttons; strength 0..1.</summary>
        public static void Tick(float strength)
        {
            if (!Application.isPlaying) return;
            Ensure();
            instance.ui.pitch = 1f + .06f * (float)(instance.random.NextDouble() - .5);
            instance.ui.PlayOneShot(tick, .22f * Mathf.Clamp01(strength));
        }

        /// <summary>The speaker draws breath and murmurs a few syllables: a new line has begun.</summary>
        public static void Murmur(string speaker, float mood = 0f)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(speaker)) return;
            Ensure();
            int hash = 17;
            foreach (char c in speaker) hash = hash * 31 + c;
            float pitch = .78f + (Mathf.Abs(hash) % 7) * .07f;   // each speaker keeps one voice
            int syllables = 2 + Mathf.Abs(hash / 7) % 3;
            if (!voices.TryGetValue(speaker, out AudioClip voice))
                voices[speaker] = voice = Voice(pitch, syllables, Mathf.Abs(hash) % 997, mood);
            instance.room.PlayOneShot(voice, .16f);
        }

        static void Ensure()
        {
            if (instance) return;
            var go = new GameObject("Story ambience");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<StoryAmbience>();
            instance.Build();
        }

        void Build()
        {
            hum ??= Make("Cave hum", LoopSeconds, HumSample, loop: true);
            rumble ??= Make("Far rumble", 4.5f, RumbleSample);
            tick ??= Make("Stone click", .35f, TickSample);
            pebbles ??= Make("Pebbles", 1.6f, PebbleSample);
            if (drips == null)
            {
                drips = new AudioClip[3];
                for (int i = 0; i < drips.Length; i++)
                {
                    float f = 1450f + 380f * i;
                    drips[i] = Make("Drip " + i, 1.4f, t => DripSample(t, f));
                }
            }

            bed = Source("Hum", hum, loop: true);
            room = Source("Room", null, loop: false);
            ui = Source("UI", null, loop: false);
            var reverb = room.gameObject.AddComponent<AudioReverbFilter>();
            reverb.reverbPreset = AudioReverbPreset.Cave;
            var uiReverb = ui.gameObject.AddComponent<AudioReverbFilter>();
            uiReverb.reverbPreset = AudioReverbPreset.Stoneroom;
            bed.volume = 0f;
            bed.Play();
        }

        AudioSource Source(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            return source;
        }

        void Schedule()
        {
            float now = Time.unscaledTime;
            nextDrip = now + Range(1.2f, 3.5f);
            if (nextRumble < now) nextRumble = now + Range(9f, 18f);
            if (nextPebbles < now) nextPebbles = now + Range(6f, 14f);
        }

        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bed.volume = Mathf.MoveTowards(bed.volume, .5f * bedTarget, dt * .6f);
            if (bedTarget <= 0f) return;
            float now = Time.unscaledTime;
            if (now >= nextDrip)
            {
                room.panStereo = Range(-.7f, .7f);
                room.PlayOneShot(drips[random.Next(drips.Length)], Range(.12f, .26f));
                nextDrip = now + Range(1.8f, 6.5f);
            }
            if (now >= nextRumble)
            {
                room.PlayOneShot(rumble, Range(.25f, .4f));
                nextRumble = now + Range(16f, 32f);
            }
            if (now >= nextPebbles)
            {
                room.PlayOneShot(pebbles, Range(.12f, .2f));
                nextPebbles = now + Range(10f, 24f);
            }
        }

        // ------------------------------------------------------------------ synthesis

        delegate float Sample(float t);

        static AudioClip Make(string name, float seconds, Sample sample, bool loop = false)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float edge = loop ? 1f : Mathf.Clamp01(t / .005f) * Mathf.Clamp01((seconds - t) / .08f);
                data[i] = Mathf.Clamp(sample(t) * edge, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        const float Tau = Mathf.PI * 2f;

        // Seamless noise for the loop: a sum of slow sines at whole cycles per loop, so the end meets the start.
        static float LoopNoise(float t, int from, int to, float seed)
        {
            float v = 0f;
            for (int k = from; k < to; k++)
                v += Mathf.Sin(Tau * k / LoopSeconds * t + seed * k * 1.37f) / Mathf.Sqrt(k);
            return v;
        }

        static float HumSample(float t)
        {
            // 41 Hz and 55 Hz (whole cycles in 12 s), breathing at 0.25 Hz, plus an airy draft through the shaft.
            float breath = .7f + .3f * Mathf.Sin(Tau * .25f * t);
            float drone = (Mathf.Sin(Tau * 41f * t) * .55f + Mathf.Sin(Tau * 55f * t) * .3f + Mathf.Sin(Tau * 82.5f * t) * .12f) * breath;
            float draft = LoopNoise(t, 1200, 1236, .3f) * .05f * (.6f + .4f * Mathf.Sin(Tau * t / LoopSeconds * 2f));
            return (drone * .32f + draft) * .9f;
        }

        static float Echo(System.Func<float, float> dry, float t)
        {
            // Three taps off the cave walls, each darker and later.
            return dry(t) + .45f * dry(t - .19f) + .25f * dry(t - .41f) + .12f * dry(t - .73f);
        }

        static float DripSample(float t, float f) => Echo(x =>
        {
            if (x < 0f || x > .25f) return 0f;
            float pitch = f * (1f - .45f * Mathf.Min(1f, x / .06f));   // the falling "plink" of a drop
            return Mathf.Sin(Tau * pitch * x) * Mathf.Exp(-x * 28f) * .8f;
        }, t);

        static float RumbleSample(float t)
        {
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 4.5f));
            float grind = Mathf.Sin(Tau * 31f * t + 2f * Mathf.Sin(Tau * 3.1f * t)) * .5f + Mathf.Sin(Tau * 46f * t) * .25f;
            return grind * env * env * .7f;
        }

        static float TickSample(float t) => Echo(x =>
        {
            if (x < 0f || x > .06f) return 0f;
            return (Mathf.Sin(Tau * 1250f * x) * .6f + Mathf.Sin(Tau * 2730f * x) * .25f) * Mathf.Exp(-x * 120f);
        }, t) * .9f;

        static float PebbleSample(float t)
        {
            float v = 0f;
            float[] at = { .0f, .17f, .26f, .47f, .52f, .81f };
            for (int i = 0; i < at.Length; i++)
            {
                float x = t - at[i];
                if (x < 0f || x > .08f) continue;
                v += Mathf.Sin(Tau * (2100f + 400f * i) * x) * Mathf.Exp(-x * 90f) * (1f - i * .1f);
            }
            return v * .5f;
        }

        static AudioClip Voice(float pitch, int syllables, int seed, float mood)
        {
            // A short wordless murmur: a few vowel-like syllables over a breathy buzz, falling at the end.
            float length = .11f * syllables + .12f;
            return Make("Murmur", length, t =>
            {
                float s = t / .11f;
                int index = Mathf.Min(syllables - 1, (int)s);
                float within = s - index;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(within)) * (t < .11f * syllables ? 1f : 0f);
                float f0 = 120f * pitch * (1f + .08f * Mathf.Sin(seed + index * 2.3f)) * (index == syllables - 1 ? 1f - .15f * within : 1f);
                f0 *= 1f + .05f * mood;
                float formant = 500f + 300f * Mathf.Abs(Mathf.Sin(seed * .7f + index * 1.9f));
                float buzz = 0f;
                for (int h = 1; h <= 6; h++)
                {
                    float freq = f0 * h;
                    float weight = Mathf.Exp(-Mathf.Abs(freq - formant) / 260f) / h;
                    buzz += Mathf.Sin(Tau * freq * t) * weight;
                }
                return buzz * env * .55f;
            });
        }
    }
}
