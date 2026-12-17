using Shards.Core.Enemies;
using Shards.Game.Enemies;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 过载蜂:挂在 enemy.overload_wasp 身上的装饰与改写脉冲。
    /// overload_pulse 进入生效窗口时,把半径内炮塔的归属改写一遍(世界规则负责结算)。
    /// </summary>
    public sealed class OverloadWasp : MonoBehaviour
    {
        public const string PulseAttackId = "overload_pulse";

        private readonly System.Collections.Generic.List<Object> _owned = new System.Collections.Generic.List<Object>();
        private EnemyActor _actor;
        private CyberpunkWorld _world;
        private EnemyAttackDef _pulsed;
        private Transform _leftWing;
        private Transform _rightWing;
        private float _phase;
        private bool _disposed;

        public void Initialize(CyberpunkWorld world)
        {
            _world = world;
            _actor = GetComponent<EnemyActor>();
            BuildVisuals();
        }

        private void Update()
        {
            _phase += Time.deltaTime * 26f;
            if (_leftWing != null) _leftWing.localRotation = Quaternion.Euler(0f, 0f, 24f + Mathf.Sin(_phase) * 26f);
            if (_rightWing != null) _rightWing.localRotation = Quaternion.Euler(0f, 0f, -24f - Mathf.Sin(_phase) * 26f);
            if (_actor == null) return;

            var attack = _actor.CurrentAttack;
            if (_actor.State == EnemyState.Attacking && attack != null && attack.Id == PulseAttackId)
            {
                if (_pulsed != attack)
                {
                    _pulsed = attack;
                    Pulse();
                }
            }
            else if (_actor.State != EnemyState.Attacking)
            {
                _pulsed = null;
            }
        }

        /// <summary>释放一次改写脉冲:特效 + 半径内炮塔归属改写。</summary>
        public void Pulse()
        {
            var origin = _actor != null
                ? _actor.Position + Vector3.up * 0.9f
                : transform.position + Vector3.up * 0.9f;
            if (_world == null) return;
            _world.ShowRing(origin, CyberpunkWorld.OverloadRadius, new Color(0.55f, 0.85f, 1f));
            _world.OverloadAt(origin, CyberpunkWorld.OverloadRadius);
        }

        private void BuildVisuals()
        {
            var wingMaterial = Emissive("Wasp Wing", new Color(0.5f, 0.85f, 1f), 0.5f);
            var glowMaterial = Emissive("Wasp Glow", new Color(0.75f, 0.55f, 1f), 0.9f);
            _leftWing = Wing("Wing L", wingMaterial, -1f);
            _rightWing = Wing("Wing R", wingMaterial, 1f);
            var stinger = Part("Stinger", glowMaterial, new Vector3(0f, 0.62f, -0.42f), new Vector3(0.1f, 0.1f, 0.3f));
            stinger.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Part("Abdomen", glowMaterial, new Vector3(0f, 0.72f, -0.18f), Vector3.one * 0.22f);
            Part("Eye", wingMaterial, new Vector3(0f, 0.95f, 0.24f), Vector3.one * 0.14f);
        }

        private Transform Wing(string name, Material material, float side)
        {
            var go = Part(name, material, new Vector3(side * 0.34f, 0.92f, -0.05f), new Vector3(0.44f, 0.03f, 0.22f));
            return go.transform;
        }

        private GameObject Part(string name, Material material, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            _owned.Add(go);
            return go;
        }

        private Material Emissive(string name, Color color, float intensity)
        {
            var material = new Material(Shards.Game.Rendering.ShardsShaders.Cel) { name = name };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", color * intensity);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _owned.Add(material);
            return material;
        }

        private void OnDestroy()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var owned in _owned)
            {
                if (owned != null) Object.Destroy(owned);
            }

            _owned.Clear();
        }
    }
}
