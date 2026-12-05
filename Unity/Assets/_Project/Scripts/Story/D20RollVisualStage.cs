using System;
using Horse.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Автономная 3D-сцена броска D20 в RenderTexture для StoryNodeScreen:
    /// катит модель DiceHero_D20 (из Unity/Assets/_Project/Art/Models/DiceHeroes/DiceHero_D20.fbx
    /// или переданного префаба, с процедурным 20-гранным икосаэдром как безопасным фолбэком).
    /// Не конфликтует с основной камерой HorseGame и работает при urp.maxAdditionalLightsCount = 0.
    /// </summary>
    public sealed class D20RollVisualStage : IDisposable
    {
        public const string DefaultEditorFbxPath = "Assets/_Project/Art/Models/DiceHeroes/DiceHero_D20.fbx";
        private static readonly Vector3 StageOrigin = new Vector3(0f, -420f, 0f);

        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly RenderTexture _renderTexture;
        private readonly Transform _diePivot;
        private readonly GameObject _fallbackLightGo;
        private GameObject _dieInstance;
        private Mesh _proceduralMesh;
        private Material _proceduralMat;
        private Material _numberMat;
        // Procedural die: outward normal and "up" (towards a corner) of the face carrying each number 1..20.
        private readonly Vector3[] _faceNormal = new Vector3[21];
        private readonly Vector3[] _faceUp = new Vector3[21];
        private bool _hasNumberedFaces;
        private readonly System.Collections.Generic.List<(MeshRenderer label, Vector3 normal)> _faceLabels =
            new System.Collections.Generic.List<(MeshRenderer, Vector3)>();

        private bool _isRolling;
        private float _rollElapsed;
        private float _rollDuration = 1.15f;
        private Vector3 _spinSpeed;
        private Quaternion _settleRotation;
        private Action _onRollFinished;
        private bool _usingDiceHeroModel;

        public RenderTexture OutputTexture => _renderTexture;
        public bool IsRolling => _isRolling;
        public bool IsUsingDiceHeroModel => _usingDiceHeroModel;

        public D20RollVisualStage(Transform parent, GameObject explicitD20Prefab = null, int resolution = 512)
        {
            _root = new GameObject("D20RollVisualStage");
            if (parent != null) _root.transform.SetParent(parent, false);
            _root.transform.position = StageOrigin;

            _renderTexture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32)
            {
                name = "StoryD20RollRT",
                antiAliasing = 2,
                filterMode = FilterMode.Bilinear,
            };
            _renderTexture.Create();

            var camGo = new GameObject("D20StageCamera");
            camGo.transform.SetParent(_root.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.35f, -4.3f);
            camGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            _camera = camGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.fieldOfView = 32f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 30f;
            _camera.targetTexture = _renderTexture;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.enabled = false;

            var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpData.renderPostProcessing = false;
            urpData.antialiasing = AntialiasingMode.None;

            // Если сцена пустая (без главного Directional Light от HorseGame), создаём локальный fallback-свет
            if (UnityEngine.Object.FindFirstObjectByType<Light>() == null)
            {
                _fallbackLightGo = new GameObject("D20FallbackKeyLight");
                _fallbackLightGo.transform.SetParent(_root.transform, false);
                var light = _fallbackLightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.color = new Color(1.0f, 0.94f, 0.86f, 1f);
                light.intensity = 1.25f;
                light.shadows = LightShadows.None;
                _fallbackLightGo.transform.rotation = Quaternion.Euler(42f, -30f, 0f);
            }

            var pivotGo = new GameObject("D20Pivot");
            pivotGo.transform.SetParent(_root.transform, false);
            _diePivot = pivotGo.transform;

            SetDiePrefab(explicitD20Prefab);
            SetVisible(false);
        }

        public void SetDiePrefab(GameObject explicitPrefab)
        {
            if (_dieInstance != null)
            {
                UnityEngine.Object.Destroy(_dieInstance);
                _dieInstance = null;
            }

            GameObject source = explicitPrefab;
            if (source == null) source = Resources.Load<GameObject>("Story/DiceHero_D20");
#if UNITY_EDITOR
            if (source == null) source = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultEditorFbxPath);
