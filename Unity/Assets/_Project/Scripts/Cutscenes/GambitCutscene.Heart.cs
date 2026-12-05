using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horse.Gameplay.Gambit
{
    /// <summary>
    /// The Heart chamber and the vision of the first expedition, built as stonework instead of plain slabs: flagstone
    /// floors, ashlar walls with a Greek-key frieze (the board's pattern), fluted columns, torches whose flicker warms the
    /// stones around them, rising embers and dust. Static stone is baked into one mesh per material.
    /// </summary>
    public sealed partial class GambitCutscene
    {
        sealed class Flame
        {
            public Transform outer, inner;
            public Transform[] embers;
            public Vector3 at;
            public float seed, size;
        }

        static readonly string[] KeyRows = { "######", "#.###.", "#.#.#.", "#...#.", "#####." };
        static readonly Color TorchLight = new(.95f, .55f, .24f);

        readonly List<Flame> flames = new();
        readonly List<Transform> dust = new();
        readonly List<Mesh> baked = new();
        readonly List<(Material material, Color glow)> warmed = new();
        Material[] stones, warmStones;
        Material mortar, trim, iron, bronzeTrim, flameOuter, flameInner, rune, dustMote, cloth, gold;
        System.Random random;

        // Painted stone: the baked stone is drawn with the shaft's hand-painted stone shader instead of flat colour.
        readonly Dictionary<Material, Material> paintOf = new();
        readonly List<(Material paint, Color tint, bool warm)> painted = new();
        readonly HashSet<Material> paintable = new();
        Shader paintShader;

        // The vision's moving light: runes on the ring, threads from each of the seven to the seal, pillars of light.
        readonly List<Renderer> ringRunes = new();
        readonly List<Renderer>[] threads = new List<Renderer>[7];
        readonly Transform[] pillars = new Transform[7];
        MaterialPropertyBlock glowBlock;

        void HeartPalette()
        {
            random = new System.Random(5);
            stones = new[]
            {
                stage.Surface("#4b3a2d"), stage.Surface("#55412f"), stage.Surface("#45352a"), stage.Surface("#5c4634"),
            };
            // Warm sandstone, the same as the shaft above: the Heart is the bottom of that shaft, not another world.
            Color baseStone = GambitStage.Hex("#55412f");
            warmStones = new Material[3];
            for (int i = 0; i < warmStones.Length; i++)
            {
                float k = (i + 1) / 3f;
                Color tint = Color.Lerp(baseStone, GambitStage.Hex("#a8693a"), .25f + .3f * k);
                warmStones[i] = stage.Surface(tint, .12f + .22f * k);
                warmed.Add((warmStones[i], tint * (.12f + .22f * k)));
            }
            mortar = stage.Surface("#140d09");
            trim = stage.Surface("#76624c");
            iron = stage.Surface("#2e2621", 0f, .45f);
            bronzeTrim = stage.Surface("#9a7048", .12f, .55f);
            flameOuter = stage.Surface("#ff8a2a", 1.4f);
            flameInner = stage.Surface("#ffe08a", 2.2f);
            rune = stage.Surface("#f0a850", .7f);
            dustMote = stage.Surface("#e8d9b8", .9f);
            cloth = stage.Surface("#6b2420");
            gold = stage.Surface("#d6a24e", .35f, .6f);
            foreach (Material m in stones) paintable.Add(m);
            foreach (Material m in warmStones) paintable.Add(m);
            paintable.Add(mortar);
            paintable.Add(trim);
            paintable.Add(cloth);
            paintable.Add(iron);
            glowBlock = new MaterialPropertyBlock();
        }

        // ------------------------------------------------------------------ the chamber

        void BuildChamber(Transform parent)
        {
            var stoneRoot = GambitStage.Group(parent, "Chamber stone", Vector3.zero);
            var torches = new List<Vector3>();
            for (int i = -3; i <= 3; i += 2) torches.Add(new Vector3(i * 1.5f, 3.25f, 2.9f - .32f));

            Flagstones(stoneRoot, -13f, 13f, -11f, 3.6f, 0f, 1.25f);
            // Stepped dais with a bronze edge and a row of faint runes.
            Box(stoneRoot, "Dais step", new Vector3(0, .1f, .45f), new Vector3(7.5f, .2f, 4.7f), trim);
            Box(stoneRoot, "Dais", new Vector3(0, .29f, .45f), new Vector3(6.7f, .2f, 3.9f), stones[1]);
            Box(stoneRoot, "Dais edge", new Vector3(0, .4f, -1.51f), new Vector3(6.7f, .035f, .05f), bronzeTrim);
            for (int i = -6; i <= 6; i++)
                Box(stoneRoot, "Dais rune", new Vector3(i * .5f, .29f, -1.52f), new Vector3(.12f, .05f, .02f), rune);

            AshlarWall(stoneRoot, -14f, 14f, 3.6f, 0f, 5.5f, torches);
            KeyFrieze(stoneRoot, -14f, 14f, 5.55f, 3.56f, .13f);
            Box(stoneRoot, "Cornice", new Vector3(0, 6.55f, 3.45f), new Vector3(28f, .25f, .5f), trim);
            Box(stoneRoot, "Cornice shadow", new Vector3(0, 6.32f, 3.5f), new Vector3(28f, .2f, .35f), stones[2]);
            AshlarWall(stoneRoot, -14f, 14f, 3.6f, 6.68f, 9.98f, null);
            Box(stoneRoot, "Vault", new Vector3(0, 10.2f, -3f), new Vector3(28f, .4f, 14f), mortar);
            for (int i = -8; i <= 8; ++i)
            {
                Column(stoneRoot, new Vector3(i * 1.5f, 0f, 2.9f), 6.4f, torches);
                Box(stoneRoot, "Copper gutter", new Vector3(i * 1.5f + .32f, 1.92f, 2.62f), new Vector3(.03f, 3.3f, .03f), bronzeTrim);
            }
            foreach (Vector3 at in torches) Torch(parent, stoneRoot, at, 1f);
            Bake(stoneRoot);
        }

        void BuildVision(Transform parent)
        {
            var stoneRoot = GambitStage.Group(parent, "Vision stone", Vector3.zero);
            var torches = new List<Vector3> { new(-4.6f, 2.3f, 3.05f), new(-2.2f, 2.3f, 3.05f), new(2.2f, 2.3f, 3.05f), new(4.6f, 2.3f, 3.05f) };
            Flagstones(stoneRoot, -6.6f, 6.6f, -5.5f, 3.3f, 0f, 1.1f);
            AshlarWall(stoneRoot, -6.5f, 6.5f, 3.3f, 0f, 3.4f, torches);
            KeyFrieze(stoneRoot, -6.5f, 6.5f, 3.45f, 3.26f, .1f);
            Box(stoneRoot, "Cornice", new Vector3(0, 4.2f, 3.2f), new Vector3(13f, .2f, .4f), trim);

            // Side walls close the room, so the vision is a chamber and not a slab in the void.
            for (int side = -1; side <= 1; side += 2)
            {
                var wall = GambitStage.Group(stoneRoot, "Side wall", new Vector3(side * 6.5f, 0f, -1.1f));
                wall.localRotation = Quaternion.Euler(0f, side < 0 ? -90f : 90f, 0f);
                AshlarWall(wall, -4.6f, 4.6f, 0f, 0f, 3.4f, null);
                KeyFrieze(wall, -4.6f, 4.6f, 3.45f, -.04f, .1f);
                Box(wall, "Cornice", new Vector3(0, 4.2f, -.1f), new Vector3(9.2f, .2f, .4f), trim);
                Box(stoneRoot, "Corner pillar", new Vector3(side * 6.35f, 2.1f, 3.15f), new Vector3(.6f, 4.2f, .6f), trim);
            }
            // Two tapestries with the Eye between the torches.
            for (int side = -1; side <= 1; side += 2)
            {
                var at = new Vector3(side * 3.4f, 0f, 3.15f);
                Box(stoneRoot, "Tapestry rod", at + new Vector3(0, 3.12f, -.05f), new Vector3(1.2f, .06f, .06f), iron);
                Box(stoneRoot, "Tapestry", at + new Vector3(0, 2.2f, 0f), new Vector3(.95f, 1.8f, .03f), cloth);
                Box(stoneRoot, "Tapestry border", at + new Vector3(0, 2.2f, -.02f), new Vector3(.82f, 1.66f, .01f), gold);
                Box(stoneRoot, "Tapestry field", at + new Vector3(0, 2.2f, -.03f), new Vector3(.74f, 1.58f, .01f), cloth);
                Box(stoneRoot, "Woven eye", at + new Vector3(0, 2.35f, -.045f), new Vector3(.34f, .34f, .01f), gold)
                    .localRotation = Quaternion.Euler(0, 0, 45f);
                Box(stoneRoot, "Woven slit", at + new Vector3(0, 2.35f, -.055f), new Vector3(.06f, .3f, .01f), mortar);
                for (int k = 0; k < 7; k++)
                    Box(stoneRoot, "Fringe", at + new Vector3(-.39f + k * .13f, 1.24f, -.01f), new Vector3(.05f, .14f, .02f), gold);
            }

            // A ring of runes on the floor where the seven stood; a wave of light runs round it.
            for (int i = 0; i < 42; i++)
            {
                float a = i * 2f * Mathf.PI / 42f;
                var glyph = Box(memoryLights(parent), "Floor rune", new Vector3(3.6f * Mathf.Sin(a), .01f, -2.7f * Mathf.Cos(a)),
                    new Vector3(.16f, .03f, .07f), rune);
                glyph.localRotation = Quaternion.Euler(0, a * Mathf.Rad2Deg, 0);
                ringRunes.Add(glyph.GetComponent<Renderer>());
            }
            // A thread of light from each of the seven to the seal, and a pillar of light over each of them.
            var seal = new Vector3(0f, .015f, .75f);
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 2f * Mathf.PI / 7f;
                var from = new Vector3(3f * Mathf.Sin(angle), .015f, -2.2f * Mathf.Cos(angle));
                Vector3 dir = seal - from;
                dir.y = 0f;
                float length = Mathf.Max(.1f, dir.magnitude - 1.5f);
                dir.Normalize();
                threads[i] = new List<Renderer>();
                const int pieces = 10;
                for (int k = 0; k < pieces; k++)
                {
                    var piece = Box(memoryLights(parent), "Thread", from + dir * (.45f + length * (k + .5f) / pieces),
                        new Vector3(.05f, .02f, length / pieces * .7f), rune);
                    piece.localRotation = Quaternion.LookRotation(dir);
                    threads[i].Add(piece.GetComponent<Renderer>());
                }
                pillars[i] = Box(memoryLights(parent), "Pillar of light", from + Vector3.up * 1.9f, new Vector3(.04f, 2.6f, .04f), i == 0 ? flameOuter : rune);
            }
            // The sealing plinth in two steps and the seal as a bronze door with panels and a frame.
            Box(stoneRoot, "Plinth step", new Vector3(0, .13f, .68f), new Vector3(3.1f, .26f, 2.5f), trim);
            Box(stoneRoot, "Sealing plinth", new Vector3(0, .42f, .75f), new Vector3(2.6f, .34f, 2.0f), stones[1]);
            Box(stoneRoot, "Seal frame", new Vector3(0, 1.22f, 1.3f), new Vector3(2.55f, 1.36f, .2f), bronzeTrim);
            for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
                Box(stoneRoot, "Seal panel", new Vector3(-.78f + .78f * col, .92f + .58f * row, 1.19f),
                    new Vector3(.62f, .46f, .04f), iron);
            // Braziers either side of the seal.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = new(side * 1.95f, 0f, .2f);
                Box(stoneRoot, "Brazier foot", foot + Vector3.up * .1f, new Vector3(.4f, .2f, .4f), trim);
                Box(stoneRoot, "Brazier stem", foot + Vector3.up * .45f, new Vector3(.12f, .55f, .12f), iron);
                Box(stoneRoot, "Brazier bowl", foot + Vector3.up * .78f, new Vector3(.46f, .14f, .46f), bronzeTrim);
                Torch(parent, null, foot + Vector3.up * .7f, 1.5f);
            }
            foreach (Vector3 at in torches) Torch(parent, stoneRoot, at, .9f);
            Bake(stoneRoot);
        }

        void Pedestal(Transform parent, Vector3 top)
        {
            var root = GambitStage.Group(parent, "Pedestal", Vector3.zero);
            Box(root, "Base", new Vector3(top.x, .06f, top.z), new Vector3(.78f, .12f, .78f), trim);
            Box(root, "Drum", new Vector3(top.x, top.y * .5f + .06f, top.z), new Vector3(.52f, top.y - .12f, .52f), stones[1]);
            Box(root, "Top", new Vector3(top.x, top.y - .03f, top.z), new Vector3(.66f, .07f, .66f), stones[3]);
            Box(root, "Rune", new Vector3(top.x, top.y * .5f, top.z - .27f), new Vector3(.08f, .2f, .02f), rune);
        }

        // ------------------------------------------------------------------ pieces

        void Flagstones(Transform parent, float x0, float x1, float z0, float z1, float top, float size)
        {
            Box(parent, "Mortar bed", new Vector3((x0 + x1) * .5f, top - .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .16f, z1 - z0), mortar);
            int row = 0;
            for (float z = z0; z < z1 - .05f; z += size, row++)
            {
                float zz = Mathf.Min(z + size, z1);
                for (float x = x0 - (row % 2 == 0 ? 0f : size * .5f); x < x1 - .05f; x += size)
                {
                    float a = Mathf.Max(x, x0), b = Mathf.Min(x + size, x1);
                    if (b - a < .15f) continue;
                    float lift = (float)random.NextDouble() * .02f;
                    Box(parent, "Flagstone", new Vector3((a + b) * .5f, top - .03f + lift, (z + zz) * .5f),
                        new Vector3(b - a - .05f, .06f, zz - z - .05f), stones[random.Next(stones.Length)]);
                }
            }
        }

        void AshlarWall(Transform parent, float x0, float x1, float z, float y0, float y1, List<Vector3> torches)
        {
            Box(parent, "Wall core", new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z + .25f), new Vector3(x1 - x0, y1 - y0, .4f), mortar);
            const float course = .55f;
            int row = 0;
            for (float y = y0; y + course <= y1 + .01f; y += course, row++)
            {
                float x = x0 - (row % 2 == 0 ? 0f : .55f);
                while (x < x1)
                {
                    float len = .8f + (float)random.NextDouble() * .6f;
                    float a = Mathf.Max(x, x0), b = Mathf.Min(x + len, x1);
                    if (b - a > .15f)
                    {
                        var centre = new Vector3((a + b) * .5f, y + course * .5f, z - (float)random.NextDouble() * .03f);
                        Box(parent, "Ashlar", centre, new Vector3(b - a - .045f, course - .045f, .12f), Lit(centre, torches));
                    }
                    x += len;
                }
            }
        }

        // Stones near a torch take a warm material whose glow flickers with the flame: light without real lights.
        Material Lit(Vector3 at, List<Vector3> torches)
        {
            float nearest = float.MaxValue;
            if (torches != null)
                foreach (Vector3 t in torches)
                    nearest = Mathf.Min(nearest, Vector2.Distance(new Vector2(at.x, at.y), new Vector2(t.x, t.y)));
            if (nearest < .6f) return warmStones[2];
            if (nearest < 1.1f) return warmStones[1];
            if (nearest < 1.6f) return warmStones[0];
            return stones[random.Next(stones.Length)];
        }

        void KeyFrieze(Transform parent, float x0, float x1, float y, float z, float cell)
        {
            float unit = cell * 6f;
            Box(parent, "Frieze band", new Vector3((x0 + x1) * .5f, y + cell * 2.5f, z + .03f), new Vector3(x1 - x0, cell * 6.4f, .1f), stones[2]);
            for (float x = x0; x + unit <= x1 + .001f; x += unit)
                for (int row = 0; row < KeyRows.Length; row++)
                {
                    string pattern = KeyRows[row];
                    float cy = y + (KeyRows.Length - 1 - row) * cell + cell * .5f;
                    for (int c = 0; c < pattern.Length;)
                    {
                        if (pattern[c] != '#') { c++; continue; }
                        int start = c;
                        while (c < pattern.Length && pattern[c] == '#') c++;
                        float len = (c - start) * cell;
                        Box(parent, "Key", new Vector3(x + start * cell + len * .5f, cy, z - .03f),
                            new Vector3(len - cell * .18f, cell * .82f, .04f), trim);
                    }
                }
        }

        void Column(Transform parent, Vector3 foot, float height, List<Vector3> torches)
        {
            Box(parent, "Plinth", foot + Vector3.up * .16f, new Vector3(.74f, .32f, .74f), trim);
            bool torchHere = false;
            foreach (Vector3 t in torches) torchHere |= Mathf.Abs(t.x - foot.x) < .1f;
            Box(parent, "Column", foot + Vector3.up * height * .5f, new Vector3(.48f, height - .6f, .5f),
                torchHere ? warmStones[0] : stones[3]);
            for (int k = -1; k <= 1; k++)
                Box(parent, "Flute", foot + new Vector3(k * .14f, height * .5f, -.255f), new Vector3(.045f, height - 1.1f, .02f), mortar);
            Box(parent, "Capital", foot + Vector3.up * (height - .22f), new Vector3(.7f, .26f, .72f), trim);
            Box(parent, "Abacus", foot + Vector3.up * (height - .04f), new Vector3(.86f, .1f, .86f), stones[3]);
        }

        void Torch(Transform parent, Transform stoneRoot, Vector3 at, float size)
        {
            if (stoneRoot)
            {
                Box(stoneRoot, "Torch bracket", at + new Vector3(0, -.05f, .1f), new Vector3(.07f, .07f, .3f), iron);
                Box(stoneRoot, "Torch shaft", at + new Vector3(0, -.12f, -.05f), new Vector3(.07f, .36f, .07f), iron);
                Box(stoneRoot, "Torch cup", at + new Vector3(0, .1f, -.05f), new Vector3(.17f, .12f, .17f), iron);
            }
            var flame = new Flame { at = at + new Vector3(0, .26f * size, -.05f), seed = (float)random.NextDouble() * 50f, size = size };
            flame.outer = Icosa(parent, "Flame", flame.at, .09f * size, flameOuter);
            flame.inner = Icosa(parent, "Flame core", flame.at + new Vector3(0, -.03f, -.06f), .05f * size, flameInner);
            flame.embers = new Transform[4];
            for (int i = 0; i < flame.embers.Length; i++)
                flame.embers[i] = Icosa(parent, "Ember", flame.at, .012f, flameOuter);
            flames.Add(flame);
        }

        void BuildDust()
        {
            var root = GambitStage.Group(transform, "Dust", Vector3.zero);
            for (int i = 0; i < 46; i++) dust.Add(Icosa(root, "Mote", Vector3.zero, .012f, dustMote));
        }

        // ------------------------------------------------------------------ life

        void AnimateFire(float t)
        {
            float time = Time.unscaledTime;
            float common = 0f;
            foreach (Flame flame in flames)
            {
                float n = Mathf.PerlinNoise(flame.seed, time * 3.1f);
                float m = Mathf.PerlinNoise(flame.seed + 7f, time * 5.3f);
                common += n;
                flame.outer.localScale = new Vector3(.09f * (.85f + .3f * m), .16f * (.75f + .5f * n), .09f) * flame.size;
                flame.outer.localRotation = Quaternion.Euler(0, time * 40f + flame.seed, (m - .5f) * 14f);
                flame.inner.localScale = new Vector3(.05f, .08f * (.8f + .4f * m), .05f) * flame.size;
                for (int i = 0; i < flame.embers.Length; i++)
                {
                    float phase = Mathf.Repeat(time * .55f + i / (float)flame.embers.Length + flame.seed, 1f);
                    float sway = Mathf.Sin(phase * 7f + flame.seed + i) * .12f;
                    flame.embers[i].localPosition = flame.at + new Vector3(sway, .1f + phase * 1.1f * flame.size, -.02f);
                    flame.embers[i].localScale = Vector3.one * .016f * (1f - phase) * flame.size;
                }
            }
            float flicker = flames.Count > 0 ? .75f + .5f * common / flames.Count : 1f;
            foreach (var (material, glow) in warmed) material.SetColor("_EmissionColor", glow * flicker);
            foreach (var (paint, tint, warm) in painted)
                if (warm) paint.SetColor("_Color", tint * (.88f + .24f * (flicker - .75f) * 2f));
            flameOuter.SetColor("_EmissionColor", GambitStage.Hex("#ff8a2a") * (1.2f + .5f * flicker));

            Vector3 focus = view.transform.position + view.transform.forward * 5f;
            for (int i = 0; i < dust.Count; i++)
            {
                float seed = i * 12.9898f;
                float rise = Mathf.Repeat(t * (.06f + .04f * Mathf.Repeat(seed, 1f)) + Mathf.Repeat(seed * .37f, 1f), 1f);
                var offset = new Vector3(Mathf.Repeat(seed * .713f, 1f) * 9f - 4.5f, rise * 5f - 2.5f, Mathf.Repeat(seed * .291f, 1f) * 6f - 3f);
                offset.x += Mathf.Sin(t * .4f + i) * .3f;
                dust[i].position = focus + offset;
                dust[i].localScale = Vector3.one * .014f * Mathf.Sin(Mathf.PI * rise);
            }
        }

        void Bake(Transform root)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var parts = new List<GameObject>();
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh || !renderer.sharedMaterial) continue;
                if (!groups.TryGetValue(renderer.sharedMaterial, out var list)) groups[renderer.sharedMaterial] = list = new();
                list.Add(new CombineInstance { mesh = filter.sharedMesh, transform = toRoot * filter.transform.localToWorldMatrix });
                parts.Add(filter.gameObject);
            }
            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = root.name + " (baked)", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                baked.Add(mesh);
                Material paint = PaintFor(pair.Key);
                if (paint)
                {
                    // The painted shader reads vertex alpha as glow: plain stone is alpha 0.
                    var colours = new Color[mesh.vertexCount];
                    for (int c = 0; c < colours.Length; c++) colours[c] = new Color(1f, 1f, 1f, 0f);
                    mesh.colors = colours;
                }
                var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = paint ? paint : pair.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            foreach (GameObject part in parts) Destroy(part);
        }

        Material PaintFor(Material source)
        {
            if (!paintable.Contains(source)) return null;
            if (paintOf.TryGetValue(source, out Material made)) return made;
            if (!paintShader)
            {
                var kit = Horse.Gameplay.Descent.DescentKit.Load();
                paintShader = kit && kit.descentShader ? kit.descentShader : Shader.Find("Gambit/Descent Unlit");
                var paintTexture = Resources.Load<Texture2D>("GambitPaint/StonePaint");
                if (!paintShader || !paintTexture) { paintable.Clear(); return null; }
                Shader.SetGlobalTexture("_GambitPaintTex", paintTexture);
            }
            bool warm = warmStones != null && System.Array.IndexOf(warmStones, source) >= 0;
            Color tint = source.color * (warm ? 1.45f : 1.3f);
            made = new Material(paintShader) { name = "Painted " + source.name, hideFlags = HideFlags.DontSave };
            made.SetColor("_Color", tint);
            made.SetFloat("_Glow", 0f);
            made.SetFloat("_VertexWeight", 1f);
            made.SetFloat("_PaintStrength", source == cloth ? .6f : source == iron ? .55f : .95f);
            made.SetFloat("_PaintScale", source == cloth ? 1.4f : .55f);
            paintOf[source] = made;
            painted.Add((made, tint, warm));
            return made;
        }

        SpriteRenderer paintedLens;
        Sprite[] lensFrames;
        Material lensMaterial;

        /// <summary>The Eye of the shaft (the Blender loop) burns in the lens instead of a blue glass ball.</summary>
        void BuildPaintedLens()
        {
            var sheet = Resources.Load<Texture2D>("EyeFlipbook/EyeLoop_calm");
            Shader sprites = Shader.Find("Sprites/Default");
            if (!sheet || !lens || !sprites) return;
            const int cell = 256, columns = 8, frames = 48;
            lensFrames = new Sprite[frames];
            for (int k = 0; k < frames; k++)
                lensFrames[k] = Sprite.Create(sheet, new Rect(k % columns * cell, sheet.height - (k / columns + 1) * cell, cell, cell),
                    new Vector2(.5f, .5f), 100f);
            float size = 1.2f;
            foreach (Renderer r in lens.GetComponentsInChildren<Renderer>(true))
            {
                size = Mathf.Max(size, r.bounds.size.y);
                r.enabled = false;
            }
            var go = new GameObject("Painted lens");
            go.transform.SetParent(pavilion, false);
            paintedLens = go.AddComponent<SpriteRenderer>();
            paintedLens.sprite = lensFrames[0];
            lensMaterial = new Material(sprites) { name = "Painted lens", hideFlags = HideFlags.DontSave };
            paintedLens.sharedMaterial = lensMaterial;
            go.transform.localScale = Vector3.one * (size * 1.5f / 2.56f);
            // One Eye only: the old housing above the rings would be a second one.
            if (eye) eye.gameObject.SetActive(false);
        }

        void AnimatePaintedLens(float t)
        {
            if (!paintedLens || !lens || !view) return;
            paintedLens.sprite = lensFrames[(int)(t * 16f) % lensFrames.Length];
            Vector3 cam = view.transform.position;
            Vector3 at = lens.position + (cam - lens.position).normalized * .1f;
            paintedLens.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - cam, Vector3.up));
        }

        Transform memoryLightsRoot;

        Transform memoryLights(Transform parent)
        {
            if (!memoryLightsRoot) memoryLightsRoot = GambitStage.Group(parent, "Vision lights", Vector3.zero);
            return memoryLightsRoot;
        }

        // The vision breathes: a wave runs round the rune ring, light runs along each thread to the seal and the pillars
        // over the seven flicker; when one of them falls, their thread and pillar go out.
        void AnimateVision(float t)
        {
            if (glowBlock == null) return;
            Color runeGlow = GambitStage.Hex("#f0a850");
            for (int i = 0; i < ringRunes.Count; i++)
            {
                float phase = Mathf.Repeat(i / (float)ringRunes.Count - t * .18f, 1f);
                float wave = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(phase * Mathf.PI * 2f)), 12f);
                glowBlock.SetColor("_EmissionColor", runeGlow * (.35f + 1.8f * wave));
                ringRunes[i].SetPropertyBlock(glowBlock);
                ringRunes[i].transform.localScale = new Vector3(.16f, .03f + .05f * wave, .07f);
            }
            for (int i = 0; i < 7; i++)
            {
                float collapse = Ease(17.7f + (i == 0 ? 6.3f : .77f * i), 18.3f + (i == 0 ? 6.3f : .77f * i), t);
                float alive = 1f - collapse;
                Color tone = i == 0 ? GambitStage.Hex("#ffb35a") : runeGlow;
                for (int k = 0; k < threads[i].Count; k++)
                {
                    float phase = Mathf.Repeat(k / (float)threads[i].Count - t * .55f + i * .13f, 1f);
                    float pulse = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(phase - .5f) * 4f);
                    glowBlock.SetColor("_EmissionColor", tone * (.15f + 1.6f * pulse) * alive);
                    threads[i][k].SetPropertyBlock(glowBlock);
                    threads[i][k].enabled = alive > .02f;
                }
                if (pillars[i])
                {
                    float flicker = .75f + .25f * Mathf.PerlinNoise(i * 3.7f, t * 2.3f);
                    pillars[i].localScale = new Vector3(.04f * flicker, 2.6f * alive, .04f * flicker);
                    Vector3 p = pillars[i].localPosition;
                    pillars[i].localPosition = new Vector3(p.x, .4f + 1.3f * alive, p.z);
                    pillars[i].gameObject.SetActive(alive > .02f);
                }
            }
        }

        void ReleaseBaked()
        {
            if (lensMaterial) Destroy(lensMaterial);
            foreach (Mesh mesh in baked) if (mesh) Destroy(mesh);
            baked.Clear();
            foreach (Material material in paintOf.Values) if (material) Destroy(material);
            paintOf.Clear();
        }
    }
}
