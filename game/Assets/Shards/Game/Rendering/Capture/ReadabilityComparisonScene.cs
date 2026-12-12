using System.Collections.Generic;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rendering.Capture
{
    /// <summary>
    /// 可读性对比场景(任务 9.1 的验收):同一组可读性元素摆在一块亮地面或一块暗地面上,
    /// 镜头和元素的位置在两种背景下完全相同,所以两张图可以逐像素对比。
    /// 截图场景点和 PlayMode 测试共用这一份搭建代码。
    /// </summary>
    public sealed class ReadabilityComparisonScene
    {
        /// <summary>圆形预警的半径(米)与位置,测试按它们推算取样点。</summary>
        public const float CircleRadius = 2f;

        public static readonly Vector3 CirclePosition = new Vector3(-4.2f, 0f, 1.6f);
        public static readonly Vector3 HostileShotPosition = new Vector3(-2.2f, 0.6f, -2.2f);
        public static readonly Vector3 FriendlyShotPosition = new Vector3(1.4f, 0.6f, -2.2f);
        public static readonly Vector3 PickupPosition = new Vector3(4.6f, 0.6f, -2.2f);

        private ReadabilityComparisonScene(Transform root)
        {
            Root = root;
        }

        public Transform Root { get; }

        public Renderer Ground { get; private set; }

        public ReadabilityGroundMark Circle { get; private set; }

        /// <summary>
        /// 搭建场景并摆好镜头。亮背景:浅色水彩地面加田园的日光;暗背景:深色地面、没有主光、开着浓雾
        /// (可读性元素不受光照和雾影响,这两项正好一起验证)。
        /// </summary>
        public static ReadabilityComparisonScene Build(RenderingServices rendering, Camera camera, bool bright)
        {
            var root = new GameObject(bright ? "Readability Comparison (bright)" : "Readability Comparison (dark)").transform;
            var scene = new ReadabilityComparisonScene(root);
            var readability = rendering.Readability;
            var style = rendering.Style;

            style.ApplyEnvironment();
            if (!bright)
            {
                style.Sun.intensity = 0f;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = 0.2f;
                RenderSettings.fogColor = new Color(0.05f, 0.05f, 0.08f);
            }

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(ground.GetComponent<Collider>());
            ground.name = "Ground";
            ground.transform.SetParent(root, false);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            scene.Ground = ground.GetComponent<Renderer>();
            var groundRecipe = bright
                ? new WatercolorRecipe
                {
                    BaseColor = new Color32(246, 240, 214, 255),
                    WashColor = new Color32(226, 232, 190, 255),
                    PaperShow = 0.2f,
                }
                : new WatercolorRecipe
                {
                    BaseColor = new Color32(26, 24, 40, 255),
                    WashColor = new Color32(40, 30, 34, 255),
                    PaperShow = 0f,
                    BloomStrength = 0.05f,
                };
            var groundMaterial = groundRecipe.CreateMaterial(rendering.PaperNoise);
            root.gameObject.AddComponent<OwnedObjects>().Own(groundMaterial);
            scene.Ground.sharedMaterial = groundMaterial;

            var lift = new Vector3(0f, ReadabilityKit.GroundLift, 0f);

            // 第一排:贴地标记的四种形状,敌方的红与橙、己方的蓝。
            var circle = readability.CreateGroundMark("Danger Circle", ReadabilityRole.HostileDanger, root);
            circle.transform.localPosition = CirclePosition + lift;
            circle.SetCircle(CircleRadius);
            circle.Progress = 0.5f;
            scene.Circle = circle;

            var sector = readability.CreateGroundMark("Warning Sector", ReadabilityRole.HostileWarning, root);
            sector.transform.localPosition = new Vector3(0.2f, 0f, 0.2f) + lift;
            sector.SetSector(2.6f, 40f);
            sector.Progress = 0.35f;

            var box = readability.CreateGroundMark("Danger Box", ReadabilityRole.HostileDanger, root);
            box.transform.localPosition = new Vector3(3.6f, 0f, 1.6f) + lift;
            box.transform.localRotation = Quaternion.Euler(0f, 12f, 0f);
            box.SetBox(1.5f, 3.6f);
            box.Progress = 0.6f;

            var line = readability.CreateGroundMark("Warning Line", ReadabilityRole.HostileWarning, root);
            line.transform.localPosition = new Vector3(6f, 0f, 1.6f) + lift;
            line.transform.localRotation = Quaternion.Euler(0f, -8f, 0f);
            line.SetLine(0.6f, 3.8f);

            var friendly = readability.CreateGroundMark("Friendly Circle", ReadabilityRole.FriendlyAttack, root);
            friendly.transform.localPosition = new Vector3(-7.2f, 0f, -1.6f) + lift;
            friendly.SetCircle(1.2f);
            friendly.Progress = 0.4f;

            // 第二排:敌我投射物、拾取物、刀光。
            Solid(readability, root, "Hostile Shot", ReadabilityRole.HostileProjectile, HostileShotPosition, new Vector3(0.5f, 0.5f, 0.5f));
            Solid(readability, root, "Hostile Shot Small", ReadabilityRole.HostileProjectile, HostileShotPosition + new Vector3(1.1f, -0.25f, 0.3f), new Vector3(0.2f, 0.2f, 0.38f));
            Solid(readability, root, "Friendly Shot", ReadabilityRole.FriendlyProjectile, FriendlyShotPosition, new Vector3(0.5f, 0.5f, 0.5f));
            Solid(readability, root, "Friendly Shot Small", ReadabilityRole.FriendlyProjectile, FriendlyShotPosition + new Vector3(1.1f, -0.25f, 0.3f), new Vector3(0.15f, 0.15f, 0.3f));
            Solid(readability, root, "Pickup", ReadabilityRole.Pickup, PickupPosition, new Vector3(0.4f, 0.52f, 0.4f));

            var ring = readability.CreateGroundMark("Pickup Ring", ReadabilityRole.Pickup, root);
            ring.transform.localPosition = new Vector3(PickupPosition.x, 0f, PickupPosition.z) + lift;
            ring.SetHatch(0f);
            ring.SetCircle(0.7f);

            var owned = root.GetComponent<OwnedObjects>();
            Trail(readability, owned, root, "Friendly Slash", ReadabilityRole.FriendlyAttack, new Vector3(-4.6f, 0.4f, -3.2f), 1f);
            Trail(readability, owned, root, "Hostile Slash", ReadabilityRole.HostileDanger, new Vector3(7.4f, 0.4f, -3.2f), 0.75f);

            camera.orthographic = false;
            camera.fieldOfView = 40f;
            camera.transform.position = new Vector3(0f, 13.5f, -10.5f);
            camera.transform.LookAt(new Vector3(0f, 0f, -0.2f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = bright ? new Color(0.93f, 0.92f, 0.85f) : new Color(0.04f, 0.04f, 0.06f);
            return scene;
        }

        /// <summary>圆形预警上几个取样点的世界坐标:对比描边、主色色带、推进区内部。</summary>
        public static IReadOnlyDictionary<string, Vector3> CircleSamplePoints()
        {
            // 与 ReadabilityGround.shader 的默认宽度一致:描边 0.045 米,色带 0.09 米。
            const float contrast = 0.045f;
            const float band = 0.09f;
            var direction = new Vector3(1f, 0f, 0f);
            var lift = new Vector3(0f, ReadabilityKit.GroundLift, 0f);
            return new Dictionary<string, Vector3>
            {
                ["edge"] = CirclePosition + lift + direction * (CircleRadius - contrast * 0.5f),
                ["band"] = CirclePosition + lift + direction * (CircleRadius - contrast - band * 0.5f),
                ["filled"] = CirclePosition + lift + direction * (CircleRadius * 0.25f),
            };
        }

        private static void Solid(ReadabilityKit readability, Transform root, string name, ReadabilityRole role, Vector3 position, Vector3 scale)
        {
            var solid = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(solid.GetComponent<Collider>());
            solid.name = name;
            solid.transform.SetParent(root, false);
            solid.transform.localPosition = position;
            solid.transform.localRotation = Quaternion.Euler(0f, 60f, 0f);
            solid.transform.localScale = scale;
            readability.ApplySolid(solid.GetComponent<Renderer>(), role);
        }

        private static void Trail(ReadabilityKit readability, OwnedObjects owned, Transform root, string name, ReadabilityRole role, Vector3 position, float life)
        {
            var trail = new GameObject(name);
            trail.transform.SetParent(root, false);
            trail.transform.localPosition = position;
            trail.transform.localRotation = Quaternion.Euler(0f, -40f, 0f);
            trail.AddComponent<MeshFilter>().sharedMesh = owned.Own(ReadabilityMeshes.CreateArcRibbon(0.9f, 1.8f, -70f, 80f, 40));
            var renderer = trail.AddComponent<MeshRenderer>();
            readability.ApplyTrail(renderer, role);
            var block = new MaterialPropertyBlock();
            block.SetFloat(ReadabilityKit.LifeId, life);
            renderer.SetPropertyBlock(block);
        }
    }
}
