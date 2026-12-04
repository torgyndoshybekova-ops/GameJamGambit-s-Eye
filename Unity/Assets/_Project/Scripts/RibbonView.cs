using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Horse.Gameplay
{
    // Every strip, tile, wall, torch, light pool, mimic, knight, jump trail and hint lives for the lifetime of the scene.
    internal sealed class RibbonView
    {
        const int RowCount = 24;
        const float TileYOffset = -.3f;
        const float WallHalfOffset = 1.02f; // Leaves crisp 0.27m curb gutter so torches NEVER overlap col 0 / col 4 tiles
        const float BridgeEdgeHalfOffset = .80f; // Per Art/Scripts/README.md: SM_Bridge_Edge sits 0.8m outside edge tile centre
        const float StartKnightYawDeg = -115f; // Profile turned ~25-30 deg toward camera at start (shows head/mane, not back)
        const float KnightTurnSmoothTime = .052f; // Reaches jump heading smoothly in ~0.15s
        const float MarkFadeSeconds = .24f;
        const float CaptureFlashSeconds = .16f;
        const float MimicOpenHoldTime = .155f;
        const float EyelidOpenPeakTime = .1667f; // Frame 10 / 60fps of SM_Tile_Mimic_Dream_Eyelid A_Mimic_Bite
        const float EyelidReadDuration = .86f;   // Reveal -> pupil narrow & spark drain -> blink -> close & seal
        const float TrailHoldSeconds = .28f;
        const float TrailFadeSeconds = .32f;

        sealed class MimicSlot
        {
            public readonly Transform root;
            public readonly Transform jawFar;
            public readonly Transform mouthPool;
            public readonly MeshRenderer mouthPoolRenderer;
            readonly bool isEyelidMimic;
            readonly MeshRenderer closedTile;
            readonly MeshRenderer[] animatedRenderers;
            readonly MeshRenderer eyeRootRenderer;
            readonly MaterialPropertyBlock eyePropBlock;
            readonly List<(MeshRenderer renderer, int matIndex)> shellSlots = new List<(MeshRenderer, int)>(4);
            public readonly PlayableGraph graph;
            public readonly AnimationClipPlayable clipPlayable;
            public readonly float clipLength;
            public bool active;
            public Cell cell;
            public bool holdingOpen;
            public bool closingDown;
            public bool playingBite;
            public bool playingReadSequence;
            public bool loggedPeak;
            public float animTime;
            public float breathClock;
            public float readElapsed;
            float readStartOpen;
            float pupilContract;
            float drainFlash;
            Vector2 gazeDir;

            public float DrainFlash => drainFlash;
            public bool IsEyelidMimic => isEyelidMimic;

            public MimicSlot(Transform parent, GameObject prefab, AnimationClip clip,
                Action<Transform> applyMaterials, Material jellyRole, Mesh softTile, Material dreamEyeMat,
                Mesh quadMesh, Material poolMat, int index)
            {
                var inst = Object.Instantiate(prefab, parent);
                inst.name = $"SM_Tile_Mimic_{index}";
                root = inst.transform;
                root.localRotation = Quaternion.identity;
                applyMaterials(root);

                isEyelidMimic = jellyRole && softTile && prefab.name.IndexOf("Eyelid", StringComparison.OrdinalIgnoreCase) >= 0;
                if (jellyRole && softTile)
                {
                    // Match floating Dream SM_Tile_Soft 4.5cm gap so closed & open eyelid tiles align cleanly on the grid
                    root.localScale = new Vector3(.955f, 1f, .955f);
                    animatedRenderers = root.GetComponentsInChildren<MeshRenderer>(true);
                    foreach (var r in animatedRenderers)
                    {
                        var mats = r.sharedMaterials;
                        for (int m = 0; m < mats.Length; m++)
                            if (mats[m] == jellyRole) shellSlots.Add((r, m));
                    }
                    if (shellSlots.Count > 0)
                    {
                        // The board shader is translucent. Use the board mesh at rest so the iris stays concealed.
                        var tile = Group(root, "ClosedTile");
                        tile.gameObject.AddComponent<MeshFilter>().sharedMesh = softTile;
                        closedTile = AddRenderer(tile);
                        closedTile.sharedMaterial = jellyRole;
                        closedTile.enabled = false;
                        shellSlots.Add((closedTile, 0));
                    }
                }

                if (isEyelidMimic && dreamEyeMat)
                {
                    eyeRootRenderer = root.GetComponent<MeshRenderer>();
                    if (eyeRootRenderer)
                    {
                        var mats = eyeRootRenderer.sharedMaterials;
                        bool replaced = false;
                        for (int m = 0; m < mats.Length; m++)
                        {
                            string mn = mats[m] ? mats[m].name : "";
                            if (mn.Equals("M_Eye", StringComparison.OrdinalIgnoreCase) ||
                                mn.Equals("M_StoneDark", StringComparison.OrdinalIgnoreCase) ||
                                mn.Equals("M_Trim", StringComparison.OrdinalIgnoreCase) ||
                                mn.Equals("M_Knight_Accent", StringComparison.OrdinalIgnoreCase))
                            {
                                mats[m] = dreamEyeMat;
                                replaced = true;
                            }
                        }
                        if (replaced)
                        {
                            eyeRootRenderer.sharedMaterials = mats;
                            eyePropBlock = new MaterialPropertyBlock();
                        }
                    }
                }

                jawFar = FindChildRecursive(root, prefab.name + "_LidFar") ?? FindChildRecursive(root, "SM_Tile_Mimic_JawFar");

                // Warm amber mouth/eye glow pool spilling softly around the active Mimic tile
                if (quadMesh && poolMat)
                {
                    var poolGo = new GameObject("MimicMouthPool");
                    poolGo.transform.SetParent(root, false);
                    poolGo.transform.localPosition = new Vector3(0f, .312f, isEyelidMimic ? .02f : -.18f);
                    poolGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    poolGo.transform.localScale = isEyelidMimic ? new Vector3(1.45f, 1.35f, 1f) : new Vector3(1.55f, 1.45f, 1f);
                    poolGo.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                    mouthPoolRenderer = AddRenderer(poolGo.transform);
                    mouthPoolRenderer.sharedMaterial = poolMat;
                    mouthPool = poolGo.transform;
                    mouthPool.gameObject.SetActive(false);
                }

                var animator = inst.GetComponent<Animator>();
                if (!animator) animator = inst.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                clipLength = clip ? clip.length : .4f;
                if (clip)
                {
                    graph = PlayableGraph.Create($"MimicBite_{index}");
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(graph, "MimicOut", animator);
                    clipPlayable = AnimationClipPlayable.Create(graph, clip);
                    clipPlayable.SetApplyFootIK(false);
                    clipPlayable.SetApplyPlayableIK(false);
                    output.SetSourcePlayable(clipPlayable);
                    graph.Play();
                    Evaluate(0f);
                }
                root.gameObject.SetActive(false);
            }

            public void ApplyShellMaterial(Material shellMat)
            {
                if (!shellMat || shellSlots.Count == 0) return;
                for (int i = 0; i < shellSlots.Count; i++)
                {
                    var (r, idx) = shellSlots[i];
                    if (!r) continue;
                    var mats = r.sharedMaterials;
                    if (idx >= 0 && idx < mats.Length && mats[idx] != shellMat)
                    {
                        mats[idx] = shellMat;
                        r.sharedMaterials = mats;
                    }
                }
            }

            public void PlaceOpenAndHold(Cell targetCell, float centerColumn)
            {
                cell = targetCell;
                active = true;
                holdingOpen = true;
                closingDown = false;
                playingBite = false;
                playingReadSequence = false;
                loggedPeak = false;
                animTime = 0f;
                breathClock = 0f;
                readElapsed = 0f;
                pupilContract = 0f;
                drainFlash = 0f;
                gazeDir = new Vector2(0f, -0.25f);
                root.localPosition = new Vector3(targetCell.Col - centerColumn, TileYOffset, targetCell.Row);
                root.gameObject.SetActive(true);
                if (mouthPool) mouthPool.gameObject.SetActive(true);
                PushEyeParams();
                Evaluate(0f);
            }

            public void PlayFullBite(Cell targetCell, float centerColumn)
            {
                cell = targetCell;
                active = true;
                holdingOpen = false;
                closingDown = false;
                loggedPeak = false;
                animTime = 0f;
                root.localPosition = new Vector3(targetCell.Col - centerColumn, TileYOffset, targetCell.Row);
                root.gameObject.SetActive(true);
                if (mouthPool) mouthPool.gameObject.SetActive(true);
                if (isEyelidMimic)
                {
                    playingBite = false;
                    playingReadSequence = true;
                    readElapsed = 0f;
                    readStartOpen = 0f;
                    pupilContract = 0f;
                    drainFlash = 0f;
                    PushEyeParams();
                }
                else
                {
                    playingReadSequence = false;
                    playingBite = true;
                }
                Evaluate(0f);
            }

            public void TriggerBiteFromCurrent()
            {
                holdingOpen = false;
                closingDown = false;
                if (isEyelidMimic)
                {
                    playingBite = false;
                    playingReadSequence = true;
                    readElapsed = 0f;
                    readStartOpen = Mathf.Clamp(animTime, 0f, EyelidOpenPeakTime);
                }
                else
                {
                    playingReadSequence = false;
                    playingBite = true;
                    animTime = Mathf.Clamp(animTime, 0f, MimicOpenHoldTime);
                }
                if (mouthPool) mouthPool.gameObject.SetActive(true);
            }

            public void BeginClose()
            {
                if (!active || !holdingOpen) return;
                holdingOpen = false;
                closingDown = true;
            }

            public void Hide()
            {
                active = false;
                holdingOpen = false;
                closingDown = false;
                playingBite = false;
                playingReadSequence = false;
                animTime = 0f;
                readElapsed = 0f;
                pupilContract = 0f;
                drainFlash = 0f;
                PushEyeParams();
                if (mouthPool) mouthPool.gameObject.SetActive(false);
                root.gameObject.SetActive(false);
            }

            public float OpenAmount => active ? Mathf.Clamp01(animTime / (isEyelidMimic ? EyelidOpenPeakTime : MimicOpenHoldTime)) : 0f;

            public void Tick(float dt, Vector3 heroLocalPos)
            {
                if (!active) return;

                if (isEyelidMimic)
                {
                    Vector3 delta = heroLocalPos - root.localPosition;
                    Vector2 desiredGaze = new Vector2(delta.x, delta.z);
                    float dist = desiredGaze.magnitude;
                    desiredGaze = dist > .04f
                        ? (desiredGaze / dist) * Mathf.Clamp01(dist / 1.35f)
                        : new Vector2(0f, -.35f);
                    float trackSpeed = playingReadSequence ? 18f : 5.5f;
                    gazeDir = Vector2.MoveTowards(gazeDir, desiredGaze, dt * trackSpeed);
                }

                if (holdingOpen)
                {
                    float peak = isEyelidMimic ? EyelidOpenPeakTime : MimicOpenHoldTime;
                    if (animTime < peak)
                    {
                        animTime = Mathf.Min(peak, animTime + dt);
                        Evaluate(animTime);
                    }
                    else
                    {
                        breathClock += dt;
                        float breath = peak - .007f + .008f * Mathf.Sin(breathClock * 4.2f);
                        Evaluate(Mathf.Clamp(breath, .11f, peak));
                    }
                    if (isEyelidMimic)
                    {
                        pupilContract = Mathf.MoveTowards(pupilContract, .06f, dt * 4f);
                        drainFlash = Mathf.MoveTowards(drainFlash, 0f, dt * 4f);
                        PushEyeParams();
                    }
#if DEVELOPMENT_BUILD
                    if (!loggedPeak && animTime >= .14f)
                    {
                        loggedPeak = true;
                        LogMimicState("open_peak", this);
                    }
#endif
                }
                else if (closingDown)
                {
                    animTime = Mathf.Max(0f, animTime - dt * 1.4f);
                    if (isEyelidMimic)
                    {
                        pupilContract = Mathf.MoveTowards(pupilContract, 0f, dt * 5f);
                        drainFlash = Mathf.MoveTowards(drainFlash, 0f, dt * 5f);
                        PushEyeParams();
                    }
                    Evaluate(animTime);
                    if (animTime <= 0f)
                    {
                        closingDown = false;
                        if (mouthPool) mouthPool.gameObject.SetActive(false);
                    }
                }
                else if (playingReadSequence)
                {
                    // Dream Variant A "Веко" 4-beat sequence on "ПРОЧИТАН!":
                    //  0.00 - 0.10s: Eyelid snaps wide open
                    //  0.10 - 0.50s: Pupil sharply contracts onto the Knight + golden energy sparks drain into the eye
                    //  0.50 - 0.68s: Satisfied quick blink (close -> half reopen)
                    //  0.68 - 0.86s: Eyelid closes and seals seamlessly back into a jelly/honey tile
                    readElapsed += dt;
                    if (readElapsed < .10f)
                    {
                        float u = Mathf.SmoothStep(0f, 1f, readElapsed / .10f);
                        animTime = Mathf.Lerp(readStartOpen, EyelidOpenPeakTime, u);
                        pupilContract = Mathf.Lerp(.06f, .38f, u);
                        drainFlash = Mathf.Lerp(0f, .35f, u);
                    }
                    else if (readElapsed < .50f)
                    {
                        animTime = EyelidOpenPeakTime;
                        float cT = Mathf.Clamp01((readElapsed - .10f) / .07f);
                        pupilContract = Mathf.SmoothStep(.38f, 1f, cT);
                        float dT = Mathf.Clamp01((readElapsed - .10f) / .40f);
                        drainFlash = .38f + .62f * Mathf.Sin(dT * Mathf.PI);
                    }
                    else if (readElapsed < .58f)
                    {
                        float b1 = Mathf.SmoothStep(0f, 1f, (readElapsed - .50f) / .08f);
                        animTime = Mathf.Lerp(EyelidOpenPeakTime, .012f, b1);
                        pupilContract = Mathf.Lerp(1f, .55f, b1);
                        drainFlash = Mathf.Lerp(.38f, .10f, b1);
                    }
                    else if (readElapsed < .68f)
                    {
                        float b2 = Mathf.SmoothStep(0f, 1f, (readElapsed - .58f) / .10f);
                        animTime = Mathf.Lerp(.012f, .125f, b2);
                        pupilContract = Mathf.Lerp(.55f, .24f, b2);
                        drainFlash = Mathf.Lerp(.10f, 0f, b2);
                    }
                    else if (readElapsed < EyelidReadDuration)
                    {
                        float seal = Mathf.SmoothStep(0f, 1f, (readElapsed - .68f) / (EyelidReadDuration - .68f));
                        animTime = Mathf.Lerp(.125f, 0f, seal);
                        pupilContract = Mathf.Lerp(.24f, 0f, seal);
                        drainFlash = 0f;
                    }
                    else
                    {
                        animTime = 0f;
                        pupilContract = 0f;
                        drainFlash = 0f;
                        playingReadSequence = false;
                        if (mouthPool) mouthPool.gameObject.SetActive(false);
                    }
                    PushEyeParams();
                    Evaluate(animTime);
#if DEVELOPMENT_BUILD
                    if (!loggedPeak && readElapsed >= .14f)
                    {
                        loggedPeak = true;
                        LogMimicState("eyelid_read_peak", this);
                    }
#endif
                }
                else if (playingBite)
                {
                    animTime += dt;
                    if (animTime >= clipLength)
                    {
                        animTime = clipLength;
                        playingBite = false;
                        if (mouthPool) mouthPool.gameObject.SetActive(false);
                    }
                    Evaluate(animTime);
#if DEVELOPMENT_BUILD
                    if (!loggedPeak && animTime >= .12f)
                    {
                        loggedPeak = true;
                        LogMimicState("bite_peak", this);
                    }
#endif
                }
            }

            void PushEyeParams()
            {
                if (!eyeRootRenderer || eyePropBlock == null) return;
                eyePropBlock.SetVector(EyeParamsProp, new Vector4(pupilContract, gazeDir.x, gazeDir.y, drainFlash));
                eyeRootRenderer.SetPropertyBlock(eyePropBlock);
            }

            void Evaluate(float timeSec)
            {
                if (closedTile)
                {
                    bool closed = timeSec <= .0005f || timeSec >= clipLength;
                    if (mouthPool && mouthPool.gameObject.activeSelf == closed) mouthPool.gameObject.SetActive(!closed);
                    if (closedTile.enabled != closed)
                    {
                        closedTile.enabled = closed;
                        foreach (var renderer in animatedRenderers) renderer.enabled = !closed;
                    }
                }
                if (!graph.IsValid()) return;
                clipPlayable.SetTime(timeSec);
                graph.Evaluate(0f);
            }

            public void Dispose()
            {
                if (graph.IsValid()) graph.Destroy();
            }
        }

        struct TorchAnchor
        {
            public Transform flame;
            public bool isLeft;
            public int rowSlot;
        }

        readonly Transform[] rows = new Transform[RowCount];
        readonly MeshRenderer[] fallbackRowRenderers = new MeshRenderer[RowCount];
        readonly int[] rowIndices = new int[RowCount];

        // Per-cell floor & rune pools (art models)
        readonly Transform[,] floorCells;
        readonly MeshFilter[,] floorFilters;
        readonly MeshRenderer[,] floorRenderers;
        readonly Transform[,] runeCells;
        readonly Transform[,] runeGlyphs;
        readonly MeshRenderer[,] runeGlyphRenderers;

        // Intact floor tile (SM_Tile_Floor_00, ~70%) + cracked floor variants (SM_Tile_Floor_01..03, ~30%)
        readonly Mesh intactFloorMesh;
        readonly Material[] intactFloorMaterials;
        readonly Mesh[] floorVariantMeshes;
        readonly Material[][] floorVariantMaterials;
        readonly bool useArtFloor, useArtRune, useArtMimic, useArtKnight;
        readonly bool floatingBoard, checkerboardTiles, useJellyTiles, useGoldenDiamondMarks;

        // Dream theme: smooth pillowed jelly/honey tile mesh, golden diamond mark meshes & live-switchable presets
        readonly Mesh jellyTileMesh, diamondBaseMesh, diamondGoldMesh;
        readonly Material jellyDarkMat, jellyLightMat, dreamDiamondBaseMat, dreamDiamondGoldMat, dreamMimicEyeMat;
        readonly bool isDreamEyelidMimic;
        readonly TileMaterialPreset[] tilePresets;
        int activePresetIndex;
        TileSurfaceStyle activeDarkStyle, activeLightStyle;
        Color activeMimicShift;

        struct TileSpring
        {
            public bool active;
            public float elapsed;
            public float delay;
            public float duration;
            public float amplitude;
            public float cycles;
            public float damping;
            public float jiggleStrength;
            public float dirX;
            public float dirZ;
            public float impactTime;
            public Color impactColor;
        }

        struct Spark3D
        {
            public Transform transform;
            public MeshRenderer renderer;
            public Vector3 velocity;
            public Vector3 spin;
            public Color color;
            public float elapsed;
            public float delay;
            public float lifetime;
            public float gravity;
            public float baseScale;
            public bool active;
            // Homing vortex mode: energy sparks sucked out of the Knight directly into the Dream Eyelid Mimic eye
            public bool homing;
            public Vector3 startPos;
            public Vector3 targetPos;
            public float swirlDir;
            public float swirlRadius;
            public float arcHeight;
        }

        // 3D Knight visual rotation, projected blob shadow & landing squash animation (A_Knight_Land on child SM_Knight_Body)
        static readonly int ShadowOpacityProp = Shader.PropertyToID("_Opacity");
        readonly Transform knightVisual;
        readonly Transform knightBody;
        readonly Transform knightShadow;
        readonly Material knightShadowMat;
        readonly Vector2 shadowCastDirXZ;
        readonly PlayableGraph knightGraph;
        readonly AnimationClipPlayable knightLandPlayable;
        readonly float knightLandLength;
        readonly DiceHeroActor diceHero;
        bool knightLanding;
        float knightLandTime;
        float knightYaw = StartKnightYawDeg, knightTargetYaw = StartKnightYawDeg, knightYawVel;
        float knightTiltDeg;
#if DEVELOPMENT_BUILD
        bool knightLandLogged;
#endif

        // Per-cell tile depression, spring bounce & neighbor ripple wave + pooled 3D impact/drain sparks (zero GC)
        readonly TileSpring[,] tileSprings;
        readonly Spark3D[] worldSparks = new Spark3D[32];
        readonly MaterialPropertyBlock sparkTint = new MaterialPropertyBlock();
        int nextSparkIdx;
        uint sparkRng = 0xCAFEBABEu;

        // Per-row zone decor containers (Corridor / Column Hall / Chasm Bridge / Crypt — zero runtime Instantiate!)
        readonly GameObject[] rowCorridorDecor = new GameObject[RowCount];
        readonly GameObject[] rowHallDecor = new GameObject[RowCount];
        readonly GameObject[] rowBridgeDecor = new GameObject[RowCount];
        readonly GameObject[] rowCryptDecor = new GameObject[RowCount];
        readonly List<GameObject> sarcophagusCandles = new List<GameObject>(16);
        readonly bool hasHallDecor, hasBridgeDecor, hasCryptDecor;

        // Legacy procedural mark fallback
        readonly Transform[,] marks;
        readonly MeshRenderer[,] markGoldRenderers;

        readonly bool[,] markExists;
        readonly bool[,] markConsumed;
        readonly bool[,] markInWindow;
        readonly bool[,] markHiddenByMimic;
        readonly float[,] markReveal;

        // Wall torches & 3 pooled realtime URP point lights near knight/mimic (<= 4 budget)
        readonly List<TorchAnchor> torchAnchors = new List<TorchAnchor>(16);
        readonly Light leftTorchLight, rightTorchLight, accentPointLight;

        // Sleek glowing mint corner brackets (⌜ ⌝ ⌞ ⌟) for legal landings
        readonly Transform[] hints = new Transform[JumpDirs.Count];
        readonly MeshRenderer[][] hintMintRenderers = new MeshRenderer[JumpDirs.Count][];
        readonly Transform[] fallbackBadges = new Transform[JumpDirs.Count];
        readonly Transform[] closedEyes = new Transform[2];

        // Glowing mint L-shaped jump trajectory ("буква Г", matches concept PNG & MP4)
        readonly Transform trailRoot, trailOriginOutline, trailLegForward, trailLegLateral, trailElbow, trailArrow;
        readonly Transform trailPoolOrigin, trailPoolTarget;
        readonly Material trailMintMat, trailPoolMat;
        readonly Color trailMintBase, trailMintHdr;
        Cell trailFrom, trailTo;
        bool trailActive, trailJumping;
        float trailFadeTimer;

        // Fork mark cells tracked for strictly identical synchronized pulsation
        readonly Cell[] forkMarkCells = new Cell[JumpDirs.Count];
        int forkMarkCount;

        // Pooled 3D Mimics (2 slots)
        readonly MimicSlot[] mimicSlots = new MimicSlot[2];
        int nextMimicSlot;

        // Procedural fallback mimic jaws
        readonly Transform[] fallbackJaws = new Transform[2];
        readonly Transform fallbackMimicTile;

        readonly Transform actor, belt, captureFlash;
        readonly MeshRenderer captureFlashRenderer;
        readonly List<Object> owned = new List<Object>();
        readonly Dictionary<string, Material> roleMaterials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        readonly Material stoneMat, wallStoneMat, curbMat, hintMintMat, mouthPoolMat;
        readonly Mesh cube, quad;

        readonly MaterialPropertyBlock tileTint = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock tileWobbleBlock = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock markTint = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock captureTint = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock hintPulseTint = new MaterialPropertyBlock();
        static readonly int SurfaceColor = Shader.PropertyToID("_Color");
        static readonly int ShadeMinProp = Shader.PropertyToID("_ShadeMin");
        static readonly int EmissionProp = Shader.PropertyToID("_EmissionColor");
        static readonly int RimColorProp = Shader.PropertyToID("_RimColor");
        static readonly int RimPowerProp = Shader.PropertyToID("_RimPower");
        static readonly int RimStrengthProp = Shader.PropertyToID("_RimStrength");
        static readonly int BacklightStrengthProp = Shader.PropertyToID("_BacklightStrength");
        static readonly int MetallicProp = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessProp = Shader.PropertyToID("_Smoothness");
        static readonly int HeroFalloffProp = Shader.PropertyToID("_HeroFalloff");
        static readonly int BevelGlintProp = Shader.PropertyToID("_BevelGlint");
        static readonly int LacquerPatternProp = Shader.PropertyToID("_LacquerPattern");
        static readonly int EyeParamsProp = Shader.PropertyToID("_EyeParams");
        static readonly int HeroPosGlobalProp = Shader.PropertyToID("_HorseHeroPos");
        static readonly int FalloffProp = Shader.PropertyToID("_Falloff");
        static readonly int SSSColorProp = Shader.PropertyToID("_SSSColor");
        static readonly int SpecColorProp = Shader.PropertyToID("_SpecColor");
        static readonly int ImpactColorProp = Shader.PropertyToID("_ImpactColor");
        static readonly int CenterAlphaProp = Shader.PropertyToID("_CenterAlpha");
        static readonly int EdgeAlphaProp = Shader.PropertyToID("_EdgeAlpha");
        static readonly int SSSStrengthProp = Shader.PropertyToID("_SSSStrength");
        static readonly int SSSWrapProp = Shader.PropertyToID("_SSSWrap");
        static readonly int SSSPowerProp = Shader.PropertyToID("_SSSPower");
        static readonly int SSSDistortionProp = Shader.PropertyToID("_SSSDistortion");
        static readonly int SpecStrengthProp = Shader.PropertyToID("_SpecStrength");
        static readonly int BroadSpecStrengthProp = Shader.PropertyToID("_BroadSpecStrength");
        static readonly int EnvReflectStrengthProp = Shader.PropertyToID("_EnvReflectStrength");
        static readonly int ViscosityProp = Shader.PropertyToID("_Viscosity");
        static readonly int WobbleDataProp = Shader.PropertyToID("_WobbleData");

        readonly Color tileCalmColor, tileMimicColor, wallCalmColor, wallMimicColor;
        readonly Color markGoldColor, markGoldHdr, flashDefaultColor;
        readonly Color hintGlowColor, hintGlowHdr, hintGlowBrightHdr;
        readonly Color torchCoolColor, torchWarmColor, mimicMouthGlowColor;
        readonly int columns;
        readonly float centerColumn;

        int visualSeed = 1337;
        int firstVisibleRow;
        float fallbackMouthOpening, closedEyeSeconds;
        float mimicBlend, mimicTarget;
        float forkPulseClock, startPulseClock, flameClock;
        float captureFlashTime;
        Color captureFlashColor;
        bool forkActive, startPulseActive, fastMode;

        public RibbonView(Transform root, ThemeData theme, ThemeData defaults, int columns)
        {
            this.columns = columns;
            centerColumn = (columns - 1) * .5f;
            floatingBoard = theme.floatingBoard;
            checkerboardTiles = theme.checkerboardTiles;
            useJellyTiles = theme.useJellyTiles;
            useGoldenDiamondMarks = theme.useGoldenDiamondMarks;
            tilePresets = theme.GetEffectiveTilePresets();
            floorCells = new Transform[RowCount, columns];
            floorFilters = new MeshFilter[RowCount, columns];
            floorRenderers = new MeshRenderer[RowCount, columns];
            runeCells = new Transform[RowCount, columns];
            runeGlyphs = new Transform[RowCount, columns];
            runeGlyphRenderers = new MeshRenderer[RowCount, columns];
            marks = new Transform[RowCount, columns];
            markGoldRenderers = new MeshRenderer[RowCount, columns];
            markExists = new bool[RowCount, columns];
            markConsumed = new bool[RowCount, columns];
            markInWindow = new bool[RowCount, columns];
            markHiddenByMimic = new bool[RowCount, columns];
            markReveal = new float[RowCount, columns];
            tileSprings = new TileSpring[RowCount, columns];

            cube = BuildUnitCubeMesh();
            quad = BuildUnitQuadMesh();
            if (useJellyTiles)
            {
                GameObject softPrefab = theme.softTileModel ? theme.softTileModel : (defaults ? defaults.softTileModel : null);
                var smf = softPrefab ? softPrefab.GetComponentInChildren<MeshFilter>(true) : null;
                jellyTileMesh = (smf && smf.sharedMesh) ? smf.sharedMesh : BuildJellyTileMesh();
            }
            if (useGoldenDiamondMarks) BuildGoldenDiamondMeshes(out diamondBaseMesh, out diamondGoldMesh);

            belt = Group(root, "Ribbon");
            var tileMat = theme.tileDark ? theme.tileDark : defaults.tileDark;
            var gold = theme.forkMaterial ? theme.forkMaterial : defaults.forkMaterial;
            var ivory = theme.riderMaterial ? theme.riderMaterial : defaults.riderMaterial;
            var ink = theme.inkMaterial ? theme.inkMaterial : defaults.inkMaterial;
            var rune = theme.runeMaterial ? theme.runeMaterial : defaults.runeMaterial;
            Shader surfaceShader = tileMat ? tileMat.shader : Shader.Find("Horse/Ride Surface");
            Shader poolShader = theme.lightPoolShader ? theme.lightPoolShader
                : (defaults && defaults.lightPoolShader ? defaults.lightPoolShader : Shader.Find("Horse/Ride Light Pool"));
            Shader jellyShader = theme.jellyTileShader ? theme.jellyTileShader
                : (defaults && defaults.jellyTileShader ? defaults.jellyTileShader : Shader.Find("Horse/Ride Jelly"));
            Shader dreamEyeShader = theme.dreamMimicEyeShader ? theme.dreamMimicEyeShader
                : (defaults && defaults.dreamMimicEyeShader ? defaults.dreamMimicEyeShader : Shader.Find("Horse/Dream Mimic Eye"));

            // Concept-faithful dark teal dungeon palette + PBR values from Art/Scripts/README.md (Smoothness = 1 - roughness)
            tileCalmColor = theme.stoneColor.a > 0 ? theme.stoneColor : new Color32(43, 66, 75, 255);
            tileMimicColor = Color.Lerp(tileCalmColor, new Color(.26f, .10f, .21f, 1f), .55f);
            wallCalmColor = Color.Lerp(tileCalmColor, new Color(.26f, .40f, .46f, 1f), .45f);
            wallMimicColor = Color.Lerp(wallCalmColor, new Color(.30f, .12f, .24f, 1f), .50f);

            Color runeCol = theme.amber.a > 0 ? theme.amber : new Color32(255, 177, 70, 255);
            Color eyeCol = theme.eyeColor.a > 0 ? theme.eyeColor : new Color32(255, 169, 58, 255);
            Color flameCol = theme.flameColor.a > 0 ? theme.flameColor : new Color32(63, 224, 196, 255);
            Color flameCoreCol = theme.flameCoreColor.a > 0 ? theme.flameCoreColor : new Color32(239, 255, 252, 255);
            Color glowCol = theme.glowColor.a > 0 ? theme.glowColor : new Color32(63, 224, 196, 255);
            Color trimCol = theme.trimColor.a > 0 ? theme.trimColor : new Color32(217, 164, 65, 255);
            Color waxCol = theme.waxColor.a > 0 ? theme.waxColor : new Color32(236, 224, 200, 255);
            Color candleCol = theme.candleFlameColor.a > 0 ? theme.candleFlameColor : new Color32(255, 177, 59, 255);
            Color knightBodyCol = theme.knightBodyColor.a > 0 ? theme.knightBodyColor : new Color32(243, 233, 214, 255);
            Color knightAccentCol = theme.knightAccentColor.a > 0 ? theme.knightAccentColor : new Color32(233, 180, 76, 255);
            Color knightRim = theme.knightRimColor.a > 0 ? theme.knightRimColor : new Color32(170, 255, 238, 255);

            markGoldColor = runeCol;
            markGoldHdr = ScaleHdr(runeCol, 1.35f);
            flashDefaultColor = theme.mint;
            hintGlowColor = theme.mint;
            hintGlowHdr = ScaleHdr(theme.mint, 1.75f);
            hintGlowBrightHdr = ScaleHdr(Color.Lerp(theme.mint, Color.white, .35f), 2.40f);
            torchCoolColor = theme.torchCoolGlow.a > 0 ? theme.torchCoolGlow : new Color32(63, 224, 196, 255);
            torchWarmColor = theme.torchWarmGlow.a > 0 ? theme.torchWarmGlow : new Color32(255, 168, 68, 255);
            mimicMouthGlowColor = floatingBoard
                ? new Color(1.0f, .72f, .24f, 1f)   // Dream Eyelid: warm golden-amber iris glow
                : new Color(1.0f, .58f, .22f, 1f);

            Color stoneRim = new Color(.38f, .56f, .62f, 1f);
            Color curbRim = new Color(1.0f, .70f, .30f, 1f); // Warm golden edge glints matching Art/Concept/

            // Floor stone: brighter near knight, darker in distance + warm golden bevel glints on tile edges
            stoneMat = RegisterRole("M_Stone", surfaceShader, tileCalmColor, .38f, Color.black, stoneRim, 3.0f, .18f, 0f, .38f, heroFalloff: 1.0f, bevelGlint: .75f);
            wallStoneMat = MakeRuntimeSurface("M_Stone_Wall", surfaceShader, wallCalmColor, .38f, Color.black, curbRim, 3.2f, .24f, 0f, .44f, heroFalloff: .72f, bevelGlint: .85f);
            RegisterRole("M_StoneDark", surfaceShader, theme.stoneDarkColor, .44f, Color.black, Color.black, 3f, 0f, 0f, .10f, heroFalloff: .85f, bevelGlint: 0f);

            // Exact PBR table from Art/Scripts/README.md (Smoothness = 1 - roughness)
            RegisterRole("M_Rune", surfaceShader, runeCol, .85f, markGoldHdr, Color.black, 3f, 0f, 0f, .65f);
            if (floatingBoard)
            {
                // Dream Variant A "Веко" (SM_Tile_Mimic_Dream_Eyelid): velvety rose-mulberry lid rim, oxblood limbal ring,
                // creamy porcelain-ivory sclera (M_Teeth), luminous amber iris (DreamMimicEye.shader).
                Color lidRose = theme.fleshColor.a > 0 ? theme.fleshColor : new Color32(160, 68, 86, 255);
                Color lidThroat = theme.throatColor.a > 0 ? theme.throatColor : new Color32(56, 21, 38, 255);
                RegisterRole("M_Flesh", surfaceShader, lidRose,
                    .46f, Color.black, new Color32(255, 212, 168, 255), 3.2f, .28f, 0f, .68f);
                RegisterRole("M_Throat", surfaceShader, lidThroat,
                    .34f, Color.black, Color.black, 3f, 0f, 0f, .58f);
                RegisterRole("M_Teeth", surfaceShader, theme.ivory,
                    .64f, ScaleHdr(theme.ivory, .10f), new Color32(255, 244, 218, 255), 3.0f, .20f, 0f, .78f);
                RegisterRole("M_Eye", surfaceShader, eyeCol,
                    1f, ScaleHdr(eyeCol, 1.35f), ScaleHdr(new Color(1f, .72f, .20f, 1f), .95f), 2.4f, .28f, 0f, .92f);
                if (dreamEyeShader)
                {
                    dreamMimicEyeMat = new Material(dreamEyeShader) { name = "DreamMimicEye", enableInstancing = true };
                    owned.Add(dreamMimicEyeMat);
                }
            }
            else
            {
                RegisterRole("M_Flesh", surfaceShader, theme.fleshColor, .52f, ScaleHdr(new Color(.95f, .20f, .26f, 1f), .55f), Color.black, 3f, 0f, 0f, .55f);
                RegisterRole("M_Throat", surfaceShader, theme.throatColor, .60f, ScaleHdr(new Color(.55f, .14f, .08f, 1f), .32f), Color.black, 3f, 0f, 0f, .15f);
                RegisterRole("M_Teeth", surfaceShader, theme.ivory, .62f, ScaleHdr(theme.ivory, .14f), Color.black, 3f, 0f, 0f, .60f);
                RegisterRole("M_Eye", surfaceShader, eyeCol, 1f, ScaleHdr(eyeCol, 1.85f), Color.black, 3f, 0f, 0f, .75f);
            }
            RegisterRole("M_Wood", surfaceShader, theme.woodColor, .44f, Color.black, curbRim, 3f, .15f, 0f, .24f, heroFalloff: .6f, bevelGlint: .25f);
            RegisterRole("M_Metal", surfaceShader, theme.metalColor, .40f, Color.black, curbRim, 2.6f, .45f, .88f, .68f, heroFalloff: .5f, bevelGlint: .65f);
            RegisterRole("M_Cloth", surfaceShader, theme.clothColor, .44f, Color.black, Color.black, 3f, 0f, 0f, .15f, heroFalloff: .6f);
            RegisterRole("M_Trim", surfaceShader, trimCol, .42f, Color.black, ScaleHdr(curbRim, 1.05f), 2.8f, .48f, 1.0f, .75f, heroFalloff: .45f, bevelGlint: .75f);
            RegisterRole("M_Flame", surfaceShader, flameCol, 1f, ScaleHdr(flameCol, 2.50f), Color.black, 3f, 0f, 0f, 0f);
            RegisterRole("M_FlameCore", surfaceShader, flameCoreCol, 1f, ScaleHdr(flameCoreCol, 4.00f), Color.black, 3f, 0f, 0f, 0f);
            RegisterRole("M_Glow", surfaceShader, glowCol, 1f, ScaleHdr(glowCol, 2.00f), Color.black, 3f, 0f, 0f, .50f);
            RegisterRole("M_Wax", surfaceShader, waxCol, .52f, ScaleHdr(waxCol, .08f), curbRim, 3f, .22f, 0f, .35f, heroFalloff: .55f);
            RegisterRole("M_CandleFlame", surfaceShader, candleCol, 1f, ScaleHdr(candleCol, 3.00f), Color.black, 3f, 0f, 0f, 0f);
            var knightBodyMat = RegisterRole("M_Knight_Body", surfaceShader, knightBodyCol, .25f, Color.black, ScaleHdr(knightRim, 1.45f), 2.3f, .65f, 0f, .88f);
            var knightAccentMat = RegisterRole("M_Knight_Accent", surfaceShader, knightAccentCol, .35f, ScaleHdr(knightAccentCol, .06f), ScaleHdr(new Color(1f, .82f, .42f, 1f), 1.35f), 2.3f, .58f, .86f, .84f);
            knightBodyMat.SetFloat(BacklightStrengthProp, floatingBoard ? 1.55f : 0.95f);
            knightAccentMat.SetFloat(BacklightStrengthProp, floatingBoard ? 1.25f : 0.80f);

            // Corridor side curb material (dark stone catching crisp warm golden bevel glints matching concept)
            curbMat = MakeRuntimeSurface("CurbStone", surfaceShader, Color.Lerp(wallCalmColor, theme.stoneDarkColor, .28f),
                .38f, Color.black, ScaleHdr(curbRim, 1.18f), 2.5f, .62f, .15f, .52f, heroFalloff: .82f, bevelGlint: 1.0f);

            // Glowing HDR mint material for legal-landing corner brackets
            hintMintMat = MakeRuntimeSurface("HintMintGlow", surfaceShader, hintGlowColor, 1f, hintGlowHdr, Color.black, 3f, 0f, 0f, 0f);

            // Glowing HDR material for L-shaped jump trajectory
            trailMintBase = theme.mint;
            trailMintHdr = ScaleHdr(theme.mint, 2.40f);
            trailMintMat = MakeRuntimeSurface("TrailMintGlow", surfaceShader, trailMintBase, 1f, trailMintHdr, Color.black, 3f, 0f, 0f, 0f);

            // Dream jelly/honey live-switchable tile materials & golden diamond mark materials
            if (useJellyTiles && jellyShader)
            {
                jellyDarkMat = new Material(jellyShader) { name = "DreamJellyDark", enableInstancing = true };
                jellyLightMat = new Material(jellyShader) { name = "DreamJellyLight", enableInstancing = true };
                owned.Add(jellyDarkMat);
                owned.Add(jellyLightMat);

                roleMaterials["M_Jelly"] = jellyDarkMat;
                ApplyTilePreset(theme.defaultTilePresetIndex);
            }

            if (useGoldenDiamondMarks)
            {
                dreamDiamondBaseMat = MakeRuntimeSurface("DreamDiamondRim", surfaceShader, new Color32(34, 24, 18, 255),
                    .28f, Color.black, new Color32(220, 175, 86, 255), 3.0f, .35f, .55f, .62f);
                dreamDiamondGoldMat = MakeRuntimeSurface("DreamDiamondGold", surfaceShader, runeCol,
                    .45f, ScaleHdr(runeCol, 1.05f), new Color32(255, 245, 205, 255), 2.6f, .55f, .92f, .88f);
            }

            // Crisper, smaller focused sconce light pools (NO muddy wide blobs!)
            Material coolTorchPoolMat = MakePoolMaterial("TorchCoolPool", poolShader, torchCoolColor, .32f, 3.25f);
            Material warmTorchPoolMat = MakePoolMaterial("TorchWarmPool", poolShader, torchWarmColor, .36f, 3.05f);
            Material candlePoolMat = MakePoolMaterial("CandleWarmPool", poolShader, candleCol, .38f, 2.95f);
            mouthPoolMat = MakePoolMaterial("MimicMouthPool", poolShader,
                floatingBoard ? new Color(1.0f, .70f, .18f, 1f) : mimicMouthGlowColor,
                floatingBoard ? .24f : .56f, floatingBoard ? 2.85f : 2.25f);
            trailPoolMat = MakePoolMaterial("TrailMintPool", poolShader, theme.mint, .36f, 2.55f);
            Material knightFloorPoolMat = MakePoolMaterial("KnightFloorPool", poolShader,
                floatingBoard ? theme.amber : torchCoolColor, floatingBoard ? .16f : .14f, 2.85f);

            tileTint.SetColor(SurfaceColor, tileCalmColor);

            if (useJellyTiles && jellyTileMesh && jellyDarkMat && jellyLightMat)
            {
                useArtFloor = true;
            }
            else
            {
                // Inspect & cache intact SM_Tile_Floor_00 (~70%) and cracked SM_Tile_Floor_01..03 (~30%)
                GameObject intactPrefab = theme.intactFloorTileModel
                    ? theme.intactFloorTileModel
                    : defaults ? defaults.intactFloorTileModel : null;
                if (intactPrefab)
                {
                    var imf = intactPrefab.GetComponentInChildren<MeshFilter>(true);
                    var imr = intactPrefab.GetComponentInChildren<MeshRenderer>(true);
                    if (imf && imf.sharedMesh && imr)
                    {
                        intactFloorMesh = imf.sharedMesh;
                        intactFloorMaterials = MapMaterialArray(imr.sharedMaterials);
                    }
                }

                GameObject[] floorPrefabs = theme.floorTileModels != null && theme.floorTileModels.Length > 0
                    ? theme.floorTileModels
                    : defaults ? defaults.floorTileModels : null;
                if (floorPrefabs != null && floorPrefabs.Length > 0)
                {
                    var validMeshes = new List<Mesh>(floorPrefabs.Length);
                    var validMats = new List<Material[]>(floorPrefabs.Length);
                    for (int i = 0; i < floorPrefabs.Length; i++)
                    {
                        if (!floorPrefabs[i]) continue;
                        var mf = floorPrefabs[i].GetComponentInChildren<MeshFilter>(true);
                        var mr = floorPrefabs[i].GetComponentInChildren<MeshRenderer>(true);
                        if (!mf || !mf.sharedMesh || !mr) continue;
                        validMeshes.Add(mf.sharedMesh);
                        validMats.Add(MapMaterialArray(mr.sharedMaterials));
                    }
                    if (validMeshes.Count > 0)
                    {
                        floorVariantMeshes = validMeshes.ToArray();
                        floorVariantMaterials = validMats.ToArray();
                        useArtFloor = true;
                    }
                }
                else if (intactFloorMesh)
                {
                    floorVariantMeshes = new[] { intactFloorMesh };
                    floorVariantMaterials = new[] { intactFloorMaterials };
                    useArtFloor = true;
                }
            }

            GameObject runePrefab = useGoldenDiamondMarks ? null
                : (theme.runeTileModel ? theme.runeTileModel : (defaults ? defaults.runeTileModel : null));
            useArtRune = runePrefab != null;

            GameObject mimicPrefab = theme.mimicTileModel ? theme.mimicTileModel : (defaults ? defaults.mimicTileModel : null);
            AnimationClip biteClip = theme.mimicBiteClip ? theme.mimicBiteClip : (defaults ? defaults.mimicBiteClip : null);
            useArtMimic = mimicPrefab != null;

            GameObject wallPrefab = floatingBoard ? null : (theme.wallModel ? theme.wallModel : (defaults ? defaults.wallModel : null));
            GameObject torchPrefab = floatingBoard ? null : (theme.torchModel ? theme.torchModel : (defaults ? defaults.torchModel : null));
            GameObject columnPrefab = floatingBoard ? null : (theme.columnModel ? theme.columnModel : (defaults ? defaults.columnModel : null));
            GameObject bridgePrefab = floatingBoard ? null : (theme.bridgeEdgeModel ? theme.bridgeEdgeModel : (defaults ? defaults.bridgeEdgeModel : null));
            GameObject sarcPrefab = floatingBoard ? null : (theme.sarcophagusModel ? theme.sarcophagusModel : (defaults ? defaults.sarcophagusModel : null));
            hasHallDecor = !floatingBoard && columnPrefab != null;
            hasBridgeDecor = !floatingBoard && bridgePrefab != null;
            hasCryptDecor = !floatingBoard && sarcPrefab != null;

            Mesh fallbackStrip = useArtFloor ? null : MakeUniformStrip(columns);

            for (int i = 0; i < rows.Length; i++)
            {
                rowIndices[i] = int.MinValue;
                var row = rows[i] = Group(belt, "Strip");

                if (useArtFloor)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        var cell = floorCells[i, c] = Group(row, $"Floor_{c}");
                        cell.localPosition = new Vector3(c - centerColumn, TileYOffset, 0);
                        var mf = floorFilters[i, c] = cell.gameObject.AddComponent<MeshFilter>();
                        var mr = floorRenderers[i, c] = AddRenderer(cell);
                        if (useJellyTiles && jellyTileMesh)
                        {
                            mf.sharedMesh = jellyTileMesh;
                            mr.sharedMaterial = ((i + c) & 1) != 0 ? jellyLightMat : jellyDarkMat;
                            // Crisp 4.5cm luminous gap between floating SM_Tile_Soft jelly/honey cubes
                            cell.localScale = new Vector3(.955f, 1f, .955f);
                        }
                        else
                        {
                            mf.sharedMesh = intactFloorMesh ? intactFloorMesh : floorVariantMeshes[0];
                            mr.sharedMaterials = intactFloorMesh ? intactFloorMaterials : floorVariantMaterials[0];
                        }
                    }
                }
                else
                {
                    Box(row, "Seam bed", new Vector3(0, -.11f, 0), new Vector3(columns - .015f, .12f, .992f), ink);
                    var tiles = Group(row, "Tiles");
                    tiles.gameObject.AddComponent<MeshFilter>().sharedMesh = fallbackStrip;
                    var mr = AddRenderer(tiles);
                    mr.sharedMaterial = tileMat;
                    mr.SetPropertyBlock(tileTint);
                    fallbackRowRenderers[i] = mr;
                }

                for (int c = 0; c < columns; c++)
                {
                    if (useArtRune)
                    {
                        var runeObj = Object.Instantiate(runePrefab, row);
                        runeObj.name = $"Rune_{c}";
                        var rt = runeCells[i, c] = runeObj.transform;
                        rt.localPosition = new Vector3(c - centerColumn, TileYOffset, 0);
                        rt.localRotation = Quaternion.identity;
                        ApplyRoleMaterials(rt);

                        Transform glyph = FindChildRecursive(rt, "SM_Tile_Rune_Glyph");
                        if (!glyph && rt.childCount > 0) glyph = rt.GetChild(0);
                        runeGlyphs[i, c] = glyph;
                        runeGlyphRenderers[i, c] = glyph ? glyph.GetComponent<MeshRenderer>() : null;
                        rt.gameObject.SetActive(false);
                    }
                    else if (useGoldenDiamondMarks && diamondBaseMesh && diamondGoldMesh)
                    {
                        var mark = marks[i, c] = Group(row, $"DiamondMark_{c}");
                        mark.localPosition = new Vector3(c - centerColumn, .016f, 0);
                        mark.localRotation = Quaternion.identity;

                        var rimGo = Group(mark, "DiamondRim");
                        rimGo.gameObject.AddComponent<MeshFilter>().sharedMesh = diamondBaseMesh;
                        AddRenderer(rimGo).sharedMaterial = dreamDiamondBaseMat;

                        var goldGo = Group(mark, "DiamondGold");
                        goldGo.gameObject.AddComponent<MeshFilter>().sharedMesh = diamondGoldMesh;
                        markGoldRenderers[i, c] = AddRenderer(goldGo);
                        markGoldRenderers[i, c].sharedMaterial = dreamDiamondGoldMat;
                        mark.gameObject.SetActive(false);
                    }
                    else
                    {
                        var mark = marks[i, c] = Group(row, "Mark");
                        mark.localPosition = new Vector3(c - centerColumn, .05f, 0);
                        mark.localRotation = Quaternion.Euler(0, 45, 0);
                        Box(mark, "Outline", Vector3.zero, new Vector3(.36f, .04f, .36f), ink);
                        var goldBox = Box(mark, "Gold", new Vector3(0, .025f, 0), new Vector3(.27f, .04f, .27f), gold);
                        markGoldRenderers[i, c] = goldBox.GetComponent<MeshRenderer>();
                        mark.gameObject.SetActive(false);
                    }
                }

                // Zone 0: Corridor (curbs + SM_Wall + staggered SM_Torch cleanly outside col 0 & col 4 + crisp sconce pools)
                if (wallPrefab)
                {
                    var corridor = Group(row, "Zone_Corridor");
                    rowCorridorDecor[i] = corridor.gameObject;

                    Box(corridor, "Curb_Left", new Vector3(-centerColumn - .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);
                    Box(corridor, "Curb_Right", new Vector3(centerColumn + .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);

                    var leftWall = Object.Instantiate(wallPrefab, corridor).transform;
                    leftWall.name = "Wall_Left";
                    leftWall.localPosition = new Vector3(-centerColumn - WallHalfOffset, TileYOffset, 0);
                    leftWall.localRotation = Quaternion.Euler(0, 90f, 0);
                    ApplyRoleMaterials(leftWall, useWallStone: true);

                    var rightWall = Object.Instantiate(wallPrefab, corridor).transform;
                    rightWall.name = "Wall_Right";
                    rightWall.localPosition = new Vector3(centerColumn + WallHalfOffset, TileYOffset, 0);
                    rightWall.localRotation = Quaternion.Euler(0, -90f, 0);
                    ApplyRoleMaterials(rightWall, useWallStone: true);

                    if (torchPrefab)
                    {
                        if (i % 4 == 1)
                            AttachTorch(leftWall, corridor, torchPrefab, "Torch_Left", isLeft: true, rowSlot: i,
                                coolTorchPoolMat, warmTorchPoolMat);
                        if (i % 4 == 3)
                            AttachTorch(rightWall, corridor, torchPrefab, "Torch_Right", isLeft: false, rowSlot: i,
                                coolTorchPoolMat, warmTorchPoolMat);
                    }
                }

                // Zone 1: Column Hall (golden curbs + open hall + SM_Column pillars with cyan glow slits & torches)
                if (hasHallDecor)
                {
                    var hall = Group(row, "Zone_Hall");
                    rowHallDecor[i] = hall.gameObject;
                    Box(hall, "Curb_Left", new Vector3(-centerColumn - .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);
                    Box(hall, "Curb_Right", new Vector3(centerColumn + .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);
                    if (i % 3 == 0)
                    {
                        var colL = Object.Instantiate(columnPrefab, hall).transform;
                        colL.name = "Column_Left";
                        colL.localPosition = new Vector3(-centerColumn - 1.18f, TileYOffset, 0f);
                        colL.localRotation = Quaternion.Euler(0f, 90f, 0f);
                        ApplyRoleMaterials(colL, useWallStone: true);

                        var colR = Object.Instantiate(columnPrefab, hall).transform;
                        colR.name = "Column_Right";
                        colR.localPosition = new Vector3(centerColumn + 1.18f, TileYOffset, 0f);
                        colR.localRotation = Quaternion.Euler(0f, -90f, 0f);
                        ApplyRoleMaterials(colR, useWallStone: true);

                        if (torchPrefab && i % 6 == 0)
                            AttachTorch(colL, hall, torchPrefab, "HallTorch_Left", isLeft: true, rowSlot: i,
                                coolTorchPoolMat, warmTorchPoolMat, torchLocalZ: .30f);
                        else if (torchPrefab && i % 6 == 3)
                            AttachTorch(colR, hall, torchPrefab, "HallTorch_Right", isLeft: false, rowSlot: i,
                                coolTorchPoolMat, warmTorchPoolMat, torchLocalZ: .30f);
                    }
                    hall.gameObject.SetActive(false);
                }

                // Zone 2: Chasm Bridge (SM_Bridge_Edge parapets with merlons & hanging abyss rock, per README)
                if (hasBridgeDecor)
                {
                    var bridge = Group(row, "Zone_Bridge");
                    rowBridgeDecor[i] = bridge.gameObject;

                    // Track side faces -Y (Unity +Z), abyss +Y (Unity -Z); sit 0.8m out, rotated so abyss points away
                    var edgeL = Object.Instantiate(bridgePrefab, bridge).transform;
                    edgeL.name = "Bridge_Left";
                    edgeL.localPosition = new Vector3(-centerColumn - BridgeEdgeHalfOffset, TileYOffset, 0f);
                    edgeL.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    ApplyRoleMaterials(edgeL, useWallStone: true);

                    var edgeR = Object.Instantiate(bridgePrefab, bridge).transform;
                    edgeR.name = "Bridge_Right";
                    edgeR.localPosition = new Vector3(centerColumn + BridgeEdgeHalfOffset, TileYOffset, 0f);
                    edgeR.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    ApplyRoleMaterials(edgeR, useWallStone: true);

                    if (i % 4 == 1)
                    {
                        var gl = MakeLightPoolQuad(bridge, "BridgeWarm_L", new Vector3(-(centerColumn + .56f), .010f, 0f), 1f, warmTorchPoolMat);
                        if (gl) gl.localScale = new Vector3(1.10f, 1.30f, 1f);
                    }
                    if (i % 4 == 3)
                    {
                        var gr = MakeLightPoolQuad(bridge, "BridgeWarm_R", new Vector3(centerColumn + .56f, .010f, 0f), 1f, warmTorchPoolMat);
                        if (gr) gr.localScale = new Vector3(1.10f, 1.30f, 1f);
                    }
                    bridge.gameObject.SetActive(false);
                }

                // Zone 3: Crypt (golden curbs + SM_Column + SM_Sarcophagus with glowing warm candles)
                if (hasCryptDecor)
                {
                    var crypt = Group(row, "Zone_Crypt");
                    rowCryptDecor[i] = crypt.gameObject;
                    Box(crypt, "Curb_Left", new Vector3(-centerColumn - .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);
                    Box(crypt, "Curb_Right", new Vector3(centerColumn + .635f, -.03f, 0f), new Vector3(.27f, .20f, 1.002f), curbMat);

                    if (columnPrefab && i % 4 == 0)
                    {
                        var cL = Object.Instantiate(columnPrefab, crypt).transform;
                        cL.name = "CryptCol_Left";
                        cL.localPosition = new Vector3(-centerColumn - 1.18f, TileYOffset, 0f);
                        cL.localRotation = Quaternion.Euler(0f, 90f, 0f);
                        ApplyRoleMaterials(cL, useWallStone: true);

                        var cR = Object.Instantiate(columnPrefab, crypt).transform;
                        cR.name = "CryptCol_Right";
                        cR.localPosition = new Vector3(centerColumn + 1.18f, TileYOffset, 0f);
                        cR.localRotation = Quaternion.Euler(0f, -90f, 0f);
                        ApplyRoleMaterials(cR, useWallStone: true);
                    }

                    if (i % 4 == 2)
                    {
                        var sL = Object.Instantiate(sarcPrefab, crypt).transform;
                        sL.name = "Sarcophagus_Left";
                        sL.localPosition = new Vector3(-centerColumn - 1.24f, TileYOffset, 0f);
                        sL.localRotation = Quaternion.Euler(0f, 90f, 0f);
                        ApplyRoleMaterials(sL, useWallStone: true);
                        var candlesL = FindChildRecursive(sL, "SM_Sarcophagus_Candles");
                        if (candlesL) sarcophagusCandles.Add(candlesL.gameObject);

                        var sR = Object.Instantiate(sarcPrefab, crypt).transform;
                        sR.name = "Sarcophagus_Right";
                        sR.localPosition = new Vector3(centerColumn + 1.24f, TileYOffset, 0f);
                        sR.localRotation = Quaternion.Euler(0f, -90f, 0f);
                        ApplyRoleMaterials(sR, useWallStone: true);
                        var candlesR = FindChildRecursive(sR, "SM_Sarcophagus_Candles");
                        if (candlesR) sarcophagusCandles.Add(candlesR.gameObject);

                        var cpL = MakeLightPoolQuad(crypt, "CandlePool_L", new Vector3(-(centerColumn + .62f), .010f, 0f), 1f, candlePoolMat);
                        if (cpL) cpL.localScale = new Vector3(1.25f, 1.65f, 1f);
                        var cpR = MakeLightPoolQuad(crypt, "CandlePool_R", new Vector3(centerColumn + .62f, .010f, 0f), 1f, candlePoolMat);
                        if (cpR) cpR.localScale = new Vector3(1.25f, 1.65f, 1f);
                    }
                    crypt.gameObject.SetActive(false);
                }

                row.gameObject.SetActive(false);
            }

            // Sleek glowing mint corner brackets (⌜ ⌝ ⌞ ⌟) matching concept PNG & MP4
            for (int i = 0; i < hints.Length; i++)
            {
                var hint = hints[i] = Group(belt, "Legal landing");
                if (useArtFloor || useArtRune)
                {
                    BuildCornerBracketHighlight(hint, ink, hintMintMat, out hintMintRenderers[i]);
                }
                else
                {
                    Box(hint, "Border", Vector3.zero, new Vector3(.92f, .025f, .92f), ink);
                    var inset = Box(hint, "Inset", new Vector3(0, .012f, 0), new Vector3(.83f, .025f, .83f), hintMintMat);
                    hintMintRenderers[i] = new[] { inset.GetComponent<MeshRenderer>() };

                    var badge = fallbackBadges[i] = Group(hint, "Fork");
                    badge.localPosition = new Vector3(0, .062f, 0);
                    badge.localRotation = Quaternion.Euler(0, 45, 0);
                    Box(badge, "Outline", Vector3.zero, new Vector3(.38f, .05f, .38f), ink);
                    Box(badge, "Gold", new Vector3(0, .03f, 0), new Vector3(.28f, .055f, .28f), gold);
                }
                hint.gameObject.SetActive(false);
            }

            // Glowing mint L-shaped jump trajectory ("буква Г")
            trailRoot = Group(belt, "JumpTrajectoryL");
            trailOriginOutline = BuildOriginOutline(trailRoot, trailMintMat);
            trailLegForward = Box(trailRoot, "LegForward", Vector3.zero, new Vector3(.062f, .018f, 1f), trailMintMat);
            trailLegLateral = Box(trailRoot, "LegLateral", Vector3.zero, new Vector3(1f, .018f, .062f), trailMintMat);
            trailElbow = Box(trailRoot, "ElbowNode", Vector3.zero, new Vector3(.095f, .022f, .095f), trailMintMat);
            trailArrow = BuildArrowHead(trailRoot, trailMintMat);
            trailPoolOrigin = MakeLightPoolQuad(trailRoot, "TrailPoolOrigin", new Vector3(0, .012f, 0), 1.35f, trailPoolMat);
            trailPoolTarget = MakeLightPoolQuad(trailRoot, "TrailPoolTarget", new Vector3(0, .012f, 0), 1.45f, trailPoolMat);
            trailRoot.gameObject.SetActive(false);

            // Compact bright capture flash diamond
            captureFlash = Group(belt, "Capture flash");
            captureFlash.localRotation = Quaternion.Euler(0, 45, 0);
            var flashBox = Box(captureFlash, "Glow", Vector3.zero, new Vector3(.48f, .07f, .48f), rune);
            captureFlashRenderer = flashBox.GetComponent<MeshRenderer>();
            captureFlash.gameObject.SetActive(false);

            // Pooled 3D world-space spark burst particles (zero GC, bursts off captured mark tiles!)
            for (int i = 0; i < worldSparks.Length; i++)
            {
                var sp = Box(belt, $"ImpactSpark3D_{i}", Vector3.zero, Vector3.one * .09f, rune);
                sp.gameObject.SetActive(false);
                worldSparks[i] = new Spark3D
                {
                    transform = sp,
                    renderer = sp.GetComponent<MeshRenderer>(),
                    active = false
                };
            }

            // Pooled 3D SM_Tile_Mimic instances with A_Mimic_Bite PlayableGraph + mouth/eye glow pool
            if (useArtMimic)
            {
                isDreamEyelidMimic = floatingBoard && useJellyTiles &&
                    mimicPrefab.name.IndexOf("Eyelid", StringComparison.OrdinalIgnoreCase) >= 0;
                for (int i = 0; i < mimicSlots.Length; i++)
                    mimicSlots[i] = new MimicSlot(belt, mimicPrefab, biteClip, ApplyRoleMaterials,
                        jellyDarkMat, jellyTileMesh, isDreamEyelidMimic ? dreamMimicEyeMat : null, quad, mouthPoolMat, i);
            }
            else
            {
                fallbackMimicTile = Group(belt, "Open Mimic prediction");
                Box(fallbackMimicTile, "Throat", Vector3.zero, new Vector3(.68f, .07f, .65f), ink);
                var jawTint = new MaterialPropertyBlock();
                jawTint.SetColor(SurfaceColor, theme.danger);
                for (int i = 0; i < fallbackJaws.Length; i++)
                {
                    float side = i == 0 ? -1 : 1;
                    var jaw = fallbackJaws[i] = Group(fallbackMimicTile, "Jaw");
                    Box(jaw, "Lip", Vector3.zero, new Vector3(.67f, .075f, .105f), defaults.runeMaterial)
                        .GetComponent<MeshRenderer>().SetPropertyBlock(jawTint);
                    for (int tooth = -2; tooth <= 2; tooth++)
                    {
                        var tip = Box(jaw, "Tooth", new Vector3(tooth * .116f, .032f, -side * .065f),
                            new Vector3(.082f, .058f, .082f), ivory);
                        tip.localRotation = Quaternion.Euler(0, 45, 0);
                    }
                }
                fallbackMimicTile.gameObject.SetActive(false);
            }

            for (int i = 0; i < closedEyes.Length; i++)
                closedEyes[i] = MakeClosedEye(ink, ivory);

            // Knight actor: SM_Knight + A_Knight_Land on child SM_Knight_Body + cheap projected blob shadow (A06-safe!)
            actor = Group(belt, "Knight");
            if (!floatingBoard)
                MakeLightPoolQuad(actor, "KnightGlowPool", new Vector3(0, .010f, 0), 1.35f, knightFloorPoolMat);

            Vector3 sunAngles = (floatingBoard && theme.backgroundTheme) ? theme.backgroundTheme.keyLightAngles : theme.lightAngles;
            Vector3 sunFwd = Quaternion.Euler(sunAngles) * Vector3.forward;
            Vector2 castXZ = new Vector2(sunFwd.x, sunFwd.z);
            shadowCastDirXZ = castXZ.sqrMagnitude > .001f ? castXZ.normalized : new Vector2(-.65f, -.76f);

            Shader shadowShader = theme.blobShadowShader ? theme.blobShadowShader
                : (defaults && defaults.blobShadowShader ? defaults.blobShadowShader : Shader.Find("Horse/Ride Blob Shadow"));
            if (shadowShader && quad)
            {
                knightShadowMat = new Material(shadowShader) { name = "KnightBlobShadow" };
                knightShadowMat.SetColor(SurfaceColor, floatingBoard
                    ? new Color(.020f, .034f, .125f, .80f)
                    : new Color(.012f, .022f, .038f, .68f));
                knightShadowMat.SetFloat(FalloffProp, 1.95f);
                knightShadowMat.SetFloat(ShadowOpacityProp, 1f);
                owned.Add(knightShadowMat);

                knightShadow = Group(belt, "KnightBlobShadow");
                float yaw = Mathf.Atan2(shadowCastDirXZ.x, shadowCastDirXZ.y) * Mathf.Rad2Deg;
                knightShadow.localPosition = new Vector3(0f, .024f, 0f);
                knightShadow.localRotation = Quaternion.Euler(90f, yaw, 0f);
                knightShadow.localScale = new Vector3(.92f, 1.48f, 1f);
                knightShadow.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
                AddRenderer(knightShadow).sharedMaterial = knightShadowMat;
            }
            diceHero = DiceHeroActor.Create(actor, ActiveHero.Key);
            GameObject knightPrefab = theme.horseModel ? theme.horseModel : (defaults ? defaults.horseModel : null);
            AnimationClip landClip = theme.knightLandClip ? theme.knightLandClip : (defaults ? defaults.knightLandClip : null);
            if (diceHero != null)
            {
                knightVisual = diceHero.Root;
                knightVisual.localRotation = Quaternion.Euler(0f, StartKnightYawDeg, 0f);
            }
            else if (knightPrefab)
            {
                useArtKnight = true;
                var model = Object.Instantiate(knightPrefab, actor);
                model.name = "SM_Knight";
                knightVisual = model.transform;
                knightVisual.localPosition = Vector3.zero;
                knightVisual.localRotation = Quaternion.Euler(0f, StartKnightYawDeg, 0f);
                ApplyRoleMaterials(knightVisual);
                knightBody = FindChildRecursive(knightVisual, "SM_Knight_Body");

                if (landClip)
                {
                    var animator = model.GetComponent<Animator>();
                    if (!animator) animator = model.AddComponent<Animator>();
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    knightLandLength = landClip.length;
                    knightGraph = PlayableGraph.Create("KnightLand");
                    knightGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output = AnimationPlayableOutput.Create(knightGraph, "KnightOut", animator);
                    knightLandPlayable = AnimationClipPlayable.Create(knightGraph, landClip);
                    knightLandPlayable.SetApplyFootIK(false);
                    knightLandPlayable.SetApplyPlayableIK(false);
                    output.SetSourcePlayable(knightLandPlayable);
                    knightGraph.Play();
                    EvaluateKnightLand(0f);
                }
            }
            else
            {
                Box(actor, "Base outline", new Vector3(0, .046f, 0), new Vector3(.72f, .09f, .72f), ink);
                Box(actor, "Base", new Vector3(0, .11f, 0), new Vector3(.62f, .13f, .62f), ivory);
                Box(actor, "Collar", new Vector3(0, .20f, 0), new Vector3(.45f, .10f, .49f), ink);
                Box(actor, "Neck", new Vector3(0, .41f, -.055f), new Vector3(.3f, .46f, .32f), ivory);
                Box(actor, "Mane", new Vector3(0, .46f, -.23f), new Vector3(.23f, .44f, .11f), ink);
                Box(actor, "Head", new Vector3(0, .66f, .09f), new Vector3(.38f, .27f, .50f), ivory);
                foreach (float x in new[] { -.12f, .12f })
                    Box(actor, "Ear", new Vector3(x, .84f, -.06f), new Vector3(.09f, .17f, .11f), ivory);
                foreach (float x in new[] { -.191f, .191f })
                    Box(actor, "Eye", new Vector3(x, .69f, .14f), new Vector3(.015f, .06f, .07f), ink);
            }

            // 3 pooled realtime URP point lights near knight/torches/mimic (strictly <= 4 mobile budget)
            leftTorchLight = MakePointLight(root, "RealtimeTorchLeft", torchCoolColor, 2.3f, 5.4f);
            rightTorchLight = MakePointLight(root, "RealtimeTorchRight", torchWarmColor, 2.5f, 5.6f);
            accentPointLight = MakePointLight(root, "RealtimeHeroAccent", new Color(.70f, .96f, 1.0f, 1f), 1.4f, 4.6f);
        }

        static Color ScaleHdr(Color c, float multiplier) =>
            new Color(c.r * multiplier, c.g * multiplier, c.b * multiplier, 1f);

        Material RegisterRole(string roleName, Shader shader, Color color, float shadeMin,
            Color emission, Color rimColor, float rimPower, float rimStrength, float metallic, float smoothness,
            float heroFalloff = 0f, float bevelGlint = 0f)
        {
            var mat = MakeRuntimeSurface(roleName, shader, color, shadeMin, emission, rimColor, rimPower, rimStrength,
                metallic, smoothness, heroFalloff, bevelGlint);
            roleMaterials[roleName] = mat;
            return mat;
        }

        Material MakeRuntimeSurface(string name, Shader shader, Color color, float shadeMin,
            Color emission, Color rimColor, float rimPower, float rimStrength, float metallic, float smoothness,
            float heroFalloff = 0f, float bevelGlint = 0f)
        {
            var mat = new Material(shader)
            {
                name = name,
                enableInstancing = true
            };
            mat.SetColor(SurfaceColor, color);
            mat.SetFloat(ShadeMinProp, shadeMin);
            mat.SetColor(EmissionProp, emission);
            mat.SetColor(RimColorProp, rimColor);
            mat.SetFloat(RimPowerProp, rimPower);
            mat.SetFloat(RimStrengthProp, rimStrength);
            mat.SetFloat(MetallicProp, metallic);
            mat.SetFloat(SmoothnessProp, smoothness);
            mat.SetFloat(HeroFalloffProp, heroFalloff);
            mat.SetFloat(BevelGlintProp, bevelGlint);
            owned.Add(mat);
            return mat;
        }

        Material MakePoolMaterial(string name, Shader shader, Color color, float intensity, float falloff)
        {
            if (!shader) return null;
            var mat = new Material(shader)
            {
                name = name,
                enableInstancing = true
            };
            mat.SetColor(SurfaceColor, new Color(color.r, color.g, color.b, intensity));
            mat.SetFloat(FalloffProp, falloff);
            owned.Add(mat);
            return mat;
        }

        Light MakePointLight(Transform parent, string name, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        Transform MakeLightPoolQuad(Transform parent, string name, Vector3 localPos, float size, Material mat)
        {
            if (!mat || !quad) return null;
            var t = Group(parent, name);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(90f, 0f, 0f);
            t.localScale = new Vector3(size, size, 1f);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
            AddRenderer(t).sharedMaterial = mat;
            return t;
        }

        Material ResolveRoleMaterial(Material source, bool useWallStone = false)
        {
            if (!source) return null;
            string name = source.name;
            if (string.IsNullOrEmpty(name)) return source;
            int instIdx = name.IndexOf(" (Instance)", StringComparison.Ordinal);
            if (instIdx >= 0) name = name.Substring(0, instIdx);
            if (useWallStone && wallStoneMat && name.Equals("M_Stone", StringComparison.OrdinalIgnoreCase))
                return wallStoneMat;
            if (roleMaterials.TryGetValue(name, out Material mapped)) return mapped;
            Material best = null;
            int bestLen = 0;
            foreach (var kv in roleMaterials)
            {
                if (name.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase) && kv.Key.Length > bestLen)
                {
                    best = kv.Value;
                    bestLen = kv.Key.Length;
                }
            }
            if (useWallStone && wallStoneMat && best == stoneMat) return wallStoneMat;
            return best ? best : source;
        }

        Material[] MapMaterialArray(Material[] source, bool useWallStone = false)
        {
            if (source == null) return Array.Empty<Material>();
            var mapped = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
                mapped[i] = ResolveRoleMaterial(source[i], useWallStone);
            return mapped;
        }

        void ApplyRoleMaterials(Transform root) => ApplyRoleMaterials(root, useWallStone: false);

        void ApplyRoleMaterials(Transform root, bool useWallStone)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                ConfigureRenderer(r);
                r.sharedMaterials = MapMaterialArray(r.sharedMaterials, useWallStone);
            }
        }

        void AttachTorch(Transform wall, Transform row, GameObject torchPrefab, string name,
            bool isLeft, int rowSlot, Material coolPoolMat, Material warmPoolMat, float torchLocalZ = .20f)
        {
            // Mounted high & snug to wall/column face so torch stays cleanly outside col 0 & col 4!
            var torch = Object.Instantiate(torchPrefab, wall).transform;
            torch.name = name;
            torch.localPosition = new Vector3(0f, .96f, torchLocalZ);
            torch.localRotation = Quaternion.identity;
            torch.localScale = Vector3.one * .92f;
            ApplyRoleMaterials(torch, useWallStone: false);

            Transform flame = FindChildRecursive(torch, "SM_Torch_Flame");
            if (flame)
                torchAnchors.Add(new TorchAnchor { flame = flame, isLeft = isLeft, rowSlot = rowSlot });

            // Crisp, smaller focused sconce glow pools hugging wall & curb bevels (NO wide blurry blobs!)
            float sign = isLeft ? -1f : 1f;
            var fpWarm = MakeLightPoolQuad(row, name + "_FloorWarm", new Vector3(sign * (centerColumn + .56f), .010f, .06f), 1f, warmPoolMat);
            if (fpWarm) fpWarm.localScale = new Vector3(1.12f, 1.34f, 1f);
            var fpCool = MakeLightPoolQuad(row, name + "_FloorCool", new Vector3(sign * (centerColumn + .64f), .011f, -.04f), 1f, coolPoolMat);
            if (fpCool) fpCool.localScale = new Vector3(.88f, 1.04f, 1f);
            if (coolPoolMat && quad)
            {
                var wallPool = Group(wall, name + "_WallPool");
                wallPool.localPosition = new Vector3(0f, 1.06f, torchLocalZ + .085f);
                wallPool.localRotation = Quaternion.identity;
                wallPool.localScale = new Vector3(.96f, 1.06f, 1f);
                wallPool.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
                AddRenderer(wallPool).sharedMaterial = coolPoolMat;
            }
        }

        void BuildCornerBracketHighlight(Transform parent, Material ink, Material mintMat, out MeshRenderer[] mintBars)
        {
            // Sleek glowing mint corner brackets (⌜ ⌝ ⌞ ⌟) matching Horse-concept.png & Horse-jump.mp4!
            const float edge = .44f;
            const float armLen = .24f;
            const float thick = .052f;
            const float armCenter = edge - armLen * .5f;
            const float y = .022f;
            const float h = .020f;

            mintBars = new MeshRenderer[8];
            int idx = 0;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    // Horizontal arm
                    Box(parent, "InkH", new Vector3(sx * armCenter, y - .007f, sz * edge), new Vector3(armLen + .03f, .012f, thick + .03f), ink);
                    mintBars[idx++] = Box(parent, "MintH", new Vector3(sx * armCenter, y, sz * edge), new Vector3(armLen, h, thick), mintMat).GetComponent<MeshRenderer>();
                    // Vertical arm
                    Box(parent, "InkV", new Vector3(sx * edge, y - .007f, sz * armCenter), new Vector3(thick + .03f, .012f, armLen + .03f), ink);
                    mintBars[idx++] = Box(parent, "MintV", new Vector3(sx * edge, y, sz * armCenter), new Vector3(thick, h, armLen), mintMat).GetComponent<MeshRenderer>();
                }
            }
        }

        Transform BuildOriginOutline(Transform parent, Material mat)
        {
            var g = Group(parent, "OriginOutline");
            const float e = .44f, t = .036f, h = .014f, y = .018f;
            Box(g, "N", new Vector3(0, y, e), new Vector3(.90f, h, t), mat);
            Box(g, "S", new Vector3(0, y, -e), new Vector3(.90f, h, t), mat);
            Box(g, "E", new Vector3(e, y, 0), new Vector3(t, h, .90f), mat);
            Box(g, "W", new Vector3(-e, y, 0), new Vector3(t, h, .90f), mat);
            return g;
        }

        Transform BuildArrowHead(Transform parent, Material mat)
        {
            var g = Group(parent, "ArrowHead");
            var top = Box(g, "WingTop", new Vector3(-.075f, 0f, .062f), new Vector3(.19f, .022f, .048f), mat);
            top.localRotation = Quaternion.Euler(0f, 35f, 0f);
            var bot = Box(g, "WingBot", new Vector3(-.075f, 0f, -.062f), new Vector3(.19f, .022f, .048f), mat);
            bot.localRotation = Quaternion.Euler(0f, -35f, 0f);
            return g;
        }

        Transform MakeClosedEye(Material ink, Material ivory)
        {
            var eye = Group(belt, "Closed eye");
            Box(eye, "Plaque", Vector3.zero, new Vector3(.79f, .38f, .055f), ink);
            Box(eye, "Lid center", new Vector3(0, -.015f, -.043f), new Vector3(.34f, .048f, .026f), ivory);
            for (int side = -1; side <= 1; side += 2)
            {
                var lid = Box(eye, "Lid edge", new Vector3(side * .224f, .011f, -.043f),
                    new Vector3(.15f, .048f, .026f), ivory);
                lid.localRotation = Quaternion.Euler(0, 0, side * 21);
            }
            for (int i = -1; i <= 1; i++)
            {
                var lash = Box(eye, "Lash", new Vector3(i * .15f, -.069f, -.044f),
                    new Vector3(.037f, .10f, .027f), ivory);
                lash.localRotation = Quaternion.Euler(0, 0, i * 23);
            }
            eye.gameObject.SetActive(false);
            return eye;
        }

        static Transform FindChildRecursive(Transform root, string exactName)
        {
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), exactName);
                if (found) return found;
            }
            return null;
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static void ConfigureRenderer(MeshRenderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static MeshRenderer AddRenderer(Transform t)
        {
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            ConfigureRenderer(renderer);
            return renderer;
        }

        Transform Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var t = Group(parent, name);
            t.localPosition = position;
            t.localScale = size;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = cube;
            AddRenderer(t).sharedMaterial = material;
            return t;
        }

        Mesh MakeUniformStrip(int cols)
        {
            var cells = new CombineInstance[cols];
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].mesh = cube;
                cells[i].transform = Matrix4x4.TRS(new Vector3(i - centerColumn, -.086f, 0),
                    Quaternion.identity, new Vector3(.946f, .17f, .946f));
            }
            var mesh = new Mesh { name = "Uniform ribbon strip" };
            mesh.CombineMeshes(cells, true, true);
            owned.Add(mesh);
            return mesh;
        }

        public float MimicTintBlend => mimicBlend;
        public bool IsFloatingBoard => floatingBoard;
        public void SetVisible(bool visible)
        {
            if (belt) belt.gameObject.SetActive(visible);
        }

        /// <summary>Class shown on the board: "" when the old knight is used.</summary>
        public string HeroKey => diceHero != null ? diceHero.Key : "";

        public void SetRollProgress(float progress) => diceHero?.Roll(progress);

        /// <summary>World position of the top of tile (0,0): the parent for enemies follows it.</summary>
        // The story board keeps its pooled meshes and gameplay marks. Only its runtime stone roles change shader.
        internal void ApplyStoryMasonry(Material floor, Material wall, Material crackBed)
        {
            Apply(stoneMat, floor);
            Apply(wallStoneMat, wall);
            if (roleMaterials.TryGetValue("M_StoneDark", out Material seam))
            {
                // In the cracked floor models this role is the inset face under the opening.
                // The same role on columns and sarcophagi is ordinary shadowed stone.
                Apply(seam, floor);
                if (floorVariantMaterials != null)
                    foreach (Material[] slab in floorVariantMaterials)
                        for (int i = 0; i < slab.Length; i++)
                            if (slab[i] == seam) slab[i] = crackBed;
            }
            foreach (MeshRenderer fallback in fallbackRowRenderers)
                if (fallback) fallback.sharedMaterial = floor;

            static void Apply(Material runtime, Material source)
            {
                runtime.shader = source.shader;
                runtime.CopyPropertiesFromMaterial(source);
            }
        }

        public Vector3 BoardOrigin => belt.TransformPoint(new Vector3(-centerColumn, 0f, 0f));

        public void SetKnightVisible(bool visible)
        {
            if (actor) actor.gameObject.SetActive(visible);
            if (knightShadow) knightShadow.gameObject.SetActive(visible);
        }
        public int TilePresetCount => tilePresets != null ? tilePresets.Length : 0;
        public int CurrentTilePresetIndex => activePresetIndex;
        public TileMaterialPreset CurrentTilePreset =>
            tilePresets != null && tilePresets.Length > 0 ? tilePresets[activePresetIndex] : TileMaterialPreset.CreateJellyBoth();

        internal static bool IsLightSquare(int row, int col) => ((row + col) & 1) != 0;

        public void ApplyTilePreset(int index)
        {
            if (tilePresets == null || tilePresets.Length == 0) return;
            activePresetIndex = ((index % tilePresets.Length) + tilePresets.Length) % tilePresets.Length;
            TileMaterialPreset preset = tilePresets[activePresetIndex];
            activeDarkStyle = preset.darkTile;
            activeLightStyle = preset.lightTile;
            activeMimicShift = preset.mimicTintShift.a > 0f ? preset.mimicTintShift : new Color(.28f, .10f, .26f, 1f);

            if (jellyDarkMat) WriteJellyStyle(jellyDarkMat, activeDarkStyle, mimicBlend);
            if (jellyLightMat) WriteJellyStyle(jellyLightMat, activeLightStyle, mimicBlend);

            if (useJellyTiles && useArtMimic)
            {
                for (int i = 0; i < mimicSlots.Length; i++)
                {
                    if (mimicSlots[i] != null && mimicSlots[i].active)
                        ApplyDreamMimicShell(mimicSlots[i], mimicSlots[i].cell);
                }
            }
        }

        void WriteJellyStyle(Material mat, TileSurfaceStyle s, float mimicT)
        {
            Color baseCol = Color.Lerp(s.baseColor, activeMimicShift, mimicT * .26f);
            Color sssCol = Color.Lerp(s.sssColor, activeMimicShift * 1.45f, mimicT * .22f);
            mat.SetColor(SurfaceColor, baseCol);
            mat.SetColor(SSSColorProp, sssCol);
            mat.SetColor(RimColorProp, s.rimColor);
            mat.SetColor(SpecColorProp, s.specColor);
            mat.SetFloat(CenterAlphaProp, s.centerAlpha);
            mat.SetFloat(EdgeAlphaProp, s.edgeAlpha);
            mat.SetFloat(SSSStrengthProp, s.sssStrength);
            mat.SetFloat(SSSWrapProp, s.sssWrap);
            mat.SetFloat(SSSPowerProp, s.sssPower);
            mat.SetFloat(SSSDistortionProp, s.sssDistortion);
            mat.SetFloat(SmoothnessProp, s.smoothness);
            mat.SetFloat(SpecStrengthProp, s.specStrength);
            mat.SetFloat(BroadSpecStrengthProp, s.broadSpecStrength);
            mat.SetFloat(RimPowerProp, s.rimPower);
            mat.SetFloat(RimStrengthProp, s.rimStrength);
            mat.SetFloat(EnvReflectStrengthProp, s.envReflectStrength);
            mat.SetFloat(ViscosityProp, s.viscosity);
        }

        void ApplyDreamMimicShell(MimicSlot slot, Cell cell)
        {
            if (!useJellyTiles || slot == null) return;
            slot.ApplyShellMaterial(checkerboardTiles && IsLightSquare(cell.Row, cell.Col) ? jellyLightMat : jellyDarkMat);
        }

        public void SetMimicPhase(bool active)
        {
            mimicTarget = active ? 1f : 0f;
        }

        public void SetStartPulse(bool active)
        {
            if (startPulseActive == active) return;
            startPulseActive = active;
            startPulseClock = 0;
            if (!active) ResetHintPulseVisuals();
        }

        void ResetHintPulseVisuals()
        {
            for (int i = 0; i < hints.Length; i++)
            {
                hints[i].localScale = Vector3.one;
                Vector3 p = hints[i].localPosition;
                hints[i].localPosition = new Vector3(p.x, .006f, p.z);
                if (hintMintRenderers[i] == null) continue;
                for (int b = 0; b < hintMintRenderers[i].Length; b++)
                    if (hintMintRenderers[i][b]) hintMintRenderers[i][b].SetPropertyBlock(null);
            }
        }

        public void SetFastMode(bool fast)
        {
            fastMode = fast;
            if (fast)
            {
                if (leftTorchLight) leftTorchLight.enabled = false;
                if (rightTorchLight) rightTorchLight.enabled = false;
                if (accentPointLight) accentPointLight.enabled = false;
            }
            for (int i = 0; i < sarcophagusCandles.Count; i++)
                if (sarcophagusCandles[i]) sarcophagusCandles[i].SetActive(!fast);
        }

        public void SetKnightHeading(Cell from, Cell to)
        {
            int dc = to.Col - from.Col;
            int dr = to.Row - from.Row;
            if (dc == 0) return;
            if (diceHero != null)
            {
                // The die rolls towards its face, so it must look exactly along the jump.
                knightTargetYaw = Mathf.Atan2(dc, dr) * Mathf.Rad2Deg;
                diceHero.BeginRoll();
                return;
            }
            // Turn toward the jump direction while keeping the knight's heroic profile readable to the 56 deg camera
            float absAngle = Mathf.Abs(dc) > Mathf.Abs(dr) ? 78f : 58f;
            knightTargetYaw = dc > 0 ? absAngle : -absAngle;
        }

        public void ResetRows(int runVisualSeed = 1337)
        {
            visualSeed = runVisualSeed;
            firstVisibleRow = 0;
            mimicBlend = mimicTarget = 0;
            forkPulseClock = startPulseClock = 0;
            forkActive = startPulseActive = false;
            forkMarkCount = 0;
            captureFlashTime = 0;
            captureFlash.gameObject.SetActive(false);
            trailActive = trailJumping = false;
            trailFadeTimer = 0f;
            trailRoot.gameObject.SetActive(false);
            knightLanding = false;
            knightLandTime = 0f;
            knightYaw = knightTargetYaw = StartKnightYawDeg;
            knightYawVel = 0f;
            knightTiltDeg = 0f;
            if (knightVisual) knightVisual.localRotation = Quaternion.Euler(0f, knightYaw, 0f);
            if (knightGraph.IsValid()) EvaluateKnightLand(0f);
            diceHero?.Idle();
            for (int i = 0; i < worldSparks.Length; i++)
            {
                worldSparks[i].active = false;
                if (worldSparks[i].transform) worldSparks[i].transform.gameObject.SetActive(false);
            }
            ResetHintPulseVisuals();
            HideClosedFork();
            HideAllMimics();
            ApplyTileTint();
            for (int i = 0; i < rows.Length; i++)
            {
                rowIndices[i] = int.MinValue;
                rows[i].gameObject.SetActive(false);
                for (int c = 0; c < columns; c++)
                {
                    markExists[i, c] = false;
                    markConsumed[i, c] = false;
                    markInWindow[i, c] = false;
                    markHiddenByMimic[i, c] = false;
                    markReveal[i, c] = 0;
                    tileSprings[i, c].active = false;
                    ApplyCellElevation(i, c, 0f);
                    if (useJellyTiles && floorRenderers[i, c]) floorRenderers[i, c].SetPropertyBlock(null);
                    if (useArtFloor && floorCells[i, c]) floorCells[i, c].gameObject.SetActive(true);
                    if (useArtRune && runeCells[i, c]) runeCells[i, c].gameObject.SetActive(false);
                    if (!useArtRune && marks[i, c]) marks[i, c].gameObject.SetActive(false);
                }
            }
        }

        public void SpawnRow(RowData data)
        {
            int slot = ModSlot(data.Index);
            var row = rows[slot];
            rowIndices[slot] = data.Index;
            row.localPosition = new Vector3(0, 0, data.Index);
            if (!useArtFloor && fallbackRowRenderers[slot])
                fallbackRowRenderers[slot].SetPropertyBlock(tileTint);

            if (!floatingBoard)
            {
                // Switch environment zone smoothly along the run: Corridor -> Column Hall -> Chasm Bridge -> Crypt
                int rawZone = data.Index >= 0 ? (data.Index / 14) % 4 : 0;
                int activeZone = rawZone;
                if (activeZone == 1 && !hasHallDecor) activeZone = 0;
                else if (activeZone == 2 && !hasBridgeDecor) activeZone = 0;
                else if (activeZone == 3 && !hasCryptDecor) activeZone = 0;
                if (rowCorridorDecor[slot]) rowCorridorDecor[slot].SetActive(activeZone == 0);
                if (rowHallDecor[slot]) rowHallDecor[slot].SetActive(activeZone == 1);
                if (rowBridgeDecor[slot]) rowBridgeDecor[slot].SetActive(activeZone == 2);
                if (rowCryptDecor[slot]) rowCryptDecor[slot].SetActive(activeZone == 3);
            }

            // Deterministic ~70% intact SM_Tile_Floor_00 / ~30% cracked SM_Tile_Floor_01..03 (or checkerboard jelly in Dream)
            for (int col = 0; col < columns; col++)
            {
                if (useJellyTiles && jellyTileMesh)
                {
                    bool isLight = checkerboardTiles ? IsLightSquare(data.Index, col) : false;
                    floorFilters[slot, col].sharedMesh = jellyTileMesh;
                    floorRenderers[slot, col].sharedMaterial = isLight ? jellyLightMat : jellyDarkMat;
                    floorRenderers[slot, col].SetPropertyBlock(null);
                    floorCells[slot, col].localRotation = Quaternion.identity;
                    floorCells[slot, col].gameObject.SetActive(true);
                }
                else if (useArtFloor)
                {
                    uint h = VisualHash(visualSeed, data.Index, col);
                    int quarterTurn = (int)((h >> 8) & 3u);
                    if (intactFloorMesh && (h % 100u) < 70u)
                    {
                        floorFilters[slot, col].sharedMesh = intactFloorMesh;
                        floorRenderers[slot, col].sharedMaterials = intactFloorMaterials;
                    }
                    else
                    {
                        int variant = (int)((h >> 10) % (uint)floorVariantMeshes.Length);
                        floorFilters[slot, col].sharedMesh = floorVariantMeshes[variant];
                        floorRenderers[slot, col].sharedMaterials = floorVariantMaterials[variant];
                    }
                    floorCells[slot, col].localRotation = Quaternion.Euler(0f, quarterTurn * 90f, 0f);
                    floorCells[slot, col].gameObject.SetActive(true);
                }

                markExists[slot, col] = data.HasMark(col);
                markConsumed[slot, col] = false;
                markInWindow[slot, col] = false;
                markHiddenByMimic[slot, col] = false;
                markReveal[slot, col] = 0;
                tileSprings[slot, col].active = false;
                ApplyCellElevation(slot, col, 0f);
                if (useArtRune && runeCells[slot, col])
                    runeCells[slot, col].gameObject.SetActive(false);
                if (!useArtRune && marks[slot, col])
                    marks[slot, col].gameObject.SetActive(false);
            }
            row.gameObject.SetActive(true);
        }

        public void ShowJumpTrajectory(Cell from, Cell to)
        {
            trailFrom = from;
            trailTo = to;
            trailActive = true;
            trailJumping = true;
            trailFadeTimer = 0f;
            trailRoot.gameObject.SetActive(true);
            trailMintMat.SetColor(SurfaceColor, trailMintBase);
            trailMintMat.SetColor(EmissionProp, trailMintHdr);
            if (trailPoolMat) trailPoolMat.SetColor(SurfaceColor, new Color(trailMintBase.r, trailMintBase.g, trailMintBase.b, .42f));
            UpdateJumpTrajectoryGeometry(.05f, 1f);
        }

        public void UpdateJumpTrajectoryProgress(float jumpProgress)
        {
            if (!trailActive) return;
            UpdateJumpTrajectoryGeometry(Mathf.Clamp01(jumpProgress), 1f);
            if (jumpProgress >= 1f) trailJumping = false;
        }

        void UpdateJumpTrajectoryGeometry(float progress, float widthAlpha)
        {
            float x0 = trailFrom.Col - centerColumn;
            float z0 = trailFrom.Row;
            float x1 = trailTo.Col - centerColumn;
            float z1 = trailTo.Row;
            float dz = z1 - z0;
            float dx = x1 - x0;
            float signX = dx >= 0f ? 1f : -1f;
            const float y = .026f;

            // Origin square outline around departure cell
            trailOriginOutline.localPosition = new Vector3(x0, 0f, z0);
            trailOriginOutline.localScale = new Vector3(1f, Mathf.Max(.01f, widthAlpha), 1f);
            if (trailPoolOrigin) trailPoolOrigin.localPosition = new Vector3(x0, .012f, z0);
            if (trailPoolTarget) trailPoolTarget.localPosition = new Vector3(x1, .012f, z1);

            float fFrac = Mathf.Clamp01(progress / .55f);
            float fStart = z0 + .44f; // Starts cleanly at front edge of origin outline!
            float fLen = Mathf.Max(.01f, (z1 - fStart) * fFrac);
            float barThick = .062f * Mathf.Max(.15f, widthAlpha);
            trailLegForward.localPosition = new Vector3(x0, y, fStart + fLen * .5f);
            trailLegForward.localScale = new Vector3(barThick, .018f, fLen);
            trailLegForward.gameObject.SetActive(fFrac > .01f);

            float lFrac = Mathf.Clamp01((progress - .46f) / .44f);
            trailElbow.localPosition = new Vector3(x0, y, z1);
            trailElbow.localScale = new Vector3(.095f * widthAlpha, .022f, .095f * widthAlpha);
            trailElbow.gameObject.SetActive(fFrac >= .92f);

            float fullLat = Mathf.Max(.1f, Mathf.Abs(dx) - .46f); // Stops cleanly at landing cell bracket edge!
            float curLat = fullLat * lFrac;
            trailLegLateral.localPosition = new Vector3(x0 + signX * (curLat * .5f), y, z1);
            trailLegLateral.localScale = new Vector3(Mathf.Max(.01f, curLat), .018f, barThick);
            trailLegLateral.gameObject.SetActive(lFrac > .02f);

            trailArrow.localPosition = new Vector3(x0 + signX * curLat, y, z1);
            trailArrow.localRotation = Quaternion.Euler(0f, signX > 0f ? 0f : 180f, 0f);
            trailArrow.localScale = Vector3.one * Mathf.Lerp(.4f, 1.0f, lFrac) * Mathf.Max(.15f, widthAlpha);
            trailArrow.gameObject.SetActive(lFrac > .25f);
        }

        public void UpdateMarkVisibility(Cell origin, bool snapReveal = false)
        {
            for (int slot = 0; slot < RowCount; slot++)
            {
                int rowIdx = rowIndices[slot];
                bool passed = rowIdx <= origin.Row;
                for (int col = 0; col < columns; col++)
                {
                    markInWindow[slot, col] = false;
                    if (passed && markExists[slot, col])
                    {
                        markConsumed[slot, col] = true;
                        markReveal[slot, col] = 0;
                        SetCellTileVisual(slot, col, showRune: false);
                    }
                }
            }

            for (int d1 = 0; d1 < JumpDirs.Count; d1++)
            {
                Cell s1 = ((JumpDir)d1).Apply(origin);
                if (s1.Col < 0 || s1.Col >= columns) continue;
                EnableMarkInWindow(s1, snapReveal);

                for (int d2 = 0; d2 < JumpDirs.Count; d2++)
                {
                    Cell s2 = ((JumpDir)d2).Apply(s1);
                    if (s2.Col < 0 || s2.Col >= columns) continue;
                    EnableMarkInWindow(s2, snapReveal);
                }
            }
        }

        void EnableMarkInWindow(Cell cell, bool snapReveal)
        {
            int slot = ModSlot(cell.Row);
            if (rowIndices[slot] != cell.Row) return;
            if (!markExists[slot, cell.Col] || markConsumed[slot, cell.Col]) return;
            markInWindow[slot, cell.Col] = true;
            if (snapReveal && !markHiddenByMimic[slot, cell.Col])
            {
                markReveal[slot, cell.Col] = 1f;
                ApplyMarkVisual(slot, cell.Col);
            }
        }

        public void ConsumeMark(Cell cell, Color flashColor)
        {
            int slot = ModSlot(cell.Row);
            if (rowIndices[slot] == cell.Row && cell.Col >= 0 && cell.Col < columns)
            {
                markConsumed[slot, cell.Col] = true;
                markInWindow[slot, cell.Col] = false;
                markReveal[slot, cell.Col] = 0;
                SetCellTileVisual(slot, cell.Col, showRune: false);
            }

            captureFlashColor = flashColor;
            captureFlashTime = CaptureFlashSeconds;
            captureFlash.localPosition = new Vector3(cell.Col - centerColumn, .058f, cell.Row);
            captureFlash.localScale = Vector3.one * .72f;
            captureTint.SetColor(SurfaceColor, flashColor);
            captureTint.SetColor(EmissionProp, ScaleHdr(flashColor, 2.2f));
            captureFlashRenderer.SetPropertyBlock(captureTint);
            captureFlash.gameObject.SetActive(true);
        }

        public bool IsDreamEyelidMimic => isDreamEyelidMimic;

        public void TriggerMimicBite(Cell cell, Vector2 knightDrainOffset = default)
        {
            int slot = ModSlot(cell.Row);
            if (rowIndices[slot] == cell.Row && cell.Col >= 0 && cell.Col < columns)
            {
                markConsumed[slot, cell.Col] = true;
                markInWindow[slot, cell.Col] = false;
                markReveal[slot, cell.Col] = 0;
                markHiddenByMimic[slot, cell.Col] = true;
                HideUnderlyingCellForMimic(slot, cell.Col);
            }

            if (useArtMimic)
            {
                MimicSlot existing = FindMimicAt(cell);
                if (existing != null)
                {
                    ApplyDreamMimicShell(existing, cell);
                    existing.TriggerBiteFromCurrent();
                    if (isDreamEyelidMimic) EmitEyeDrainSparks(cell, knightDrainOffset);
#if DEVELOPMENT_BUILD
                    LogMimicState("bite_from_open", existing);
#endif
                    return;
                }

                MimicSlot m = AcquireMimicSlot();
                ApplyDreamMimicShell(m, cell);
                m.PlayFullBite(cell, centerColumn);
                if (isDreamEyelidMimic) EmitEyeDrainSparks(cell, knightDrainOffset);
#if DEVELOPMENT_BUILD
                LogMimicState("reveal_bite", m);
#endif
            }
            else if (fallbackMimicTile)
            {
                fallbackMimicTile.localPosition = new Vector3(cell.Col - centerColumn, .13f, cell.Row);
                fallbackMouthOpening = 0;
                PositionFallbackJaws();
                fallbackMimicTile.gameObject.SetActive(true);
            }
        }

        public void SweepBefore(int index)
        {
            for (; firstVisibleRow < index; firstVisibleRow++)
            {
                int slot = ModSlot(firstVisibleRow);
                if (rowIndices[slot] == firstVisibleRow)
                    rows[slot].gameObject.SetActive(false);
            }

            if (useArtMimic)
            {
                for (int i = 0; i < mimicSlots.Length; i++)
                {
                    if (mimicSlots[i] != null && mimicSlots[i].active && mimicSlots[i].cell.Row < index)
                        mimicSlots[i].Hide();
                }
            }
        }

        public Cell CellAt(Vector3 worldPoint)
        {
            Vector3 local = belt.InverseTransformPoint(worldPoint);
            return new Cell(Mathf.FloorToInt(local.x + centerColumn + .5f), Mathf.FloorToInt(local.z + .5f));
        }

        public Vector3 LandingPoint(Cell cell) => belt.TransformPoint(cell.Col - centerColumn, .031f, cell.Row);

        public Vector3 ActorWorldPosition => actor.position;

        public void ShowMoves(IReadOnlyList<LegalMove> moves, bool isFork, JumpDir? openPrediction = null)
        {
            if (fallbackMimicTile) fallbackMimicTile.gameObject.SetActive(false);
            HideClosedFork();
            ResetForkRuneGlyphs();

            if (useArtMimic)
            {
                for (int m = 0; m < mimicSlots.Length; m++)
                    mimicSlots[m]?.BeginClose();
            }

            forkMarkCount = 0;
            forkActive = isFork && moves.Count > 0;
            if (forkActive) forkPulseClock = 0;

            for (int i = 0; i < hints.Length; i++)
            {
                bool show = i < moves.Count;
                if (!show)
                {
                    hints[i].gameObject.SetActive(false);
                    continue;
                }
                var move = moves[i];
                bool revealed = move.Dir == openPrediction;
                hints[i].gameObject.SetActive(!(useArtMimic && revealed));
                hints[i].localPosition = new Vector3(move.Target.Col - centerColumn, .006f, move.Target.Row);
                hints[i].localScale = Vector3.one;
                if (!startPulseActive && hintMintRenderers[i] != null)
                {
                    for (int b = 0; b < hintMintRenderers[i].Length; b++)
                        if (hintMintRenderers[i][b]) hintMintRenderers[i][b].SetPropertyBlock(null);
                }

                if (isFork && move.HasMark && !revealed && forkMarkCount < forkMarkCells.Length)
                {
                    forkMarkCells[forkMarkCount++] = move.Target;
                    int fSlot = ModSlot(move.Target.Row);
                    if (rowIndices[fSlot] == move.Target.Row && !markConsumed[fSlot, move.Target.Col])
                    {
                        markInWindow[fSlot, move.Target.Col] = true;
                        markReveal[fSlot, move.Target.Col] = 1f;
                        ApplyMarkVisual(fSlot, move.Target.Col);
                    }
                }

                if (!useArtRune && fallbackBadges[i])
                {
                    bool showBadge = isFork && move.HasMark && !revealed;
                    fallbackBadges[i].gameObject.SetActive(showBadge);
                    if (showBadge)
                    {
                        fallbackBadges[i].localScale = Vector3.one;
                        fallbackBadges[i].localPosition = new Vector3(0, .062f, 0);
                    }
                }

                if (!revealed) continue;

                int slot = ModSlot(move.Target.Row);
                if (rowIndices[slot] == move.Target.Row)
                {
                    markHiddenByMimic[slot, move.Target.Col] = true;
                    HideUnderlyingCellForMimic(slot, move.Target.Col);
                }

                if (useArtMimic)
                {
                    MimicSlot m = FindMimicAt(move.Target) ?? AcquireMimicSlot();
                    ApplyDreamMimicShell(m, move.Target);
                    m.PlaceOpenAndHold(move.Target, centerColumn);
#if DEVELOPMENT_BUILD
                    LogMimicState("open_tutorial", m);
#endif
                }
                else if (fallbackMimicTile)
                {
                    fallbackMimicTile.localPosition = new Vector3(move.Target.Col - centerColumn, .13f, move.Target.Row);
                    fallbackMouthOpening = 0;
                    PositionFallbackJaws();
                    fallbackMimicTile.gameObject.SetActive(true);
                }
            }
        }

        public void ShowClosedFork(IReadOnlyList<LegalMove> moves, Quaternion rotation)
        {
            HideClosedFork();
            int eyeIndex = 0;
            for (int i = 0; i < moves.Count && eyeIndex < closedEyes.Length; i++)
            {
                var move = moves[i];
                if (!move.HasMark) continue;
                var eye = closedEyes[eyeIndex++];
                eye.localPosition = new Vector3(move.Target.Col - centerColumn, .18f, move.Target.Row + .50f);
                eye.localScale = Vector3.one * .78f;
                eye.rotation = rotation;
                eye.gameObject.SetActive(true);
            }
            closedEyeSeconds = 1f;
        }

        public void HideClosedFork()
        {
            closedEyeSeconds = 0;
            foreach (var eye in closedEyes) eye.gameObject.SetActive(false);
        }

        public void TriggerKnightLand()
        {
            diceHero?.Land();
            if (!useArtKnight || !knightGraph.IsValid()) return;
            knightLanding = true;
            knightLandTime = 0f;
#if DEVELOPMENT_BUILD
            knightLandLogged = false;
#endif
            EvaluateKnightLand(0f);
        }

        void EvaluateKnightLand(float timeSec)
        {
            if (!knightGraph.IsValid()) return;
            knightLandPlayable.SetTime(timeSec);
            knightGraph.Evaluate(0f);
        }

        TileSurfaceStyle StyleForCell(Cell cell)
        {
            bool isLight = checkerboardTiles && IsLightSquare(cell.Row, cell.Col);
            return isLight ? activeLightStyle : activeDarkStyle;
        }

        public void TriggerTileImpact(Cell center, bool isMark, bool isStrong, JuiceSettings juice, Color sparkColor)
        {
            if (juice == null) return;
            float baseDip = isStrong ? juice.fooledTileDipDepth
                : isMark ? juice.markTileDipDepth
                : useJellyTiles ? Mathf.Max(juice.plainTileDipDepth, .115f) : juice.plainTileDipDepth;

            if (baseDip > .001f)
            {
                if (useJellyTiles)
                {
                    TileSurfaceStyle st = StyleForCell(center);
                    float amp = baseDip * Mathf.Max(.4f, st.wobbleAmplitudeScale);
                    float dur = juice.tileSpringDuration * Mathf.Max(.4f, st.wobbleDurationScale);
                    float cyc = juice.tileSpringCycles * Mathf.Max(.3f, st.wobbleCyclesScale);
                    float damp = juice.tileSpringDamping * Mathf.Max(.4f, st.wobbleDampingScale);
                    TriggerCellSpring(center, amp, 0f, dur, cyc, damp, st.jellyJiggleStrength, 0f, 1f, sparkColor, .28f);
                }
                else
                {
                    TriggerCellSpring(center, baseDip, 0f, juice.tileSpringDuration, juice.tileSpringCycles, juice.tileSpringDamping, 0f, 0f, 0f, Color.clear, 0f);
                }
            }

            // Propagate timed ripple wave to neighboring tiles:
            // In Dream jelly/honey mode, EVERY landing ripples neighbors weakly; marks/fooled ripple even stronger.
            bool doRipple = (useJellyTiles || isMark || isStrong) && juice.rippleStrength > .001f && juice.rippleRadius >= 1f;
            if (doRipple)
            {
                float rippleMul = (isMark || isStrong) ? juice.rippleStrength : juice.rippleStrength * .74f;
                int rSpan = Mathf.CeilToInt(juice.rippleRadius);
                for (int dr = -rSpan; dr <= rSpan; dr++)
                {
                    for (int dc = -rSpan; dc <= rSpan; dc++)
                    {
                        if (dr == 0 && dc == 0) continue;
                        int nc = center.Col + dc;
                        int nr = center.Row + dr;
                        if (nc < 0 || nc >= columns) continue;
                        float dist = Mathf.Sqrt(dr * dr + dc * dc);
                        if (dist > juice.rippleRadius) continue;
                        var nCell = new Cell(nc, nr);
                        float amp = baseDip * rippleMul / (1f + dist * .78f);
                        float delay = dist * juice.rippleWaveDelayPerMeter;
                        if (useJellyTiles)
                        {
                            TileSurfaceStyle nst = StyleForCell(nCell);
                            float invDist = 1f / Mathf.Max(.01f, dist);
                            TriggerCellSpring(nCell,
                                amp * Mathf.Max(.4f, nst.wobbleAmplitudeScale),
                                delay,
                                juice.tileSpringDuration * .94f * Mathf.Max(.4f, nst.wobbleDurationScale),
                                juice.tileSpringCycles * Mathf.Max(.3f, nst.wobbleCyclesScale),
                                juice.tileSpringDamping * 1.05f * Mathf.Max(.4f, nst.wobbleDampingScale),
                                nst.jellyJiggleStrength * .85f,
                                dc * invDist, dr * invDist,
                                sparkColor, (isMark || isStrong) ? .14f : .08f);
                        }
                        else
                        {
                            TriggerCellSpring(nCell, amp, delay,
                                juice.tileSpringDuration * .92f, juice.tileSpringCycles, juice.tileSpringDamping * 1.05f, 0f, 0f, 0f, Color.clear, 0f);
                        }
                    }
                }
            }

            if (isMark || isStrong)
            {
                int count = isStrong ? juice.fooledSparkCount : juice.markSparkCount;
                EmitWorldSparks(center, count, sparkColor, juice);
            }
        }

        void TriggerCellSpring(Cell cell, float amplitude, float delay, float duration, float cycles, float damping,
            float jiggleStrength, float dirX, float dirZ, Color impactColor, float impactDuration)
        {
            if (cell.Col < 0 || cell.Col >= columns) return;
            int slot = ModSlot(cell.Row);
            if (rowIndices[slot] != cell.Row) return;
            ref TileSpring sp = ref tileSprings[slot, cell.Col];
            // Never downgrade an already stronger immediate hit on this cell
            if (sp.active && sp.delay <= 0f && sp.amplitude > amplitude && sp.elapsed < sp.duration * .4f) return;
            sp.active = true;
            sp.elapsed = 0f;
            sp.delay = Mathf.Max(0f, delay);
            sp.duration = Mathf.Max(.08f, duration);
            sp.amplitude = amplitude;
            sp.cycles = Mathf.Max(.5f, cycles);
            sp.damping = Mathf.Max(.5f, damping);
            sp.jiggleStrength = jiggleStrength;
            sp.dirX = dirX;
            sp.dirZ = dirZ;
            sp.impactTime = impactDuration;
            sp.impactColor = impactColor;
        }

        void ApplyCellElevation(int slot, int col, float yOffset)
        {
            float y = TileYOffset + yOffset;
            if (useArtFloor && floorCells[slot, col])
            {
                Vector3 p = floorCells[slot, col].localPosition;
                floorCells[slot, col].localPosition = new Vector3(p.x, y, p.z);
            }
            if (useArtRune && runeCells[slot, col])
            {
                Vector3 p = runeCells[slot, col].localPosition;
                runeCells[slot, col].localPosition = new Vector3(p.x, y, p.z);
            }
            else if (!useArtRune && marks[slot, col])
            {
                Vector3 p = marks[slot, col].localPosition;
                float restY = useGoldenDiamondMarks ? .016f : .05f;
                marks[slot, col].localPosition = new Vector3(p.x, restY + yOffset, p.z);
            }
        }

        void TickTileSprings(float dt)
        {
            for (int slot = 0; slot < RowCount; slot++)
            {
                if (!rows[slot].gameObject.activeSelf) continue;
                for (int col = 0; col < columns; col++)
                {
                    ref TileSpring sp = ref tileSprings[slot, col];
                    if (!sp.active) continue;
                    if (sp.delay > 0f)
                    {
                        sp.delay -= dt;
                        continue;
                    }
                    sp.elapsed += dt;
                    if (sp.elapsed >= sp.duration)
                    {
                        sp.active = false;
                        ApplyCellElevation(slot, col, 0f);
                        if (useJellyTiles && floorRenderers[slot, col])
                            floorRenderers[slot, col].SetPropertyBlock(null);
                        continue;
                    }
                    float t = sp.elapsed / sp.duration;
                    // Immediate downward dip -> spring overshoot above rest -> damped settle to 0
                    float env = Mathf.Exp(-sp.damping * t) * (1f - t);
                    float wave = Mathf.Sin(t * sp.cycles * 2f * Mathf.PI);
                    float yOffset = -sp.amplitude * wave * env * 1.85f;
                    if (useJellyTiles && floorRenderers[slot, col])
                    {
                        // Expressive jelly/honey deformation on SM_Tile_Soft's 8x8 top grid:
                        // whole-tile float + deep central cushion sag + volume bulge + gelatinous lateral quiver!
                        ApplyCellElevation(slot, col, yOffset * .46f);
                        float dimple = yOffset * 1.15f;
                        float squash = Mathf.Clamp(-yOffset * 6.2f, -.65f, 1.15f);
                        float jiggleWave = Mathf.Sin(t * sp.cycles * 3.6f * Mathf.PI) * env * sp.amplitude * sp.jiggleStrength * .58f;
                        float jx = sp.dirX * jiggleWave;
                        float jz = sp.dirZ * jiggleWave;
                        tileWobbleBlock.SetVector(WobbleDataProp, new Vector4(dimple, squash, jx, jz));
                        float glowA = sp.impactTime > .001f ? Mathf.Clamp01(1f - sp.elapsed / sp.impactTime) * .52f : 0f;
                        tileWobbleBlock.SetColor(ImpactColorProp, new Color(sp.impactColor.r, sp.impactColor.g, sp.impactColor.b, glowA));
                        floorRenderers[slot, col].SetPropertyBlock(tileWobbleBlock);
                    }
                    else
                    {
                        ApplyCellElevation(slot, col, yOffset);
                    }
                }
            }
        }

        void EmitWorldSparks(Cell cell, int count, Color primary, JuiceSettings juice)
        {
            Vector3 origin = new Vector3(cell.Col - centerColumn, .09f, cell.Row);
            int n = Mathf.Clamp(count, 1, worldSparks.Length);
            for (int i = 0; i < n; i++)
            {
                ref Spark3D sp = ref worldSparks[nextSparkIdx++ % worldSparks.Length];
                float angle = (i / (float)n) * Mathf.PI * 2f + (NextSparkUnit() - .5f) * .55f;
                float horiz = juice.sparkSpeed * (.42f + NextSparkUnit() * .55f);
                float vert = juice.sparkSpeed * (.75f + NextSparkUnit() * .65f);
                sp.active = true;
                sp.homing = false;
                sp.elapsed = 0f;
                sp.delay = 0f;
                sp.lifetime = juice.sparkLifetime * (.78f + NextSparkUnit() * .42f);
                sp.gravity = juice.sparkGravity;
                sp.baseScale = .065f + NextSparkUnit() * .055f;
                sp.color = i % 3 == 0 ? Color.Lerp(primary, Color.white, .45f) : primary;
                sp.velocity = new Vector3(Mathf.Cos(angle) * horiz, vert, Mathf.Sin(angle) * horiz);
                sp.spin = new Vector3(260f + NextSparkUnit() * 340f, 220f + NextSparkUnit() * 360f, 180f);
                sp.transform.localPosition = origin + new Vector3(Mathf.Cos(angle) * .16f, .02f, Mathf.Sin(angle) * .16f);
                sp.transform.localScale = Vector3.one * sp.baseScale;
                sp.transform.localRotation = Quaternion.Euler(45f, angle * Mathf.Rad2Deg, 45f);
                sparkTint.SetColor(SurfaceColor, sp.color);
                sparkTint.SetColor(EmissionProp, ScaleHdr(sp.color, 2.5f));
                sp.renderer.SetPropertyBlock(sparkTint);
                sp.transform.gameObject.SetActive(true);
            }
        }

        void EmitEyeDrainSparks(Cell mimicCell, Vector2 knightDrainOffset)
        {
            // Dream Eyelid "ПРОЧИТАН!": 22 delicate golden-amber energy sparks spiral out of the Knight right into the eye!
            Vector3 eyeTarget = new Vector3(mimicCell.Col - centerColumn, .00f, mimicCell.Row + .025f);
            Vector3 knightCenter = new Vector3(mimicCell.Col - centerColumn + knightDrainOffset.x, .58f, mimicCell.Row + knightDrainOffset.y);
            const int count = 22;
            Color goldCore = new Color32(255, 206, 74, 255);
            Color amberEdge = new Color32(255, 144, 22, 255);
            Color ivoryBright = new Color32(255, 238, 174, 255);

            for (int i = 0; i < count; i++)
            {
                ref Spark3D sp = ref worldSparks[nextSparkIdx++ % worldSparks.Length];
                float angle = (i / (float)count) * Mathf.PI * 2f + (NextSparkUnit() - .5f) * .42f;
                float ringR = .22f + NextSparkUnit() * .54f;
                float startY = .28f + NextSparkUnit() * .74f;
                Vector3 start = knightCenter + new Vector3(Mathf.Cos(angle) * ringR, startY - .58f, Mathf.Sin(angle) * ringR);

                sp.active = true;
                sp.homing = true;
                sp.elapsed = 0f;
                sp.delay = (i / (float)count) * .15f;
                sp.lifetime = .28f + NextSparkUnit() * .11f;
                sp.gravity = 0f;
                sp.baseScale = .034f + NextSparkUnit() * .026f;
                sp.startPos = start;
                sp.targetPos = eyeTarget;
                sp.swirlDir = (i & 1) == 0 ? 1f : -1f;
                sp.swirlRadius = .14f + NextSparkUnit() * .24f;
                sp.arcHeight = .14f + NextSparkUnit() * .24f;
                sp.color = (i % 4 == 0) ? ivoryBright : (i % 3 == 0) ? amberEdge : goldCore;
                sp.velocity = Vector3.zero;
                sp.spin = Vector3.zero;

                sp.transform.localPosition = start;
                sp.transform.localScale = Vector3.one * sp.baseScale;
                sparkTint.SetColor(SurfaceColor, sp.color);
                sparkTint.SetColor(EmissionProp, ScaleHdr(sp.color, 2.25f));
                sp.renderer.SetPropertyBlock(sparkTint);
                sp.transform.gameObject.SetActive(sp.delay <= .001f);
            }
        }

        void TickWorldSparks(float dt)
        {
            for (int i = 0; i < worldSparks.Length; i++)
            {
                ref Spark3D sp = ref worldSparks[i];
                if (!sp.active) continue;
                if (sp.delay > 0f)
                {
                    sp.delay -= dt;
                    if (sp.delay <= 0f) sp.transform.gameObject.SetActive(true);
                    continue;
                }
                sp.elapsed += dt;
                if (sp.elapsed >= sp.lifetime)
                {
                    sp.active = false;
                    sp.homing = false;
                    sp.transform.gameObject.SetActive(false);
                    continue;
                }

                if (sp.homing)
                {
                    float u = sp.elapsed / sp.lifetime;
                    // Accelerating suction curve straight into the Mimic's narrowed pupil!
                    float pull = Mathf.Pow(u, 1.85f);
                    Vector3 prevPos = sp.transform.localPosition;
                    Vector3 basePos = Vector3.LerpUnclamped(sp.startPos, sp.targetPos, pull);
                    float swirlEnv = Mathf.Sin(Mathf.PI * u) * (1f - pull * .65f);
                    float swirlAng = u * 4.4f * sp.swirlDir;
                    Vector3 swirlOff = new Vector3(
                        Mathf.Cos(swirlAng) * sp.swirlRadius * swirlEnv,
                        Mathf.Sin(Mathf.PI * u) * sp.arcHeight * (1f - pull * .5f),
                        Mathf.Sin(swirlAng) * sp.swirlRadius * swirlEnv);
                    Vector3 nextPos = basePos + swirlOff;
                    sp.transform.localPosition = nextPos;

                    Vector3 vel = nextPos - prevPos;
                    if (vel.sqrMagnitude > 1e-6f)
                        sp.transform.localRotation = Quaternion.LookRotation(vel.normalized, Vector3.up);
                    float fadeIn = Mathf.Clamp01(u * 6f);
                    float fadeOut = Mathf.Clamp01((1f - u) * 3.8f);
                    float sc = sp.baseScale * fadeIn * (.35f + .65f * fadeOut);
                    float streak = Mathf.Lerp(1.35f, 3.0f, pull);
                    sp.transform.localScale = new Vector3(sc * .52f, sc * .52f, sc * streak);
                    continue;
                }

                sp.velocity.y -= sp.gravity * dt;
                Vector3 p = sp.transform.localPosition + sp.velocity * dt;
                if (p.y < .03f)
                {
                    p.y = .03f;
                    sp.velocity.y = Mathf.Abs(sp.velocity.y) * .35f;
                    sp.velocity.x *= .72f;
                    sp.velocity.z *= .72f;
                }
                sp.transform.localPosition = p;
                sp.transform.Rotate(sp.spin * dt, Space.Self);
                float remain = 1f - sp.elapsed / sp.lifetime;
                float sc2 = sp.baseScale * Mathf.Clamp01(remain * 1.4f);
                sp.transform.localScale = new Vector3(sc2, sc2 * 1.35f, sc2);
            }
        }

        float NextSparkUnit()
        {
            sparkRng ^= sparkRng << 13;
            sparkRng ^= sparkRng >> 17;
            sparkRng ^= sparkRng << 5;
            return (sparkRng & 0xFFFFu) / 65535f;
        }

        public void AnimateVisuals(float dt)
        {
            // 0a. Smoothly turn SM_Knight toward last jump direction (~0.15s) so camera always sees heroic profile
            if (knightVisual && Mathf.Abs(Mathf.DeltaAngle(knightYaw, knightTargetYaw)) > .05f)
            {
                knightYaw = Mathf.SmoothDampAngle(knightYaw, knightTargetYaw, ref knightYawVel, KnightTurnSmoothTime, 900f, dt);
                knightVisual.localRotation = Quaternion.Euler(knightTiltDeg, knightYaw, 0f);
            }

            diceHero?.Tick(dt);

            // 0b. Animate 3D SM_Knight landing squash (A_Knight_Land on child SM_Knight_Body)
            if (knightLanding && knightGraph.IsValid())
            {
                knightLandTime += dt;
                if (knightLandTime >= knightLandLength)
                {
                    knightLandTime = knightLandLength;
                    knightLanding = false;
                }
                EvaluateKnightLand(knightLandTime);
#if DEVELOPMENT_BUILD
                if (!knightLandLogged && knightLandTime >= .025f && knightBody)
                {
                    knightLandLogged = true;
                    Vector3 s = knightBody.localScale;
                    Debug.Log($"RideKnightLand t={knightLandTime:F3}s bodyScale=({s.x:F2},{s.y:F2},{s.z:F2})");
                }
#endif
            }

            // 1. Animate 3D SM_Tile_Mimic PlayableGraphs & live Dream Eyelid gaze/contraction
            if (useArtMimic)
            {
                Vector3 heroLocal = actor ? actor.localPosition : Vector3.zero;
                for (int i = 0; i < mimicSlots.Length; i++)
                    mimicSlots[i]?.Tick(dt, heroLocal);
            }
            else if (fallbackMimicTile && fallbackMimicTile.gameObject.activeSelf && fallbackMouthOpening < 1)
            {
                fallbackMouthOpening = Mathf.Min(1, fallbackMouthOpening + dt / .14f);
                PositionFallbackJaws();
            }

            if (closedEyeSeconds > 0)
            {
                closedEyeSeconds -= dt;
                if (closedEyeSeconds <= 0) HideClosedFork();
            }

            // 2. Smooth Mimic phase tint shift on M_Stone ONLY
            if (!Mathf.Approximately(mimicBlend, mimicTarget))
            {
                mimicBlend = Mathf.MoveTowards(mimicBlend, mimicTarget, dt / .32f);
                ApplyTileTint();
            }

            // 3. Synchronized identical pulsation on BOTH fork marks
            if (forkActive && forkMarkCount > 0)
            {
                forkPulseClock += dt;
                float wave = .5f + .5f * Mathf.Sin(forkPulseClock * 6.8f);
                if (useArtRune)
                {
                    float scaleXZ = Mathf.Lerp(.95f, 1.13f, wave);
                    Color pulseEmiss = ScaleHdr(Color.Lerp(markGoldColor, Color.white, .32f * wave), Mathf.Lerp(1.65f, 2.65f, wave));
                    markTint.SetColor(SurfaceColor, Color.Lerp(markGoldColor, Color.white, .25f * wave));
                    markTint.SetColor(EmissionProp, pulseEmiss);
                    for (int i = 0; i < forkMarkCount; i++)
                    {
                        Cell c = forkMarkCells[i];
                        int slot = ModSlot(c.Row);
                        if (rowIndices[slot] != c.Row || markConsumed[slot, c.Col] || markHiddenByMimic[slot, c.Col]) continue;
                        if (runeGlyphs[slot, c.Col])
                        {
                            runeGlyphs[slot, c.Col].localScale = new Vector3(scaleXZ, 1f, scaleXZ);
                            runeGlyphs[slot, c.Col].localPosition = Vector3.zero;
                        }
                        if (runeGlyphRenderers[slot, c.Col])
                            runeGlyphRenderers[slot, c.Col].SetPropertyBlock(markTint);
                    }
                }
                else if (useGoldenDiamondMarks)
                {
                    float scaleXZ = Mathf.Lerp(.94f, 1.16f, wave);
                    Color pulseEmiss = ScaleHdr(Color.Lerp(markGoldColor, Color.white, .30f * wave), Mathf.Lerp(1.25f, 2.25f, wave));
                    markTint.SetColor(SurfaceColor, Color.Lerp(markGoldColor, Color.white, .22f * wave));
                    markTint.SetColor(EmissionProp, pulseEmiss);
                    for (int i = 0; i < forkMarkCount; i++)
                    {
                        Cell c = forkMarkCells[i];
                        int slot = ModSlot(c.Row);
                        if (rowIndices[slot] != c.Row || markConsumed[slot, c.Col] || markHiddenByMimic[slot, c.Col]) continue;
                        if (marks[slot, c.Col])
                            marks[slot, c.Col].localScale = new Vector3(scaleXZ, 1f + .16f * wave, scaleXZ);
                        if (markGoldRenderers[slot, c.Col])
                            markGoldRenderers[slot, c.Col].SetPropertyBlock(markTint);
                    }
                }
                else
                {
                    float scaleMul = Mathf.Lerp(.90f, 1.24f, wave);
                    float hoverY = Mathf.Lerp(.060f, .105f, wave);
                    for (int i = 0; i < fallbackBadges.Length; i++)
                    {
                        if (!fallbackBadges[i] || !fallbackBadges[i].gameObject.activeSelf) continue;
                        fallbackBadges[i].localScale = new Vector3(scaleMul, 1f + .18f * wave, scaleMul);
                        fallbackBadges[i].localPosition = new Vector3(0, hoverY, 0);
                    }
                }
            }

            // 3b. Gentle start pulsation on the 2..4 corner-bracket landing cells before the first move
            if (startPulseActive)
            {
                startPulseClock += dt;
                float wave = .5f + .5f * Mathf.Sin(startPulseClock * 4.2f);
                float scale = Mathf.Lerp(.95f, 1.055f, wave);
                float liftY = Mathf.Lerp(.005f, .026f, wave);
                hintPulseTint.SetColor(SurfaceColor, Color.Lerp(hintGlowColor, Color.white, .30f * wave));
                hintPulseTint.SetColor(EmissionProp, Color.Lerp(hintGlowHdr, hintGlowBrightHdr, wave));
                for (int i = 0; i < hints.Length; i++)
                {
                    if (!hints[i].gameObject.activeSelf) continue;
                    Vector3 p = hints[i].localPosition;
                    hints[i].localPosition = new Vector3(p.x, liftY, p.z);
                    hints[i].localScale = new Vector3(scale, 1f, scale);
                    if (hintMintRenderers[i] == null) continue;
                    for (int b = 0; b < hintMintRenderers[i].Length; b++)
                        if (hintMintRenderers[i][b]) hintMintRenderers[i][b].SetPropertyBlock(hintPulseTint);
                }
            }

            // 3c. Post-landing fade of glowing mint L-shape trajectory
            if (trailActive && !trailJumping)
            {
                trailFadeTimer += dt;
                if (trailFadeTimer >= TrailHoldSeconds)
                {
                    float fadeT = Mathf.Clamp01((trailFadeTimer - TrailHoldSeconds) / TrailFadeSeconds);
                    float alpha = 1f - fadeT * fadeT;
                    if (alpha <= .01f)
                    {
                        trailActive = false;
                        trailRoot.gameObject.SetActive(false);
                    }
                    else
                    {
                        trailMintMat.SetColor(EmissionProp, trailMintHdr * alpha);
                        if (trailPoolMat) trailPoolMat.SetColor(SurfaceColor, new Color(trailMintBase.r, trailMintBase.g, trailMintBase.b, .42f * alpha));
                        UpdateJumpTrajectoryGeometry(1f, alpha);
                    }
                }
            }

            // 4. Smooth fade-in / fade-out of marks entering or leaving the 2-move horizon
            float step = dt / MarkFadeSeconds;
            for (int slot = 0; slot < RowCount; slot++)
            {
                if (!rows[slot].gameObject.activeSelf) continue;
                for (int col = 0; col < columns; col++)
                {
                    float target = markInWindow[slot, col] && markExists[slot, col] && !markConsumed[slot, col] && !markHiddenByMimic[slot, col] ? 1f : 0f;
                    float cur = markReveal[slot, col];
                    if (Mathf.Approximately(cur, target)) continue;
                    cur = Mathf.MoveTowards(cur, target, target > cur ? step : step * 1.6f);
                    markReveal[slot, col] = cur;
                    ApplyMarkVisual(slot, col);
                }
            }

            // 5. Compact bright capture flash on landed mark
            if (captureFlashTime > 0)
            {
                captureFlashTime = Mathf.Max(0, captureFlashTime - dt);
                float t = 1f - captureFlashTime / CaptureFlashSeconds;
                float scale = t < .25f
                    ? Mathf.Lerp(.70f, 1.02f, t / .25f)
                    : Mathf.Lerp(1.02f, .05f, (t - .25f) / .75f);
                captureFlash.localScale = new Vector3(scale, Mathf.Lerp(1.1f, .3f, t), scale);
                Color col = Color.Lerp(Color.white, captureFlashColor, Mathf.Min(1f, t * 1.4f));
                captureTint.SetColor(SurfaceColor, col);
                captureTint.SetColor(EmissionProp, ScaleHdr(col, 2.2f * (1f - t)));
                captureFlashRenderer.SetPropertyBlock(captureTint);
                if (captureFlashTime <= 0) captureFlash.gameObject.SetActive(false);
            }

            // 5b. Tile spring depression, neighbor ripple waves & 3D world-space impact sparks
            TickTileSprings(dt);
            TickWorldSparks(dt);

            // 6. Subtle torch flame flicker + update 3 pooled realtime URP point lights near knight/mimic
            flameClock += dt;
            UpdateTorchFlamesAndLights();
        }

        void UpdateTorchFlamesAndLights()
        {
            Vector3 heroWorld = actor.position;
            Transform bestLeft = null, bestRight = null;
            float bestLeftDist = float.PositiveInfinity, bestRightDist = float.PositiveInfinity;

            for (int i = 0; i < torchAnchors.Count; i++)
            {
                TorchAnchor a = torchAnchors[i];
                Transform fl = a.flame;
                if (!fl || !fl.gameObject.activeInHierarchy) continue;

                float phase = flameClock * (7.2f + (i % 3) * 1.1f) + i * 1.7f;
                float sy = 1f + .15f * Mathf.Sin(phase) + .06f * Mathf.Sin(phase * 2.3f);
                float sxz = 1f - .06f * Mathf.Sin(phase);
                fl.localScale = new Vector3(sxz, sy, sxz);

                float dz = Mathf.Abs(fl.position.z - (heroWorld.z + 1.8f));
                if (a.isLeft)
                {
                    if (dz < bestLeftDist) { bestLeftDist = dz; bestLeft = fl; }
                }
                else
                {
                    if (dz < bestRightDist) { bestRightDist = dz; bestRight = fl; }
                }
            }

            // 0.7.1 mobile performance: enforce max 1 realtime light (directional keyLight only; light pools & emission carry local glow!)
            if (leftTorchLight && leftTorchLight.enabled) leftTorchLight.enabled = false;
            if (rightTorchLight && rightTorchLight.enabled) rightTorchLight.enabled = false;
            if (accentPointLight && accentPointLight.enabled) accentPointLight.enabled = false;
        }

        public bool TryGetOpenMimicWorldPosition(out Vector3 worldPos)
        {
            if (useArtMimic)
            {
                for (int i = 0; i < mimicSlots.Length; i++)
                {
                    if (mimicSlots[i] != null && mimicSlots[i].active && mimicSlots[i].OpenAmount > .25f)
                    {
                        worldPos = mimicSlots[i].root.position;
                        return true;
                    }
                }
            }
            worldPos = Vector3.zero;
            return false;
        }

        public bool TryGetActiveMimicReadState(out float readElapsed, out Vector3 worldPos)
        {
            if (useArtMimic)
            {
                for (int i = 0; i < mimicSlots.Length; i++)
                {
                    if (mimicSlots[i] != null && mimicSlots[i].active && mimicSlots[i].playingReadSequence)
                    {
                        readElapsed = mimicSlots[i].readElapsed;
                        worldPos = mimicSlots[i].root.position;
                        return true;
                    }
                }
            }
            readElapsed = -1f;
            worldPos = Vector3.zero;
            return false;
        }

        void ApplyTileTint()
        {
            if (useJellyTiles)
            {
                if (jellyDarkMat) WriteJellyStyle(jellyDarkMat, activeDarkStyle, mimicBlend);
                if (jellyLightMat) WriteJellyStyle(jellyLightMat, activeLightStyle, mimicBlend);
                return;
            }
            Color c = Color.Lerp(tileCalmColor, tileMimicColor, mimicBlend);
            Color w = Color.Lerp(wallCalmColor, wallMimicColor, mimicBlend);
            if (stoneMat) stoneMat.SetColor(SurfaceColor, c);
            if (wallStoneMat) wallStoneMat.SetColor(SurfaceColor, w);
            if (curbMat) curbMat.SetColor(SurfaceColor, Color.Lerp(w, new Color(.04f, .07f, .09f, 1f), .28f));
            if (!useArtFloor)
            {
                tileTint.SetColor(SurfaceColor, c);
                for (int i = 0; i < fallbackRowRenderers.Length; i++)
                    if (fallbackRowRenderers[i]) fallbackRowRenderers[i].SetPropertyBlock(tileTint);
            }
        }

        void SetCellTileVisual(int slot, int col, bool showRune)
        {
            if (markHiddenByMimic[slot, col])
            {
                HideUnderlyingCellForMimic(slot, col);
                return;
            }
            if (useArtRune)
            {
                if (runeCells[slot, col]) runeCells[slot, col].gameObject.SetActive(showRune);
                if (useArtFloor && floorCells[slot, col]) floorCells[slot, col].gameObject.SetActive(!showRune);
            }
            else
            {
                if (marks[slot, col]) marks[slot, col].gameObject.SetActive(showRune);
            }
        }

        void HideUnderlyingCellForMimic(int slot, int col)
        {
            if (useArtFloor && floorCells[slot, col]) floorCells[slot, col].gameObject.SetActive(false);
            if (useArtRune && runeCells[slot, col]) runeCells[slot, col].gameObject.SetActive(false);
            if (!useArtRune && marks[slot, col]) marks[slot, col].gameObject.SetActive(false);
        }

        void ApplyMarkVisual(int slot, int col)
        {
            float v = markReveal[slot, col];
            if (v <= .01f || markHiddenByMimic[slot, col])
            {
                SetCellTileVisual(slot, col, showRune: false);
                return;
            }

            SetCellTileVisual(slot, col, showRune: true);
            float ease = v * v * (3f - 2f * v);
            Color tileNow = Color.Lerp(tileCalmColor, tileMimicColor, mimicBlend);

            if (useArtRune)
            {
                Transform glyph = runeGlyphs[slot, col];
                if (glyph)
                {
                    glyph.localScale = new Vector3(ease, 1f, ease);
                    glyph.localPosition = new Vector3(0f, Mathf.Lerp(-.026f, 0f, ease), 0f);
                }
                if (runeGlyphRenderers[slot, col])
                {
                    if (ease >= .99f)
                        runeGlyphRenderers[slot, col].SetPropertyBlock(null);
                    else
                    {
                        markTint.SetColor(SurfaceColor, Color.Lerp(tileNow, markGoldColor, ease));
                        markTint.SetColor(EmissionProp, markGoldHdr * (ease * ease));
                        runeGlyphRenderers[slot, col].SetPropertyBlock(markTint);
                    }
                }
            }
            else if (marks[slot, col])
            {
                marks[slot, col].localScale = new Vector3(ease, ease, ease);
                if (useGoldenDiamondMarks)
                {
                    if (ease >= .99f)
                        markGoldRenderers[slot, col].SetPropertyBlock(null);
                    else
                    {
                        markTint.SetColor(SurfaceColor, Color.Lerp(tileNow, markGoldColor, ease));
                        markTint.SetColor(EmissionProp, ScaleHdr(markGoldColor, 1.05f * ease * ease));
                        markGoldRenderers[slot, col].SetPropertyBlock(markTint);
                    }
                }
                else
                {
                    markTint.SetColor(SurfaceColor, Color.Lerp(tileNow, markGoldColor, ease));
                    markGoldRenderers[slot, col].SetPropertyBlock(markTint);
                }
            }
        }

        void ResetForkRuneGlyphs()
        {
            if (useArtRune)
            {
                for (int i = 0; i < forkMarkCount; i++)
                {
                    Cell c = forkMarkCells[i];
                    int slot = ModSlot(c.Row);
                    if (rowIndices[slot] != c.Row) continue;
                    if (runeGlyphs[slot, c.Col])
                    {
                        runeGlyphs[slot, c.Col].localScale = Vector3.one;
                        runeGlyphs[slot, c.Col].localPosition = Vector3.zero;
                    }
                    if (runeGlyphRenderers[slot, c.Col])
                        runeGlyphRenderers[slot, c.Col].SetPropertyBlock(null);
                }
            }
            else if (useGoldenDiamondMarks)
            {
                for (int i = 0; i < forkMarkCount; i++)
                {
                    Cell c = forkMarkCells[i];
                    int slot = ModSlot(c.Row);
                    if (rowIndices[slot] != c.Row) continue;
                    if (marks[slot, c.Col])
                        marks[slot, c.Col].localScale = Vector3.one;
                    if (markGoldRenderers[slot, c.Col])
                        markGoldRenderers[slot, c.Col].SetPropertyBlock(null);
                }
            }
        }

        MimicSlot FindMimicAt(Cell cell)
        {
            for (int i = 0; i < mimicSlots.Length; i++)
                if (mimicSlots[i] != null && mimicSlots[i].active && mimicSlots[i].cell == cell)
                    return mimicSlots[i];
            return null;
        }

        MimicSlot AcquireMimicSlot()
        {
            for (int i = 0; i < mimicSlots.Length; i++)
                if (mimicSlots[i] != null && !mimicSlots[i].active)
                    return mimicSlots[i];
            MimicSlot recycled = mimicSlots[nextMimicSlot++ % mimicSlots.Length];
            if (recycled.active)
            {
                int oldSlot = ModSlot(recycled.cell.Row);
                if (rowIndices[oldSlot] == recycled.cell.Row)
                {
                    markHiddenByMimic[oldSlot, recycled.cell.Col] = false;
                    SetCellTileVisual(oldSlot, recycled.cell.Col, showRune: false);
                }
                recycled.Hide();
            }
            return recycled;
        }

        void HideAllMimics()
        {
            for (int i = 0; i < mimicSlots.Length; i++)
                mimicSlots[i]?.Hide();
            if (fallbackMimicTile) fallbackMimicTile.gameObject.SetActive(false);
        }

