using System;
using System.Collections.Generic;
using Horse.Gameplay.Descent;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Horse.Gameplay.Enemies
{
    /// <summary>
    /// The visible body of a board enemy. Gameplay moves the unit's root to its new cell at once; this pivot
    /// catches up with anticipation, travel, overshoot and a decaying spring, idles in the enemy's own rhythm,
    /// turns toward the player, winds up and strikes with a hit-stop, flinches when hurt and dies its own death.
    /// Everything is time-based (no per-frame lerp constants), so it looks the same at 30 and 144 FPS.
    /// Gameplay never reads it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyMotion : MonoBehaviour
    {
        public const string PivotName = "Motion";

        // Parts that stay on the floor: they mark cells and must not scale, lean or hop with the body.
        static readonly HashSet<string> FloorParts = new() { "Pool", "Portal", "Contact", "Embers", "Burst", "Wake", "Signal" };
        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        static readonly int BacklightId = Shader.PropertyToID("_BacklightStrength");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly Dictionary<EnemyType, (Mesh mesh, Material material)> Sigils = new();

        /// <summary>Raised at the moment a strike connects: camera shake amplitude in metres.</summary>
        public static event Action<float> Impact;

        static int clockFrame = -1;
        static float clockDelta, hitStop;

        /// <summary>Enemy time for this frame: zero during a hit-stop.</summary>
        public static float FrameDelta
        {
            get
            {
                if (Time.frameCount == clockFrame) return clockDelta;
                clockFrame = Time.frameCount;
                if (hitStop > 0f)
                {
                    hitStop -= Time.unscaledDeltaTime;
                    clockDelta = 0f;
                }
                else clockDelta = Mathf.Min(Time.deltaTime, .1f);
                return clockDelta;
            }
        }

        /// <summary>True while a strike holds the frame. Hosts freeze their own actors too.</summary>
        public static bool Frozen => hitStop > 0f;

        public static void HitStop(float seconds) => hitStop = Mathf.Max(hitStop, seconds);

        struct Slot
        {
            public Renderer renderer;
            public int index;
            public Color emission;
            public bool eyes;
        }

        IEnemyUnit unit;
        EnemyLook look;
        Transform container, pivot, sigil;
        readonly List<Slot> slots = new();
        readonly List<MeshFilter> filters = new();
        MaterialPropertyBlock block;
        float phase, time;

        // Travel: offset of the body from the new cell, in root space.
        Vector3 travelFrom, lastTravelDirection = Vector3.forward;
        float travelAge = -1f, travelTime;
        int travelEvents;

        // Squash spring: positive squashes, negative stretches. Integrated in fixed substeps.
        float squash, squashVelocity, springClock;

        // Facing and idle twitch.
        Quaternion facing = Quaternion.identity;
        Vector3 faceTarget = Vector3.back;
        float twitchYaw;
        int twitchBeat = -1;
        public bool HoldFacing { get; set; }

        // Strike: windup, hit, hit-stop, return.
        const float Windup = .16f, Hit = .07f, Recover = .26f;
        Vector3 strikeDirection;
        float strikeAge = -1f;
        bool strikeLanded;
        readonly List<(float at, float stop, float shake)> impacts = new();

        // Hurt flash and look.
        float flashAge = 99f, flashTime = .2f, flashStrength;
        Color flashColor = Color.white;
        float rimLevel = -1f, eyeLevel = -1f, sigilLevel;
        bool lookDirty = true, stone;

        // Entrance and death.
        float enterAge = 99f;
        bool dying;
        float deathAge;
        int deathStep;
        Action deathDone;
        bool destroyWhenDone;

        public bool IsDying => dying;
        public EnemyLook Look => look;
        Transform Space => transform.parent ? transform.parent : transform;

        static int plain = -1;

        /// <summary>--enemies-plain: the old look (no motion layer), for before/after captures.</summary>
        public static bool Plain
        {
            get
            {
                if (plain < 0) plain = Array.IndexOf(Environment.GetCommandLineArgs(), "--enemies-plain") >= 0 ? 1 : 0;
                return plain == 1;
            }
        }

        /// <summary>Insert the motion pivot between the unit's visual container and its body parts.</summary>
        public static EnemyMotion Attach(MonoBehaviour owner, Transform visual)
        {
            if (Plain && Application.isPlaying) return null;
            var motion = owner.GetComponent<EnemyMotion>();
            if (!motion) motion = owner.gameObject.AddComponent<EnemyMotion>();
            motion.Bind((IEnemyUnit)owner, visual);
            return motion;
        }

        /// <summary>
        /// Remove a unit from the board. A living one that the sweep swallows plays its death first.
        /// </summary>
        public static void Retire(GameObject go)
        {
            if (!go) return;
            var motion = go.GetComponent<EnemyMotion>();
            if (Application.isPlaying && motion && motion.dying && motion.pivot && motion.pivot.gameObject.activeSelf)
            {
                motion.destroyWhenDone = true;
                return;
            }
            bool alive = motion && motion.unit != null && motion.unit.IsAlive && !motion.dying &&
                         motion.pivot && motion.pivot.gameObject.activeInHierarchy;
            if (!Application.isPlaying || !alive)
            {
                if (Application.isPlaying) Object.Destroy(go);
                else Object.DestroyImmediate(go);
                return;
            }
            motion.destroyWhenDone = true;
            motion.Die(null);
        }

        void Bind(IEnemyUnit owner, Transform visual)
        {
            unit = owner;
            look = EnemyLook.For(owner.Type);
            block ??= new MaterialPropertyBlock();
            if (!pivot || container != visual)
            {
                container = visual;
                pivot = visual.Find(PivotName);
                if (!pivot)
                {
                    pivot = new GameObject(PivotName).transform;
                    pivot.SetParent(visual, false);
                    var parts = new List<Transform>();
                    foreach (Transform child in visual)
                        if (child != pivot && !FloorParts.Contains(child.name)) parts.Add(child);
                    foreach (Transform part in parts) part.SetParent(pivot, true);
                }
                CollectRenderers();
            }
            phase = (Mathf.Abs(GetInstanceID() * 0.6180339f) % 1f) * Mathf.PI * 2f;
            BuildSigil();
            Revive();
        }

        void CollectRenderers()
        {
            slots.Clear();
            filters.Clear();
            foreach (Renderer r in pivot.GetComponentsInChildren<Renderer>(true))
            {
                if (r is not MeshRenderer && r is not SkinnedMeshRenderer) continue;
                bool eyes = r.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0;
                Material[] materials = r.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material m = materials[i];
                    if (!m || !m.HasProperty(EmissionId)) continue;
                    slots.Add(new Slot { renderer = r, index = i, emission = m.GetColor(EmissionId), eyes = eyes });
                }
            }
            pivot.GetComponentsInChildren(true, filters);
        }

        void BuildSigil()
        {
            if (!Application.isPlaying || sigil) return;
            if (!Sigils.TryGetValue(look.Type, out var art) || !art.mesh || !art.material)
            {
                DescentKit kit = DescentKit.Load();
                Shader shader = kit && kit.descentShader ? kit.descentShader : Shader.Find("Gambit/Descent Unlit");
                if (!shader) return;
                var builder = new DescentMesh();
                Quaternion flat = Quaternion.Euler(90f, 0f, 0f);
                Color bright = DescentMesh.Glow(Color.white), dim = DescentMesh.Glow(new Color(.55f, .55f, .55f), .7f);
                builder.Ring(Vector3.zero, flat, 1f, .07f, 28, bright);
                builder.Ring(Vector3.zero, flat, .78f, .03f, 24, dim);
                int ticks = 3 + (int)look.Type;
                for (int i = 0; i < ticks; i++)
                {
                    float a = i * Mathf.PI * 2f / ticks;
                    var at = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    builder.Box(at * .89f, new Vector3(.05f, .02f, .05f) + new Vector3(Mathf.Abs(at.z), 0f, Mathf.Abs(at.x)) * .1f,
                        bright, Quaternion.LookRotation(at));
                }
                var material = new Material(shader) { name = "Sigil " + look.Type };
                material.SetColor("_Color", look.Glow);
                material.SetFloat("_Glow", 1f);
                art = (builder.Build("Sigil " + look.Type), material);
                Sigils[look.Type] = art;
            }
            var go = new GameObject("Sigil");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, .012f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = art.mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = art.material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            sigil = go.transform;
        }

        /// <summary>Back to a fresh body: used on Initialize, also after a defeat.</summary>
        public void Revive()
        {
            dying = false;
            deathAge = 0f;
            deathStep = 0;
            deathDone = null;
            destroyWhenDone = false;
            stone = false;
            travelAge = strikeAge = -1f;
            impacts.Clear();
            squash = squashVelocity = 0f;
            flashAge = 99f;
            facing = Quaternion.identity;
            faceTarget = Vector3.back;
            pivot.gameObject.SetActive(true);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;
            pivot.localScale = Vector3.one * look.Scale;
            enterAge = Application.isPlaying ? 0f : 99f;
            lookDirty = true;
            sigilLevel = 0f;
        }

        // ---- Commands from the unit ----------------------------------------------------------------

        /// <summary>The root has just jumped to a new cell; the body was at fromOffset (root space) a moment ago.</summary>
        public void Travel(Vector3 fromOffset)
        {
            if (fromOffset.sqrMagnitude < 1e-4f) return;
            travelFrom = fromOffset;
            float cells = Mathf.Max(Mathf.Abs(fromOffset.x), Mathf.Abs(fromOffset.z));
            float jitter = .9f + .2f * Mathf.Repeat(phase * 7.3f, 1f);
            travelTime = look.StepSeconds * jitter * (1f + .3f * Mathf.Max(0f, cells - 1f));
            travelAge = 0f;
            travelEvents = 0;
            lastTravelDirection = (-fromOffset).normalized;
        }

        /// <summary>Turn toward a point in root space (usually the player's cell).</summary>
        public void Face(Vector3 target)
        {
            target.y = 0f;
            if (target.sqrMagnitude > 1e-4f) faceTarget = target;
        }

        /// <summary>Windup, strike, hit-stop, return. A zero direction is a jump-and-slam on the spot.</summary>
        public void Strike(Vector3 toward)
        {
            toward.y = 0f;
            strikeDirection = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.zero;
            if (strikeDirection != Vector3.zero) Face(toward);
            strikeAge = 0f;
            strikeLanded = false;
        }

        /// <summary>A camera beat later in the current animation, e.g. each dagger of a combo.</summary>
        public void QueueImpact(float delay, float stop, float shake) => impacts.Add((delay, stop, shake));

        public void Hurt()
        {
            if (dying) return;
            Flash(Color.white, .2f, 2.6f);
            squashVelocity += 3.2f;
        }

        public void Flash(Color color, float seconds, float strength)
        {
            flashColor = color;
            flashTime = seconds;
            flashStrength = strength;
            flashAge = 0f;
        }

        /// <summary>Squash impulse: positive squashes, negative stretches.</summary>
        public void Kick(float amount) => squashVelocity += amount;

        /// <summary>A copy of the current pose, glowing in the enemy's colour, left behind to fade.</summary>
        public void Afterimage(float life = .16f)
        {
            if (!pivot.gameObject.activeInHierarchy) return;
            Matrix4x4 toSpace = Space.worldToLocalMatrix;
            Color ghost = look.Glow * .9f;
            foreach (MeshFilter f in filters)
                if (f && f.sharedMesh && f.gameObject.activeInHierarchy)
                    EnemyFx.Ghost(Space, f.sharedMesh, toSpace * f.transform.localToWorldMatrix, ghost, life);
        }

        /// <summary>Sparks in the enemy's colour at its body, e.g. as the Wisp fades out.</summary>
        public void Sparkle(int count = 10) =>
            EnemyFx.Burst(Space, BodyCenter(), look.Glow, 1f, count, 1.6f, .05f, .55f, 1.5f, Vector3.up * .8f);

        /// <summary>Stone flakes breaking off a waking statue.</summary>
        public void Crumble() =>
            EnemyFx.Burst(Space, BodyCenter(), new Color(.42f, .43f, .45f), 0f, 14, 1.4f, .07f, .7f, 9f, Vector3.up * .5f);

        public void Lightning(Vector3 targetRootSpace)
        {
            Vector3 from = BodyCenter();
            Vector3 to = Space.InverseTransformPoint(transform.TransformPoint(targetRootSpace + Vector3.up * .3f));
            EnemyFx.Bolt(Space, from, to, look.Glow);
            EnemyFx.Bolt(Space, from, to, look.Eyes, .12f);
        }

        Vector3 BodyCenter() =>
            Space.InverseTransformPoint(pivot.position + transform.up * (.35f * look.Scale));

        Vector3 FloorPoint() => Space.InverseTransformPoint(transform.position);

        /// <summary>Play this enemy's death; done runs when the body is gone.</summary>
        public void Die(Action done)
        {
            if (dying) return;
            dying = true;
            deathAge = 0f;
            deathStep = 0;
            deathDone = done;
            travelAge = strikeAge = -1f;
            impacts.Clear();
            if (!Application.isPlaying) Finish();
        }

        void Finish()
        {
            pivot.gameObject.SetActive(false);
            if (sigil) sigil.gameObject.SetActive(false);
            Action done = deathDone;
            deathDone = null;
            done?.Invoke();
            if (destroyWhenDone) Object.Destroy(gameObject);
        }

        // ---- Per frame ---------------------------------------------------------------------------------

        void LateUpdate()
        {
            if (!pivot) return;
            float dt = FrameDelta;
            time += dt;

            Vector3 offset = Vector3.zero;          // root space
            Quaternion extra = Quaternion.identity; // root space, applied after facing
            Vector3 scale = Vector3.one;
            float crouch = 0f, hover = look.Hover;
            float t = time * look.IdleHz * Mathf.PI * 2f + phase;
            bool disguised = unit != null && unit.IsDisguised;

            Idle(t, disguised, ref offset, ref extra, ref scale, ref hover);
            if (enterAge < 1f) Enter(dt, ref offset, ref scale);
            if (travelAge >= 0f) Travelling(dt, ref offset, ref extra, ref crouch);
            if (strikeAge >= 0f) Striking(dt, ref offset, ref extra, ref crouch);
            RunImpacts(dt);

            // Facing: exponential smoothing toward the player, clamped so the face stays readable from the camera.
            Vector3 aim = HoldFacing || disguised && look.Move != EnemyMoveStyle.Glide ? Vector3.back : faceTarget;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(Vector3.back, aim, Vector3.up), -70f, 70f) + twitchYaw;
            float rate = look.Move == EnemyMoveStyle.Lumber ? 5f : look.Move == EnemyMoveStyle.Dash ? 16f : 9f;
            facing = Quaternion.Slerp(facing, Quaternion.Euler(0f, yaw, 0f), 1f - Mathf.Exp(-rate * dt));

            Spring(dt);
            if (dying) Dying(dt, ref offset, ref extra, ref scale, ref hover);
            if (!pivot.gameObject.activeSelf) return;

            float s = Mathf.Clamp(squash + crouch, -.45f, .45f);
            scale = Vector3.Scale(scale, new Vector3(1f + .5f * s, 1f - s, 1f + .5f * s));

            // Root space → the container's space (Pack B models sit in a container turned 180°).
            Quaternion toContainer = Quaternion.Inverse(transform.rotation) * container.rotation;
            Vector3 local = offset + Vector3.up * hover;
            pivot.localPosition = container.InverseTransformVector(transform.TransformVector(local));
            pivot.localRotation = Quaternion.Inverse(toContainer) * (facing * extra) * toContainer;
            pivot.localScale = scale * look.Scale;

            UpdateLook(dt, disguised);
        }

        void Idle(float t, bool disguised, ref Vector3 offset, ref Quaternion extra, ref Vector3 scale, ref float hover)
        {
            float a = look.IdleAmount;
            switch (look.Move)
            {
                case EnemyMoveStyle.Skitter:
                    // Spidery: a low scuttle bob and sudden twitches of the head.
                    offset.y += a * Mathf.Abs(Mathf.Sin(t));
                    int beat = Mathf.FloorToInt(time * look.IdleHz * .55f + phase);
                    if (beat != twitchBeat)
                    {
                        twitchBeat = beat;
                        twitchYaw = (Mathf.Repeat(beat * 0.7548777f + phase, 1f) - .5f) * 30f;
                    }
                    extra *= Quaternion.Euler(4f * Mathf.Sin(t * 2f), 0f, 0f);
                    break;
                case EnemyMoveStyle.Dash:
                    // Restless: vibrating on the toes, leaning forward.
                    offset.y += a * Mathf.Abs(Mathf.Sin(t));
                    extra *= Quaternion.Euler(-7f, 0f, 3f * Mathf.Sin(t * .5f));
                    break;
                case EnemyMoveStyle.Lumber:
                    // Heavy: a slow waddle from foot to foot, breathing like a bellows.
                    offset.y += a * .5f * Mathf.Abs(Mathf.Sin(t));
                    extra *= Quaternion.Euler(0f, 0f, 5f * Mathf.Sin(t));
                    scale.y *= 1f + .035f * Heartbeat(time);
                    break;
                case EnemyMoveStyle.Hop:
                    // A chest does not breathe. Almost.
                    scale.y *= 1f + a * Mathf.Sin(t);
                    if (!disguised) offset.y += .03f * Mathf.Abs(Mathf.Sin(t * 6f));
                    break;
                case EnemyMoveStyle.Glide:
                    offset.x += a * 2f * Mathf.Sin(t);
                    offset.y += a * Mathf.Sin(t * 2f);
                    extra *= Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(t));
                    break;
                case EnemyMoveStyle.Flap:
                    // A statue until it wakes; then it hangs in the air on beating wings.
                    if (!disguised)
                    {
                        hover += .24f + .06f * Mathf.Sin(t * 6f);
                        extra *= Quaternion.Euler(8f, 0f, 0f);
                    }
                    break;
                default:
                    // Will-o'-wisp: a lazy figure eight with a flickering core.
                    offset.x += .12f * Mathf.Sin(t);
                    offset.z += .06f * Mathf.Sin(t * 2f);
                    offset.y += a * Mathf.Sin(t * 1.3f);
                    scale *= 1f + .05f * (Mathf.PerlinNoise(time * 9f, phase) - .5f);
                    break;
            }
        }

        /// <summary>Two beats and a pause, like a heart. 0..1.</summary>
        public static float Heartbeat(float seconds)
        {
            float f = Mathf.Repeat(seconds * .9f, 1f);
            float b1 = (f - .05f) / .06f, b2 = (f - .24f) / .07f;
            return Mathf.Exp(-b1 * b1) + .65f * Mathf.Exp(-b2 * b2);
        }

        void Enter(float dt, ref Vector3 offset, ref Vector3 scale)
        {
            float before = enterAge;
            enterAge += dt;
            switch (look.Move)
            {
                case EnemyMoveStyle.Skitter:
                    {
                        float k = Mathf.Clamp01(enterAge / .3f);
                        offset.y += .9f * (1f - k * k);
                        if (before < .3f && enterAge >= .3f) squashVelocity += 3.5f;
                        break;
                    }
                case EnemyMoveStyle.Dash:
                    {
                        float k = Mathf.Clamp01(enterAge / .2f);
                        offset.x -= 1.1f * (1f - k) * (1f - k);
                        if (k < 1f) Afterimage(.12f);
                        break;
                    }
                case EnemyMoveStyle.Lumber:
                    {
                        float k = Mathf.Clamp01(enterAge / .55f);
                        offset.y -= .55f * (1f - Mathf.SmoothStep(0f, 1f, k));
                        if (before == 0f && enterAge > 0f) EnemyFx.Ring(Space, FloorPoint(), look.Glow, 10, 1.8f, .05f, .4f);
                        break;
                    }
                case EnemyMoveStyle.Glide:
                    {
                        // Rises out of its own shadow.
                        float k = Mathf.Clamp01(enterAge / .75f);
                        float e = 1f - Mathf.Pow(1f - k, 3f);
                        offset.y -= .95f * (1f - e);
                        scale.y *= Mathf.Lerp(1.5f, 1f, e);
                        break;
                    }
                case EnemyMoveStyle.Float:
                    {
                        float k = Mathf.Clamp01(enterAge / .45f);
                        scale *= Mathf.Max(.01f, EaseOutBack(k, 1.6f));
                        if (before == 0f && enterAge > 0f) Sparkle(8);
                        break;
                    }
                default:
                    enterAge = 99f;
                    break;
            }
            if (enterAge >= 1f) enterAge = 99f;
        }

        void Travelling(float dt, ref Vector3 offset, ref Quaternion extra, ref float crouch)
        {
            travelAge += dt;
            float u = Mathf.Clamp01(travelAge / travelTime);
            Vector3 dir = lastTravelDirection;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            const float A = .18f, Back = .1f;
            Vector3 start = travelFrom - dir * Back;
            float hop = 0f, lean = 0f;
            if (u < A)
            {
                // Anticipation: a small step back and a crouch.
                float k = Mathf.Sin(u / A * Mathf.PI * .5f);
                offset += travelFrom - dir * (Back * k);
                crouch += .14f * k;
            }
            else
            {
                float v = (u - A) / (1f - A);
                float e = EaseOutBack(v, look.Move == EnemyMoveStyle.Glide ? .6f : 1.3f);
                offset += Vector3.LerpUnclamped(start, Vector3.zero, e);
                float arc = Mathf.Sin(Mathf.PI * v);
                switch (look.Move)
                {
                    case EnemyMoveStyle.Skitter:
                        hop = .06f * Mathf.Abs(Mathf.Sin(3f * Mathf.PI * v));
                        offset += side * (.06f * Mathf.Sin(3f * Mathf.PI * v) * (1f - v));
                        break;
                    case EnemyMoveStyle.Dash:
                        hop = .03f * arc;
                        if (travelEvents < 3 && v > .2f + travelEvents * .22f)
                        {
                            travelEvents++;
                            Afterimage();
                        }
                        break;
                    case EnemyMoveStyle.Lumber:
                        hop = .1f * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * v));
                        if (travelEvents < 1 && v > .5f)
                        {
                            travelEvents++;
                            EnemyFx.Ring(Space, FloorPoint(), look.Glow, 8, 1.4f, .045f, .3f);
                        }
                        break;
                    case EnemyMoveStyle.Hop: hop = .45f * arc; break;
                    case EnemyMoveStyle.Flap: hop = .55f * arc; break;
                    case EnemyMoveStyle.Float: hop = .2f * arc; break;
                }
                lean = 14f * arc;
            }
            offset.y += hop;
            if (side.sqrMagnitude > 1e-4f) extra = Quaternion.AngleAxis(lean, side) * extra;
            if (u >= 1f)
            {
                travelAge = -1f;
                squashVelocity += look.Move switch
                {
                    EnemyMoveStyle.Hop => 5.5f,
                    EnemyMoveStyle.Lumber => 4.5f,
                    EnemyMoveStyle.Flap => 3.2f,
                    EnemyMoveStyle.Skitter => 2.2f,
                    EnemyMoveStyle.Dash => 1.2f,
                    _ => .6f,
                };
                if (look.Move == EnemyMoveStyle.Lumber) EnemyFx.Ring(Space, FloorPoint(), look.Glow, 12, 1.8f, .05f, .35f);
            }
        }

        void Striking(float dt, ref Vector3 offset, ref Quaternion extra, ref float crouch)
        {
            strikeAge += dt;
            Vector3 d = strikeDirection;
            bool slam = d == Vector3.zero;
            Vector3 side = slam ? Vector3.right : Vector3.Cross(Vector3.up, d);
            float pitch;
            if (strikeAge < Windup)
            {
                float k = 1f - Mathf.Pow(1f - strikeAge / Windup, 2f);
                offset += slam ? Vector3.up * (.32f * k) : -d * (.14f * k);
                crouch += slam ? -.12f * k : .12f * k;
                pitch = -14f * k;
            }
            else if (strikeAge < Windup + Hit)
            {
                float k = (strikeAge - Windup) / Hit;
                k *= k;
                offset += slam ? Vector3.up * (.32f * (1f - k)) : Vector3.LerpUnclamped(-d * .14f, d * .42f, k);
                pitch = Mathf.Lerp(-14f, 20f, k);
            }
            else
            {
                if (!strikeLanded)
                {
                    strikeLanded = true;
                    HitStop(.07f);
                    Impact?.Invoke(slam ? .09f : .07f);
                    squashVelocity += slam ? 5f : 2.5f;
                    Vector3 at = slam ? FloorPoint() : Space.InverseTransformPoint(transform.TransformPoint(d * .55f + Vector3.up * .3f));
                    if (slam) EnemyFx.Ring(Space, at, look.Glow, 14, 2.2f, .05f, .35f);
                    else EnemyFx.Burst(Space, at, look.Glow, 1f, 9, 2.4f, .045f, .3f, 6f, d * 1.2f);
                }
                float k = Mathf.Clamp01((strikeAge - Windup - Hit) / Recover);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                offset += slam ? Vector3.zero : Vector3.Lerp(d * .42f, Vector3.zero, e);
                pitch = Mathf.Lerp(20f, 0f, e);
                if (k >= 1f) strikeAge = -1f;
            }
            if (!slam) extra = Quaternion.AngleAxis(pitch, side) * extra;
        }

        void RunImpacts(float dt)
        {
            for (int i = impacts.Count - 1; i >= 0; i--)
            {
                var (at, stop, shake) = impacts[i];
                at -= dt;
                if (at > 0f)
                {
                    impacts[i] = (at, stop, shake);
                    continue;
                }
                impacts.RemoveAt(i);
                HitStop(stop);
                Impact?.Invoke(shake);
                squashVelocity += 1.5f;
            }
        }

        void Spring(float dt)
        {
            // Damped spring, fixed 240 Hz substeps: the same wobble at any frame rate.
            const float K = 320f, Damping = 10f, SubStep = 1f / 240f;
            springClock += dt;
            int guard = 0;
            while (springClock >= SubStep && guard++ < 48)
            {
                springClock -= SubStep;
                squashVelocity += (-K * squash - Damping * squashVelocity) * SubStep;
                squash += squashVelocity * SubStep;
            }
            if (guard >= 48) springClock = 0f;
        }

        void Dying(float dt, ref Vector3 offset, ref Quaternion extra, ref Vector3 scale, ref float hover)
        {
            deathAge += dt;
            float d = deathAge;
            Color glow = look.Glow;
            switch (look.Death)
            {
                case EnemyDeathStyle.IntoPortal:
                    {
                        // Smazen: a startled hop, then it spirals down into its own portal.
                        if (d < .15f) offset.y += .14f * Mathf.Sin(d / .15f * Mathf.PI * .5f);
                        else
                        {
                            float k = Mathf.Clamp01((d - .15f) / .75f);
                            k *= k;
                            offset.y += .14f * (1f - k) - .8f * k;
                            extra = Quaternion.Euler(0f, 900f * k, 0f) * extra;
                            scale *= 1f - .75f * k;
                            if (Step(1)) EnemyFx.Ring(Space, FloorPoint(), glow, 12, 1.2f, .04f, .5f);
                        }
                        if (d >= .9f && Step(2))
                        {
                            EnemyFx.Burst(Space, FloorPoint(), glow, 1f, 12, 1.4f, .05f, .6f, -1.5f, Vector3.up * .6f);
                            Finish();
                        }
                        break;
                    }
                case EnemyDeathStyle.IntoTrail:
                    {
                        // Skokren: stretched thin along its own trail and gone in a streak of ghosts.
                        float k = Mathf.Clamp01(d / .5f);
                        Vector3 trail = -lastTravelDirection;
                        if (Mathf.Abs(trail.x) + Mathf.Abs(trail.z) < .1f) trail = Vector3.forward;
                        offset += trail * (.9f * k * k);
                        scale = Vector3.Scale(scale, new Vector3(1f - .8f * k, 1f - .6f * k, 1f + 1.8f * k));
                        if (d > deathStep * .07f && deathStep < 7)
                        {
                            deathStep++;
                            Afterimage(.22f);
                        }
                        if (k >= 1f && deathStep < 99)
                        {
                            deathStep = 99;
                            EnemyFx.Burst(Space, BodyCenter(), glow, 1f, 14, 1.2f, .04f, .45f, 0f, trail * 2.6f);
                            Finish();
                        }
                        break;
                    }
                case EnemyDeathStyle.Burst:
                    {
                        // Magmin: swells, shakes, glows white-hot and bursts in a ring of sparks.
                        float k = Mathf.Clamp01(d / .42f);
                        scale *= 1f + .55f * k * k;
                        offset += new Vector3(Mathf.Sin(d * 90f), 0f, Mathf.Cos(d * 77f)) * (.03f * k);
                        if (Step(1)) Flash(Color.Lerp(glow, Color.white, .4f), .45f, 3.5f);
                        if (k >= 1f && Step(2))
                        {
                            EnemyFx.Ring(Space, FloorPoint(), glow, 28, 4.2f, .06f, .55f);
                            EnemyFx.Ring(Space, FloorPoint(), look.Eyes, 14, 2.6f, .05f, .45f);
                            EnemyFx.Burst(Space, BodyCenter(), look.Eyes, 1f, 12, 3.2f, .05f, .6f, 9f, Vector3.up * 2f);
                            Impact?.Invoke(.1f);
                            Finish();
                        }
                        break;
                    }
                case EnemyDeathStyle.Planks:
                    {
                        // Mimic: the lid slams shut, the chest shudders and flies apart into planks.
                        if (Step(1)) squashVelocity += 6f;
                        offset.x += Mathf.Sin(d * 70f) * .025f * Mathf.Clamp01(d / .1f);
                        if (d >= .32f && Step(2))
                        {
                            Vector3 c = BodyCenter();
                            EnemyFx.Burst(Space, c, new Color(.36f, .2f, .1f), 0f, 10, 3f, .16f, .9f, 10f,
                                Vector3.up * 2.2f, 1f, new Vector3(.4f, .25f, 2f));
                            EnemyFx.Burst(Space, c, new Color(.95f, .72f, .28f), .8f, 6, 2.4f, .05f, .7f, 9f, Vector3.up * 1.6f);
                            EnemyFx.Burst(Space, c, look.Eyes, 1f, 6, 1.6f, .04f, .5f, 4f, Vector3.up);
                            Impact?.Invoke(.06f);
                            Finish();
                        }
                        break;
                    }
                case EnemyDeathStyle.Ash:
                    {
                        // Tenegran: a white flash, then it crumbles from the top into drifting ash.
                        if (Step(1))
                        {
                            Flash(Color.white, .3f, 5f);
                            EnemyFx.Burst(Space, BodyCenter(), Color.white, 1f, 12, 2.6f, .035f, .35f, 0f);
                        }
                        float k = Mathf.Clamp01((d - .14f) / .7f);
                        scale = Vector3.Scale(scale, new Vector3(1f - .35f * k, Mathf.Max(.02f, 1f - k), 1f - .35f * k));
                        if (d > .14f && d > .14f + deathStep * .07f && deathStep < 12)
                        {
                            deathStep++;
                            EnemyFx.Burst(Space, BodyCenter() + Vector3.up * (.25f * (1f - k)), new Color(.16f, .16f, .2f), 0f,
                                4, .6f, .045f, .9f, -.6f, new Vector3(.2f, .3f, .4f));
                        }
                        if (k >= 1f && deathStep < 99)
                        {
                            deathStep = 99;
                            Finish();
                        }
                        break;
                    }
                case EnemyDeathStyle.Petrify:
                    {
                        // Gargoyle: turns to dead stone, shivers and splits apart.
                        if (Step(1))
                        {
                            stone = true;
                            lookDirty = true;
                        }
                        offset.x += Mathf.Sin(d * 80f) * .015f * Mathf.Clamp01(d / .4f);
                        if (d >= .45f && Step(2))
                        {
                            Vector3 c = BodyCenter();
                            Color rock = new(.4f, .41f, .43f);
                            Vector3 across = transform.InverseTransformDirection(pivot.right);
                            EnemyFx.Burst(Space, c - across * .15f, rock, 0f, 1, .3f, .32f, 1.1f, 12f, -across * 1.6f + Vector3.up * 2f);
                            EnemyFx.Burst(Space, c + across * .15f, rock, 0f, 1, .3f, .3f, 1.1f, 12f, across * 1.6f + Vector3.up * 2f);
                            EnemyFx.Burst(Space, c, rock, 0f, 16, 2.4f, .07f, .9f, 10f, Vector3.up);
                            EnemyFx.Burst(Space, c, look.Eyes, 1f, 4, 1.2f, .04f, .5f, 3f);
                            Impact?.Invoke(.08f);
                            Finish();
                        }
                        break;
                    }
                default:
                    {
                        // Will-o'-wisp: a last flare, then it collapses into a single point.
                        if (d < .12f) scale *= 1f + .35f * d / .12f;
                        else
                        {
                            float k = Mathf.Clamp01((d - .12f) / .38f);
                            scale *= Mathf.Max(.02f, 1.35f * (1f - k * k));
                            hover *= 1f - .5f * k;
                        }
                        if (Step(1)) Flash(glow, .5f, 3f);
                        if (d >= .5f && Step(2))
                        {
                            Vector3 c = BodyCenter();
                            EnemyFx.Burst(Space, c, look.Eyes, 1f, 8, 2.2f, .04f, .45f, 0f);
                            EnemyFx.Burst(Space, c, glow, 1f, 8, 1.2f, .03f, .6f, -1f);
                            Finish();
                        }
                        break;
                    }
            }
        }

        bool Step(int index)
        {
            if (deathStep >= index) return false;
            deathStep = index;
            return true;
        }

        void UpdateLook(float dt, bool disguised)
        {
            // Mimic and the sleeping Gargoyle must pass for furniture; the Tenegran in shadow is only half there.
            float rimTarget = dying && stone ? 0f
                : disguised ? look.Move == EnemyMoveStyle.Glide ? .45f : 0f
                : 1f;
            float eyeTarget = stone ? 0f : disguised && look.Move != EnemyMoveStyle.Glide ? 0f : 1f;
            float k = 1f - Mathf.Exp(-7f * dt);
            float rim = rimLevel < 0f ? rimTarget : Mathf.Lerp(rimLevel, rimTarget, k);
            float eye = eyeLevel < 0f ? eyeTarget : Mathf.Lerp(eyeLevel, eyeTarget, k);
            bool flashing = flashAge < flashTime;
            if (flashing) flashAge += dt;
            if (lookDirty || flashing || Mathf.Abs(rim - rimLevel) > .004f || Mathf.Abs(eye - eyeLevel) > .004f)
            {
                rimLevel = rim;
                eyeLevel = eye;
                lookDirty = false;
                float f = flashing ? flashStrength * Mathf.Pow(1f - Mathf.Clamp01(flashAge / flashTime), 2f) : 0f;
                Color flash = flashColor * f;
                Color rimColor = stone ? new Color(.25f, .25f, .27f) : look.Glow * (1.7f * rim);
                foreach (Slot slot in slots)
                {
                    if (!slot.renderer) continue;
                    slot.renderer.GetPropertyBlock(block, slot.index);
                    block.SetColor(RimColorId, rimColor);
                    block.SetFloat(RimStrengthId, 1.3f);
                    block.SetFloat(RimPowerId, 2.3f);
                    block.SetFloat(BacklightId, 0f);
                    Color baseEmission = stone ? Color.black : slot.eyes ? look.Eyes * (2.4f * eye) : slot.emission;
                    block.SetColor(EmissionId, baseEmission + flash);
                    slot.renderer.SetPropertyBlock(block, slot.index);
                }
            }

            if (!sigil) return;
            float sigilTarget = dying ? 0f : disguised ? look.Move == EnemyMoveStyle.Glide ? .5f : 0f : 1f;
            sigilLevel = Mathf.Lerp(sigilLevel, sigilTarget, 1f - Mathf.Exp(-6f * dt));
            bool show = sigilLevel > .02f;
            if (sigil.gameObject.activeSelf != show) sigil.gameObject.SetActive(show);
            float pulse = look.Move == EnemyMoveStyle.Lumber ? .08f * Heartbeat(time) : .04f * Mathf.Sin(time * 3f + phase);
            sigil.localScale = Vector3.one * (look.SigilRadius * sigilLevel * (1f + pulse));
            sigil.localRotation = Quaternion.Euler(0f, time * (look.Move == EnemyMoveStyle.Skitter ? 40f : 12f), 0f);
        }

        static float EaseOutBack(float x, float c1)
        {
            float c3 = c1 + 1f, m = x - 1f;
            return 1f + c3 * m * m * m + c1 * m * m;
        }
    }
}
