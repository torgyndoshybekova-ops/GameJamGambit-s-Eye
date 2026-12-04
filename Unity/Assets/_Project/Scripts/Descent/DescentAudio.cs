using UnityEngine;

namespace Horse.Gameplay.Descent
{
    /// <summary>
    /// Sounds of the descent synthesised at runtime: no recorded audio, so nothing to license.
    /// A low drone, the Eye's heartbeat, the rush of the fall and one deep impact.
    /// </summary>
    public static class DescentAudio
    {
        const int Rate = 22050;
        static AudioClip intro, fall, impact;

        public static AudioClip IntroScore(float seconds) => intro ? intro : intro = Make("Gambit intro score", seconds, IntroSample);
        public static AudioClip Fall() => fall ? fall : fall = Make("Descent fall", 2.6f, (t, n) => Rush(t, 2.6f, n) * .9f);
        public static AudioClip Impact() => impact ? impact : impact = Make("Descent impact", 1.6f, (t, n) => Boom(t) * .9f);

        delegate float Sample(float t, float noise);

        static AudioClip Make(string name, float seconds, Sample sample)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            uint seed = 2463534242u;
            float lowNoise = 0f;
            for (int i = 0; i < count; i++)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float white = (seed & 0xFFFF) / 32768f - 1f;
                lowNoise += (white - lowNoise) * .06f;
                float t = i / (float)Rate;
                // Short fades at both ends: no clicks.
                float edge = Mathf.Clamp01(t / .02f) * Mathf.Clamp01((seconds - t) / .05f);
                data[i] = Mathf.Clamp(sample(t, lowNoise) * edge, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float IntroSample(float t, float noise)
        {
            float tau = Mathf.PI * 2f;
            float swell = Mathf.SmoothStep(0f, 1f, t / 2.5f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 9.6f) / 1.4f));
            // A minor drone: A1 and E2, slightly detuned, breathing.
            float drone = (Mathf.Sin(tau * 55f * t) + .7f * Mathf.Sin(tau * 82.6f * t) + .35f * Mathf.Sin(tau * 110.4f * t))
                * (.55f + .2f * Mathf.Sin(tau * .21f * t)) * .22f * swell;
            // The Eye's heartbeat, slowing into the title.
            float beat = 0f;
            for (float b = .9f; b < 3f; b += .78f) beat += Thump(t - b) + .6f * Thump(t - b - .2f);
            for (float b = 7.9f; b < 10.5f; b += 1.05f) beat += .8f * Thump(t - b) + .5f * Thump(t - b - .22f);
            float rush = t > 3f && t < 7.4f ? Rush(t - 3f, 4.4f, noise) : 0f;
            float boom = Boom(t - 7.2f);
            // A high glassy tone when the inscription appears.
            float bell = t > 8.1f ? Mathf.Sin(tau * 880f * t) * Mathf.Exp(-(t - 8.1f) * 1.6f) * .07f
                + Mathf.Sin(tau * 1318.5f * t) * Mathf.Exp(-(t - 8.1f) * 2.2f) * .04f : 0f;
            return drone + beat * .55f + rush + boom + bell;
        }

        static float Thump(float t)
        {
            if (t < 0f || t > .4f) return 0f;
            float pitch = 48f + 40f * Mathf.Exp(-t * 18f);
            return Mathf.Sin(Mathf.PI * 2f * pitch * t) * Mathf.Exp(-t * 11f);
        }

        static float Rush(float t, float length, float noise)
        {
            if (t < 0f || t > length) return 0f;
            float env = Mathf.Sin(Mathf.PI * t / length);
            float whistle = Mathf.Sin(Mathf.PI * 2f * (180f + 260f * t / length) * t) * .05f;
            return (noise * 2.2f + whistle) * env * env * .6f;
        }

        static float Boom(float t)
        {
            if (t < 0f || t > 1.6f) return 0f;
            float pitch = 38f + 60f * Mathf.Exp(-t * 9f);
            return Mathf.Sin(Mathf.PI * 2f * pitch * t) * Mathf.Exp(-t * 3.2f) * .8f;
        }
    }
}
