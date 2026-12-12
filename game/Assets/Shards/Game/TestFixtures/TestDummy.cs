using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具,不是游戏内容】一个会挨打的靶子:用基础几何体拼的胶囊,带一个规则核心的战斗单位。
    /// 它不会动、不会还手,只记下自己挨了多少下。验证武器判定、投射物和范围效果用;真正的敌人见任务组 10。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TestDummy : MonoBehaviour
    {
        /// <summary>靶子的尺寸与生命。只是夹具用的数字,不是游戏内容的数值。</summary>
        public const float DefaultHeight = 1.8f;
        public const float DefaultRadius = 0.4f;
        public const float DefaultMaxHealth = 1000f;

        private static readonly Color EnemyColor = new Color(0.82f, 0.36f, 0.30f);
        private static readonly Color FriendlyColor = new Color(0.36f, 0.68f, 0.46f);
        private static readonly Color NeutralColor = new Color(0.70f, 0.70f, 0.70f);
        private static readonly Color DeadColor = new Color(0.30f, 0.30f, 0.32f);

        private readonly List<HitResult> _hits = new List<HitResult>();
        private Renderer _renderer;
        private Collider _collider;

        public CombatActor Actor { get; private set; }

        public CombatUnit Unit => Actor.Unit;

        /// <summary>挨过的每一下的结算结果(造成伤害、被弹反、因无敌穿过都算),按先后顺序。</summary>
        public IReadOnlyList<HitResult> Hits => _hits;

        /// <summary>造成了伤害的命中次数。</summary>
        public int DamagingHits { get; private set; }

        /// <summary>累计失去的生命。</summary>
        public float DamageTaken { get; private set; }

        /// <summary>被击退的累计距离(米)。靶子自己不会移动,只记数。</summary>
        public float KnockbackReceived { get; private set; }

        public Collider Collider => _collider;

        /// <summary>
        /// 在 <paramref name="position"/>(脚底位置)放一个靶子。
        /// </summary>
        public static TestDummy Create(
            CombatWorld world,
            Vector3 position,
            string id = "test-dummy",
            Faction faction = Faction.Enemy,
            float maxHealth = DefaultMaxHealth,
            PoiseDef poise = null)
        {
            var root = new GameObject($"Test Dummy {id} (fixture)");
            root.transform.position = position;

            // Unity 的胶囊原始体高 2、半径 0.5。
            var body = PrimitiveKit.Create(
                PrimitiveType.Capsule, "Body", root.transform,
                new Vector3(0f, DefaultHeight * 0.5f, 0f),
                new Vector3(DefaultRadius * 2f, DefaultHeight * 0.5f, DefaultRadius * 2f),
                ColorOf(faction), solid: true);

            var dummy = root.AddComponent<TestDummy>();
            dummy._renderer = body.GetComponent<Renderer>();
            dummy._collider = body.GetComponent<Collider>();
            dummy.Actor = world.Attach(root, world.Context.CreateUnit(id, faction, maxHealth, poise), new Vector3(0f, DefaultHeight * 0.5f, 0f));
            dummy.Actor.HitTaken += dummy.OnHitTaken;
            dummy.Actor.KnockedBack += dummy.OnKnockedBack;
            dummy.Actor.Died += dummy.OnDied;

            // 刚创建的碰撞体要同步后才能被查询到。
            Physics.SyncTransforms();
            return dummy;
        }

        private static Color ColorOf(Faction faction)
        {
            switch (faction)
            {
                case Faction.Enemy: return EnemyColor;
                case Faction.Player: return FriendlyColor;
                default: return NeutralColor;
            }
        }

        private void OnHitTaken(HitResult result)
        {
            _hits.Add(result);
            if (result.HealthLost > 0f)
            {
                DamagingHits++;
                DamageTaken += result.HealthLost;
            }
        }

        private void OnKnockedBack(Vector3 direction, float distance) => KnockbackReceived += distance;

        private void OnDied(CombatActor actor)
        {
            // 倒下的靶子不再挡路,也不再被判定碰到。
            _collider.enabled = false;
            PrimitiveKit.Tint(_renderer, DeadColor);
        }
    }
}
