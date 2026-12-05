using System.Collections.Generic;
using UnityEngine;

namespace Horse.Gameplay.Descent
{
    /// <summary>What happens to the Eye at the end of the campaign.</summary>
    public enum EyeEnding { None, Watch, Shatter, Cage, Triumph }

    /// <summary>
    /// The shaft the heroes sink through on the way to the Eye. Replaces the Horse sky (SkyBackdropView stays
    /// in the project and is still used by Ride): four parallax layers of wall slide upward, dust and sparks rise,
    /// each chapter adds its own props, and far below a glowing Eye grows, blinks faster and turns to the hero.
    /// Opaque vertex-coloured geometry only, no real-time lights or shadows: one draw call per wall segment.
    /// Origin is the middle of the board; rows run along +Z.
    /// </summary>
    public sealed class DungeonDescentBackdrop : MonoBehaviour
    {
        static readonly int FogColorId = Shader.PropertyToID("_DescentFogColor");
        static readonly int FogRangeId = Shader.PropertyToID("_DescentFogRange");
        static readonly int EyeColorId = Shader.PropertyToID("_DescentEyeColor");
        static readonly int KeyColorId = Shader.PropertyToID("_DescentKeyColor");

        const float SegmentHeight = 7f, Top = 14f, Bottom = -50f;
        const float TransitionSeconds = 2.6f;

        sealed class Layer
        {
            public readonly List<Transform> segments = new();
            public float speed, offset;
            public int kind; // 0 near sides, 1 mid sides, 2 far sides, 3 back wall
        }

        sealed class Mote
        {
            public Transform transform;
            public float speed, phase, size;
        }

        readonly List<Layer> layers = new();
        readonly List<Mote> motes = new();
        readonly List<Mesh> meshes = new();      // eye, rings and motes: live as long as the backdrop
        readonly List<Mesh> wallMeshes = new();  // rebuilt with every chapter
        readonly Transform[] rings = new Transform[7];
        Material material;
        Camera view;
        Transform layerRoot, eye, eyeBall, iris, pupil;
        DescentLevel from, to;
        DescentChapter chapter;
        float blend = 1f, transition = -1f, clock, blinkTimer, blinkPhase = -1f, flare;
        float extraSpeed, eyeScale = 1f;
        Vector3? lookTarget;
        bool rebuiltMidway;

        /// <summary>Current depth for the HUD, animated during a descent.</summary>
        public float DepthMeters { get; private set; }
        public DescentChapter Chapter => chapter;
        public bool IsDescending => transition >= 0f;
        /// <summary>0..1 strength of the fall effect, for camera shake and HUD.</summary>
        public float FallStrength { get; private set; }
        public DescentLevel Level => DescentDepth.Get(chapter);

        public static DungeonDescentBackdrop Create(Transform parent, Camera camera, DescentChapter chapter)
        {
            var go = new GameObject("DungeonDescentBackdrop");
            go.transform.SetParent(parent, false);
            var backdrop = go.AddComponent<DungeonDescentBackdrop>();
            backdrop.Build(camera, chapter);
            return backdrop;
        }

        void Build(Camera camera, DescentChapter start)
        {
            view = camera;
            Shader shader = Shader.Find("Gambit/Descent Unlit");
            var kit = DescentKit.Load();
            if (kit && kit.descentShader) shader = kit.descentShader;
            material = new Material(shader) { name = "Descent (runtime)", enableInstancing = false };
            // Hand-painted stone on the shaft walls (the fx pieces keep their own material without paint).
            var paint = Resources.Load<Texture2D>("GambitPaint/StonePaint");
            if (paint) Shader.SetGlobalTexture("_GambitPaintTex", paint);
            material.SetFloat("_PaintStrength", .85f);
            chapter = start;
            from = to = DescentDepth.Get(start);
            DepthMeters = from.DepthMeters;
            layerRoot = new GameObject("Shaft layers").transform;
            layerRoot.SetParent(transform, false);
            for (int kind = 0; kind < 4; kind++)
                layers.Add(new Layer { kind = kind, speed = kind switch { 0 => .55f, 1 => .36f, 2 => .22f, _ => .13f } });
            RebuildLayers(from);
            BuildMotes();
            BuildEye();
            ApplyGlobals(0f);
        }

        /// <summary>Jump straight to a chapter, or fall to it through the layers over 2.6 s.</summary>
        public void SetChapter(DescentChapter next, bool animate)
        {
            if (next == chapter && transition < 0f) return;
            if (!animate)
            {
                chapter = next;
                from = to = DescentDepth.Get(next);
                blend = 1f;
                transition = -1f;
                DepthMeters = to.DepthMeters;
                RebuildLayers(to);
                RebuildEyeRings();
                return;
            }
            from = Current();
            to = DescentDepth.Get(next);
            chapter = next;
            blend = 0f;
            transition = 0f;
            rebuiltMidway = false;
        }

        /// <summary>Extra fall speed, for the intro and the boss entrance. 0 is the calm drift.</summary>
        public void SetFallBoost(float boost) => extraSpeed = Mathf.Max(0f, boost);

        /// <summary>The Eye turns to look at this world point (the active hero). Null lets it wander.</summary>
        public void LookAt(Vector3? worldPoint) => lookTarget = worldPoint;

        /// <summary>The Eye has predicted a move: it flares and narrows its pupil.</summary>
        public void Predict() => flare = 1f;

        /// <summary>Forces a blink now.</summary>
        public void Blink() => blinkPhase = 0f;

        public Transform EyeTransform => eye;

