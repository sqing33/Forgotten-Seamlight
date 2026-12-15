using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;

namespace Shards.Core.Tests.Build
{
    public class WardAndDashSkillTests
    {
        [Test]
        public void 护身_保护期内免伤且不算闪避_过期后受伤_冷却结束可再用()
        {
            var h = RealContent.NewHarness(39UL);
            var def = h.Build.Content.Skills.Get("skill.ward");
            Assert.IsTrue(h.Build.Acquire(def).Succeeded);
            var evades = h.Capture<AttackEvadedEvent>();
            var hit = new HitRequest { Attacker = h.Enemy(), Target = h.Player, BaseDamage = 10f, Kind = AttackKind.Melee };
            float health = h.Player.Health;
            float duration = def.GetValue("duration");

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            var cooldown = h.Build.Skills.CooldownOf(0);
            Assert.AreEqual(def.Cooldown, cooldown.Remaining, 1e-4f);
            h.Advance(duration - BuildFixtures.Frame);
            Assert.AreEqual(HitOutcome.PassedThrough, h.Combat.Hits.Resolve(hit).Outcome);
            Assert.AreEqual(health, h.Player.Health);
            Assert.IsEmpty(evades);
            Assert.IsFalse(h.Build.Skills.TryUse(0));

            h.Advance(2f * BuildFixtures.Frame);
            Assert.IsFalse(h.Player.IsInvincible);
            Assert.Greater(h.Combat.Hits.Resolve(hit).Damage, 0f);
            Assert.Less(h.Player.Health, health);
            Assert.IsFalse(h.Build.Skills.TryUse(0));
            h.Advance(cooldown.Remaining + BuildFixtures.Frame);
            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.IsTrue(h.Player.IsInvincible);
        }

        [Test]
        public void 疾步_每次只请求一次施放者位移_冷却期间不重复_不附带无敌()
        {
            var h = RealContent.NewHarness(40UL);
            var def = h.Build.Content.Skills.Get("skill.dash");
            Assert.IsTrue(h.Build.Acquire(def).Succeeded);
            var moves = h.Capture<DashRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(def.Cooldown, h.Build.Skills.CooldownOf(0).Remaining, 1e-4f);
            Assert.IsFalse(h.Player.IsInvincible);
            h.Advance(def.Cooldown - BuildFixtures.Frame);
            Assert.IsFalse(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, moves.Count);
            Assert.AreSame(h.Player, moves[0].Owner);
            Assert.AreEqual(def.GetValue("distance"), moves[0].Distance, 1e-4f);

            h.Advance(2f * BuildFixtures.Frame);
            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(2, moves.Count);
        }
    }
}
