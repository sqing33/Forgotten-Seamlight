using UnityEngine;

namespace Shards.Game.Projectiles
{
    /// <summary>
    /// 持续范围法阵(法杖武器技能)的外观:贴在地面上的一圈半透明圆盘,随法阵持续存在,结束时销毁。
    /// 只做外观;伤害与范围结算由规则核心的 <c>AreaFieldTickRequest</c> 与投射物系统完成。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaFieldVisual : MonoBehaviour
    {
        private Transform _disk;
        private Material _material;
        private Color _color;
        private float _radius;
        private float _pulse;

        /// <summary>法阵的半径(米)。</summary>
        public float Radius => _radius;

        /// <summary>法阵外观是否还在场。</summary>
        public bool IsActive => _disk != null;

        public static AreaFieldVisual Create(Transform parent, Vector3 center, float radius, Color color, string name = "Area Field")
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = center;

            var effect = root.AddComponent<AreaFieldVisual>();
            effect._radius = Mathf.Max(0.05f, radius);
            effect._color = color;
            effect._material = Shards.Game.Weapons.CombatVisualKit.CreateTransparentMaterial(new Color(color.r, color.g, color.b, 0.28f));

            var disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "Field";
            var collider = disk.GetComponent<Collider>();
            if (collider != null)
            {
                DestroyImmediate(collider);
            }

            disk.transform.SetParent(root.transform, false);
            disk.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            disk.transform.localScale = new Vector3(effect._radius * 2f, 0.004f, effect._radius * 2f);
            var renderer = disk.GetComponent<Renderer>();
            renderer.sharedMaterial = effect._material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            effect._disk = disk.transform;
            return effect;
        }

        private void Update()
        {
            if (_disk == null || _material == null)
            {
                return;
            }

            // 缓慢明暗呼吸,让持续法阵与一次性爆开区分开。
            _pulse += Time.deltaTime * 4f;
            var alpha = 0.22f + 0.10f * Mathf.Sin(_pulse);
            Shards.Game.Weapons.CombatVisualKit.SetColor(_material, new Color(_color.r, _color.g, _color.b, alpha));
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }
        }
    }
}