        DescentLevel Current() => blend >= 1f ? to : from;

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            clock += dt;
            float fall = 0f;
            if (transition >= 0f)
            {
                transition += dt / TransitionSeconds;
                float t = Mathf.Clamp01(transition);
                fall = Mathf.Sin(Mathf.PI * t);
                fall *= fall;
                blend = Mathf.SmoothStep(0f, 1f, t);
                DepthMeters = Mathf.Lerp(from.DepthMeters, to.DepthMeters, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .9f, t)));
                if (!rebuiltMidway && t >= .5f)
                {
                    rebuiltMidway = true;
                    RebuildLayers(to);
                    RebuildEyeRings();
                }
                if (t >= 1f)
                {
                    transition = -1f;
                    blend = 1f;
                    from = to;
                    DepthMeters = to.DepthMeters;
                }
            }
            FallStrength = Mathf.Max(fall, Mathf.Clamp01(extraSpeed / 8f));
            float speedScale = 1f + 11f * fall + extraSpeed + endingSpeed;

            foreach (Layer layer in layers)
            {
                layer.offset += layer.speed * speedScale * dt;
                float span = layer.segments.Count * SegmentHeight;
                for (int i = 0; i < layer.segments.Count; i++)
                {
                    float y = Bottom + Mathf.Repeat(i * SegmentHeight + layer.offset, span);
                    Transform segment = layer.segments[i];
                    Vector3 p = segment.localPosition;
                    segment.localPosition = new Vector3(p.x, y, p.z);
                }
            }
            AnimateMotes(dt, speedScale, fall);
            AnimateEye(dt);
            AnimateTorches();
            ApplyGlobals(dt);
        }

        void ApplyGlobals(float dt)
        {
            float k = blend;
            Color fog = Color.Lerp(from.Fog, to.Fog, k);
            float near = Mathf.Lerp(from.FogNear, to.FogNear, k), far = Mathf.Lerp(from.FogFar, to.FogFar, k);
            // Falling through the layers thickens the fog: the shaft blurs past.
            near *= 1f - .35f * FallStrength;
            far *= 1f - .25f * FallStrength;
            float heartbeat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(clock * 2.4f)), 6f) * Mathf.Lerp(.15f, .6f, k * to.EyeSize);
            float pulse = Mathf.Clamp01(Mathf.Max(flare, heartbeat) + .2f * FallStrength);
            Shader.SetGlobalColor(FogColorId, fog);
            Shader.SetGlobalVector(FogRangeId, new Vector4(near, far, Mathf.Lerp(from.HeightFog, to.HeightFog, k), pulse));
            Shader.SetGlobalColor(EyeColorId, Color.Lerp(from.Eye, to.Eye, k) * (.6f + .8f * pulse));
            Shader.SetGlobalColor(KeyColorId, Color.Lerp(from.Key, to.Key, k));
            if (view) view.backgroundColor = fog;
        }

        // ---------------------------------------------------------------- walls

        // Warm sandstone, not the green-grey of the board: the shaft reads brown and torch-lit all the way down.
        static readonly Color WarmStone = new(.42f, .33f, .26f);
        static readonly Color WarmStoneLight = new(.56f, .44f, .34f);

        // ---------------------------------------------------------------- torchlight

        const float TorchY = 3.9f, TorchFirst = -14f + 4f, TorchStep = 16f;
        static readonly Color TorchWarm = new(1f, .52f, .2f);
        readonly List<Vector3> pendingHalos = new();
        readonly List<(SpriteRenderer halo, float seed, float size)> halos = new();
        readonly List<(SpriteRenderer flame, float seed)> flames = new();
        static Sprite haloSprite, flameSprite;
        static Material haloMaterial;

        /// <summary>The stone around each torch catches its warm light; between torches the wall falls back to dark.</summary>
        static Color TorchLit(Color c, float y, float z, int index)
        {
            float pool = 0f;
            for (float tz = TorchFirst + (index % 2) * 8f; tz < 46f; tz += TorchStep)
            {
                float dy = (y - TorchY) / 2.4f, dz = (z - tz) / 3.4f;
                pool += Mathf.Exp(-(dy * dy + dz * dz));
            }
            pool = Mathf.Clamp01(pool);
            Color dark = DescentMesh.Shade(c, .72f);
            return new Color(
                Mathf.Lerp(dark.r, c.r * (1f + 1.1f * TorchWarm.r), pool),
                Mathf.Lerp(dark.g, c.g * (1f + 1.1f * TorchWarm.g), pool),
                Mathf.Lerp(dark.b, c.b * (1f + 1.1f * TorchWarm.b), pool), c.a);
        }

        static Sprite HaloSprite()
        {
            if (haloSprite) return haloSprite;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Torch halo" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2f - 1f, dy = (y + .5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a * a * a));
                }
            tex.SetPixels32(px);
            tex.Apply();
            haloSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), n);
            Shader sprites = Shader.Find("Sprites/Default");
            if (sprites) haloMaterial = new Material(sprites) { name = "Torch halo (runtime)" };
            return haloSprite;
        }

        /// <summary>A teardrop of fire: white-gold core, orange body, red tips, soft edges.</summary>
        static Sprite FlameSprite()
        {
            if (flameSprite) return flameSprite;
            const int w = 32, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Torch flame" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = (y + .5f) / h, u = (x + .5f) / w * 2f - 1f;
                    // Round at the bottom, pointed at the top.
                    float width = Mathf.Sin(Mathf.PI * Mathf.Pow(v, .6f)) * Mathf.Lerp(1f, .25f, v);
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(u) / Mathf.Max(.01f, width));
                    float a = Mathf.SmoothStep(0f, 1f, edge) * Mathf.SmoothStep(0f, .15f, v);
                    float heat = edge * (1f - v);
                    Color c = Color.Lerp(new Color(.9f, .2f, .04f), new Color(1f, .62f, .18f), Mathf.Clamp01(heat * 2f));
                    c = Color.Lerp(c, new Color(1f, .95f, .75f), Mathf.Clamp01(heat * 2.2f - 1f));
                    px[y * w + x] = new Color(c.r, c.g, c.b, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            flameSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .1f), h);
            return flameSprite;
        }

        void AddHalos(Transform segment)
        {
            Sprite sprite = HaloSprite();
            Sprite fire = FlameSprite();
            foreach (Vector3 at in pendingHalos)
            {
                var go = new GameObject("Torch glow");
                go.transform.SetParent(segment, false);
                go.transform.localPosition = at;
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                if (haloMaterial) sr.sharedMaterial = haloMaterial;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float size = Random.Range(3.4f, 4.2f);
                float seed = Random.value * 100f;
                halos.Add((sr, seed, size));
                var flameGo = new GameObject("Torch flame");
                flameGo.transform.SetParent(segment, false);
                flameGo.transform.localPosition = at + new Vector3(0f, -.25f, 0f);
                var fr = flameGo.AddComponent<SpriteRenderer>();
                fr.sprite = fire;
                if (haloMaterial) fr.sharedMaterial = haloMaterial;
                fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fr.sortingOrder = 1;
                flames.Add((fr, seed));
            }
            pendingHalos.Clear();
        }

        /// <summary>Every torch flickers on its own; far down the shaft its glow sinks into the fog.</summary>
        void AnimateTorches()
        {
            Vector3 cam = view ? view.transform.position : Vector3.zero;
            Quaternion facing = view ? view.transform.rotation : Quaternion.identity;
            foreach (var (halo, seed, size) in halos)
            {
                if (!halo) continue;
                float flicker = .75f + .25f * Mathf.PerlinNoise(clock * 6f, seed) + .1f * Mathf.Sin(clock * 23f + seed);
                float fade = view ? Mathf.Clamp01(1f - (Vector3.Distance(halo.transform.position, cam) - 8f) / 30f) : 1f;
                halo.color = new Color(TorchWarm.r, TorchWarm.g, TorchWarm.b, .5f * flicker * fade);
                halo.transform.localScale = Vector3.one * size * (.92f + .12f * flicker);
                halo.transform.rotation = facing;
            }
            foreach (var (flame, seed) in flames)
            {
                if (!flame) continue;
                // The flame licks: it stretches, narrows and sways, never twice the same.
                float n = Mathf.PerlinNoise(clock * 7f, seed), m = Mathf.PerlinNoise(seed, clock * 9f);
                float fade = view ? Mathf.Clamp01(1f - (Vector3.Distance(flame.transform.position, cam) - 12f) / 34f) : 1f;
                flame.color = new Color(1f, 1f, 1f, fade);
                flame.transform.localScale = new Vector3(.42f * (.85f + .3f * m), .8f * (.8f + .45f * n), 1f);
                Vector3 toCam = view ? flame.transform.position - cam : Vector3.forward;
                flame.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up) * Quaternion.Euler(0f, 0f, 9f * (m - .5f));
            }
        }

        void RebuildLayers(DescentLevel level)
        {
            halos.Clear();
            flames.Clear();
            pendingHalos.Clear();
            foreach (Layer layer in layers)
            {
                foreach (Transform segment in layer.segments) Destroy(segment.gameObject);
                layer.segments.Clear();
            }
            foreach (Mesh mesh in wallMeshes) Destroy(mesh);
            wallMeshes.Clear();
            var builder = new DescentMesh();
            int count = Mathf.CeilToInt((Top - Bottom) / SegmentHeight) + 1;
            foreach (Layer layer in layers)
            {
                for (int i = 0; i < count; i++)
                {
                    builder.Clear();
                    var random = new System.Random(1000 * layer.kind + i * 7919 + (int)level.Chapter * 31);
                    if (layer.kind == 3) BackWall(builder, level, random, i);
                    else
                    {
                        SideWall(builder, level, random, -1, layer.kind, i);
                        SideWall(builder, level, random, 1, layer.kind, i);
                    }
                    Mesh mesh = builder.Build($"Shaft L{layer.kind} S{i}");
                    wallMeshes.Add(mesh);
                    var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(layerRoot, false);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    layer.segments.Add(go.transform);
                    AddHalos(go.transform);
                }
            }
        }

        static float Range(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        void SideWall(DescentMesh b, DescentLevel level, System.Random r, int side, int depthLayer, int index)
        {
            float x = side * (level.ShaftHalfWidth + depthLayer * (depthLayer == 1 ? 5f : 5.5f));
            float shade = 1f - .22f * depthLayer;
            // The same stonework as the walls of the board (Story/StoryWalls): dressed ashlar in running bond, a
            // Greek-key frieze and a cornice on every storey, pilasters between bays, in the board's grey stone.
            Color stone = DescentMesh.Shade(Color.Lerp(level.Stone, WarmStone, .5f), shade);
            Color mortar = DescentMesh.Shade(stone, .45f);
            Color light = DescentMesh.Shade(Color.Lerp(stone, WarmStoneLight, .55f), 1.05f);
            const float zFrom = -14f, zTo = 46f, depth = .9f;
            float face = x + side * depth * .5f;
            // Mortar bed behind the blocks.
            b.Box(new Vector3(x + side * (depth + .05f), SegmentHeight * .5f, (zFrom + zTo) * .5f), new Vector3(.2f, SegmentHeight, zTo - zFrom), mortar);

            const float course = .95f, plinthTop = .1f, friezeBottom = 5.75f;
            int row = 0;
            for (float y = plinthTop; y + course <= friezeBottom + .01f; y += course, row++)
            {
                float z = zFrom - (row % 2 == 0 ? 0f : 1f);
                while (z < zTo)
                {
                    float len = Range(r, 1.7f, 2.3f);
                    Color c = DescentMesh.Shade(stone, Range(r, .86f, 1.1f));
                    if (depthLayer == 0) c = TorchLit(c, y + course * .5f, z + len * .5f, index);
                    float jut = depthLayer == 0 ? Range(r, -.04f, .04f) : 0f;
                    b.Box(new Vector3(face + side * jut, y + course * .5f, z + len * .5f), new Vector3(depth, course - .07f, len - .07f), c);
                    z += len;
                }
            }

            // Frieze: a dark band with the Greek key inlaid in pale stone (near wall only; the far ones get the band).
            float fy = friezeBottom + .05f;
            b.Box(new Vector3(face - side * .02f, fy + .45f, (zFrom + zTo) * .5f), new Vector3(depth + .04f, .9f, zTo - zFrom), DescentMesh.Shade(stone, .6f));
            if (depthLayer == 0) KeyFrieze(b, face - side * (depth * .5f + .03f), fy + .1f, zFrom, zTo, light);
            // Cornice and plinth, like the board's.
            b.Box(new Vector3(face - side * .12f, SegmentHeight - .5f, (zFrom + zTo) * .5f), new Vector3(depth + .3f, .22f, zTo - zFrom), light);
            b.Box(new Vector3(face - side * .08f, SegmentHeight - .2f, (zFrom + zTo) * .5f), new Vector3(depth + .18f, .38f, zTo - zFrom), DescentMesh.Shade(stone, .8f));
            // Pilasters every bay.
            if (depthLayer < 2)
                for (float z = zFrom + 4f; z < zTo; z += 8f)
                    b.Box(new Vector3(face - side * .25f, (friezeBottom + plinthTop) * .5f, z), new Vector3(depth + .1f, friezeBottom - plinthTop, .7f), DescentMesh.Shade(light, .92f));
            // A torch on every other pilaster of the near wall, warm in every chapter.
            if (depthLayer == 0)
                for (float z = zFrom + 4f + (index % 2) * 8f; z < zTo; z += 16f)
                {
                    FireTorch(b, new Vector3(face - side * (depth * .5f + .3f), 3.4f, z), side);
                    pendingHalos.Add(new Vector3(face - side * (depth * .5f + .5f), 3.4f + .5f, z));
                }
            // Faint amber runes cut into some blocks, as before.
            for (int i = 0; i < 5; i++)
            {
                if (r.NextDouble() > .5f) continue;
                b.Box(new Vector3(face - side * (depth * .5f + .02f), Range(r, .6f, friezeBottom - .4f), Range(r, zFrom, zTo)),
                    new Vector3(.06f, .07f, Range(r, .6f, 1.6f)), DescentMesh.Glow(RuneEmber, .7f));
            }

            DescentProps props = level.Props;
            if ((props & DescentProps.Chains) != 0 && depthLayer < 2 && r.NextDouble() < .7f)
                Chain(b, new Vector3(x - side * Range(r, .8f, 1.6f), SegmentHeight, Range(r, -2f, 24f)), Range(r, 3f, 6.5f), level);
            if ((props & DescentProps.Roots) != 0 && r.NextDouble() < .65f)
                Root(b, new Vector3(x - side * .3f, Range(r, 1f, SegmentHeight), Range(r, -4f, 30f)), side, r, level);
            if ((props & DescentProps.BlueTorches) != 0 && depthLayer == 0 && r.NextDouble() < .75f)
                Torch(b, new Vector3(x - side * .5f, Range(r, 2f, 5f), Range(r, 0f, 26f)), side, Horse.Gameplay.Story.NordPalette.WinterholdIce);
            if ((props & DescentProps.Doors) != 0 && depthLayer < 2 && r.NextDouble() < .6f)
                Door(b, new Vector3(x - side * .1f, .2f, Range(r, 2f, 30f)), side, level, r);
            if ((props & DescentProps.Mirrors) != 0 && depthLayer < 2 && r.NextDouble() < .55f)
                Mirror(b, new Vector3(x - side * .2f, 1.2f, Range(r, 0f, 28f)), side, level);
            if ((props & DescentProps.Bones) != 0 && r.NextDouble() < .8f)
                Bones(b, new Vector3(x - side * .9f, SegmentHeight - .05f, Range(r, -2f, 28f)), r, level);
        }

        // Greek key, one unit of 6 x 5 cells; row 0 is the running rail (same pattern as Story/StoryWalls).
        static readonly string[] KeyRows = { "######", "#.###.", "#.#.#.", "#...#.", "#####." };

        static void KeyFrieze(DescentMesh b, float x, float y, float zFrom, float zTo, Color color)
        {
            const float cell = .14f;
            float unit = cell * 6f;
            for (float z = zFrom; z + unit <= zTo; z += unit)
                for (int row = 0; row < KeyRows.Length; row++)
                {
                    string pattern = KeyRows[row];
                    float cy = y + (KeyRows.Length - 1 - row) * cell + cell * .5f;
                    // One box per run of '#', so a unit costs nine boxes, not nineteen.
                    for (int c = 0; c < pattern.Length;)
                    {
                        if (pattern[c] != '#') { c++; continue; }
                        int start = c;
                        while (c < pattern.Length && pattern[c] == '#') c++;
                        float len = (c - start) * cell;
                        b.Box(new Vector3(x, cy, z + start * cell + len * .5f), new Vector3(.05f, cell * .82f, len - cell * .18f), color);
                    }
                }
        }

        void BackWall(DescentMesh b, DescentLevel level, System.Random r, int index)
        {
            const float z = 38f;
            // One continuous wall of dressed stone, in the side walls' colour, faintly self-lit so the fog at the far
            // end of the shaft greys it instead of swallowing it into a black hole.
            Color stone = DescentMesh.Shade(Color.Lerp(level.Stone, WarmStone, .5f), .85f);
            b.Box(new Vector3(0f, SegmentHeight * .5f, z + .6f), new Vector3(70f, SegmentHeight, 1f), DescentMesh.Shade(stone, .5f));
            const float course = 1.1f;
            int row = 0;
            for (float y = 0f; y + course <= SegmentHeight + .01f; y += course, row++)
                for (float x = -35f - (row % 2) * 1.2f; x < 35f;)
                {
                    float len = Range(r, 2f, 2.8f);
                    Color c = DescentMesh.Shade(stone, Range(r, .85f, 1.1f));
                    c.a = .22f;
                    b.Box(new Vector3(x + len * .5f, y + course * .5f, z), new Vector3(len - .1f, course - .1f, .8f), c);
                    x += len;
                }
            DescentProps props = level.Props;
            // Gallery fresco: seven figures and one enormous eye above them.
            if ((props & DescentProps.Frescoes) != 0 && index % 2 == 0)
                Fresco(b, new Vector3(Range(r, -14f, 14f), 1.2f, z - 1.1f), level);
            if ((props & DescentProps.Doors) != 0 && index % 3 == 1)
                for (int i = 0; i < 7; i++)
                    Door(b, new Vector3(-15f + i * 5f, .3f, z - 1f), 0, level, r);
            if ((props & DescentProps.BlueTorches) != 0)
                for (int i = 0; i < 3; i++)
                    Torch(b, new Vector3(Range(r, -24f, 24f), Range(r, 2f, 5f), z - 1.2f), 0, Horse.Gameplay.Story.NordPalette.WinterholdIce);
        }

        // Runes and chain weights smoulder like coals; pale rune colour at half glow read as white sticks.
        static readonly Color RuneEmber = new(.62f, .32f, .12f);

        static void Chain(DescentMesh b, Vector3 top, float length, DescentLevel level)
        {
            Color iron = DescentMesh.Shade(new Color(.42f, .44f, .46f), .9f);
            int links = Mathf.Max(3, Mathf.RoundToInt(length / .32f));
            for (int i = 0; i < links; i++)
            {
                Quaternion turn = Quaternion.Euler(0, i % 2 == 0 ? 0 : 90, 0);
                b.Box(top + Vector3.down * (i * .32f), new Vector3(.18f, .3f, .05f), iron, turn);
            }
            b.Box(top + Vector3.down * (links * .32f + .1f), new Vector3(.22f, .22f, .22f), DescentMesh.Glow(RuneEmber, .8f));
        }

        static void Root(DescentMesh b, Vector3 start, int side, System.Random r, DescentLevel level)
        {
            Color bark = DescentMesh.Shade(new Color(.33f, .27f, .2f), 1f);
            Vector3 p = start;
            float radius = Range(r, .12f, .22f);
            for (int i = 0; i < 7; i++)
            {
                Vector3 next = p + new Vector3(-side * Range(r, .1f, .5f), -Range(r, .5f, 1.1f), Range(r, -.6f, .6f));
                b.Rod(p, next, radius, bark);
                p = next;
                radius *= .82f;
            }
            // Roots feed on memories here: faint mint sap at the tips.
            b.Ball(p, Vector3.one * .16f, DescentMesh.Glow(Horse.Gameplay.Story.NordPalette.WinterholdIce, .8f));
        }

        static void Torch(DescentMesh b, Vector3 at, int side, Color flame)
        {
            Color iron = new(.25f, .25f, .27f, 0);
            Vector3 outward = side == 0 ? Vector3.back : Vector3.left * side;
            b.Box(at, new Vector3(.18f, .5f, .18f), iron);
            b.Box(at + outward * .25f + Vector3.up * .25f, new Vector3(.36f, .12f, .36f), iron);
            b.Ball(at + outward * .25f + Vector3.up * .55f, new Vector3(.34f, .6f, .34f), DescentMesh.Glow(flame));
            b.Ball(at + outward * .25f + Vector3.up * .5f, new Vector3(.2f, .32f, .2f), DescentMesh.Glow(Color.white * .95f));
        }

        // A warm torch: the glow is brightened about twice by the shader, so the colours stay deep orange here.
        static void FireTorch(DescentMesh b, Vector3 at, int side)
        {
            Color iron = new(.22f, .22f, .24f, 0);
            Vector3 outward = Vector3.left * side;
            b.Box(at, new Vector3(.14f, .42f, .14f), iron);
            b.Box(at + outward * .2f + Vector3.up * .22f, new Vector3(.26f, .1f, .26f), iron);
            // The flame itself is a flickering sprite (see AnimateTorches); here only its glowing coals.
            b.Ball(at + outward * .2f + Vector3.up * .3f, new Vector3(.16f, .1f, .16f), DescentMesh.Glow(new Color(.6f, .22f, .05f)));
            // Warm light on the stone behind the flame.
            b.Box(at - outward * .06f + Vector3.up * .5f, new Vector3(.02f, 1.3f, 1.1f), DescentMesh.Glow(new Color(.16f, .08f, .03f), .35f));
        }

        static void Door(DescentMesh b, Vector3 at, int side, DescentLevel level, System.Random r)
        {
            Quaternion face = side == 0 ? Quaternion.identity : Quaternion.Euler(0, 90 * side, 0);
            Color frame = DescentMesh.Shade(level.Stone, 1.25f);
            b.Box(at + face * new Vector3(-1f, 1.6f, 0), new Vector3(.4f, 3.2f, .5f), frame, face);
            b.Box(at + face * new Vector3(1f, 1.6f, 0), new Vector3(.4f, 3.2f, .5f), frame, face);
            b.Box(at + face * new Vector3(0, 3.35f, 0), new Vector3(2.5f, .45f, .5f), frame, face);
            b.Box(at + face * new Vector3(0, 1.55f, .05f), new Vector3(1.6f, 3.1f, .2f), new Color(.06f, .05f, .08f, 0), face);
            // Light leaks around the door: each one shows a different vision.
            b.Box(at + face * new Vector3(0, .02f, -.15f), new Vector3(1.5f, .06f, .1f), DescentMesh.Glow(level.Rune), face);
            b.Ball(at + face * new Vector3(0, 2.7f, -.12f), new Vector3(.22f, .22f, .1f), DescentMesh.Glow(level.Rune), face);
        }

        static void Mirror(DescentMesh b, Vector3 at, int side, DescentLevel level)
        {
            Quaternion face = Quaternion.Euler(0, 90 * side, 0);
            b.Box(at + Vector3.up * 1.4f, new Vector3(1.4f, 3f, .2f), new Color(.3f, .26f, .2f, 0), face);
            b.Box(at + Vector3.up * 1.4f + face * new Vector3(0, 0, -.08f), new Vector3(1.1f, 2.6f, .08f),
                DescentMesh.Glow(new Color(.3f, .2f, .13f), .3f), face); // old bronze, catching the torchlight
        }

        static void Bones(DescentMesh b, Vector3 at, System.Random r, DescentLevel level)
        {
            Color bone = new(.78f, .74f, .64f, .1f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = at + new Vector3(Range(r, -.4f, .4f), .05f, Range(r, -1.2f, 1.2f));
                b.Add(DescentMesh.Capsule, p, Quaternion.Euler(90, Range(r, 0, 180), 0), new Vector3(.08f, .3f, .08f), bone);
            }
            b.Ball(at + new Vector3(0, .16f, 0), new Vector3(.3f, .28f, .32f), bone);
            // The skull's eye sockets still glow faintly: every bed here holds a hero.
            b.Ball(at + new Vector3(-.07f, .2f, -.14f), Vector3.one * .06f, DescentMesh.Glow(level.Rune, .7f));
            b.Ball(at + new Vector3(.07f, .2f, -.14f), Vector3.one * .06f, DescentMesh.Glow(level.Rune, .7f));
        }

        static void Fresco(DescentMesh b, Vector3 at, DescentLevel level)
        {
            // A relief cut into the stone, not a painted poster: dark slab, raised figures, an ember-lit eye.
            Color slab = DescentMesh.Shade(Color.Lerp(level.Stone, WarmStone, .5f), .55f);
            b.Box(at + new Vector3(0, 2.6f, .2f), new Vector3(12f, 5.4f, .3f), slab);
            b.Box(at + new Vector3(0, 2.6f, .12f), new Vector3(11.4f, 4.8f, .1f), DescentMesh.Shade(slab, .75f));
            Color paint = DescentMesh.Shade(WarmStoneLight, 1.45f);
            for (int i = 0; i < 7; i++)
            {
                Vector3 p = at + new Vector3(-4.5f + i * 1.5f, 1.1f, 0);
                b.Add(DescentMesh.Capsule, p, Quaternion.identity, new Vector3(.45f, .7f, .1f), paint);
                b.Ball(p + Vector3.up * .95f, new Vector3(.36f, .36f, .1f), paint);
            }
            b.Ball(at + new Vector3(0, 4f, 0), new Vector3(3.6f, 1.3f, .1f), DescentMesh.Shade(slab, 1.35f));
            b.Ball(at + new Vector3(0, 4f, -.04f), new Vector3(3.2f, 1.05f, .1f), DescentMesh.Glow(new Color(.32f, .1f, .03f), .45f));
            b.Ball(at + new Vector3(0, 4f, -.07f), new Vector3(1.1f, 1.1f, .1f), DescentMesh.Glow(level.Eye * .8f, .8f));
            b.Box(at + new Vector3(0, 4f, -.1f), new Vector3(.18f, .9f, .1f), new Color(.02f, .01f, .02f, 0));
        }

        // ---------------------------------------------------------------- dust and sparks

        void BuildMotes()
        {
            var b = new DescentMesh();
            // Deep orange: the shader doubles glow, so brighter values burn out to white sticks.
            b.Box(Vector3.zero, Vector3.one, DescentMesh.Glow(new Color(.7f, .28f, .06f)));
            Mesh mesh = b.Build("Mote");
            meshes.Add(mesh);
            var root = new GameObject("Rising motes").transform;
            root.SetParent(transform, false);
            var random = new System.Random(7);
            for (int i = 0; i < 64; i++)
            {
                var go = new GameObject("Mote", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                // Sparks share one material per colour band so the glow follows the chapter.
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                float size = Range(random, .03f, .085f);
                go.transform.localPosition = new Vector3(Range(random, -9f, 9f), Range(random, -18f, 12f), Range(random, -3f, 30f));
                motes.Add(new Mote { transform = go.transform, speed = Range(random, .5f, 1.8f), phase = Range(random, 0f, 6.28f), size = size });
            }
        }

        void AnimateMotes(float dt, float speedScale, float fall)
        {
            float half = Mathf.Lerp(from.ShaftHalfWidth, to.ShaftHalfWidth, blend) + 2f;
            foreach (Mote mote in motes)
            {
                Vector3 p = mote.transform.localPosition;
                p.y += mote.speed * dt * (1f + 5f * fall + extraSpeed + endingSpeed);
                p.x += Mathf.Sin(clock * 1.3f + mote.phase) * dt * .25f;
                if (p.y > Top) p.y = Bottom * .4f;
                if (p.y < Bottom * .4f) p.y = Top;
                p.x = Mathf.Clamp(p.x, -half, half);
                mote.transform.localPosition = p;
                float stretch = 1f + 2.5f * Mathf.Max(fall, Mathf.Clamp01(Mathf.Max(extraSpeed, Mathf.Abs(endingSpeed)) / 6f));
                mote.transform.localScale = new Vector3(mote.size, mote.size * stretch, mote.size);
            }
        }

        // ---------------------------------------------------------------- the Eye

        // Same look as the gameplay Eye on the board (Story/Eye/GambitEyeView): a burning lens with a black slit,
        // seven blackened-iron rings with copper edges tumbling around it, and embers blown off to the side.
        static readonly Color EyeCoal = new(.060f, .064f, .070f, 0f);
        static readonly Color EyeCopper = new(.72f, .26f, .08f);
        const float LensWidth = 6.2f, LensHeight = 4.9f;

        sealed class Ember
        {
            public Transform transform;
            public Vector3 start, velocity;
            public float age, life, size;
        }

        readonly List<Ember> embers = new();
        Transform emberRoot;
        readonly float[] ringTilt = new float[7];
        System.Random emberRandom;

        void BuildEye()
        {
            eye = new GameObject("The Eye").transform;
            eye.SetParent(transform, false);
            eye.localPosition = new Vector3(0f, -17f, 36f);

            eyeBall = new GameObject("Eyeball").transform;
            eyeBall.SetParent(eye, false);
            var b = new DescentMesh();
            // The lens: a dark almond rimmed with dull red fire, filled with streaks of flame drawn in towards the
            // centre, as if the fire itself were the eye.
            b.Ball(Vector3.zero, new Vector3(LensWidth * 1.04f, LensHeight * 1.04f, 1.0f), EyeCoal);
            b.Ball(new Vector3(0, 0, -.22f), new Vector3(LensWidth, LensHeight, 1.1f), DescentMesh.Glow(new Color(.45f, .04f, .01f), .8f));
            b.Ball(new Vector3(0, 0, -.42f), new Vector3(LensWidth * .8f, LensHeight * .84f, 1.0f), DescentMesh.Glow(new Color(.7f, .12f, .015f)));
            var streaks = new System.Random(4242);
            for (int i = 0; i < 96; i++)
            {
                float a = (i + Range(streaks, -.4f, .4f)) * Mathf.PI * 2f / 96f;
                float ex = Mathf.Cos(a) / (LensWidth * .4f), ey = Mathf.Sin(a) / (LensHeight * .42f);
                float rim = 1f / Mathf.Sqrt(ex * ex + ey * ey);
                float r0 = Range(streaks, 1.2f, 1.45f), r1 = rim * Range(streaks, .72f, 1f);
                float mid = (r0 + r1) * .5f;
                Color c = Color.Lerp(new Color(.6f, .07f, .01f), new Color(1f, .45f, .05f), Range(streaks, 0f, 1f));
                b.Box(new Vector3(Mathf.Cos(a) * mid, Mathf.Sin(a) * mid, -.93f - .003f * (i % 4)),
                    new Vector3(r1 - r0, Range(streaks, .05f, .12f), .02f), DescentMesh.Glow(c, Range(streaks, .75f, 1f)),
                    Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg));
            }
            AddPart("Fire lens", eyeBall, b, tint: true);

            // The core, its dark limbal ring and the slit follow the gaze together, as on the board.
            iris = new GameObject("Iris").transform;
            iris.SetParent(eyeBall, false);
            b.Clear();
            // A cat's iris, yellow at the heart and orange at its dark edge, with fine streaks swirling slowly.
            b.Ball(new Vector3(0, 0, -.92f), new Vector3(2.5f, 2.7f, .5f), DescentMesh.Glow(new Color(1f, .5f, .05f)));
            b.Ball(new Vector3(0, 0, -.98f), new Vector3(1.8f, 2.3f, .4f), DescentMesh.Glow(new Color(1f, .82f, .25f)));
            b.Ring(new Vector3(0, 0, -1.04f), Quaternion.identity, 1.3f, .12f, 40, new Color(.2f, .05f, .02f, 0f));
            AddPart("Core", iris, b, tint: true);
            swirl = new GameObject("Iris streaks").transform;
            swirl.SetParent(iris, false);
            b.Clear();
            for (int i = 0; i < 60; i++)
            {
                float a = (i + Range(streaks, -.3f, .3f)) * Mathf.PI * 2f / 60f;
                float r0 = Range(streaks, .3f, .5f), r1 = Range(streaks, .9f, 1.22f);
                float mid = (r0 + r1) * .5f;
                Color c = Color.Lerp(new Color(1f, .85f, .35f), new Color(.85f, .22f, .02f), Range(streaks, 0f, 1f));
                b.Box(new Vector3(Mathf.Cos(a) * mid, Mathf.Sin(a) * mid * 1.15f, -1.19f - .002f * (i % 3)),
                    new Vector3(r1 - r0, Range(streaks, .03f, .07f), .02f), DescentMesh.Glow(c, Range(streaks, .8f, 1f)),
                    Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg));
            }
            AddPart("Streaks", swirl, b, tint: true);

            pupil = new GameObject("Pupil").transform;
            pupil.SetParent(iris, false);
            pupil.localPosition = new Vector3(0, 0, -1.24f);
            b.Clear();
            // The slit opens on a pit: a black blade with pointed ends, edged with a thin white-hot glow.
            b.Ball(new Vector3(0, 0, .03f), new Vector3(.84f, 3.8f, .06f), DescentMesh.Glow(new Color(1f, .62f, .16f), .9f));
            b.Ball(Vector3.zero, new Vector3(.66f, 3.6f, .1f), new Color(.015f, .0f, .008f, 0));
            b.Box(Vector3.zero, new Vector3(.4f, 2.6f, .12f), new Color(.015f, .0f, .008f, 0));
            AddPart("Slit", pupil, b);

            // Seven rings, as on the board: blackened iron with a thin glowing copper edge.
            for (int i = 0; i < rings.Length; i++)
            {
                b.Clear();
                float radius = (1.58f + .103f * i) * LensWidth / 4.25f;
                b.Ring(Vector3.zero, Quaternion.identity, radius, .16f, 48 + i * 4, EyeCoal);
                b.Ring(new Vector3(0, 0, -.1f), Quaternion.identity, radius, .06f, 48 + i * 4, DescentMesh.Glow(EyeCopper, .3f));
                var ring = new GameObject("Heart ring " + (i + 1)).transform;
                ring.SetParent(eye, false);
                AddPart("Ring mesh", ring, b);
                rings[i] = ring;
                ringTilt[i] = i * 37.7f;
            }
            BuildEmbers();
            BuildCorona();
            BuildPaintedEye();
        }

        // ---------------------------------------------------------------- the painted Eye

        // The shaft shows the painted Eye of the dialogue portraits: a fire iris caged in seven copper rings,
        // rendered in Blender (Art/GambitCutscenes/GambitEye.blend) as a seamless 48-frame loop in which every ring
        // tumbles about its own diameter. Three sheets share the same ring motion: calm, "read you" and cracked, so
        // a prediction or the endings switch faces without a jump. The modelled lens and corona stay hidden; the
        // modelled rings only come back where an ending needs loose iron (cage bars, debris, the final sweep).
        const int FlipColumns = 8, FlipFrames = 48, FlipCell = 256;
        const float FlipPixelsPerUnit = 22.5f, FlipFps = 16f;
        SpriteRenderer painted;
        Sprite[] calmFrames, readFrames, crackedFrames;
        float frameClock;
        int proceduralMask = -1;

        void BuildPaintedEye()
        {
            calmFrames = Flipbook("EyeFlipbook/EyeLoop_calm", "StoryPortraits/Eye");
            if (calmFrames == null) return;
            readFrames = Flipbook("EyeFlipbook/EyeLoop_read", "StoryPortraits/Eye_Read") ?? calmFrames;
            crackedFrames = Flipbook("EyeFlipbook/EyeLoop_cracked", "StoryPortraits/Eye_Cracked") ?? calmFrames;
            var go = new GameObject("Painted Eye");
            go.transform.SetParent(eye, false);
            painted = go.AddComponent<SpriteRenderer>();
            painted.sprite = calmFrames[0];
            Shader sprites = Shader.Find("Sprites/Default");
            if (sprites) painted.sharedMaterial = new Material(sprites) { name = "Painted Eye (runtime)" };
            painted.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            painted.receiveShadows = false;
            SetProcedural(false, false);
        }

        /// <summary>The loop's frames from an 8-column sheet; without the sheet, the single painted portrait.</summary>
        static Sprite[] Flipbook(string sheetPath, string stillPath)
        {
            var sheet = Resources.Load<Texture2D>(sheetPath);
            if (sheet && sheet.width >= FlipColumns * FlipCell)
            {
                var frames = new Sprite[FlipFrames];
                for (int k = 0; k < FlipFrames; k++)
                {
                    int col = k % FlipColumns, row = k / FlipColumns;
                    var rect = new Rect(col * FlipCell, sheet.height - (row + 1) * FlipCell, FlipCell, FlipCell);
                    frames[k] = Sprite.Create(sheet, rect, new Vector2(.5f, .5f), FlipPixelsPerUnit, 0, SpriteMeshType.FullRect);
                }
                return frames;
            }
            var still = Resources.Load<Texture2D>(stillPath);
            if (!still) return null;
            return new[] { Sprite.Create(still, new Rect(0, 0, still.width, still.height), new Vector2(.5f, .5f),
                FlipPixelsPerUnit * still.width / FlipCell, 0, SpriteMeshType.FullRect) };
        }

        void SetProcedural(bool ball, bool ironRings)
        {
            int mask = (ball ? 1 : 0) | (ironRings ? 2 : 0);
            if (mask == proceduralMask) return;
            proceduralMask = mask;
            eyeBall.gameObject.SetActive(ball);
            if (corona) corona.gameObject.SetActive(ball);
            foreach (Transform ring in rings)
                if (ring) ring.gameObject.SetActive(ironRings);
        }

        void AnimatePaintedEye(float dt, Vector3 drift, Vector2 gaze, float lid)
        {
            if (!painted) return;
            float t = endingClock;
            bool iron = ending == EyeEnding.Cage || (ending == EyeEnding.Shatter && t > 6f) || (ending == EyeEnding.Triumph && t > 6.5f);
            SetProcedural(false, iron);

            float fps = FlipFps * (1f + 1.5f * flare);
            Sprite[] sheet = flare > .3f ? readFrames : calmFrames;
            Color tint = Color.white;
            float alpha = 1f, burst = 0f;
            Vector3 shake = Vector3.zero;
            switch (ending)
            {
                case EyeEnding.Watch:
                    // The rings stop one by one, the fire cools to gold, then the lid closes and it only watches.
                    fps *= 1f - Stage(0f, 3.5f, t);
                    sheet = calmFrames;
                    tint = Color.Lerp(Color.white, new Color(1f, .87f, .6f), Stage(3.5f, 7.5f, t));
                    float sleep = Stage(8.5f, 11f, t);
                    lid = Mathf.Min(lid, Mathf.Lerp(1f, .04f, sleep));
                    alpha = 1f - .45f * sleep;
                    break;
                case EyeEnding.Shatter:
                    // The rolls break off: it stutters, cracks, trembles white-hot, then bursts into loose iron.
                    fps *= t < 3f ? (Mathf.Repeat(t, .38f) < .19f ? 2.5f : 0f) : 1.8f;
                    sheet = t >= 3f ? crackedFrames : calmFrames;
                    float crack = Stage(3f, 6f, t);
                    shake = new Vector3(Mathf.Sin(t * 34f), Mathf.Cos(t * 29f), 0f) * .22f * crack;
                    tint = Color.Lerp(Color.white, new Color(1f, .95f, .85f), crack);
                    burst = Stage(6f, 6.7f, t);
                    alpha = 1f - burst;
                    break;
                case EyeEnding.Cage:
                    // The iron closes into bars around it; inside it burns angry red, still awake, then dims.
                    float turn = Stage(4f, 8f, t);
                    fps *= 1f + 1.5f * turn;
                    sheet = turn > .5f ? readFrames : calmFrames;
                    tint = Color.Lerp(Color.white, new Color(1f, .42f, .36f), turn);
                    alpha = Mathf.Lerp(1f, .45f, Stage(9f, 12f, t));
                    break;
                case EyeEnding.Triumph:
                    // It stops and stares, rises burning red with a beating heart, and its rings sweep past you.
                    fps *= 1f - Stage(0f, 2f, t);
                    sheet = readFrames;
                    float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 2.2f)), 10f);
                    tint = Color.Lerp(Color.white, new Color(1f, .4f + .15f * beat, .34f), Stage(2f, 7f, t));
                    break;
            }

            frameClock += dt * fps;
            painted.sprite = sheet[(int)frameClock % sheet.Length];
            painted.color = new Color(tint.r, tint.g, tint.b, alpha);
            Transform tr = painted.transform;
            tr.localPosition = drift + shake + new Vector3(gaze.x * 1.2f, gaze.y * 1.2f, 0f);
            float breathe = (1f + .025f * Mathf.Sin(clock * 1.7f)) * (1f + .7f * burst);
            tr.localScale = new Vector3(breathe, breathe * Mathf.Max(.04f, lid), 1f);
            tr.localRotation = Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(clock * .41f));
        }

        // ---------------------------------------------------------------- the corona of fire

        Transform corona, swirl;
        readonly List<(Transform tongue, float angle, float length, float phase)> tongues = new();

        /// <summary>Tongues of fire all around the lens, longest on top because fire rises; they lick and lean.</summary>
        void BuildCorona()
        {
            var b = new DescentMesh();
            // One tongue, pointing up: red outside, then orange, a yellow heart near the base.
            Color red = DescentMesh.Glow(new Color(.6f, .07f, .01f), .85f), orange = DescentMesh.Glow(new Color(.95f, .32f, .03f)),
                yellow = DescentMesh.Glow(new Color(1f, .7f, .2f));
            b.Ball(new Vector3(0, .3f, 0), new Vector3(.5f, .62f, .05f), red);
            b.Ball(new Vector3(.04f, .62f, 0), new Vector3(.3f, .62f, .05f), red);
            b.Ball(new Vector3(.08f, .92f, 0), new Vector3(.13f, .36f, .05f), red);
            b.Ball(new Vector3(0, .26f, -.03f), new Vector3(.32f, .46f, .05f), orange);
            b.Ball(new Vector3(.03f, .5f, -.03f), new Vector3(.17f, .4f, .05f), orange);
            b.Ball(new Vector3(0, .2f, -.06f), new Vector3(.15f, .28f, .05f), yellow);
            Mesh mesh = b.Build("Flame tongue");
            meshes.Add(mesh);
            corona = new GameObject("Corona").transform;
            corona.SetParent(eye, false);
            var rng = new System.Random(1717);
            const int count = 64;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(rng, -.35f, .35f)) * Mathf.PI * 2f / count;
                var go = new GameObject("Tongue", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(corona, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = eyeTint ? eyeTint : material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                // Fire rises: long tongues on top, short ones underneath.
                float up = Mathf.Sin(a);
                float length = Range(rng, .9f, 1.8f) * (up > 0f ? 1f + 1.3f * up * up : 1f + .45f * up);
                tongues.Add((go.transform, a, length, Range(rng, 0f, 100f)));
            }
        }

        void AnimateCorona()
        {
            if (swirl) swirl.localRotation = Quaternion.Euler(0f, 0f, -clock * 7f);
            if (!corona) return;
            bool open = eyeBall.gameObject.activeSelf;
            if (corona.gameObject.activeSelf != open) corona.gameObject.SetActive(open);
            if (!open) return;
            corona.localPosition = eyeBall.localPosition;
            float roar = (1f + .7f * flare) * Mathf.Lerp(.2f, 1f, eyeBall.localScale.y);
            foreach (var (tongue, a, length, phase) in tongues)
            {
                float flicker = Mathf.PerlinNoise(phase, clock * 2.4f);
                float outward = a * Mathf.Rad2Deg - 90f;
                // Each tongue curls up a little, as fire does, and sways in a slow draught.
                float lean = Mathf.DeltaAngle(outward, 0f) * .3f + (Mathf.PerlinNoise(phase + 9f, clock * .8f) - .5f) * 36f;
                tongue.localPosition = new Vector3(Mathf.Cos(a) * LensWidth * .47f, Mathf.Sin(a) * LensHeight * .47f, .25f);
                tongue.localRotation = Quaternion.Euler(0f, 0f, outward + lean);
                tongue.localScale = new Vector3(.7f + .4f * flicker, length * (.5f + flicker) * roar, 1f);
            }
        }

        Material eyeTint;

        void AddPart(string name, Transform parent, DescentMesh b, bool tint = false)
        {
            Mesh mesh = b.Build(name);
            meshes.Add(mesh);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            if (tint)
            {
                if (!eyeTint)
                {
                    eyeTint = new Material(material) { name = "Eye lens (runtime)" };
                    eyeTint.SetFloat("_PaintStrength", 0f);
                }
                renderer.sharedMaterial = eyeTint;
            }
            else renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>The rings are the same at every depth (the Eye on the board always has seven).</summary>
        void RebuildEyeRings() { }

        void BuildEmbers()
        {
            var b = new DescentMesh();
            b.Box(Vector3.zero, Vector3.one, DescentMesh.Glow(new Color(.75f, .2f, .02f)));
            Mesh mesh = b.Build("Ember");
            meshes.Add(mesh);
            var root = new GameObject("Embers").transform;
            root.SetParent(eye, false);
            emberRoot = root;
            emberRandom = new System.Random(815);
            for (int i = 0; i < 40; i++)
            {
                var go = new GameObject("Ember", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var ember = new Ember { transform = go.transform };
                SpawnEmber(ember);
                ember.age = Range(emberRandom, 0f, ember.life);
                embers.Add(ember);
            }
        }

        void SpawnEmber(Ember ember)
        {
            float a = Range(emberRandom, 0f, Mathf.PI * 2f);
            float r = Range(emberRandom, .55f, 1f);
            ember.start = new Vector3(Mathf.Cos(a) * LensWidth * .5f * r, Mathf.Sin(a) * LensHeight * .5f * r, -.8f);
            // Blown sideways and up, like the flames on the board.
            ember.velocity = new Vector3(Range(emberRandom, 1.6f, 4.2f), Range(emberRandom, .4f, 1.6f), Range(emberRandom, -.6f, .2f));
            ember.life = Range(emberRandom, .5f, 1.6f);
            ember.size = Range(emberRandom, .07f, .2f);
            ember.age = 0f;
        }

        void AnimateEmbers(float dt)
        {
            float boost = 1f + 1.5f * flare;
            foreach (Ember ember in embers)
            {
                ember.age += dt * boost;
                if (ember.age >= ember.life) SpawnEmber(ember);
                float t = ember.age / ember.life;
                ember.transform.localPosition = ember.start + ember.velocity * ember.age;
                float s = ember.size * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) * (1f + .6f * flare);
                ember.transform.localScale = new Vector3(s * 2.2f, s, s);
                ember.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(ember.velocity.y, ember.velocity.x) * Mathf.Rad2Deg);
            }
        }

        void AnimateEye(float dt)
        {
            float size = Mathf.Lerp(from.EyeSize, to.EyeSize, blend);
            float blinkSeconds = Mathf.Lerp(from.BlinkSeconds, to.BlinkSeconds, blend);
            flare = Mathf.Max(0f, flare - dt * 1.3f);
            // Never a speck in the fog: the Eye of the title already reads as the Eye of the board.
            float scale = Mathf.Lerp(.62f, 1f, size);
            eyeScale = Mathf.Lerp(eyeScale, scale * (1f + .12f * flare), 1f - Mathf.Exp(-4f * dt));
            eye.localScale = Vector3.one * eyeScale;
            // Closer each chapter: the Eye climbs up the shaft towards the heroes.
            eye.localPosition = new Vector3(0f, Mathf.Lerp(-16f, -6f, size), Mathf.Lerp(33f, 26f, size));
            // The lens faces the camera like the billboard on the board.
            if (view) eye.rotation = Quaternion.LookRotation(eye.position - view.transform.position, view.transform.up);

            blinkTimer += dt;
            if (blinkPhase < 0f && blinkTimer >= blinkSeconds)
            {
                blinkTimer = 0f;
                blinkPhase = 0f;
            }
            float lid = 1f;
            if (blinkPhase >= 0f)
            {
                blinkPhase += dt / .22f;
                lid = Mathf.Abs(1f - 2f * Mathf.Clamp01(blinkPhase));
                if (blinkPhase >= 1f) blinkPhase = -1f;
            }
            eyeBall.localScale = new Vector3(1f, Mathf.Max(.04f, lid), 1f);

            Vector2 gaze = new(Mathf.Sin(clock * .23f) * .25f, Mathf.Sin(clock * .37f) * .12f);
            if (lookTarget.HasValue)
            {
                Vector3 local = eye.InverseTransformPoint(lookTarget.Value);
                gaze = new Vector2(Mathf.Clamp(local.x * .05f, -.32f, .32f), Mathf.Clamp(local.y * .05f, -.2f, .2f));
            }
            Vector3 drift = new(Mathf.Sin(clock * 1.45f) * .12f, Mathf.Sin(clock * 1.45f) * .3f, 0f);
            eyeBall.localPosition = Vector3.Lerp(eyeBall.localPosition, drift, 1f - Mathf.Exp(-5f * dt));
            iris.localPosition = Vector3.Lerp(iris.localPosition,
                new Vector3(gaze.x * LensWidth * .5f, gaze.y * LensHeight * .5f, 0f), 1f - Mathf.Exp(-9f * dt));
            pupil.localScale = new Vector3(Mathf.Lerp(1f, .45f, flare), 1f + .15f * flare, 1f);
            if (eyeTint)
            {
                // Deeper chapters burn redder; a prediction flashes white-hot.
                // The descent shader brightens glow 1.6-2.4x: keep the fire under 1 so the tonemapper leaves it orange.
                Color depth = Color.Lerp(Color.white, Color.Lerp(from.Eye, to.Eye, blend), .25f) * .66f;
                float pulse = 1f + .12f * Mathf.Sin(clock * 3.1f);
                eyeTint.color = Color.Lerp(depth * pulse, Color.white * .8f, .45f * flare);
            }

            for (int i = 0; i < rings.Length; i++)
            {
                if (!rings[i]) continue;
                float angle = clock * (11.5f + i * 2.8f) * (i % 2 == 0 ? 1f : -1f) * (1f + 2f * flare) + ringTilt[i];
                float wobble = clock * (.36f + i * .052f) + i * 1.31f;
                rings[i].localRotation = Quaternion.Euler(Mathf.Sin(wobble) * (22f + 3.6f * i),
                    Mathf.Cos(wobble * .78f) * (26f + 3.4f * i), angle);
                rings[i].localPosition = drift + new Vector3(0f, 0f, ((i % 3) - 1) * .35f);
            }
            ApplyEnding(dt, drift);
            AnimatePaintedEye(dt, drift, gaze, lid);
            AnimateEmbers(dt);
            AnimateCorona();
        }

        // ---------------------------------------------------------------- endings

        EyeEnding ending;
        float endingClock, endingSpeed, endingDt;
        readonly Quaternion[] heldPose = new Quaternion[7];
        readonly bool[] held = new bool[7];

        /// <summary>The campaign's ending happens to the Eye itself (see EndingSlidesScreen). None returns it to normal.</summary>
        public void PlayEnding(EyeEnding next)
        {
            ending = next;
            endingClock = 0f;
            endingSpeed = 0f;
            for (int i = 0; i < held.Length; i++) held[i] = false;
            if (emberRoot) emberRoot.gameObject.SetActive(true);
            if (eyeBall) eyeBall.gameObject.SetActive(true);
            for (int i = 0; i < rings.Length; i++) if (rings[i]) rings[i].localScale = Vector3.one;
            proceduralMask = -1;   // the painted Eye decides again which modelled parts this ending shows
        }

        static float Stage(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        // Each ending is a short story of three beats over about twelve seconds, one thing at a time, so it can be read
        // while the caption is on screen. Key moments make a stone chime in the cave sound.
        bool Passed(float at) => endingClock >= at && endingClock - endingDt < at;

        static void Chime(float strength) => Horse.Gameplay.Story.StoryAmbience.Tick(strength);

        void ApplyEnding(float dt, Vector3 drift)
        {
            if (ending == EyeEnding.None) return;
            endingDt = dt;
            endingClock += dt;
            float t = endingClock;
            switch (ending)
            {
                case EyeEnding.Watch:
                {
                    // Victory, "the Eye no longer decides for you".
                    // 1. Seven voices: the rings stop one by one, each with a chime and a small swell (0-3.5 s).
                    // 2. The fire cools to gold, the slit opens into a round, calm pupil and the rings open into a wide
                    //    halo that turns slowly; the sparks die out (3.5-8 s).
                    // 3. The Eye closes its lid and sinks back: it only watches now, it no longer decides (8.5-11 s).
                    float spread = Stage(3.5f, 8f, t);
                    for (int i = 0; i < rings.Length; i++)
                    {
                        if (!rings[i]) continue;
                        float stopAt = .4f + i * .45f;
                        float settle = Stage(stopAt, stopAt + .7f, t);
                        if (Passed(stopAt + .5f)) Chime(.45f);
                        float swell = .14f * Mathf.Sin(Mathf.PI * Stage(stopAt + .3f, stopAt + 1f, t));
                        Quaternion calm = Quaternion.Euler(0f, 0f, ringTilt[i] + clock * 3f * (i % 2 == 0 ? 1f : -1f));
                        rings[i].localRotation = Quaternion.Slerp(rings[i].localRotation, calm, settle);
                        rings[i].localScale = Vector3.one * (1f + swell + .2f * i * spread);
                        rings[i].localPosition = Vector3.Lerp(rings[i].localPosition, drift, settle);
                    }
                    float cool = Stage(3.5f, 7.5f, t);
                    iris.localPosition = Vector3.Lerp(iris.localPosition, Vector3.zero, cool);
                    pupil.localScale = new Vector3(Mathf.Lerp(1f, 2.4f, cool), Mathf.Lerp(1f, .55f, cool), 1f);
                    if (eyeTint) eyeTint.color = Color.Lerp(eyeTint.color, new Color(.66f, .6f, .4f), cool);
                    if (emberRoot) emberRoot.gameObject.SetActive(t < 4.5f);
                    float sleep = Stage(8.5f, 11f, t);
                    if (sleep > 0f)
                    {
                        blinkTimer = 0f;
                        blinkPhase = -1f;
                        eyeBall.localScale = new Vector3(1f, Mathf.Lerp(1f, .05f, sleep), 1f);
                        eye.localPosition += new Vector3(0f, -1.5f * sleep, 2f * sleep);
                    }
                    if (Passed(10.5f)) Chime(.8f);
                    break;
                }

                case EyeEnding.Shatter:
                {
                    // Victory at a price, "Free Fall".
                    // 1. The seven rolls break off mid-ring: the rings freeze one by one with a jolt, and the Eye
                    //    darts around, looking for the roll that never comes (0-3 s).
                    // 2. The lens trembles, grows white-hot, the slit tears wide open (3-6 s).
                    // 3. It breaks. The rings drift apart and the heroes fall free through the shaft, the walls rushing
                    //    past, until the fall slows into a quiet dark (6-13 s).
                    for (int i = 0; i < rings.Length; i++)
                    {
                        if (!rings[i]) continue;
                        float freezeAt = .3f + i * .35f;
                        if (t >= freezeAt && !held[i]) { held[i] = true; heldPose[i] = rings[i].localRotation; Chime(.6f); }
                        if (held[i] && t < 6f)
                        {
                            float jolt = Mathf.Exp(-(t - freezeAt) * 9f);
                            rings[i].localRotation = heldPose[i] * Quaternion.Euler(0f, 0f, 6f * jolt * Mathf.Sin((t - freezeAt) * 40f));
                        }
                    }
                    if (t < 3f)
                    {
                        int look = (int)(t / .38f);
                        var dart = new Vector2(Mathf.Sin(look * 12.9898f) * .3f, Mathf.Cos(look * 7.233f) * .18f);
                        iris.localPosition = Vector3.Lerp(iris.localPosition,
                            new Vector3(dart.x * LensWidth * .5f, dart.y * LensHeight * .5f, 0f), 1f - Mathf.Exp(-18f * dt));
                    }
                    float crack = Stage(3f, 6f, t);
                    eyeBall.localPosition = drift + new Vector3(Mathf.Sin(t * 34f), Mathf.Cos(t * 29f), 0f) * .16f * crack;
                    pupil.localScale = new Vector3(Mathf.Lerp(1f, 2.8f, crack), 1f + .2f * crack, 1f);
                    if (eyeTint) eyeTint.color = Color.Lerp(eyeTint.color, Color.white * .9f, crack);
                    if (Passed(6f)) { flare = 1f; Chime(1f); }
                    if (t > 6f)
                    {
                        float after = t - 6f;
                        if (eyeBall.gameObject.activeSelf) eyeBall.gameObject.SetActive(false);
                        for (int i = 0; i < rings.Length; i++)
                        {
                            if (!rings[i]) continue;
                            float a = i * Mathf.PI * 2f / rings.Length + .4f;
                            Vector3 away = new Vector3(Mathf.Cos(a), Mathf.Sin(a), -.4f) * (2.2f * after) + Vector3.down * (.9f * after * after);
                            rings[i].localPosition = drift + away;
                            rings[i].localRotation = heldPose[i] * Quaternion.Euler(after * (30f + 8f * i), after * (45f - 6f * i), 0f);
                        }
                        if (emberRoot) emberRoot.gameObject.SetActive(after < 2.5f);
                    }
                    endingSpeed = 10f * (Stage(6f, 7.2f, t) - Stage(9.5f, 13f, t));
                    break;
                }

                case EyeEnding.Cage:
                {
                    // Defeat, "Seventh Turn": the loop closes again.
                    // 1. One by one the rings turn upright into bars around the Eye, each with a clank (0-4 s).
                    // 2. The cage makes one full turn, the seventh, and tightens; inside, the Eye burns angry red, the slit
                    //    narrows, it is still awake (4-8 s).
                    // 3. The loop starts over: the shaft rewinds upward to the top while the caged Eye dims (8.5-13 s).
                    float turn = Stage(4f, 8f, t);
                    for (int i = 0; i < rings.Length; i++)
                    {
                        if (!rings[i]) continue;
                        float closeAt = .4f + i * .45f;
                        float close = Stage(closeAt, closeAt + 1.2f, t);
                        if (Passed(closeAt + 1f)) Chime(.7f);
                        Quaternion bar = Quaternion.Euler(0f, i * 180f / rings.Length + 360f * turn + clock * 2f, 0f);
                        rings[i].localRotation = Quaternion.Slerp(rings[i].localRotation, bar, close);
                        rings[i].localScale = Vector3.one * Mathf.Lerp(1f, .92f, close) * Mathf.Lerp(1f, .82f, turn);
                        rings[i].localPosition = Vector3.Lerp(rings[i].localPosition, drift, close);
                    }
                    if (Passed(8f)) Chime(1f);
                    pupil.localScale = new Vector3(Mathf.Lerp(1f, .4f, turn), 1f, 1f);
                    float rage = turn * (1f - Stage(9f, 12f, t));
                    if (eyeTint)
                    {
                        Color angry = new Color(.95f, .14f, .05f) * (.7f + .25f * Mathf.Sin(clock * 5f));
                        Color target = Color.Lerp(eyeTint.color * .45f, angry, rage);
                        eyeTint.color = Color.Lerp(eyeTint.color, target, Mathf.Max(turn, Stage(9f, 12f, t)));
                    }
                    if (emberRoot) emberRoot.gameObject.SetActive(t < 8f);
                    endingSpeed = -8f * (Stage(8.5f, 9.8f, t) - Stage(11.5f, 13.5f, t));
                    break;
                }

                case EyeEnding.Triumph:
                {
                    // Defeat: the Eye wins. Three beats. It stops and stares straight at you, without blinking. Then it
                    // rises up the shaft towards the heroes, burning red, its heart beating. Then its rings sweep out past
                    // the camera one after another: the Eye has closed around the heroes.
                    float stare = Stage(0f, 2f, t);
                    float rise = Stage(2f, 7f, t);
                    blinkTimer = 0f;
                    blinkPhase = -1f;
                    eyeBall.localScale = Vector3.one;
                    iris.localPosition = Vector3.Lerp(iris.localPosition, Vector3.zero, stare);
                    eye.localScale = Vector3.one * eyeScale * Mathf.Lerp(1f, 1.75f, rise);
                    eye.localPosition += new Vector3(0f, 1.2f * rise, -7f * rise);
                    if (emberRoot) emberRoot.gameObject.SetActive(t < 6f);
                    if (view) eye.rotation = Quaternion.LookRotation(eye.position - view.transform.position, view.transform.up);
                    pupil.localScale = new Vector3(Mathf.Lerp(1f, .3f, Stage(1f, 5f, t)), Mathf.Lerp(1f, 1.2f, rise), 1f);
                    float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 2.2f)), 10f) * rise;
                    if (rise > .1f && Passed(Mathf.Floor(t * 2.2f / (2f * Mathf.PI)) * 2f * Mathf.PI / 2.2f + Mathf.PI / 4.4f)) Chime(.5f * rise);
                    if (eyeTint)
                        eyeTint.color = Color.Lerp(eyeTint.color, new Color(.9f, .1f, .04f) * (.72f + .25f * beat), Mathf.Max(.35f * stare, rise));
                    for (int i = 0; i < rings.Length; i++)
                    {
                        if (!rings[i]) continue;
                        // The rings stop their tumbling and face you, then fly out past the camera one by one.
                        Quaternion still = Quaternion.Euler(0f, 0f, ringTilt[i] + clock * 2f * (i % 2 == 0 ? 1f : -1f));
                        rings[i].localRotation = Quaternion.Slerp(rings[i].localRotation, still, stare);
                        float sweepAt = 7f + i * .6f;
                        if (Passed(sweepAt + 1.2f)) Chime(.8f);
                        float sweep = Stage(sweepAt, sweepAt + 3f, t);
                        rings[i].localPosition = Vector3.Lerp(rings[i].localPosition, drift, stare) + new Vector3(0f, 0f, -12f * sweep);
                        rings[i].localScale = Vector3.one * (1f + 4.5f * sweep * sweep);
                    }
                    break;
                }
            }
        }

        void OnDestroy()
        {
            foreach (Mesh mesh in meshes) if (mesh) Destroy(mesh);
            foreach (Mesh mesh in wallMeshes) if (mesh) Destroy(mesh);
            if (material) Destroy(material);
            if (eyeTint) Destroy(eyeTint);
        }
    }
}
