using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horse.Gameplay.Gambit
{
    sealed class GambitStage
    {
        readonly Shader shader;
        readonly List<Material> materials = new();

        internal GambitStage(Shader shader) => this.shader = shader;

        internal static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color color);
            return color;
        }

        internal Material Surface(string hex, float emission = 0f, float metal = 0f) =>
            Surface(Hex(hex), emission, metal);

        internal Material Surface(Color tint, float emission = 0f, float metal = 0f)
        {
            var material = new Material(shader) { color = tint, hideFlags = HideFlags.DontSave };
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_ShadeMin", .66f);
            material.SetFloat("_BacklightStrength", .30f);
            material.SetColor("_RimColor", Hex("#d8935a")); // torch-warm rim, like the shaft
            material.SetColor("_EmissionColor", tint * emission);
            materials.Add(material);
            return material;
        }

        internal static Transform Group(Transform parent, string name, Vector3 position)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            group.localPosition = position;
            return group;
        }

        internal static Transform Shape(Transform parent, string name, PrimitiveType type,
            Vector3 position, Vector3 size, Material material)
        {
            var objectShape = GameObject.CreatePrimitive(type);
            objectShape.name = name;
            objectShape.transform.SetParent(parent, false);
            objectShape.transform.localPosition = position;
            objectShape.transform.localScale = size;
            Object.Destroy(objectShape.GetComponent<Collider>());
            var renderer = objectShape.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return objectShape.transform;
        }

        internal static Camera Camera(Transform parent, float fieldOfView = 44f)
        {
            var camera = Group(parent, "Camera", Vector3.zero).gameObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Hex("#0b0705");
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = .07f;
            camera.farClipPlane = 58f;
            return camera;
        }

        internal static void Light(Transform parent, Color color, float intensity, Vector3 angle)
        {
            var key = Group(parent, "Directional key", Vector3.zero).gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = color;
            key.intensity = intensity;
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(angle);
        }

        internal static void Aim(Camera camera, Vector3 position, Vector3 focus)
        {
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
        }

        internal void Release()
        {
            foreach (var material in materials) Object.Destroy(material);
        }
    }
}
