using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.Camp
{
    /// <summary>
    /// 营地专属场景:营火、帐篷、出发裂隙和几件摆设,用基础几何体搭出来,只作营地界面的背景。
    /// 材质都是本场景自己复制的实例,收起时随根物体一起停用,销毁时逐个释放;不改共享着色器与色表。
    /// </summary>
    public sealed class CampScene
    {
        private static readonly Vector3 CameraPosition = new Vector3(2.2f, 3.0f, -10.6f);
        private static readonly Vector3 CameraLookAt = new Vector3(4.4f, 1.25f, 0f);

        private readonly GameBootstrap _boot;
        private readonly List<Material> _materials = new List<Material>();
        private GameObject _root;
        private Light _fire;
        private Transform _flame;
        private float _clock;

        public CampScene(GameBootstrap boot)
        {
            _boot = boot ? boot : throw new System.ArgumentNullException(nameof(boot));
        }

        /// <summary>场景根物体;还没有搭或已经销毁时为空。</summary>
        public GameObject Root => _root;

        public bool IsVisible => _root != null && _root.activeSelf;

        /// <summary>营火点光源:测试用它确认场景真的在画面里。</summary>
        public Light Fire => _fire;

        public void Show()
        {
            if (_root == null) Build();
            _root.SetActive(true);
            var camera = _boot.MainCamera;
            // 上一个房间可能是俯视档:镜头装置退出时不还原投影方式,这里按营地的透视镜头重新设置。
            camera.orthographic = false;
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            _boot.Rendering.Style.ApplyEnvironment(camera);
            camera.transform.SetPositionAndRotation(CameraPosition,
                Quaternion.LookRotation(CameraLookAt - CameraPosition, Vector3.up));
        }

        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        /// <summary>营火的明暗跳动。</summary>
        public void Tick(float deltaTime)
        {
            if (!IsVisible) return;
            _clock += deltaTime;
            float flicker = 1f + 0.12f * Mathf.Sin(_clock * 9f) + 0.06f * Mathf.Sin(_clock * 23f);
            if (_fire != null) _fire.intensity = 3.4f * flicker;
            if (_flame != null) _flame.localScale = new Vector3(0.55f, 0.9f * (0.92f + 0.16f * flicker), 0.55f);
        }

        public void Dispose()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
            }

            foreach (var material in _materials)
            {
                if (material != null) Object.Destroy(material);
            }

            _materials.Clear();
            _fire = null;
            _flame = null;
        }

        private void Build()
        {
            _root = new GameObject("Camp Scene");
            _root.transform.SetParent(_boot.transform, false);

            Part(PrimitiveType.Cylinder, "Ground", new Vector3(3f, -0.05f, 0f), new Vector3(34f, 0.1f, 34f), new Color(0.33f, 0.43f, 0.27f));
            // 营火、裂隙和旗杆都摆在镜头右侧的可见区:营地面板只占画面左半。
            var fire = new Vector3(5.0f, 0f, -4.3f);
            var rift = new Vector3(10.2f, 0f, 0.6f);
            Part(PrimitiveType.Cylinder, "Fire Patch", fire + new Vector3(0f, 0.005f, 0f), new Vector3(4.4f, 0.01f, 4.4f), new Color(0.42f, 0.36f, 0.27f));

            // 营火:一圈石头、三根柴、两层火苗。
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 0.25f;
                Part(PrimitiveType.Cube, "Fire Stone", fire + new Vector3(Mathf.Cos(angle) * 0.78f, 0.11f, Mathf.Sin(angle) * 0.78f),
                    new Vector3(0.3f, 0.22f, 0.26f), new Color(0.47f, 0.47f, 0.5f), Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
            }

            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f + 20f;
                Part(PrimitiveType.Cylinder, "Fire Log", fire + new Vector3(0f, 0.16f, 0f), new Vector3(0.16f, 0.62f, 0.16f),
                    new Color(0.36f, 0.24f, 0.15f), Quaternion.Euler(0f, angle, 72f));
            }

            _flame = Part(PrimitiveType.Cube, "Flame", fire + new Vector3(0f, 0.52f, 0f), new Vector3(0.55f, 0.9f, 0.55f),
                new Color(1f, 0.55f, 0.15f), Quaternion.Euler(0f, 45f, 0f), emissive: 2.2f).transform;
            Part(PrimitiveType.Cube, "Flame Core", fire + new Vector3(0f, 0.4f, 0f), new Vector3(0.3f, 0.55f, 0.3f),
                new Color(1f, 0.86f, 0.42f), Quaternion.Euler(0f, 45f, 0f), emissive: 3f);

            var lightObject = new GameObject("Camp Fire Light");
            lightObject.transform.SetParent(_root.transform, false);
            lightObject.transform.localPosition = fire + new Vector3(0f, 1.15f, 0f);
            _fire = lightObject.AddComponent<Light>();
            _fire.type = LightType.Point;
            _fire.color = new Color(1f, 0.62f, 0.28f);
            _fire.intensity = 3.4f;
            _fire.range = 14f;
            _fire.shadows = LightShadows.None;

            // 帐篷:两块斜靠的篷布。
            Part(PrimitiveType.Cube, "Tent Left", new Vector3(5.0f, 0.95f, -0.4f), new Vector3(0.1f, 2.3f, 2.8f),
                new Color(0.78f, 0.72f, 0.6f), Quaternion.Euler(0f, 0f, -32f));
            Part(PrimitiveType.Cube, "Tent Right", new Vector3(6.24f, 0.95f, -0.4f), new Vector3(0.1f, 2.3f, 2.8f),
                new Color(0.7f, 0.64f, 0.53f), Quaternion.Euler(0f, 0f, 32f));
            Part(PrimitiveType.Cylinder, "Tent Pole", new Vector3(5.62f, 1.0f, -1.85f), new Vector3(0.08f, 2.0f, 0.08f), new Color(0.4f, 0.28f, 0.17f));

            // 箱子、坐木、武器架。
            Part(PrimitiveType.Cube, "Crate", new Vector3(6.3f, 0.35f, -2.6f), new Vector3(0.7f, 0.7f, 0.7f), new Color(0.5f, 0.36f, 0.22f), Quaternion.Euler(0f, 18f, 0f));
            Part(PrimitiveType.Cube, "Crate Small", new Vector3(6.9f, 0.24f, -2.1f), new Vector3(0.48f, 0.48f, 0.48f), new Color(0.56f, 0.42f, 0.26f), Quaternion.Euler(0f, -24f, 0f));
            Part(PrimitiveType.Cylinder, "Seat Log", new Vector3(4.0f, 0.2f, -5.0f), new Vector3(0.4f, 0.75f, 0.4f), new Color(0.38f, 0.26f, 0.16f), Quaternion.Euler(0f, 30f, 90f));
            Part(PrimitiveType.Cylinder, "Rack Post", new Vector3(7.0f, 0.7f, -5.2f), new Vector3(0.08f, 0.7f, 0.08f), new Color(0.4f, 0.28f, 0.17f));
            Part(PrimitiveType.Cylinder, "Rack Post", new Vector3(8.2f, 0.7f, -5.2f), new Vector3(0.08f, 0.7f, 0.08f), new Color(0.4f, 0.28f, 0.17f));
            Part(PrimitiveType.Cube, "Rack Bar", new Vector3(7.6f, 1.3f, -5.2f), new Vector3(1.4f, 0.08f, 0.08f), new Color(0.4f, 0.28f, 0.17f));
            Part(PrimitiveType.Cube, "Rack Blade", new Vector3(7.35f, 0.85f, -5.14f), new Vector3(0.07f, 1.0f, 0.04f), new Color(0.82f, 0.85f, 0.9f), Quaternion.Euler(0f, 0f, 8f));
            Part(PrimitiveType.Cube, "Rack Gun", new Vector3(7.85f, 0.85f, -5.14f), new Vector3(0.09f, 0.95f, 0.07f), new Color(0.3f, 0.32f, 0.36f), Quaternion.Euler(0f, 0f, -6f));

            // 出发裂隙:发光的裂面加门框和地面光圈。
            Part(PrimitiveType.Cube, "Departure Rift", rift + new Vector3(0f, 1.75f, 0f), new Vector3(1.7f, 3.5f, 0.1f), new Color(0.62f, 0.86f, 0.95f), emissive: 1.6f);
            Part(PrimitiveType.Cube, "Rift Frame", rift + new Vector3(-1.0f, 1.85f, 0f), new Vector3(0.2f, 3.7f, 0.2f), new Color(0.27f, 0.3f, 0.36f));
            Part(PrimitiveType.Cube, "Rift Frame", rift + new Vector3(1.0f, 1.85f, 0f), new Vector3(0.2f, 3.7f, 0.2f), new Color(0.27f, 0.3f, 0.36f));
            Part(PrimitiveType.Cylinder, "Rift Ring", rift + new Vector3(0f, 0.012f, 0f), new Vector3(3.6f, 0.02f, 3.6f), new Color(0.5f, 0.62f, 0.66f));

            // 旗杆与几棵树。
            Part(PrimitiveType.Cylinder, "Banner Pole", new Vector3(8.6f, 1.6f, 0.8f), new Vector3(0.07f, 1.6f, 0.07f), new Color(0.42f, 0.3f, 0.19f));
            Part(PrimitiveType.Cube, "Banner", new Vector3(9.08f, 2.85f, 0.8f), new Vector3(0.9f, 0.55f, 0.03f), new Color(0.9f, 0.72f, 0.37f));
            Tree(new Vector3(9.5f, 0f, 6.5f));
            Tree(new Vector3(6.0f, 0f, 7.0f));
            Tree(new Vector3(12.0f, 0f, 6.0f));
            Tree(new Vector3(-1.8f, 0f, -0.6f));

            foreach (var renderer in _root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.sharedMaterial != null && !_materials.Contains(renderer.sharedMaterial))
                    _materials.Add(renderer.sharedMaterial);
            }

            _root.SetActive(false);
        }

        private void Tree(Vector3 basePosition)
        {
            Part(PrimitiveType.Cylinder, "Trunk", basePosition + new Vector3(0f, 1.2f, 0f), new Vector3(0.32f, 1.2f, 0.32f), new Color(0.4f, 0.28f, 0.18f));
            Part(PrimitiveType.Sphere, "Canopy", basePosition + new Vector3(0f, 3.3f, 0f), new Vector3(2.5f, 2.7f, 2.5f), new Color(0.27f, 0.44f, 0.3f));
        }

        private GameObject Part(PrimitiveType type, string name, Vector3 position, Vector3 scale, Color color,
            Quaternion rotation = default, float emissive = 0f)
        {
            var item = PrimitiveKit.Create(type, name, _root.transform, position, scale, color, solid: false);
            if (rotation != default) item.transform.localRotation = rotation;
            if (emissive > 0f)
            {
                // 只改本场景自己的材质实例:开自发光并按颜色放大,不改共享材质。
                var material = item.GetComponent<Renderer>().sharedMaterial;
                if (material.HasProperty("_EmissionColor"))
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", color * emissive);
                }
            }

            return item;
        }
    }
}
