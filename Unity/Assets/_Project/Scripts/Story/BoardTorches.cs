using System;
using System.Collections.Generic;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>A recycled set of URP point lights at the nearest visible sconces on the story board.</summary>
    internal sealed class BoardTorches : IDisposable
    {
        const int MaxLights = 5;
        const float Range = 3.65f;
        internal static readonly Color TorchColor = new Color32(255, 176, 112, 255);

        readonly List<(Transform root, Renderer renderer)> torches = new();
        readonly List<(float distance, int index)> nearest = new();
        readonly Light[] lights = new Light[MaxLights];

        public BoardTorches(Transform boardRoot)
        {
            foreach (Transform torch in boardRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!torch.name.EndsWith("Torch_Left", StringComparison.Ordinal) &&
                    !torch.name.EndsWith("Torch_Right", StringComparison.Ordinal)) continue;
                torches.Add((torch, torch.GetComponentInChildren<Renderer>(true)));
            }

            for (int i = 0; i < lights.Length; i++)
            {
                var light = new GameObject($"Sconce light {i + 1}").AddComponent<Light>();
                light.transform.SetParent(boardRoot, false);
                light.type = LightType.Point;
                light.color = TorchColor;
                light.range = Range;
                light.shadows = LightShadows.None;
                light.enabled = false;
                lights[i] = light;
            }
        }

        public void Tick(Vector3 hero)
        {
            nearest.Clear();
            for (int i = 0; i < torches.Count; i++)
            {
                Transform torch = torches[i].root;
                if (!torch || !torch.gameObject.activeInHierarchy) continue;
                Vector3 delta = torch.position - hero;
                delta.z *= .8f;
                nearest.Add((delta.sqrMagnitude, i));
            }

            nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
            int count = Mathf.Min(lights.Length, nearest.Count);
            float time = Time.unscaledTime;
            for (int k = 0; k < count; k++)
            {
                int i = nearest[k].index;
                var (torch, renderer) = torches[i];
                Vector3 flame = torch.position + new Vector3(0, .32f, 0);
                if (renderer)
                {
                    Bounds bounds = renderer.bounds;
                    flame = bounds.center;
                    flame.y = bounds.max.y - .065f;
                }
                flame.x += torch.name.EndsWith("_Left", StringComparison.Ordinal) ? .22f : -.22f;
                float flicker = .88f + .14f * Mathf.PerlinNoise(time * 1.7f, i * 3.1f)
                                     + .09f * Mathf.PerlinNoise(time * 9f, i * 7.7f + 5f);
                Light light = lights[k];
                light.transform.position = flame;
                light.intensity = 7.8f * flicker;
                light.enabled = true;
            }
            for (int k = count; k < lights.Length; k++) lights[k].enabled = false;
        }

        public void Clear()
        {
            foreach (Light light in lights)
                if (light) light.enabled = false;
        }

        public void Dispose()
        {
            Clear();
            foreach (Light light in lights)
                if (light) UnityEngine.Object.Destroy(light.gameObject);
        }
    }
}
