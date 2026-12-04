using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Stonework of the story board, modelled here in code after the dungeon references: dressed ashlar walls with a
    /// plinth, a Greek-key frieze, a cornice and pilasters; a stone border with the same key inlaid along both edges
    /// of the board; a balustrade in the column hall; a deep crypt wall; urns and fallen stones at the foot.
    /// The ribbon's SM_Wall and curbs on this board are hidden (not changed) and the torches, columns and sarcophagi
    /// are moved onto the new walls. Only this board's runtime objects are touched: the Ride scene and the FBX
    /// assets stay as they are.
    /// </summary>
    internal sealed class StoryWalls : IDisposable
    {
        // |x| from the board centre (row space), set from the board width: the edge tiles end at columns / 2.
        readonly float BandInner, WallFace, CryptFace, HallColumns, CryptProps;
        const int Variants = 8;

        // Submeshes.
        const int Stone = 0, Dark = 1, Light = 2, Clay = 3;

        // Greek key, one unit of 6 x 5 cells; row 0 is the running rail.
        static readonly string[] Key = { "######", "#.###.", "#.#.#.", "#...#.", "#####." };

        readonly List<UnityEngine.Object> owned = new();
        readonly Dictionary<string, Mesh> meshes = new();
        Material[] materials;

        public StoryWalls(Transform boardRoot, RibbonView ribbon, int columns)
        {
            float half = columns * .5f;
            BandInner = half + .02f;
            WallFace = half + .62f;
            CryptFace = half + 1.55f;
            HallColumns = half + 1.4f;
            CryptProps = half + 1.1f;
            Material source = FindRibbonMaterial(ribbon, "M_Stone_Wall");
            Transform belt = FindDeep(boardRoot, "Ribbon");
            if (!source || !belt)
            {
                Debug.LogWarning("[StoryWalls] Ribbon walls not found, the board keeps its own walls.");
                return;
            }
            materials = new[]
            {
                MakeMaterial(source, "Gambit Stone", NordPalette.Stone, 1.25f),
                MakeMaterial(source, "Gambit Stone Dark", NordPalette.Step(NordPalette.StoneDark, .75f), .9f),
                MakeMaterial(source, "Gambit Stone Light", NordPalette.StoneLight, 1.05f),
                MakeMaterial(source, "Gambit Clay", NordPalette.DawnstarUmber, .8f),
            };
            int slot = 0;
            foreach (Transform strip in belt)
            {
                if (strip.name != "Strip") continue;
                Decorate(strip, slot++);
            }
        }

        // ---------------------------------------------------------------- placing

        void Decorate(Transform strip, int slot)
        {
            // Light pools painted under the torches and candles: the stone now takes the torch light itself.
            foreach (Transform t in strip.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.EndsWith("_FloorWarm") || n.EndsWith("_FloorCool") || n.EndsWith("_WallPool") || n.StartsWith("CandlePool_"))
                    HideRenderers(t, null);
            }

            Transform corridor = strip.Find("Zone_Corridor");
            if (corridor)
            {
                HideCurbs(corridor);
                for (int s = -1; s <= 1; s += 2)
                {
                    Transform wall = corridor.Find(s < 0 ? "Wall_Left" : "Wall_Right");
                    bool torch = false;
                    if (wall)
                    {
                        HideRenderers(wall, "Torch");
                        torch = FindDeep(wall, s < 0 ? "Torch_Left" : "Torch_Right");
                        // SM_Wall's face is 0.2 m in front of its pivot; the torch rides 1 m up the new wall.
                        wall.localPosition = new Vector3(s * (WallFace + .2f), .09f, 0f);
                    }
                    Place(corridor, s, WallFace, MeshFor("corridor", slot, s, torch));
                }
            }

            Transform hall = strip.Find("Zone_Hall");
            if (hall)
            {
                HideCurbs(hall);
                MoveSide(hall, "Column_Left", "Column_Right", HallColumns, null);
                for (int s = -1; s <= 1; s += 2) Place(hall, s, WallFace, MeshFor("hall", slot, s, false));
            }

            Transform crypt = strip.Find("Zone_Crypt");
            if (crypt)
            {
                HideCurbs(crypt);
                MoveSide(crypt, "CryptCol_Left", "CryptCol_Right", CryptProps, -.04f);
                MoveSide(crypt, "Sarcophagus_Left", "Sarcophagus_Right", CryptProps, -.04f);
                for (int s = -1; s <= 1; s += 2) Place(crypt, s, WallFace, MeshFor("crypt", slot, s, false));
            }
        }

        void Place(Transform zone, int side, float face, Mesh mesh)
        {
            var go = new GameObject(side < 0 ? "Stonework_Left" : "Stonework_Right");
            go.transform.SetParent(zone, false);
            // Local +z looks at the board, local x runs along the row.
            go.transform.localPosition = new Vector3(side * face, 0f, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, side < 0 ? 90f : -90f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        static void HideCurbs(Transform zone)
        {
            foreach (string name in new[] { "Curb_Left", "Curb_Right" })
            {
                Transform curb = zone.Find(name);
                if (curb) HideRenderers(curb, null);
            }
        }

        static void MoveSide(Transform zone, string left, string right, float x, float? y)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Transform t = zone.Find(s < 0 ? left : right);
                if (!t) continue;
                Vector3 p = t.localPosition;
                t.localPosition = new Vector3(s * x, y ?? p.y, p.z);
            }
        }

        /// <summary>Switches off the renderers under root, except the ones under a child whose name contains keep.</summary>
        static void HideRenderers(Transform root, string keep)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                bool kept = false;
                if (keep != null)
                    for (Transform t = r.transform; t && t != root; t = t.parent)
                        if (t.name.Contains(keep) && !t.name.EndsWith("_WallPool")) { kept = true; break; }
                if (!kept) r.enabled = false;
            }
        }

        // ---------------------------------------------------------------- meshes

        Mesh MeshFor(string zone, int slot, int side, bool torch)
        {
            int variant = slot % Variants;
            bool pilaster = slot % 2 == 0;
            string key = zone + "/" + variant + "/" + side + "/" + torch;
            if (meshes.TryGetValue(key, out Mesh cached)) return cached;
            var rng = new System.Random(variant * 7919 + (side < 0 ? 17 : 71) + zone.Length * 131);
            var kit = new MeshKit(4);
            float band = WallFace - BandInner;
            switch (zone)
            {
                case "corridor":
                    Border(kit, band);
                    Wall(kit, rng, pilaster, torch);
                    Debris(kit, rng, torch, 0f);
                    break;
                case "hall":
                    Border(kit, band);
                    Balustrade(kit, pilaster);
                    break;
                default: // crypt: a floor in front of a deeper wall, the columns and sarcophagi stand on it
                    Border(kit, band);
                    float depth = CryptFace - WallFace;
                    Paving(kit, rng, -depth, 0f);
                    kit.Xf = Matrix4x4.Translate(new Vector3(0f, 0f, -depth));
                    Wall(kit, rng, pilaster, false);
                    Debris(kit, rng, true, 0f);
                    kit.Xf = Matrix4x4.identity;
                    break;
            }
            Mesh mesh = kit.ToMesh("Stonework " + key);
            owned.Add(mesh);
            meshes[key] = mesh;
            return mesh;
        }

        static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        /// <summary>Raised Greek key: emit(row, firstCell, lastCellExclusive) for every run of filled cells.</summary>
        static void KeyRuns(int columns, Action<int, int, int> emit)
        {
            for (int v = 0; v < Key.Length; v++)
            {
                int u = 0;
                while (u < columns)
                {
                    if (Key[v][u % 6] != '#') { u++; continue; }
                    int start = u;
                    while (u < columns && Key[v][u % 6] == '#') u++;
                    emit(v, start, u);
                }
            }
        }

        /// <summary>The stone border between the board and the wall (z from 0 to depth), with the key inlaid.</summary>
        static void Border(MeshKit k, float depth)
        {
            k.Ambient = null;
            k.Tone = .92f;
            k.Box(Dark, new Vector3(-.5f, -.32f, 0f), new Vector3(.5f, -.035f, depth), Faces.Top | Faces.Front, .7f);
            const float g = 1f / 12f;           // two key units per metre, so the rows join seamlessly
            float w = 5f * g, z0 = (depth - w) * .5f;
            k.Tone = .78f;
            KeyRuns(12, (v, u0, u1) => k.Box(Light,
                new Vector3(-.5f + u0 * g, -.035f, z0 + v * g), new Vector3(-.5f + u1 * g, -.012f, z0 + (v + 1) * g),
                Faces.Top | Faces.Front | Faces.Back | (u0 > 0 ? Faces.Left : 0) | (u1 < 12 ? Faces.Right : 0), .9f));
            k.Tone = .7f;
            k.Box(Light, new Vector3(-.5f, -.035f, z0 - .07f), new Vector3(.5f, -.016f, z0 - .036f), Faces.Top | Faces.Front | Faces.Back, .9f);
            k.Box(Light, new Vector3(-.5f, -.035f, z0 + w + .036f), new Vector3(.5f, -.016f, z0 + w + .07f), Faces.Top | Faces.Front | Faces.Back, .9f);
            k.Tone = 1f;
        }

        /// <summary>Plain paving from z0 to z1 (crypt floor in front of the wall).</summary>
        static void Paving(MeshKit k, System.Random rng, float z0, float z1)
        {
            k.Ambient = p => Mathf.Lerp(.62f, 1f, Mathf.InverseLerp(z0, z1, p.z));
            float split = R(rng, -.2f, .2f);
            float[] xs = { -.5f, split, .5f };
            for (int i = 0; i < 2; i++)
            {
                k.Tone = R(rng, .62f, .78f);
                k.Slab(Stone, new Vector3(xs[i] + .012f, -.32f, z0 + .012f), new Vector3(xs[i + 1] - .012f, -.035f, z1 - .012f), .025f);
            }
            k.Tone = .6f;
            k.Box(Dark, new Vector3(-.5f, -.34f, z0), new Vector3(.5f, -.05f, z1), Faces.Top, 1f);
            k.Ambient = null;
            k.Tone = 1f;
        }

        /// <summary>
        /// One metre of wall, face at z = 0, floor at y = 0: plinth, four ashlar courses, string course, Greek-key
        /// frieze, cornice and cap stones; a pilaster on every other row, a stone plate behind a torch.
        /// </summary>
        static void Wall(MeshKit k, System.Random rng, bool pilaster, bool torchPlate)
        {
            const float J = .03f, Core = -.035f;
            k.Ambient = p => Mathf.Lerp(.5f, 1f, Mathf.SmoothStep(0f, 1f, (p.y + .15f) / 1.35f));

            // Mortar core behind the stones (shows in the joints) and the footing under the floor line.
            k.Tone = .9f;
            k.Box(Dark, new Vector3(-.5f, -.7f, -.6f), new Vector3(.5f, 1.56f, Core), Faces.Front);

            // Plinth: two long stones standing proud of the wall.
            float split = R(rng, -.12f, .12f);
            float[] px = { -.5f, split, .5f };
            for (int i = 0; i < 2; i++)
            {
                k.Tone = R(rng, .68f, .8f);
                k.Block(Stone, new Vector3(px[i] + J * .5f, -.32f, Core), new Vector3(px[i + 1] - J * .5f, .3f, .095f), .035f, .035f, Faces.Top);
            }

            // Ashlar courses, running bond.
            float[] cy = { .3f, .6f, .88f, 1.2f, 1.5f };
            for (int c = 0; c < 4; c++)
            {
                var xs = new List<float> { -.5f };
                float x = -.5f + (c % 2 == 0 ? R(rng, .32f, .52f) : R(rng, .14f, .26f));
                while (x < .5f - .14f)
                {
                    xs.Add(x);
                    x += R(rng, .3f, .52f);
                }
                xs.Add(.5f);
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    float proud = R(rng, 0f, .032f);
                    k.Tone = R(rng, .7f, 1f);
                    if (rng.NextDouble() < .07) { proud = -.018f; k.Tone *= .82f; } // a sunken, worn stone
                    k.Block(Stone, new Vector3(xs[i] + J * .5f, cy[c] + J * .5f, Core), new Vector3(xs[i + 1] - J * .5f, cy[c + 1] - J * .5f, proud),
                        .034f, .034f, Faces.Top | Faces.Bottom | Faces.Left | Faces.Right);
                }
            }

            // String course, key frieze, fillet.
            k.Ambient = null;
            k.Tone = .82f;
            k.Block(Light, new Vector3(-.5f, 1.5f, Core), new Vector3(.5f, 1.56f, .05f), 0f, .016f, Faces.Top | Faces.Bottom);
            k.Tone = .55f;
            k.Box(Dark, new Vector3(-.5f, 1.56f, -.12f), new Vector3(.5f, 1.9f, -.045f), Faces.Front, .75f);
            const float g = 1f / 18f;           // three key units per metre
            float fy = 1.56f + (.34f - 5f * g) * .5f;
            k.Tone = .86f;
            KeyRuns(18, (v, u0, u1) => k.Box(Light,
                new Vector3(-.5f + u0 * g, fy + v * g, -.045f), new Vector3(-.5f + u1 * g, fy + (v + 1) * g, -.005f),
                Faces.Front | Faces.Top | Faces.Bottom | (u0 > 0 ? Faces.Left : 0) | (u1 < 18 ? Faces.Right : 0), .85f));
            k.Tone = .82f;
            k.Block(Light, new Vector3(-.5f, 1.9f, Core), new Vector3(.5f, 1.95f, .05f), 0f, .016f, Faces.Top | Faces.Bottom);

            // Cornice and the cap stones the camera sees from above.
            k.Tone = .78f;
            k.Block(Stone, new Vector3(-.5f, 1.95f, Core), new Vector3(.5f, 2.07f, .13f), 0f, .045f, Faces.Bottom);
            float capSplit = R(rng, -.15f, .15f);
            float[] cx = { -.5f, capSplit, .5f };
            for (int i = 0; i < 2; i++)
            {
                k.Tone = R(rng, .8f, .95f);
                k.Block(Light, new Vector3(cx[i] + .012f, 2.07f, -.62f), new Vector3(cx[i + 1] - .012f, 2.17f, .17f), .02f, .03f,
                    Faces.Top | Faces.Bottom | Faces.Left | Faces.Right);
            }

            if (pilaster)
            {
                k.Ambient = p => Mathf.Lerp(.55f, 1f, Mathf.SmoothStep(0f, 1f, (p.y + .1f) / 1.2f));
                k.Tone = .8f;
                k.Block(Stone, new Vector3(-.24f, -.32f, Core), new Vector3(.24f, .4f, .2f), .03f, .03f, Faces.Top | Faces.Left | Faces.Right);
                k.Tone = .92f;
                k.Block(Stone, new Vector3(-.18f, .4f, Core), new Vector3(.18f, 1.42f, .15f), .024f, .024f, Faces.Left | Faces.Right);
                k.Tone = .5f; // two cut flutes
                foreach (float gx in new[] { -.072f, .072f })
                    k.Quad(Dark, new Vector3(gx - .012f, .48f, .1504f), new Vector3(gx + .012f, .48f, .1504f),
                        new Vector3(gx + .012f, 1.34f, .1504f), new Vector3(gx - .012f, 1.34f, .1504f), Vector3.forward);
                k.Ambient = null;
                k.Tone = .9f;
                k.Block(Light, new Vector3(-.25f, 1.42f, Core), new Vector3(.25f, 1.56f, .21f), .035f, .035f, Faces.Sides);
                k.Tone = .84f; // console under the cornice
                k.Block(Light, new Vector3(-.11f, 1.6f, -.05f), new Vector3(.11f, 1.95f, .12f), .022f, .022f, Faces.Left | Faces.Right | Faces.Bottom);
            }
            else if (torchPlate)
            {
                k.Tone = .74f;
                k.Block(Light, new Vector3(-.17f, .78f, Core), new Vector3(.17f, 1.36f, .045f), .026f, .026f, Faces.Sides);
            }
            k.Ambient = null;
            k.Tone = 1f;
        }

        /// <summary>The column hall's edge: a low balustrade on a plinth, z from -0.3 (outside) to 0 (border).</summary>
        static void Balustrade(MeshKit k, bool post)
        {
            const float zc = -.15f;
            k.Ambient = null;
            k.Tone = .74f;
            k.Block(Stone, new Vector3(-.5f, -.4f, -.3f), new Vector3(.5f, .12f, 0f), 0f, .03f, Faces.Top | Faces.Back);
            var profile = new[]
            {
                new Vector2(.06f, 0f), new Vector2(.066f, .03f), new Vector2(.045f, .07f), new Vector2(.038f, .13f),
                new Vector2(.068f, .24f), new Vector2(.074f, .29f), new Vector2(.05f, .37f), new Vector2(.036f, .42f),
                new Vector2(.06f, .47f), new Vector2(.06f, .5f),
            };
            float[] xs = post ? new[] { -.38f, -.2f, .2f, .38f } : new[] { -.375f, -.125f, .125f, .375f };
            k.Tone = .86f;
            foreach (float x in xs) k.Lathe(Light, new Vector3(x, .12f, zc), profile, 10);
            if (post)
            {
                k.Tone = .8f;
                k.Block(Stone, new Vector3(-.1f, .12f, -.27f), new Vector3(.1f, .62f, -.03f), .02f, .02f, Faces.Left | Faces.Right | Faces.Back);
            }
            k.Tone = .9f;
            k.Block(Light, new Vector3(-.5f, .62f, -.31f), new Vector3(.5f, .73f, .01f), 0f, .03f, Faces.Top | Faces.Bottom | Faces.Back);
            if (post)
            {
                k.Tone = .84f;
                k.Block(Light, new Vector3(-.13f, .73f, -.29f), new Vector3(.13f, .81f, -.01f), .025f, .025f, Faces.Top | Faces.Left | Faces.Right | Faces.Back);
            }
            k.Tone = 1f;
        }

        /// <summary>Urns and fallen stones at the foot of the wall (z &gt; 0, on the border), never under a torch.</summary>
        static void Debris(MeshKit k, System.Random rng, bool keepCentreClear, float y)
        {
            k.Ambient = null;
            if (rng.NextDouble() < .45)
            {
                float x = R(rng, .18f, .36f) * (rng.NextDouble() < .5 ? -1f : 1f);
                if (!keepCentreClear || Mathf.Abs(x) > .15f) Urn(k, new Vector3(x, -.035f, R(rng, .17f, .24f)), R(rng, .8f, 1.08f), rng);
            }
            int stones = rng.Next(0, 4);
            for (int i = 0; i < stones; i++)
            {
                float s = R(rng, .06f, .14f);
                var at = new Vector3(R(rng, -.44f, .44f), -.035f + s * .35f, R(rng, .12f, .3f));
                Matrix4x4 keep = k.Xf;
                k.Xf = keep * Matrix4x4.TRS(at, Quaternion.Euler(R(rng, -18f, 18f), R(rng, 0f, 180f), R(rng, -14f, 14f)),
                    new Vector3(s * R(rng, 1f, 1.6f), s * R(rng, .6f, .9f), s));
                k.Tone = R(rng, .55f, .75f);
                k.Block(Stone, new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, .5f, .5f), .2f, .2f, Faces.All & ~Faces.Bottom, .7f);
                k.Xf = keep;
            }
            k.Tone = 1f;
        }

        static void Urn(MeshKit k, Vector3 at, float scale, System.Random rng)
        {
            var profile = new[]
            {
                new Vector2(0f, 0f), new Vector2(.07f, 0f), new Vector2(.09f, .02f), new Vector2(.14f, .1f),
                new Vector2(.165f, .2f), new Vector2(.155f, .29f), new Vector2(.11f, .37f), new Vector2(.07f, .41f),
                new Vector2(.066f, .44f), new Vector2(.09f, .47f), new Vector2(.088f, .49f), new Vector2(.06f, .49f),
            };
            for (int i = 0; i < profile.Length; i++) profile[i] *= scale;
            k.Tone = R(rng, .62f, .82f);
            k.Lathe(Clay, at, profile, 12, .55f);
            k.Tone = 1f;
        }

        // ---------------------------------------------------------------- materials

        Material MakeMaterial(Material source, string name, Color color, float paint)
        {
            var m = new Material(source) { name = name };
            m.SetColor("_Color", color);
            m.SetFloat("_PaintStrength", paint);
            m.SetFloat("_StoneRegrade", 0f);
            m.SetFloat("_TorchReceive", 1f);
            m.SetFloat("_ShadeMin", .3f);
            m.SetFloat("_BevelGlint", .3f);
            m.SetFloat("_RimStrength", .08f);
            m.SetColor("_RimColor", NordPalette.Step(NordPalette.Fire, .7f));
            m.SetFloat("_Smoothness", .22f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_AOStrength", 1.2f);
            owned.Add(m);
            return m;
        }

        static Material FindRibbonMaterial(RibbonView ribbon, string name)
        {
            FieldInfo field = typeof(RibbonView).GetField("owned", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null || field.GetValue(ribbon) is not IList list) return null;
            foreach (object item in list)
                if (item is Material m && m && m.name == name) return m;
            return null;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        public void Dispose()
        {
            foreach (UnityEngine.Object o in owned)
                if (o) UnityEngine.Object.Destroy(o);
            owned.Clear();
            meshes.Clear();
        }
    }
}
