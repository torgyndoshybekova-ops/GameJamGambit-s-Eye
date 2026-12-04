using System.Collections.Generic;
using Horse.Gameplay.Descent;
using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    /// <summary>
    /// Pooled debris for enemy entrances, deaths, afterimages and lightning: small unlit pieces that live in the
    /// enemy board's space, so they scroll with the ribbon. Opaque, no lights, no shadows, no particle systems.
    /// </summary>
    public sealed class EnemyFx : MonoBehaviour
    {
        sealed class Piece
        {
            public Transform transform;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Vector3 velocity, spin, scale;
            public float age, life, gravity, drag;
        }

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static EnemyFx runner;
        static Material material;
        static MaterialPropertyBlock block;
        static Mesh cube;

        readonly List<Piece> live = new();
        readonly Stack<Piece> pool = new();

        static EnemyFx Runner
        {
            get
            {
                if (runner) return runner;
                runner = new GameObject("Enemy fx").AddComponent<EnemyFx>();
                return runner;
            }
        }

        /// <summary>Solid-tint descent material: colour comes from the property block, not the mesh.</summary>
        public static Material Material
        {
            get
            {
                if (material) return material;
                DescentKit kit = DescentKit.Load();
                Shader shader = kit && kit.descentShader ? kit.descentShader : Shader.Find("Gambit/Descent Unlit");
                material = new Material(shader) { name = "Enemy fx (runtime)" };
                material.SetFloat("_VertexWeight", 0f);
                return material;
            }
        }

        static Mesh Cube
        {
            get
            {
                if (cube) return cube;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = go.GetComponent<MeshFilter>().sharedMesh;
                Destroy(go);
                return cube;
            }
        }

        static bool Ready(Transform space) => Application.isPlaying && space;

        Piece Take(Transform space, Mesh mesh, Color color, float glow)
        {
            Piece piece = null;
            while (pool.Count > 0 && piece == null)
            {
                piece = pool.Pop();
                if (!piece.transform) piece = null;
            }
            if (piece == null)
            {
                var go = new GameObject("Fx piece");
                piece = new Piece
                {
                    transform = go.transform,
                    filter = go.AddComponent<MeshFilter>(),
                    renderer = go.AddComponent<MeshRenderer>(),
                };
                piece.renderer.sharedMaterial = Material;
                piece.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                piece.renderer.receiveShadows = false;
            }
            piece.transform.SetParent(space, false);
            piece.transform.gameObject.SetActive(true);
            piece.filter.sharedMesh = mesh ? mesh : Cube;
            block ??= new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            block.SetFloat(GlowId, glow);
            piece.renderer.SetPropertyBlock(block);
            piece.age = 0f;
            live.Add(piece);
            return piece;
        }

        /// <summary>A spray of pieces from a point. bias adds to every velocity (e.g. up, or along a trail).</summary>
        public static void Burst(Transform space, Vector3 center, Color color, float glow, int count, float speed,
            float size, float life, float gravity = 9f, Vector3 bias = default, float flatten = 1f, Vector3? shape = null)
        {
            if (!Ready(space)) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) * flatten;
                Piece p = Runner.Take(space, null, color, glow);
                p.transform.localPosition = center + direction * size;
                p.transform.localRotation = Random.rotation;
                p.scale = (shape ?? Vector3.one) * size * Random.Range(.6f, 1.25f);
                p.transform.localScale = p.scale;
                p.velocity = direction.normalized * speed * Random.Range(.55f, 1.15f) + bias;
                p.spin = Random.insideUnitSphere * 720f;
                p.life = life * Random.Range(.75f, 1.2f);
                p.gravity = gravity;
                p.drag = 1.6f;
            }
        }

        /// <summary>A flat ring of sparks racing outward along the floor, as from a blast.</summary>
        public static void Ring(Transform space, Vector3 center, Color color, int count, float speed, float size, float life)
        {
            if (!Ready(space)) return;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.value * .5f) / count * Mathf.PI * 2f;
                var direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Piece p = Runner.Take(space, null, color, 1f);
                p.transform.localPosition = center + direction * .2f + Vector3.up * .08f;
                p.transform.localRotation = Quaternion.LookRotation(direction);
                p.scale = new Vector3(size * .6f, size * .6f, size * 2.4f);
                p.transform.localScale = p.scale;
                p.velocity = direction * speed * Random.Range(.85f, 1.1f) + Vector3.up * Random.Range(.4f, 1.6f);
                p.spin = Vector3.zero;
                p.life = life;
                p.gravity = 5f;
                p.drag = 2.4f;
            }
        }

        /// <summary>An afterimage of the given mesh, frozen in place and shrinking away.</summary>
        public static void Ghost(Transform space, Mesh mesh, Matrix4x4 local, Color color, float life)
        {
            if (!Ready(space) || !mesh) return;
            Piece p = Runner.Take(space, mesh, color, 1f);
            p.transform.localPosition = local.GetColumn(3);
            p.transform.localRotation = local.rotation;
            p.scale = local.lossyScale;
            p.transform.localScale = p.scale;
            p.velocity = Vector3.zero;
            p.spin = Vector3.zero;
            p.life = life;
            p.gravity = 0f;
            p.drag = 0f;
        }

        /// <summary>A jagged bolt of glowing segments between two points.</summary>
        public static void Bolt(Transform space, Vector3 from, Vector3 to, Color color, float life = .2f)
        {
            if (!Ready(space)) return;
            const int segments = 7;
            Vector3 previous = from;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 next = Vector3.Lerp(from, to, t);
                if (i < segments) next += Random.insideUnitSphere * .16f;
                Vector3 span = next - previous;
                Piece p = Runner.Take(space, null, color, 1f);
                p.transform.localPosition = (previous + next) * .5f;
                p.transform.localRotation = span.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(span) : Quaternion.identity;
                p.scale = new Vector3(.035f, .035f, span.magnitude);
                p.transform.localScale = p.scale;
                p.velocity = Vector3.zero;
                p.spin = Vector3.zero;
                p.life = life;
                p.gravity = 0f;
                p.drag = 0f;
                previous = next;
            }
        }

        void LateUpdate()
        {
            float dt = EnemyMotion.FrameDelta;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Piece p = live[i];
                if (!p.transform)
                {
                    live.RemoveAt(i);
                    continue;
                }
                p.age += dt;
                if (p.age >= p.life || !p.transform.gameObject.activeInHierarchy && p.transform.parent)
                {
                    live.RemoveAt(i);
                    p.transform.SetParent(transform, false);
                    p.transform.gameObject.SetActive(false);
                    pool.Push(p);
                    continue;
                }
                p.velocity += Vector3.down * (p.gravity * dt);
                p.velocity *= Mathf.Exp(-p.drag * dt);
                p.transform.localPosition += p.velocity * dt;
                if (p.spin != Vector3.zero) p.transform.localRotation *= Quaternion.Euler(p.spin * dt);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, p.age / p.life));
                p.transform.localScale = p.scale * fade;
            }
        }

        void OnDestroy()
        {
            if (runner == this) runner = null;
        }
    }
}
