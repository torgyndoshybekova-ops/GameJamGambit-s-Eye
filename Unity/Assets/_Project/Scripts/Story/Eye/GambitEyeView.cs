using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horse.Gameplay.Story.Eye
{
    public enum EyeReaction { Read, Fooled }

    /// <summary>The board's world-space lens. Gameplay owns the prediction and decides when it can be shown.</summary>
    [DefaultExecutionOrder(150)]
    public sealed class GambitEyeView : MonoBehaviour
    {
        public const float BreakSeconds = .92f;
        const float LensWidth = 4.25f, LensHeight = 3.36f;
        static readonly int PoseId = Shader.PropertyToID("_EyePose");
        static readonly int StateId = Shader.PropertyToID("_EyeState");
        static readonly Color Coal = new(.060f, .064f, .070f);
        static readonly Color Copper = new(.29f, .095f, .036f);
        static readonly Color HotOrange = new(1f, .416f, .102f);

        readonly Transform[] rings = new Transform[7];
        readonly MeshRenderer[] pieces = new MeshRenderer[18];
        readonly Vector3[] velocities = new Vector3[18];
        readonly Vector3[] starts = new Vector3[18];
        readonly List<UnityEngine.Object> owned = new();
        Camera view;
        Func<Cell, Vector3> cellPoint;
        Transform floating, face;
        MeshRenderer lens;
        ParticleSystem flames, sparks;
        Material flameMaterial, sparkMaterial;
        MaterialPropertyBlock block;
        Light lightSource;
        Cell? watched;
        Vector2 gaze;
        float clock, confidence, displayedConfidence, reactionClock, breakAge;
        EyeReaction reaction;
        int cracks;
        bool broken;

        public static GambitEyeView Create(Transform board, Camera camera, Func<Cell, Vector3> cellPoint)
        {
            Shader lensShader = Resources.Load<Shader>("GambitEye/EyeLens");
            if (!lensShader || !lensShader.isSupported)
            {
                Debug.LogWarning("Gambit Eye: the URP lens shader is unavailable.");
                return null;
            }
            var root = new GameObject("Gambit's Eye");
            root.SetActive(false);
            root.transform.SetParent(board, false);
            root.transform.localPosition = new Vector3(0f, .87f, 4.26f);
            var eye = root.AddComponent<GambitEyeView>();
            eye.Build(camera, cellPoint, lensShader);
            return eye;
        }

        public void SetConfidence(float confidence) => this.confidence = Mathf.Clamp01(confidence);

        public void LookAt(Cell? cell) => watched = cell;

        public void React(EyeReaction response)
        {
            if (broken) return;
            reaction = response;
            reactionClock = response == EyeReaction.Read ? .46f : .53f;
            var emission = new ParticleSystem.EmitParams { position = transform.position, applyShapeToPosition = true };
            if (response == EyeReaction.Read)
            {
                flames.Emit(emission, 20);
                sparks.Emit(emission, 35);
            }
            else sparks.Emit(emission, 14);
        }

        public void Crack(int count)
        {
            cracks = Mathf.Clamp(count, 1, 4);
            if (reactionClock <= 0f) React(EyeReaction.Fooled);
        }

        public void Shatter()
        {
            if (broken) return;
            broken = true;
            breakAge = 0f;
            lens.enabled = false;
            flames.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            sparks.Emit(new ParticleSystem.EmitParams { position = transform.position, applyShapeToPosition = true }, 115);
            foreach (MeshRenderer shard in pieces) shard.gameObject.SetActive(true);
        }

        public bool FinishedBreaking => !broken || breakAge >= BreakSeconds;

        public void Begin()
        {
            watched = null;
            confidence = displayedConfidence = 0f;
            reactionClock = breakAge = 0f;
            gaze = Vector2.zero;
            cracks = 0;
            broken = false;
            lens.enabled = true;
            foreach (MeshRenderer shard in pieces) shard.gameObject.SetActive(false);
            gameObject.SetActive(true);
            UpdatePose(0f);
            flames.Play();
            sparks.Play();
        }

        public void End()
        {
            flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            gameObject.SetActive(false);
        }

        void Build(Camera camera, Func<Cell, Vector3> landingPoint, Shader shader)
        {
            view = camera;
            cellPoint = landingPoint;
            block = new MaterialPropertyBlock();
            floating = Child(transform, "Suspension");
            face = Child(floating, "Fire lens and fragments");
            Material fire = Track(new Material(shader) { name = "Lens fire (runtime)" });
            lens = Surface(face, "Iris", Quad(), fire);
            lens.transform.localScale = new Vector3(LensWidth, LensHeight, 1f);

            Material metal = MakeMetal("Blackened iron", Coal, Copper * .48f);
            Material bevel = MakeMetal("Ring bevel", Coal * 1.64f, Copper * .92f);
            Mesh thinRing = Torus();
            for (int i = 0; i < rings.Length; i++)
            {
                var ring = Surface(floating, $"Heart ring {i + 1}", thinRing, metal);
                ring.sharedMaterials = new[] { metal, bevel };
                rings[i] = ring.transform;
                rings[i].localScale = Vector3.one * (1.58f + .103f * i);
            }

            flameMaterial = Track(new Material(shader) { name = "Windblown flame" });
            sparkMaterial = Track(new Material(shader) { name = "Ember sparks" });
            flames = Particles("Tongues of fire", flameMaterial, spark: false);
            sparks = Particles("Sparks", sparkMaterial, spark: true);

            lightSource = Child(floating, "Ember light").gameObject.AddComponent<Light>();
            lightSource.type = LightType.Point;
            lightSource.range = 4.50f;
            lightSource.color = HotOrange;
            lightSource.shadows = LightShadows.None;
            lightSource.transform.localPosition = new Vector3(0f, -.34f, -.75f);
            MakeShards(fire);
        }

        void LateUpdate() => UpdatePose(Mathf.Min(.06f, Time.unscaledDeltaTime));

        void UpdatePose(float dt)
        {
            clock += dt;
            reactionClock = Mathf.Max(0f, reactionClock - dt);
            if (broken) breakAge += dt;
            float signed = ReactionStrength();
            float drift = .07f * Mathf.Sin(clock * 1.45f);
            float jerk = reaction == EyeReaction.Fooled
                ? .13f * Mathf.Sin(reactionClock * 39f) * Mathf.Clamp01(reactionClock * 4f) : 0f;
            floating.localPosition = new Vector3(drift * .4f + jerk, drift, 0f);
            face.rotation = view.transform.rotation;
            displayedConfidence = Mathf.Lerp(displayedConfidence, confidence, 1f - Mathf.Exp(-12f * dt));
            gaze = Vector2.Lerp(gaze, TargetGaze(), 1f - Mathf.Exp(-9f * dt));
            for (int i = 0; i < rings.Length; i++)
            {
                float angle = clock * (11.5f + i * 2.8f) * (i % 2 == 0 ? 1f : -1f) + i * 37.7f;
                float wobble = clock * (.36f + i * .052f) + i * 1.31f;
                float spread = broken ? Mathf.Min(.25f, breakAge * .35f) : 0f;
                Quaternion tilt = Quaternion.Euler(Mathf.Sin(wobble) * (22f + 3.6f * i),
                    Mathf.Cos(wobble * .78f) * (26f + 3.4f * i), angle);
                rings[i].rotation = face.rotation * tilt;
                rings[i].localPosition = new Vector3(0f, 0f, ((i % 3) - 1) * (.16f + spread));
            }

            Vector4 pose = new(displayedConfidence, gaze.x, gaze.y, signed);
            ApplyLens(lens, pose, 1f);
            if (broken) AnimateShards(pose);
            float fireOpacity = Mathf.Clamp01(1f + signed * 1.34f) * (broken ? Mathf.Exp(-breakAge * 3f) : 1f);
            flameMaterial.SetVector(StateId, new Vector4(clock, 0f, 1f, fireOpacity));
            sparkMaterial.SetVector(StateId, new Vector4(clock, 0f, 2f, broken ? Mathf.Clamp01(1.5f - breakAge) : 1f));
            var emission = flames.emission;
            emission.rateOverTimeMultiplier = 40f * fireOpacity + 45f * Mathf.Max(0f, signed);
            lightSource.intensity = broken ? Mathf.Exp(-breakAge * 7f) * 4.6f : 1.5f + signed * 1.25f;
        }

        float ReactionStrength()
        {
            if (reactionClock <= 0f) return 0f;
            if (reaction == EyeReaction.Read) return Mathf.Pow(reactionClock / .46f, 1.4f);
            return -.78f * Mathf.SmoothStep(0f, 1f, reactionClock / .53f);
        }

        Vector2 TargetGaze()
        {
            if (!watched.HasValue) return Vector2.zero;
            Vector3 cell = transform.InverseTransformPoint(cellPoint(watched.Value));
            float x = Mathf.Clamp(cell.x * .19f, -.32f, .32f);
            return new Vector2(x, -.14f);
        }

        void ApplyLens(MeshRenderer renderer, Vector4 pose, float opacity)
        {
            block.SetVector(PoseId, pose);
            block.SetVector(StateId, new Vector4(clock, cracks, 0f, opacity));
            renderer.SetPropertyBlock(block);
        }

        void AnimateShards(Vector4 pose)
        {
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f, BreakSeconds, breakAge));
            for (int i = 0; i < pieces.Length; i++)
            {
                Transform shard = pieces[i].transform;
                shard.localPosition = starts[i] + velocities[i] * breakAge + Vector3.down * (1.85f * breakAge * breakAge);
                shard.localRotation = Quaternion.Euler(breakAge * (115f + i * 21f), breakAge * (220f - i * 17f), breakAge * i * 27f);
                ApplyLens(pieces[i], pose, fade);
            }
        }

        void MakeShards(Material material)
        {
            // Radial fractures with staggered inner junctions. Texture coordinates preserve the iris in flight.
            const int sectors = 9;
            var points = new Vector2[sectors];
            var seams = new Vector2[sectors];
            var random = new System.Random(815);
            for (int i = 0; i < sectors; i++)
            {
                float a = (i + .26f * (float)random.NextDouble()) * Mathf.PI * 2f / sectors;
                points[i] = new Vector2(Mathf.Cos(a) * .99f, Mathf.Sin(a) * .86f);
                seams[i] = points[i] * (.29f + (float)random.NextDouble() * .37f);
            }
            for (int i = 0; i < sectors; i++)
            {
                int next = (i + 1) % sectors;
                Vector2 middle = (seams[i] + seams[next]) * .5f;
                MakeShard(i * 2, material, points[i], points[next], seams[next], seams[i]);
                MakeShard(i * 2 + 1, material, seams[i], seams[next], Vector2.zero, middle * .49f);
            }
        }

        void MakeShard(int index, Material material, params Vector2[] corners)
        {
            Vector2 center = Vector2.zero;
            foreach (Vector2 point in corners) center += point;
            center /= corners.Length;
            var xyz = new Vector3[corners.Length];
            var uv = new Vector2[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 delta = (corners[i] - center) * .997f;
                xyz[i] = new Vector3(delta.x * LensWidth * .5f, delta.y * LensHeight * .5f, 0f);
                uv[i] = corners[i] * .5f + Vector2.one * .5f;
            }
            Mesh mesh = Track(new Mesh { name = "Lens fragment", vertices = xyz, uv = uv, triangles = new[] { 0, 1, 2, 0, 2, 3 } });
            mesh.RecalculateNormals();
            pieces[index] = Surface(face, $"Fragment {index + 1}", mesh, material);
            pieces[index].gameObject.SetActive(false);
            starts[index] = new Vector3(center.x * LensWidth * .5f, center.y * LensHeight * .5f, -.04f);
            velocities[index] = new Vector3(center.x * 4.4f + .32f, center.y * 3.7f + .61f,
                -1.25f - (index % 5) * .35f);
        }

        ParticleSystem Particles(string name, Material shader, bool spark)
        {
            ParticleSystem ps = Child(floating, name).gameObject.AddComponent<ParticleSystem>();
            ps.transform.localPosition = new Vector3(.10f, .05f, -.44f);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = spark ? new(.27f, 1.02f) : new(.29f, .63f);
            main.startSpeed = spark ? new(.24f, 1.25f) : new(.12f, .54f);
            main.startSize = spark ? new(.034f, .090f) : new(.25f, .66f);
            main.startRotation = new(-.54f, .34f);
            main.maxParticles = spark ? 230 : 100;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.49f;
            shape.scale = new Vector3(1.20f, .71f, .48f);
            shape.radiusThickness = .43f;
            var emission = ps.emission;
            emission.rateOverTime = spark ? 62f : 40f;

            var wind = ps.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = spark ? new(1.05f, 2.72f) : new(.89f, 1.62f);
            wind.y = spark ? new(.18f, .68f) : new(.29f, .82f);
            wind.z = new(-.29f, .10f);
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(HotOrange, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .16f), new GradientAlphaKey(.68f, .58f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var shrink = ps.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new(0f, .32f), new(.29f, 1f), new(1f, .09f)));

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = spark ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.lengthScale = 1.8f;
            renderer.velocityScale = .25f;
            renderer.sortingFudge = spark ? -.24f : .21f;
            renderer.sharedMaterial = shader;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
            return ps;
        }

        Mesh Quad()
        {
            var mesh = Track(new Mesh
            {
                name = "Lens billboard",
                vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(.5f, .5f), new Vector3(-.5f, .5f) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            });
            mesh.RecalculateNormals();
            return mesh;
        }

        Mesh Torus()
        {
            // A bevelled cross-section and fine engraved facets that pick up ember light as the rings turn.
            const int segments = 112, sides = 8;
            var vertices = new Vector3[segments * sides];
            var normals = new Vector3[vertices.Length];
            var colors = new Color[vertices.Length];
            var iron = new List<int>();
            var rims = new List<int>();
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < sides; j++)
            {
                float a = i * Mathf.PI * 2f / segments;
                float b = (j + .5f) * Mathf.PI * 2f / sides;
                Vector3 radial = new(Mathf.Cos(a), Mathf.Sin(a), 0f);
                int index = i * sides + j;
                float cut = i % 16 is 0 or 1 ? .005f : 0f;
                vertices[index] = radial * (1f + Mathf.Cos(b) * (.0185f - cut)) + Vector3.forward * Mathf.Sin(b) * .035f;
                normals[index] = (radial * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b)).normalized;
                colors[index] = Color.white;
                int nj = (j + 1) % sides;
                int step = ((i + 1) % segments) * sides;
                var tris = j is 0 or 3 or 4 or 7 ? rims : iron;
                tris.Add(index);
                tris.Add(step + j);
                tris.Add(step + nj);
                tris.Add(index);
                tris.Add(step + nj);
                tris.Add(i * sides + nj);
            }
            var mesh = Track(new Mesh { name = "Bevelled iron ring", vertices = vertices, normals = normals, colors = colors, subMeshCount = 2 });
            mesh.SetTriangles(iron, 0);
            mesh.SetTriangles(rims, 1);
            return mesh;
        }

        Material MakeMetal(string name, Color color, Color rim)
        {
            var material = Track(new Material(Shader.Find("Horse/Ride Surface")) { name = name, color = color });
            material.SetFloat("_Metallic", .69f);
            material.SetFloat("_Smoothness", .64f);
            material.SetFloat("_ShadeMin", .19f);
            material.SetFloat("_RimStrength", .53f);
            material.SetFloat("_RimPower", 2.6f);
            material.SetColor("_RimColor", rim);
            material.SetFloat("_BevelGlint", .09f);
            return material;
        }

        T Track<T>(T asset) where T : UnityEngine.Object
        {
            owned.Add(asset);
            return asset;
        }

        static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        static MeshRenderer Surface(Transform parent, string name, Mesh mesh, Material material)
        {
            Transform part = Child(parent, name);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        void OnDestroy()
        {
            foreach (UnityEngine.Object asset in owned)
            {
                if (Application.isPlaying) Destroy(asset);
                else DestroyImmediate(asset);
            }
        }
    }
}
