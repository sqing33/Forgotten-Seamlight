using System.Collections;
using UnityEngine;

namespace Shards.Game.Screenshots
{
    /// <summary>
    /// 标定场景点:一块地面、一盏方向光和一圈由种子决定位置、形状与颜色的几何体。
    /// 它不属于游戏内容,只用来确认"URP 渲染 → 读回 → 写文件"这条截图链路是通的。
    /// </summary>
    public sealed class CalibrationScreenshotPoint : IScreenshotPoint
    {
        private static readonly PrimitiveType[] Shapes =
        {
            PrimitiveType.Cube, PrimitiveType.Sphere, PrimitiveType.Capsule, PrimitiveType.Cylinder,
        };

        private static readonly Color[] Palette =
        {
            new Color(0.90f, 0.25f, 0.20f),
            new Color(0.20f, 0.55f, 0.90f),
            new Color(0.95f, 0.80f, 0.20f),
            new Color(0.30f, 0.75f, 0.35f),
            new Color(0.65f, 0.35f, 0.85f),
            new Color(0.95f, 0.55f, 0.15f),
        };

        public string Id => "calibration";

        public string Description => "标定场景:地面、方向光和一圈由种子决定的彩色几何体。";

        public IEnumerator Setup(ScreenshotContext context)
        {
            var random = new SeededSequence(context.Seed);
            var root = new GameObject("Screenshot Calibration").transform;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(root, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane).transform;
            ground.SetParent(root, false);
            ground.localScale = new Vector3(4f, 1f, 4f);
            Tint(ground, new Color(0.55f, 0.62f, 0.50f));

            const int count = 8;
            var paletteOffset = random.NextInt(Palette.Length);
            for (var i = 0; i < count; i++)
            {
                var shape = Shapes[random.NextInt(Shapes.Length)];
                var angle = ((i + random.NextFloat() * 0.6f) / count) * Mathf.PI * 2f;
                var radius = Mathf.Lerp(2.5f, 5.5f, random.NextFloat());
                var size = Mathf.Lerp(0.8f, 1.6f, random.NextFloat());

                var item = GameObject.CreatePrimitive(shape).transform;
                item.SetParent(root, false);
                item.localScale = Vector3.one * size;
                var halfHeight = shape == PrimitiveType.Capsule || shape == PrimitiveType.Cylinder ? size : size * 0.5f;
                item.localPosition = new Vector3(Mathf.Cos(angle) * radius, halfHeight, Mathf.Sin(angle) * radius);
                item.localRotation = Quaternion.Euler(0f, random.NextFloat() * 360f, 0f);
                Tint(item, Palette[(i + paletteOffset) % Palette.Length]);
            }

            var camera = context.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.62f, 0.78f, 0.92f);
            camera.orthographic = false;
            camera.fieldOfView = 50f;
            camera.transform.position = new Vector3(0f, 7.5f, -12f);
            camera.transform.LookAt(new Vector3(0f, 0.5f, 0f));

            yield return null;
        }

        private static void Tint(Transform target, Color color)
        {
            // 复制几何体自带的默认材质再改色,不依赖按名字查找着色器。
            var renderer = target.GetComponent<Renderer>();
            var material = new Material(renderer.sharedMaterial) { name = $"Calibration {ColorUtility.ToHtmlStringRGB(color)}" };
            material.color = color;
            renderer.sharedMaterial = material;
        }

        /// <summary>只供标定画面使用的小型确定性序列(xorshift32)。游戏规则的随机数在规则核心里,不在这里。</summary>
        private struct SeededSequence
        {
            private uint _state;

            public SeededSequence(int seed)
            {
                _state = ((uint)seed * 2654435761u) ^ 0x9E3779B9u;
                if (_state == 0u)
                {
                    _state = 0x6D2B79F5u;
                }
            }

            public uint NextUInt()
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return _state;
            }

            public int NextInt(int exclusiveMax) => (int)(NextUInt() % (uint)exclusiveMax);

            public float NextFloat() => (NextUInt() & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
