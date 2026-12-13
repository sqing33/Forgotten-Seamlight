using UnityEngine;

namespace Shards.Game.Projectiles
{
    /// <summary>
    /// 范围效果的表现(任务 8.8):冲击波、爆炸这些一次性的东西在世界里扩散一圈再消失。
    /// 只做外观,规则部分(伤害、状态、硬直)已经由规则核心的 <c>AreaEffectRequest</c> 结算完了。
    /// 时间用受缩放的游戏时间,暂停时它也跟着停。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AreaEffectVisual : MonoBehaviour
    {
        private const float Duration = 0.3f;

        private float _elapsed;
        private float _radius;
        private Transform _disk;
        private Material _material;
        private Color _color;

        /// <summary>这一圈特效是不是还在播放。</summary>
        public bool IsPlaying => _elapsed < Duration;

        /// <summary>在 <paramref name="center"/> 放一圈半径为 <paramref name="radius"/> 的特效。</summary>
        public static AreaEffectVisual Create(Transform parent, Vector3 center, float radius, Color color, string name = "Area Effect")
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = center;

            var effect = root.AddComponent<AreaEffectVisual>();
            effect._radius = Mathf.Max(0.05f, radius);
            effect._color = color;
            effect._material = Shards.Game.Weapons.CombatVisualKit.CreateTransparentMaterial(new Color(color.r, color.g, color.b, 0.7f));

            var disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "Ring";
            var collider = disk.GetComponent<Collider>();
            if (collider != null)
            {
                DestroyImmediate(collider);
            }

            disk.transform.SetParent(root.transform, false);
            disk.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            disk.transform.localScale = new Vector3(0.1f, 0.005f, 0.1f);
            var renderer = disk.GetComponent<Renderer>();
            renderer.sharedMaterial = effect._material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            effect._disk = disk.transform;
            return effect;
        }

        private void Update()
        {
            if (_disk == null)
            {
                return;
            }

            _elapsed += Time.deltaTime;
            var t = Mathf.Clamp01(_elapsed / Duration);
            var diameter = Mathf.Lerp(0.2f, _radius * 2f, t);
            _disk.localScale = new Vector3(diameter, 0.005f, diameter);

            var alpha = Mathf.Lerp(0.7f, 0f, t);
            if (_material != null)
            {
                Shards.Game.Weapons.CombatVisualKit.SetColor(_material, new Color(_color.r, _color.g, _color.b, alpha));
            }

            if (t >= 1f)
            {
                if (_material != null)
                {
                    Destroy(_material);
                }

                Destroy(gameObject);
            }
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
