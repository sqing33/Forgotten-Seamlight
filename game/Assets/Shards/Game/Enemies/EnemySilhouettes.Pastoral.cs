using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public static partial class EnemySilhouettes
    {
        private static GameObject Styled(Transform parent, PrimitiveType type, string name, Vector3 center,
            Vector3 size, StyleSlot slot, bool solid = false)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = center;
            part.transform.localScale = size;
            if (!solid) Object.DestroyImmediate(part.GetComponent<Collider>());
            var services = parent.GetComponentInParent<RenderingServices>();
            if (services == null) services = parent.gameObject.AddComponent<RenderingServices>();
            services.Style.Bind(part.GetComponent<Renderer>(), slot);
            return part;
        }

        private static EnemySilhouette Body(Transform root, PrimitiveType type, Vector3 center, Vector3 size,
            StyleSlot slot = StyleSlot.EnemyBody)
        {
            var body = Styled(root, type, "Body", center, size, slot, true);
            var renderer = body.GetComponent<Renderer>();
            return new EnemySilhouette(body.GetComponent<Collider>(), renderer, renderer.sharedMaterial.GetColor("_BaseColor"), center);
        }

        private static EnemySilhouette Charger(Transform root)
        {
            var body = Body(root, PrimitiveType.Capsule, Vector3.up * 0.84f, new Vector3(1.12f, 0.84f, 1.12f));
            Styled(root, PrimitiveType.Sphere, "Mane", new Vector3(0f, 1.12f, 0.13f),
                new Vector3(1.55f, 1.28f, 1.22f), StyleSlot.EnemyBody);
            for (var side = -1; side <= 1; side += 2)
            {
                Styled(root, PrimitiveType.Cube, "Tusk", new Vector3(side * 0.52f, 1.12f, 0.88f),
                    new Vector3(0.2f, 0.2f, 0.95f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(-18f, -side * 13f, 0f);
            }
            // 菱形晶核向上倾斜,背视与正俯视均有完整投影。
            Styled(root, PrimitiveType.Cube, "Back weak point", new Vector3(0f, 1.24f, -0.68f),
                new Vector3(0.54f, 0.54f, 0.24f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(40f, 0f, 45f);
            return body;
        }

        private static EnemySilhouette Fluff(Transform root)
        {
            var body = Body(root, PrimitiveType.Sphere, Vector3.up * 0.64f, Vector3.one * 0.94f);
            for (var i = 0; i < 6; i++)
            {
                var offset = Quaternion.Euler(0f, i * 60f, 0f) * Vector3.right * 0.34f;
                Styled(root, PrimitiveType.Sphere, "Tuft", offset + Vector3.up * (0.51f + i % 2 * 0.22f),
                    Vector3.one * 0.39f, StyleSlot.EnemyBody);
            }
            for (var side = -1; side <= 1; side += 2)
                Styled(root, PrimitiveType.Sphere, "Eye", new Vector3(side * 0.14f, 0.86f, 0.36f),
                    new Vector3(0.12f, 0.2f, 0.13f), StyleSlot.EnemyAccent);
            return body;
        }

        private static EnemySilhouette Scarecrow(Transform root)
        {
            var body = Body(root, PrimitiveType.Capsule, Vector3.up * 1.6f, new Vector3(1.42f, 1.6f, 1.42f), StyleSlot.BossBody);
            Styled(root, PrimitiveType.Cube, "Yoke", Vector3.up * 2.18f, new Vector3(4.2f, 0.34f, 0.38f), StyleSlot.BossBody);
            Styled(root, PrimitiveType.Sphere, "Sack", Vector3.up * 2.85f, Vector3.one * 1.38f, StyleSlot.EnemyBody);
            Styled(root, PrimitiveType.Cylinder, "Straw brim", Vector3.up * 3.34f,
                new Vector3(2.45f, 0.08f, 2.45f), StyleSlot.EnemyAccent);
            Styled(root, PrimitiveType.Cylinder, "Straw cap", Vector3.up * 3.56f,
                new Vector3(1.25f, 0.23f, 1.25f), StyleSlot.BossBody);
            for (var side = -1; side <= 1; side += 2)
            {
                Styled(root, PrimitiveType.Cube, "Eye", new Vector3(side * 0.27f, 2.9f, 0.62f),
                    new Vector3(0.28f, 0.12f, 0.14f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(0f, 0f, side * 25f);
                for (var i = -1; i <= 1; i++)
                    Styled(root, PrimitiveType.Cube, "Straw", new Vector3(side * 2.05f, 2.17f, i * 0.16f),
                        new Vector3(0.72f, 0.15f, 0.14f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(0f, -side * i * 22f, side * i * 18f);
            }
            return body;
        }

        private static void Crown(Transform root)
        {
            for (var i = 0; i < 4; i++)
            {
                var yaw = Quaternion.Euler(0f, i * 90f, 0f);
                var point = yaw * Vector3.right * 0.84f + Vector3.up * 1.92f;
                Styled(root, PrimitiveType.Cube, "Elite crest", point, new Vector3(0.4f, 0.54f, 0.4f),
                    StyleSlot.EliteMarker).transform.localRotation = yaw * Quaternion.Euler(0f, 45f, 18f);
            }
        }

        internal static GameObject CreateShield(Transform root)
        {
            var shield = new GameObject("Shield");
            shield.transform.SetParent(root, false);
            for (var i = 0; i < 8; i++)
            {
                var yaw = Quaternion.Euler(0f, i * 45f, 0f);
                Styled(shield.transform, PrimitiveType.Cube, "Ward", yaw * Vector3.forward * 0.94f + Vector3.up * 0.9f,
                    new Vector3(0.54f, 0.32f, 0.11f), StyleSlot.EnemyAccent).transform.localRotation = yaw;
            }
            shield.SetActive(false);
            return shield;
        }
    }
}