#if DEVELOPMENT_BUILD
        static void LogMimicState(string mode, MimicSlot slot)
        {
            float jawRot = slot.jawFar ? slot.jawFar.localEulerAngles.x : -1f;
            Debug.Log($"RideMimic mode={mode} cell={slot.cell} clipLen={slot.clipLength:F2}s jawFarX={jawRot:F1}");
        }
#endif

        void PositionFallbackJaws()
        {
            float separation = Mathf.Lerp(.14f, .24f, Mathf.SmoothStep(0, 1, fallbackMouthOpening));
            fallbackJaws[0].localPosition = new Vector3(0, .068f, -separation);
            fallbackJaws[1].localPosition = new Vector3(0, .068f, separation);
        }

        public void Pose(float column, float row, float height, float squash, float scroll, float tiltDeg = 0f)
        {
            belt.localPosition = new Vector3(0, 0, -scroll);
            if (diceHero != null)
            {
                height *= DiceHeroActor.HopScale; // a roll hops low, it does not leap
                tiltDeg = 0f;
                squash *= .5f;
            }
            float x = column - centerColumn;
            actor.localPosition = new Vector3(x, height, row);
            float clampedSquash = Mathf.Clamp(squash, -.35f, .42f);
            float sxz = 1f + clampedSquash * .52f;
            float sy = 1f - clampedSquash;
            actor.localScale = new Vector3(sxz, sy, sxz);
            knightTiltDeg = tiltDeg;
            if (knightVisual)
                knightVisual.localRotation = Quaternion.Euler(knightTiltDeg, knightYaw, 0f);
            if (knightShadow && knightShadowMat)
            {
                float hNorm = Mathf.Clamp01(height / 1.45f);
                float offsetDist = .22f + height * .34f;
                knightShadow.localPosition = new Vector3(
                    x + shadowCastDirXZ.x * offsetDist,
                    .024f,
                    row + shadowCastDirXZ.y * offsetDist);
                float sc = Mathf.Lerp(1.00f, 1.36f, hNorm);
                knightShadow.localScale = new Vector3(sc * .92f, sc * 1.48f, 1f);
                knightShadowMat.SetFloat(ShadowOpacityProp, Mathf.Lerp(1.0f, .24f, hNorm));
            }
            Vector3 heroPos = actor.position;
            Shader.SetGlobalVector(HeroPosGlobalProp, new Vector4(heroPos.x, heroPos.y, heroPos.z, fastMode ? 1f : 0f));
        }

        static uint VisualHash(int seed, int row, int col)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u;
                h ^= (uint)(row + 0x9E3779B9) * 2246822519u;
                h ^= (uint)(col + 17) * 3266489917u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                return h;
            }
        }

        static int ModSlot(int index)
        {
            int m = index % RowCount;
            return m < 0 ? m + RowCount : m;
        }

        Mesh BuildUnitQuadMesh()
        {
            var m = new Mesh { name = "RideUnitQuad" };
            m.vertices = new[]
            {
                new Vector3(-.5f, -.5f, 0f),
                new Vector3( .5f, -.5f, 0f),
                new Vector3( .5f,  .5f, 0f),
                new Vector3(-.5f,  .5f, 0f)
            };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            owned.Add(m);
            return m;
        }

        Mesh BuildUnitCubeMesh()
        {
            var m = new Mesh { name = "RideUnitCube" };
            const float h = .5f;
            m.vertices = new[]
            {
                // Front (-Z)
                new Vector3(-h,-h,-h), new Vector3(-h, h,-h), new Vector3( h, h,-h), new Vector3( h,-h,-h),
                // Back (+Z)
                new Vector3( h,-h, h), new Vector3( h, h, h), new Vector3(-h, h, h), new Vector3(-h,-h, h),
                // Left (-X)
                new Vector3(-h,-h, h), new Vector3(-h, h, h), new Vector3(-h, h,-h), new Vector3(-h,-h,-h),
                // Right (+X)
                new Vector3( h,-h,-h), new Vector3( h, h,-h), new Vector3( h, h, h), new Vector3( h,-h, h),
                // Top (+Y)
                new Vector3(-h, h,-h), new Vector3(-h, h, h), new Vector3( h, h, h), new Vector3( h, h,-h),
                // Bottom (-Y)
                new Vector3(-h,-h, h), new Vector3(-h,-h,-h), new Vector3( h,-h,-h), new Vector3( h,-h, h)
            };
            m.normals = new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
                Vector3.left, Vector3.left, Vector3.left, Vector3.left,
                Vector3.right, Vector3.right, Vector3.right, Vector3.right,
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector3.down, Vector3.down, Vector3.down, Vector3.down
            };
            var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int v = f * 4, t = f * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            m.triangles = tris;
            m.RecalculateBounds();
            owned.Add(m);
            return m;
        }

        /// <summary>
        /// Smoothly rounded pillowed 1x1x0.30m jelly/honey cushion mesh with analytical normals,
        /// subtle domed crown, and UV=(radial, edgeThinness) for GPU dimple wobble & translucent edges.
        /// </summary>
        Mesh BuildJellyTileMesh()
        {
            const int sub = 6;
            const float hx = .472f, hy = .150f, hz = .472f;
            const float rx = .088f, ry = .066f, rz = .088f;
            const float cx = hx - rx, cy = hy - ry, cz = hz - rz;

            var verts = new List<Vector3>(6 * (sub + 1) * (sub + 1));
            var norms = new List<Vector3>(verts.Capacity);
            var uvs = new List<Vector2>(verts.Capacity);
            var tris = new List<int>(6 * sub * sub * 6);

            // (normal, right, up) chosen so Vector3.Cross(up, right) == normal (Unity LH clockwise outward)
            var faces = new (Vector3 n, Vector3 r, Vector3 u)[]
            {
                (Vector3.up,      Vector3.right,   Vector3.forward),
                (Vector3.down,    Vector3.right,   Vector3.back),
                (Vector3.back,    Vector3.right,   Vector3.up),
                (Vector3.forward, Vector3.left,    Vector3.up),
                (Vector3.right,   Vector3.forward, Vector3.up),
                (Vector3.left,    Vector3.back,    Vector3.up)
            };

            for (int f = 0; f < faces.Length; f++)
            {
                var (fn, fr, fu) = faces[f];
                int baseIdx = verts.Count;

                for (int iv = 0; iv <= sub; iv++)
                {
                    float sv = (iv / (float)sub) * 2f - 1f;
                    // Concentrate grid lines slightly toward beveled edges so rounded corners are silky smooth
                    float tv = Mathf.Sign(sv) * Mathf.Pow(Mathf.Abs(sv), .80f);
                    for (int iu = 0; iu <= sub; iu++)
                    {
                        float su = (iu / (float)sub) * 2f - 1f;
                        float tu = Mathf.Sign(su) * Mathf.Pow(Mathf.Abs(su), .80f);

                        Vector3 cubePt = fn + fr * tu + fu * tv;
                        Vector3 p = new Vector3(cubePt.x * hx, cubePt.y * hy, cubePt.z * hz);
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(p.x, -cx, cx),
                            Mathf.Clamp(p.y, -cy, cy),
                            Mathf.Clamp(p.z, -cz, cz));
                        Vector3 d = p - clamped;

                        Vector3 q, n;
                        if (d.sqrMagnitude > 1e-8f)
                        {
                            Vector3 uDir = new Vector3(d.x / rx, d.y / ry, d.z / rz).normalized;
                            q = clamped + new Vector3(uDir.x * rx, uDir.y * ry, uDir.z * rz);
                            n = new Vector3(uDir.x / rx, uDir.y / ry, uDir.z / rz).normalized;
                        }
                        else
                        {
                            q = p;
                            n = fn;
                        }

                        // Soft pillow crown on top so glossy jelly & syrupy honey highlights bloom smoothly
                        if (q.y > 0f)
                        {
                            float topMask = Mathf.Clamp01(q.y / hy);
                            float r2 = Mathf.Clamp01((q.x * q.x + q.z * q.z) / (hx * hx + hz * hz));
                            q.y += .015f * (1f - r2) * topMask;
                            n = (n + new Vector3(q.x * .16f, 0f, q.z * .16f) * Mathf.Clamp01(n.y)).normalized;
                        }

                        // Shift so bottom rests at y = 0 and top crown sits at y ~ 0.30..0.315
                        q.y += hy;

                        float radial = Mathf.Clamp01(Mathf.Sqrt(q.x * q.x + q.z * q.z) / .56f);
                        float boxEdge = Mathf.Max(Mathf.Abs(q.x) / hx, Mathf.Abs(q.z) / hz);
                        float edgeThin = Mathf.Clamp01(Mathf.SmoothStep(.54f, .98f, boxEdge) * .80f + (1f - Mathf.Clamp01(n.y)) * .42f);

                        verts.Add(q);
                        norms.Add(n);
                        uvs.Add(new Vector2(radial, edgeThin));
                    }
                }

                int stride = sub + 1;
                for (int iv = 0; iv < sub; iv++)
                {
                    for (int iu = 0; iu < sub; iu++)
                    {
                        int a = baseIdx + iv * stride + iu;
                        int b = a + stride;
                        int c = b + 1;
                        int d = a + 1;
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(a); tris.Add(c); tris.Add(d);
                    }
                }
            }

            var mesh = new Mesh { name = "DreamJellyTile" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            owned.Add(mesh);
            return mesh;
        }

        /// <summary>
        /// Builds the Dream mark: a crisp dark antique-bronze setting rim + sculpted faceted golden diamond
        /// (outer beveled gold diamond frame + faceted central gold lozenge jewel).
        /// </summary>
        void BuildGoldenDiamondMeshes(out Mesh baseMesh, out Mesh goldMesh)
        {
            var baseVerts = new List<Vector3>(64);
            var baseNorms = new List<Vector3>(64);
            var baseTris = new List<int>(96);
            AddBeveledDiamondRing(baseVerts, baseNorms, baseTris, outerBot: .355f, outerTop: .335f, innerTop: .195f, innerBot: .180f, botY: -.004f, topY: .014f);
            AddDiamondPyramid(baseVerts, baseNorms, baseTris, radius: .190f, botY: -.004f, peakY: .014f);

            baseMesh = new Mesh { name = "DreamDiamondRim" };
            baseMesh.SetVertices(baseVerts);
            baseMesh.SetNormals(baseNorms);
            baseMesh.SetTriangles(baseTris, 0);
            baseMesh.RecalculateBounds();
            owned.Add(baseMesh);

            var goldVerts = new List<Vector3>(96);
            var goldNorms = new List<Vector3>(96);
            var goldTris = new List<int>(144);
            // Raised beveled golden diamond frame
            AddBeveledDiamondRing(goldVerts, goldNorms, goldTris, outerBot: .320f, outerTop: .290f, innerTop: .220f, innerBot: .202f, botY: .010f, topY: .040f);
            // Faceted luminous golden lozenge gem in center
            AddDiamondPyramid(goldVerts, goldNorms, goldTris, radius: .152f, botY: .012f, peakY: .064f);

            goldMesh = new Mesh { name = "DreamDiamondGold" };
            goldMesh.SetVertices(goldVerts);
            goldMesh.SetNormals(goldNorms);
            goldMesh.SetTriangles(goldTris, 0);
            goldMesh.RecalculateBounds();
            owned.Add(goldMesh);
        }

        static readonly Vector2[] DiamondDirs =
        {
            new Vector2( 0f,  1f), // North (+Z)
            new Vector2( 1f,  0f), // East  (+X)
            new Vector2( 0f, -1f), // South (-Z)
            new Vector2(-1f,  0f)  // West  (-X)
        };

        static void AddBeveledDiamondRing(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            float outerBot, float outerTop, float innerTop, float innerBot, float botY, float topY)
        {
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                Vector2 d0 = DiamondDirs[i];
                Vector2 d1 = DiamondDirs[next];
                Vector3 outDir = new Vector3(d0.x + d1.x, .35f, d0.y + d1.y).normalized;
                Vector3 inDir = new Vector3(-(d0.x + d1.x), .35f, -(d0.y + d1.y)).normalized;

                Vector3 ob0 = new Vector3(d0.x * outerBot, botY, d0.y * outerBot);
                Vector3 ob1 = new Vector3(d1.x * outerBot, botY, d1.y * outerBot);
                Vector3 ot0 = new Vector3(d0.x * outerTop, topY, d0.y * outerTop);
                Vector3 ot1 = new Vector3(d1.x * outerTop, topY, d1.y * outerTop);
                Vector3 it0 = new Vector3(d0.x * innerTop, topY, d0.y * innerTop);
                Vector3 it1 = new Vector3(d1.x * innerTop, topY, d1.y * innerTop);
                Vector3 ib0 = new Vector3(d0.x * innerBot, botY, d0.y * innerBot);
                Vector3 ib1 = new Vector3(d1.x * innerBot, botY, d1.y * innerBot);

                AddFacingQuad(verts, norms, tris, it0, ot0, ot1, it1, Vector3.up);
                AddFacingQuad(verts, norms, tris, ot0, ob0, ob1, ot1, outDir);
                AddFacingQuad(verts, norms, tris, ib0, it0, it1, ib1, inDir);
            }
        }

        static void AddDiamondPyramid(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            float radius, float botY, float peakY)
        {
            Vector3 apex = new Vector3(0f, peakY, 0f);
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                Vector2 d0 = DiamondDirs[i];
                Vector2 d1 = DiamondDirs[next];
                Vector3 a = new Vector3(d0.x * radius, botY, d0.y * radius);
                Vector3 b = new Vector3(d1.x * radius, botY, d1.y * radius);
                Vector3 expected = new Vector3(d0.x + d1.x, 1.2f, d0.y + d1.y).normalized;
                AddFacingTri(verts, norms, tris, apex, a, b, expected);
            }
        }

        static void AddFacingQuad(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 expectedOut)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, expectedOut) < 0f)
            {
                (b, d) = (d, b);
                n = -n;
            }
            n = n.sqrMagnitude > 1e-8f ? n.normalized : expectedOut;
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
        }

        static void AddFacingTri(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 expectedOut)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, expectedOut) < 0f)
            {
                (b, c) = (c, b);
                n = -n;
            }
            n = n.sqrMagnitude > 1e-8f ? n.normalized : expectedOut;
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        public void Dispose()
        {
            if (knightGraph.IsValid()) knightGraph.Destroy();
            diceHero?.Dispose();
            for (int i = 0; i < mimicSlots.Length; i++)
                mimicSlots[i]?.Dispose();
            if (belt) Object.Destroy(belt.gameObject);
            if (leftTorchLight) Object.Destroy(leftTorchLight.gameObject);
            if (rightTorchLight) Object.Destroy(rightTorchLight.gameObject);
            if (accentPointLight) Object.Destroy(accentPointLight.gameObject);
            foreach (var asset in owned)
                if (asset) Object.Destroy(asset);
        }
    }
}
