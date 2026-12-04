using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Look of the story board: swaps the ribbon's runtime materials to Gambit/Painted Surface (hand-painted stone)
    /// and feeds the six torches nearest to the hero into it as warm, flickering light pools. Only touches runtime
    /// materials of this board, so the Ride scene and the material assets are unchanged.
    /// </summary>
    internal sealed class BoardTorches : IDisposable
    {
        const int MaxLights = 6;
        const float Radius = 4.2f;
        static readonly int PaintTexId = Shader.PropertyToID("_GambitPaintTex");
        static readonly int OriginId = Shader.PropertyToID("_GambitBoardOrigin");
        static readonly int StoneTintId = Shader.PropertyToID("_GambitStoneTint");
        static readonly int TorchPosId = Shader.PropertyToID("_GambitTorchPos");
        static readonly int TorchColorId = Shader.PropertyToID("_GambitTorchColor");
        static readonly int TorchCountId = Shader.PropertyToID("_GambitTorchCount");
        static readonly int PaintId = Shader.PropertyToID("_PaintStrength");
        static readonly int RegradeId = Shader.PropertyToID("_StoneRegrade");
        static readonly int ReceiveId = Shader.PropertyToID("_TorchReceive");
        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        static readonly int BevelGlintId = Shader.PropertyToID("_BevelGlint");

        // Ember fire of the northern palette (a touch lighter, it is light, not paint) and the grey stone the ribbon's
        // teal is pulled toward.
        static Color TorchColor => Color.Lerp(NordPalette.Fire, NordPalette.FireCore, .25f);
        static Color StoneTint => NordPalette.WithAlpha(Color.Lerp(NordPalette.WindhelmStone, NordPalette.DawnstarIron, .3f), .9f);

        readonly List<Transform> torches = new();
        readonly List<Renderer> torchRenderers = new();
        readonly Vector4[] positions = new Vector4[MaxLights];
        readonly Vector4[] colors = new Vector4[MaxLights];
        readonly List<(float distance, int index)> nearest = new();

        public BoardTorches(Transform boardRoot)
        {
            foreach (Transform t in boardRoot.GetComponentsInChildren<Transform>(true))
            {
                // Wall torches (Torch_*) and the column hall's (HallTorch_*).
                if (!t.name.EndsWith("Torch_Left") && !t.name.EndsWith("Torch_Right")) continue;
                torches.Add(t);
                torchRenderers.Add(t.GetComponentInChildren<Renderer>(true));
            }
            var paint = Resources.Load<Texture2D>("GambitPaint/StonePaint");
            if (paint) Shader.SetGlobalTexture(PaintTexId, paint);
            Shader.SetGlobalVector(StoneTintId, StoneTint);
        }

        /// <summary>Moves the ribbon's runtime Ride Surface materials to the painted shader and sets each role's paint.</summary>
        public static void Repaint(RibbonView ribbon)
        {
            var painted = Resources.Load<Shader>("GambitPaint/PaintedSurface");
            FieldInfo field = typeof(RibbonView).GetField("owned", BindingFlags.NonPublic | BindingFlags.Instance);
            if (!painted || !painted.isSupported || field == null || field.GetValue(ribbon) is not IList owned)
            {
                Debug.LogWarning("[BoardTorches] Painted surface unavailable, the board keeps its flat look.");
                return;
            }
            foreach (object item in owned)
            {
                if (item is not Material material || !material || !material.shader || material.shader.name != "Horse/Ride Surface")
                    continue;
                material.shader = painted;
                Tune(material);
            }
        }

        static void Tune(Material material)
        {
            string name = material.name;
            float paint = 0f, regrade = 0f, receive = 1f;
            if (name.StartsWith("M_Stone_Wall") || name.StartsWith("CurbStone")) { paint = 1.35f; regrade = 1f; }
            else if (name.StartsWith("M_StoneDark")) { paint = .9f; regrade = .8f; }
            else if (name.StartsWith("M_Stone")) { paint = 1.15f; regrade = .9f; }
            else if (name.StartsWith("M_Wood")) paint = .7f;
            else if (name.StartsWith("M_Cloth")) paint = .5f;
            else if (name.StartsWith("M_Metal")) paint = .3f;
            else if (name.StartsWith("M_Trim") || name.StartsWith("M_Wax")) paint = .15f;
            else if (name.Contains("Flame") || name.StartsWith("M_Glow") || name.StartsWith("M_Rune") || name.StartsWith("M_Eye"))
                receive = 0f; // self-lit parts do not take torch light
            material.SetFloat(PaintId, paint);
            material.SetFloat(RegradeId, regrade);
            material.SetFloat(ReceiveId, receive);
            if (regrade > 0f || name.StartsWith("M_Trim"))
            {
                // The ribbon's gold edge glints become a faint ember: the stone stays grey, the fire is the only warmth.
                material.SetColor(RimColorId, NordPalette.Step(NordPalette.Fire, .6f));
                material.SetFloat(BevelGlintId, material.GetFloat(BevelGlintId) * .35f);
            }
        }

        /// <summary>Every frame: the board origin (so the paint scrolls with the tiles) and the nearest flames.</summary>
        public void Tick(Vector3 boardOrigin, Vector3 hero)
        {
            Shader.SetGlobalVector(OriginId, boardOrigin);
            nearest.Clear();
            for (int i = 0; i < torches.Count; i++)
            {
                Transform t = torches[i];
                if (!t || !t.gameObject.activeInHierarchy) continue;
                Vector3 d = t.position - hero;
                d.z *= .8f; // prefer the torches ahead, the camera looks forward
                nearest.Add((d.sqrMagnitude, i));
            }
            nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
            // Five torches and a warm lantern glow over the hero, so the focus of the board is always lit.
            int count = Mathf.Min(MaxLights - 1, nearest.Count);
            float time = Time.unscaledTime;
            for (int k = 0; k < count; k++)
            {
                int i = nearest[k].index;
                Renderer r = torchRenderers[i];
                Vector3 flame = r ? r.bounds.center + Vector3.up * r.bounds.extents.y * .55f : torches[i].position + Vector3.up * .3f;
                // Two noise layers: a slow breath and a quick lick, different for every torch.
                float flicker = .78f + .14f * Mathf.PerlinNoise(time * 1.7f, i * 3.1f) + .1f * Mathf.PerlinNoise(time * 9f, i * 7.7f + 5f);
                positions[k] = new Vector4(flame.x, flame.y, flame.z, Radius * (.94f + .08f * flicker));
                colors[k] = (Vector4)(TorchColor * (4f * flicker));
            }
            float breath = .92f + .08f * Mathf.PerlinNoise(time * 1.3f, 91f);
            positions[count] = new Vector4(hero.x, hero.y + 1.3f, hero.z - .2f, 3f);
            colors[count] = (Vector4)(Color.Lerp(NordPalette.FireCore, NordPalette.WinterholdSnow, .5f) * (1.8f * breath));
            count++;
            Shader.SetGlobalVectorArray(TorchPosId, positions);
            Shader.SetGlobalVectorArray(TorchColorId, colors);
            Shader.SetGlobalFloat(TorchCountId, count);
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat(TorchCountId, 0f);
            Shader.SetGlobalVector(StoneTintId, Vector4.zero);
        }
    }
}
