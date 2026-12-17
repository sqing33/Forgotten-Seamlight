using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// WP-08:五种状态(燃烧、冰冻、感电、中毒、失衡)。这里覆盖新增的感电传导与中毒叠层/衰减,
    /// 以及五种状态的加载、来源与剩余时间查询。
    /// </summary>
    public class StatusExpansionTests
    {
        private const float Frame = 1f / 60f;

        private CombatContext _combat;
        private CombatUnit _player;
        private CombatUnit _enemy;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(505UL);
            _player = _combat.CreatePlayer("player", 100f);
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            _enemy = _combat.CreateUnit("enemy", Faction.Enemy, 1000f);
        }

        private void Advance(CombatUnit unit, float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                unit.Tick(Frame);
            }
        }

        private HitRequest WeaponHit(AttackKind kind, CombatUnit target)
        {
            return new HitRequest
            {
                Attacker = _player,
                Target = target,
                BaseDamage = 10f,
                Kind = kind,
                Action = AttackAction.Normal,
                AttackId = _combat.NextAttackId(),
            };
        }

        [Test]
        public void 五种状态载入_感电与中毒的数据与中文说明齐备()
        {
            ContentDatabase content = _combat.Content;
            Assert.AreEqual(5, content.Statuses.Count);
            var ids = new HashSet<string>();
            foreach (StatusDef def in content.Statuses.Items)
            {
                ids.Add(def.Id);
            }

            CollectionAssert.AreEquivalent(
                new[] { "status.burn", "status.freeze", "status.shock", "status.poison", "status.offbalance" }, ids);

            Localizer localizer = new Localizer(TestData.RealContent().Localization);
            foreach (string id in ids)
            {
                StatusDef def = content.Statuses.Get(id);
                Assert.IsFalse(string.IsNullOrEmpty(def.NameKey), id);
                Assert.IsFalse(string.IsNullOrEmpty(def.DescKey), id);
                string rendered = localizer.Get(def.DescKey, def.CreateLocArgs());
                Assert.IsFalse(rendered.Contains("{"), id + ":" + rendered);
            }

            StatusDef shock = content.Statuses.Get("status.shock");
            Assert.AreEqual(5f, shock.Duration, 1e-4f);
            Assert.AreEqual(3, shock.MaxStacks);
            Assert.AreEqual(3f, shock.GetValue(ShockBehavior.Radius), 1e-4f);
            Assert.AreEqual(4f, shock.GetValue(ShockBehavior.Damage), 1e-4f);
            Assert.AreEqual(1f, shock.GetValue(ShockBehavior.ConductStacks), 1e-4f);

            StatusDef poison = content.Statuses.Get("status.poison");
            Assert.AreEqual(6f, poison.Duration, 1e-4f);
            Assert.AreEqual(8, poison.MaxStacks);
            Assert.AreEqual(1f, poison.GetValue(PoisonBehavior.TickInterval), 1e-4f);
            Assert.AreEqual(2f, poison.GetValue(PoisonBehavior.DamagePerStack), 1e-4f);
            Assert.AreEqual(2f, poison.GetValue(PoisonBehavior.DecayInterval), 1e-4f);
        }

        [Test]
        public void 感电_受到武器命中时把每层伤害传导给附近敌人并附加感电层数()
        {
            var areas = new List<AreaEffectRequest>();
            _combat.Bus.Subscribe<AreaEffectRequest>(areas.Add);

            StatusInstance applied = _enemy.Statuses.Apply("status.shock", 2, _player);
            Assert.IsNotNull(applied);
            Assert.AreSame(_player, applied.Source);
            Assert.AreEqual(2, applied.Stacks);
            Assert.AreEqual(5f, applied.Remaining, 1e-4f);

            _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy));

            Assert.AreEqual(1, areas.Count);
            AreaEffectRequest conduct = areas[0];
            Assert.AreSame(_player, conduct.Owner);
            Assert.AreEqual(3f, conduct.Radius, 1e-6f);
            Assert.AreEqual(8f, conduct.BaseDamage, 1e-4f, "每层 4 点,2 层共 8 点");
            Assert.AreEqual(EffectAnchor.Unit, conduct.Anchor);
            Assert.AreSame(_enemy, conduct.AnchorUnit);
            Assert.IsNotNull(conduct.Statuses);
            Assert.AreEqual(1, conduct.Statuses.Count);
            Assert.AreEqual("status.shock", conduct.Statuses[0].StatusId);
            Assert.AreEqual(1, conduct.Statuses[0].Stacks);

            CombatUnit neighbor = _combat.CreateUnit("neighbor", Faction.Enemy, 1000f);
            HitResult result = conduct.ApplyTo(neighbor);
            Assert.IsNotNull(result);
            Assert.AreEqual(992f, neighbor.Health, 1e-3f);
            Assert.AreEqual(1, neighbor.Statuses.GetStacks("status.shock"));
            Assert.AreSame(_player, neighbor.Statuses.Get("status.shock").Source);
            Assert.IsNull(conduct.ApplyTo(_enemy), "传导不伤害被感电的本身");
            Assert.AreEqual(HitOutcome.IgnoredFriendly, conduct.ApplyTo(_player).Outcome);
            Assert.AreEqual(1, areas.Count, "传导是范围效果,不会再引发第二段连锁");
        }

        [Test]
        public void 感电_移除或到期后不再传导且来源与剩余消失()
        {
            var areas = new List<AreaEffectRequest>();
            _combat.Bus.Subscribe<AreaEffectRequest>(areas.Add);
            var removed = new List<StatusRemovedEvent>();
            _combat.Bus.Subscribe<StatusRemovedEvent>(removed.Add);

            _enemy.Statuses.Apply("status.shock", 1, _player);
            Assert.IsTrue(_enemy.Statuses.Remove("status.shock"));
            Assert.IsFalse(_enemy.Statuses.Has("status.shock"));
            Assert.AreEqual(0, _enemy.Statuses.GetStacks("status.shock"));
            Assert.AreEqual(1, removed.Count);
            Assert.AreEqual(StatusRemoveReason.Removed, removed[0].Reason);
            Assert.AreSame(_player, removed[0].Status.Source, "移除事件里仍可查到来源");

            _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy));
            Assert.AreEqual(0, areas.Count, "移除之后不再传导");

            CombatUnit fresh = _combat.CreateUnit("fresh", Faction.Enemy, 1000f);
            fresh.Statuses.Apply("status.shock", 1, _player);
            AssertShockApplied(fresh);
            Advance(fresh, 5.1f);
            Assert.IsFalse(fresh.Statuses.Has("status.shock"));
            Assert.AreEqual(StatusRemoveReason.Expired, removed[removed.Count - 1].Reason);
        }

        private static void AssertShockApplied(CombatUnit unit)
        {
            Assert.IsTrue(unit.Statuses.Has("status.shock"));
            Assert.AreEqual(5f, unit.Statuses.Get("status.shock").Remaining, 1e-3f);
        }

        [Test]
        public void 中毒_按层数每跳造成伤害并每两秒衰减一层()
        {
            var hits = new List<AfterHitEvent>();
            _combat.Bus.Subscribe<AfterHitEvent>(e =>
            {
                if (e.Hit.Kind == AttackKind.Status)
                {
                    hits.Add(e);
                }
            });

            _enemy.Statuses.Apply("status.poison", 4, _player);
            StatusInstance poison = _enemy.Statuses.Get("status.poison");
            Assert.AreEqual(4, poison.Stacks);
            Assert.AreSame(_player, poison.Source);
            Assert.AreEqual(6f, poison.Remaining, 1e-4f);

            Advance(_enemy, 1f);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(8f, hits[0].Result.Damage, 1e-4f, "每层 2 点,4 层共 8 点");
            Assert.AreEqual("status.poison", hits[0].Hit.StatusId);
            Assert.AreEqual(4, _enemy.Statuses.GetStacks("status.poison"), "第一秒还不衰减");
            Assert.AreEqual(992f, _enemy.Health, 1e-3f);
            Assert.AreEqual(5f, poison.Remaining, 0.05f, "剩余时间可查");

            Advance(_enemy, 1f);
            Assert.AreEqual(2, hits.Count);
            Assert.AreEqual(8f, hits[1].Result.Damage, 1e-4f, "第二跳先按当前 4 层结算");
            Assert.AreEqual(3, _enemy.Statuses.GetStacks("status.poison"), "两秒后衰减一层");
            Assert.AreEqual(984f, _enemy.Health, 1e-3f);

            Advance(_enemy, 1f);
            Assert.AreEqual(3, hits.Count);
            Assert.AreEqual(6f, hits[2].Result.Damage, 1e-4f, "衰减后 3 层每跳 6 点");
            Assert.AreEqual(978f, _enemy.Health, 1e-3f);

            Advance(_enemy, 1f);
            Assert.AreEqual(4, hits.Count);
            Assert.AreEqual(6f, hits[3].Result.Damage, 1e-4f);
            Assert.AreEqual(2, _enemy.Statuses.GetStacks("status.poison"));
            Assert.AreEqual(972f, _enemy.Health, 1e-3f);
        }

        [Test]
        public void 中毒_叠层有上限_再次施加刷新持续时间与来源_衰减到零时移除()
        {
            _enemy.Statuses.Apply("status.poison", 3, _player);
            Advance(_enemy, 1f);
            StatusInstance poison = _enemy.Statuses.Get("status.poison");
            Assert.AreEqual(5f, poison.Remaining, 0.05f);

            CombatUnit other = _combat.CreateUnit("other", Faction.Player, 100f);
            _enemy.Statuses.Apply("status.poison", 2, other);
            Assert.AreEqual(5, poison.Stacks);
            Assert.AreEqual(6f, poison.Remaining, 1e-4f, "再次施加刷新持续时间");
            Assert.AreSame(other, poison.Source, "再次施加更新来源");

            _enemy.Statuses.Apply("status.poison", 10, other);
            Assert.AreEqual(8, poison.Stacks, "层数上限 8");

            CombatUnit thin = _combat.CreateUnit("thin", Faction.Enemy, 100f);
            var removed = new List<StatusRemovedEvent>();
            _combat.Bus.Subscribe<StatusRemovedEvent>(removed.Add);
            thin.Statuses.Apply("status.poison", 1, _player);
            Advance(thin, 1f);
            Assert.AreEqual(1, thin.Statuses.GetStacks("status.poison"));
            Assert.AreEqual(98f, thin.Health, 1e-3f);
            Advance(thin, 1f);
            Assert.IsFalse(thin.Statuses.Has("status.poison"), "层数衰减到 0 后移除");
            Assert.AreEqual(96f, thin.Health, 1e-3f);
            Assert.AreEqual(1, removed.Count);
            Assert.AreEqual(StatusRemoveReason.Expired, removed[0].Reason);
        }
    }
}