#endif
            if (source != null)
            {
                _dieInstance = UnityEngine.Object.Instantiate(source, _diePivot, false);
                _dieInstance.name = "DiceHero_D20";
                _usingDiceHeroModel = true;
                NormalizeModelToUnitSphere(_dieInstance);
                TryEnhanceLivingLavaMaterials(_dieInstance);
            }
            else
            {
                _dieInstance = BuildProceduralD20(_diePivot);
                _usingDiceHeroModel = false;
            }

            DisableShadows(_dieInstance);
        }

        public void SetVisible(bool visible)
        {
            if (_root != null) _root.SetActive(visible);
            if (_camera != null) _camera.enabled = visible;
            if (visible && _camera != null) _camera.Render();
        }

        /// <summary>Запускает перекат модели DiceHero_D20 для выпавшего результата.</summary>
        public void StartRoll(D20RollResult result, Action onFinished, float durationSeconds = 1.15f)
        {
            _onRollFinished = onFinished;
            _rollDuration = Mathf.Max(0.2f, durationSeconds);
            _rollElapsed = 0f;
            _isRolling = true;

            int seed = result != null ? (result.NaturalRoll * 37 + result.RollIndex * 13 + 7) : 19;
            float dir = (seed & 1) == 0 ? 1f : -1f;
            _spinSpeed = new Vector3(
                620f + (seed % 5) * 45f,
                dir * (480f + (seed % 7) * 35f),
                -390f - (seed % 3) * 55f);

            // Итоговый ракурс: выпавшая грань с числом смотрит в камеру, число стоит прямо
            int face = result != null ? result.NaturalRoll : 20;
            _settleRotation = _hasNumberedFaces && face >= 1 && face <= 20
                ? FaceToCamera(face)
                : Quaternion.Euler(
                    -10f + ((face % 5) - 2) * 7f,
                    180f + ((face % 7) - 3) * 14f,
                    ((face % 3) - 1) * 8f);

            _diePivot.localPosition = new Vector3(-2.3f, 0.9f, 0f);
            _diePivot.localScale = Vector3.one;
            SetVisible(true);
            UpdateAnimation(0f);
            HideBackFaceNumbers();
        }

        /// <summary>Мгновенно завершает перекат (по клику игрока или в автотестах).</summary>
        public void SkipToSettle()
        {
            if (!_isRolling) return;
            _rollElapsed = _rollDuration;
            UpdateAnimation(0f);
        }

        public void Tick(float dt)
        {
            if (!_root || !_root.activeSelf) return;

            if (_isRolling)
            {
                UpdateAnimation(dt);
            }
            else
            {
                // Мягкое дыхание и покачивание после остановки
                float t = Time.unscaledTime;
                _diePivot.localPosition = new Vector3(0f, Mathf.Sin(t * 2.4f) * 0.06f, 0f);
                _diePivot.localRotation = _hasNumberedFaces
                    ? Quaternion.Euler(0f, Mathf.Sin(t * 1.4f) * 7f, 0f) * _settleRotation   // keep the rolled number facing us
                    : _settleRotation * Quaternion.Euler(0f, Mathf.Sin(t * 1.4f) * 12f, 0f);
            }
            HideBackFaceNumbers();
        }

        /// <summary>
        /// The die is convex: a face sees the camera exactly when its normal points at it. Numbers on the other
        /// faces are hidden, so they never show through the die (the font shader does not test depth).
        /// </summary>
        private void HideBackFaceNumbers()
        {
            if (_faceLabels.Count == 0) return;
            Vector3 cam = _camera.transform.position;
            foreach ((MeshRenderer label, Vector3 normal) in _faceLabels)
            {
                Transform t = label.transform;
                Vector3 n = t.parent.TransformDirection(normal);
                label.enabled = Vector3.Dot(n, (cam - t.position).normalized) > .12f;
            }
        }

        private void UpdateAnimation(float dt)
        {
            _rollElapsed += Mathf.Max(0f, dt);
            float t = Mathf.Clamp01(_rollElapsed / _rollDuration);

            // Горизонтальный перекат слева к центру с плавным торможением (ease-out cubic)
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);
            float x = Mathf.Lerp(-2.35f, 0f, easeOut);

            // Два затухающих отскока кости о каменную плиту
            float bounce = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f)) * Mathf.Pow(1f - t, 1.55f) * 1.15f;
            float zRoll = Mathf.Sin(t * Mathf.PI) * 0.25f;
            _diePivot.localPosition = new Vector3(x, bounce, zRoll);

            // Энергичное вращение по всем осям с выходом в финальную позу
            if (t < 0.82f)
            {
                float spinBlend = 1f - Mathf.Pow(t / 0.82f, 2f);
                Vector3 angles = _spinSpeed * (t * 0.85f + 0.15f * spinBlend);
                _diePivot.localRotation = Quaternion.Euler(angles);
            }
            else
            {
                float settleT = Mathf.SmoothStep(0f, 1f, (t - 0.82f) / 0.18f);
                Vector3 endSpinAngles = _spinSpeed * 0.82f;
                _diePivot.localRotation = Quaternion.Slerp(Quaternion.Euler(endSpinAngles), _settleRotation, settleT);
            }

            // Лёгкий squash-and-stretch в момент приземления
            float impact = t > 0.78f ? Mathf.Sin(((t - 0.78f) / 0.22f) * Mathf.PI) : 0f;
            float sx = 1f + impact * 0.12f;
            float sy = 1f - impact * 0.10f;
            _diePivot.localScale = new Vector3(sx, sy, sx);

            if (t >= 1f)
            {
                _isRolling = false;
                _diePivot.localPosition = Vector3.zero;
                _diePivot.localRotation = _settleRotation;
                _diePivot.localScale = Vector3.one;
                Action cb = _onRollFinished;
                _onRollFinished = null;
                cb?.Invoke();
            }
        }

        /// <summary>Rotation of the die that turns the face with this number to the camera, the number upright.</summary>
        private Quaternion FaceToCamera(int number)
        {
            // The camera and the pivot share the stage root; the die settles at the pivot's origin.
            Transform cam = _camera.transform;
            Vector3 toCam = cam.localPosition.normalized;
            Quaternion face = Quaternion.FromToRotation(_faceNormal[number], toCam);
            Vector3 camUp = Vector3.ProjectOnPlane(cam.localRotation * Vector3.up, toCam).normalized;
            Vector3 up = Vector3.ProjectOnPlane(face * _faceUp[number], toCam).normalized;
            float twist = Vector3.SignedAngle(up, camUp, toCam);
            return Quaternion.AngleAxis(twist, toCam) * face;
        }

        private static void NormalizeModelToUnitSphere(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float maxExtent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (maxExtent > 0.0001f)
            {
                float scale = 1.65f / maxExtent;
                go.transform.localScale *= scale;
                // Пересчитываем центр после масштабирования и ставим модель ровно в pivot
                bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                Vector3 delta = go.transform.parent.position - bounds.center;
                go.transform.position += delta;
            }
        }

        private static void DisableShadows(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        private void TryEnhanceLivingLavaMaterials(GameObject go)
        {
            Shader living = Shader.Find("DiceHeroes/LivingDice");
            if (living == null) return;

            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    string n = mat.name;
                    if (n.IndexOf("D20Skin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("D20Arm", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (mat.shader != living)
                        {
                            var inst = new Material(living);
                            inst.SetFloat("_Kind", n.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0 ? 2f : 0f);
                            inst.SetFloat("_Speed", 0.085f);
                            inst.SetFloat("_Seed", 1.5f);
                            mats[m] = inst;
                            changed = true;
                        }
                    }
                }
                if (changed) renderers[i].sharedMaterials = mats;
            }
        }

        /// <summary>Процедурный 20-гранный икосаэдр (D20), если FBX не подключён в билде.</summary>
        private GameObject BuildProceduralD20(Transform parent)
        {
            var go = new GameObject("ProceduralD20");
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();

            _proceduralMesh = CreateIcosahedronMesh(0.85f);
            mf.sharedMesh = _proceduralMesh;

            Shader shader = Shader.Find("DiceHeroes/LivingDice")
                         ?? Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard");
            _proceduralMat = new Material(shader);
            if (_proceduralMat.HasProperty("_BaseColor"))
                _proceduralMat.SetColor("_BaseColor", new Color(0.75f, 0.14f, 0.10f, 1f));
            if (_proceduralMat.HasProperty("_EmissionColor"))
            {
                _proceduralMat.EnableKeyword("_EMISSION");
                _proceduralMat.SetColor("_EmissionColor", new Color(0.55f, 0.18f, 0.04f, 1f));
            }
            mr.sharedMaterial = _proceduralMat;
            AddFaceNumbers(go.transform, _proceduralMesh);
            return go;
        }

        /// <summary>
        /// Numbers 1..20 on the faces, like a real D20: opposite faces add up to 21, 6 and 9 carry a dot.
        /// The text tests depth, so only the faces turned to the camera show their numbers.
        /// </summary>
        private void AddFaceNumbers(Transform die, Mesh mesh)
        {
            Font font = StoryUiStyle.UiFontBold;
            if (font == null || font.material == null) return;
            _numberMat = new Material(font.material) { name = "D20Numbers" };
            _numberMat.SetFloat("unity_GUIZTestMode", (float)CompareFunction.LessEqual);
            _numberMat.renderQueue = 3000;

            Vector3[] v = mesh.vertices;
            int faces = v.Length / 3;
            var centre = new Vector3[faces];
            var normal = new Vector3[faces];
            for (int f = 0; f < faces; f++)
            {
                centre[f] = (v[f * 3] + v[f * 3 + 1] + v[f * 3 + 2]) / 3f;
                normal[f] = centre[f].normalized;
            }

            var number = new int[faces];
            int next = 1;
            for (int f = 0; f < faces && next <= 10; f++)
            {
                if (number[f] != 0) continue;
                int opposite = -1;
                for (int g = 0; g < faces; g++)
                    if (g != f && number[g] == 0 && Vector3.Dot(normal[f], normal[g]) < -.99f) { opposite = g; break; }
                if (opposite < 0) continue;
                // Spread the low numbers around the die instead of one cap: alternate which side gets the small one.
                bool flip = (next & 1) == 0;
                number[flip ? opposite : f] = next;
                number[flip ? f : opposite] = 21 - next;
                next++;
            }

            for (int f = 0; f < faces; f++)
            {
                int n = number[f];
                if (n < 1 || n > 20) continue;
                Vector3 up = (v[f * 3] - centre[f]).normalized;
                _faceNormal[n] = normal[f];
                _faceUp[n] = up;

                var go = new GameObject("Face_" + n);
                go.transform.SetParent(die, false);
                go.transform.localPosition = centre[f] + normal[f] * .006f;
                go.transform.localRotation = Quaternion.LookRotation(-normal[f], up);
                var label = go.AddComponent<TextMesh>();
                label.font = font;
                label.text = n == 6 || n == 9 ? n + "." : n.ToString();
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 96;
                label.characterSize = n >= 10 ? .0185f : .021f;
                label.color = new Color(1f, .93f, .74f, 1f);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _numberMat;
                _faceLabels.Add((mr, normal[f]));
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _hasNumberedFaces = next > 10;
        }

        private static Mesh CreateIcosahedronMesh(float radius)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] raw =
            {
                new Vector3(-1,  t,  0), new Vector3( 1,  t,  0), new Vector3(-1, -t,  0), new Vector3( 1, -t,  0),
                new Vector3( 0, -1,  t), new Vector3( 0,  1,  t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
                new Vector3( t,  0, -1), new Vector3( t,  0,  1), new Vector3(-t,  0, -1), new Vector3(-t,  0,  1),
            };
            for (int i = 0; i < raw.Length; i++) raw[i] = raw[i].normalized * radius;

            int[] idx =
            {
                0,11,5,  0,5,1,  0,1,7,  0,7,10,  0,10,11,
                1,5,9,   5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4,   3,4,2,  3,2,6,  3,6,8,  3,8,9,
                4,9,5,   2,4,11, 6,2,10, 8,6,7,  9,8,1,
            };

            // Разделяем вершины по граням для чётких плоских граней настоящего D20
            var verts = new Vector3[idx.Length];
            var tris = new int[idx.Length];
            for (int i = 0; i < idx.Length; i++)
            {
                verts[i] = raw[idx[i]];
                tris[i] = i;
            }
            var mesh = new Mesh { name = "ProceduralD20Icosahedron", vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                UnityEngine.Object.Destroy(_renderTexture);
            }
            if (_proceduralMesh != null) UnityEngine.Object.Destroy(_proceduralMesh);
            if (_proceduralMat != null) UnityEngine.Object.Destroy(_proceduralMat);
            if (_numberMat != null) UnityEngine.Object.Destroy(_numberMat);
            if (_fallbackLightGo != null) UnityEngine.Object.Destroy(_fallbackLightGo);
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }
    }
}
