using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Run;

namespace Shards.Core.Tests.Run
{
    /// <summary>WP-05 复活机制:生命归零先判可用复活、同帧多击只耗一次、复活后死亡只结算一次。</summary>
    public class RunReviveTests
    {
        private static HitResult HitPlayer(RunSim sim, float damage)
        {
            CombatUnit enemy = sim.Harness.Enemy();
            return sim.Harness.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy,
                Target = sim.Harness.Player,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = sim.Harness.Combat.NextAttackId(),
            });
        }

        [Test]
        public void 有一次复活时_生命归零先消耗复活_原地部分生命并短暂无敌()
        {
            RunSim sim = RunSim.Start(21UL);
            RunState run = sim.Run;
            sim.Run.EnterDoor(0);
            sim.Run.GrantRevive(1);

            float max = sim.Harness.Player.MaxHealth;
            HitResult lethal = HitPlayer(sim, 100000f);

            Assert.IsTrue(lethal.Killed, "这一击仍算命中击杀,只是随后被复活救回。");
            Assert.IsFalse(run.IsEnded, "还有复活次数时不得以死亡结束。");
            Assert.AreEqual(RunOutcome.None, run.Outcome);
            Assert.IsFalse(sim.Harness.Player.IsDead, "复活后角色还活着。");
            Assert.AreEqual(0, run.RevivesLeft);
            Assert.AreEqual(1, run.RevivesUsed);
            Assert.AreEqual(max * RunState.ReviveHealthFraction, sim.Harness.Player.Health, 0.01f, "原地以部分生命复活。");
            Assert.IsTrue(sim.Harness.Player.IsInvincible, "复活后短暂无敌。");
            Assert.IsTrue(sim.Harness.Player.Invincibility.Has(InvincibilitySources.Revive));
            Assert.AreEqual(RunState.ReviveInvincibilitySeconds, sim.Harness.Player.Invincibility.Remaining(InvincibilitySources.Revive), 0.01f);
        }

        [Test]
        public void 同帧多击只耗一次复活_无敌结束后无复活再死亡只结算一次()
        {
            RunSim sim = RunSim.Start(22UL);
            RunState run = sim.Run;
            sim.Run.EnterDoor(0);
            sim.Run.GrantRevive(1);

            HitResult first = HitPlayer(sim, 100000f);
            HitResult second = HitPlayer(sim, 100000f);

            Assert.IsTrue(first.Killed);
            Assert.AreEqual(HitOutcome.PassedThrough, second.Outcome, "同帧第二击被复活的无敌挡下。");
            Assert.AreEqual(0, run.RevivesLeft, "同帧多击只耗一次复活。");
            Assert.AreEqual(1, run.RevivesUsed);
            Assert.IsFalse(run.IsEnded);
            Assert.IsFalse(sim.Harness.Player.IsDead);

            sim.Harness.Player.Tick(RunState.ReviveInvincibilitySeconds + 0.01f);
            Assert.IsFalse(sim.Harness.Player.IsInvincible, "无敌时间结束。");

            HitResult third = HitPlayer(sim, 100000f);
            Assert.IsTrue(third.Killed);
            Assert.IsTrue(run.IsEnded, "无复活再死亡结束本局。");
            Assert.AreEqual(RunOutcome.Death, run.Outcome);
            Assert.AreEqual(1, run.RevivesUsed);
            RunResult result = run.Result;
            Assert.IsNotNull(result);
            Assert.AreEqual(RunOutcome.Death, result.Outcome);
            Assert.AreEqual(1, result.RevivesUsed);

            run.PlayerDied();
            run.Abandon();
            Assert.AreSame(result, run.Result, "只结算一次,之后的死亡报告不改写结果。");
            Assert.AreEqual(RunOutcome.Death, run.Outcome);
        }

        [Test]
        public void 无复活时死亡直接结束_不消耗复活()
        {
            RunSim sim = RunSim.Start(23UL);
            sim.Run.EnterDoor(0);
            Assert.AreEqual(0, sim.Run.RevivesLeft);

            HitResult hit = HitPlayer(sim, 100000f);

            Assert.IsTrue(hit.Killed);
            Assert.IsTrue(sim.Run.IsEnded);
            Assert.AreEqual(RunOutcome.Death, sim.Run.Outcome);
            Assert.AreEqual(0, sim.Run.Result.RevivesUsed);
        }

        [Test]
        public void 复活次数随断点保存并恢复_已扣次数不回满_旧断点缺字段按0读()
        {
            var content = RunFixtures.Db();
            var harness = RunFixtures.EmptyBuild(content);
            RunState run = RunState.StartJourney(content, 24UL, harness.Build);
            run.GrantRevive(1);
            CrossingCheckpoint before = CrossingCheckpoint.Capture(run, "fj-revive-1");
            Assert.AreEqual(1, before.RevivesLeft);

            harness.Player.SetHealth(0f);
            run.PlayerDied();
            Assert.AreEqual(0, run.RevivesLeft, "消耗一次复活。");
            Assert.AreEqual(1, run.RevivesUsed);

            CrossingCheckpoint after = before.WithStoryState(null, null, run.RevivesLeft, run.RevivesUsed);
            Assert.AreEqual(0, after.RevivesLeft);
            Assert.AreEqual(1, after.RevivesUsed);

            string json = JsonConvert.SerializeObject(after);
            CrossingCheckpoint decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            RunState restored = decoded.Restore(content, RunFixtures.EmptyBuild(content).Build);
            Assert.AreEqual(0, restored.RevivesLeft, "续玩保留已扣的复活次数,不回满。");
            Assert.AreEqual(1, restored.RevivesUsed);
            Assert.AreEqual(before.Build.Health, restored.Build.Player.Health, 0.01f, "房初快照的其他部分不变。");

            // 旧断点没有这两个可选字段:按 0 读,仍可恢复。
            JObject legacy = JObject.Parse(json);
            legacy.Remove("RevivesLeft");
            legacy.Remove("RevivesUsed");
            CrossingCheckpoint old = JsonConvert.DeserializeObject<CrossingCheckpoint>(legacy.ToString());
            Assert.AreEqual(0, old.RevivesLeft);
            Assert.AreEqual(0, old.RevivesUsed);
            RunState fromOld = old.Restore(content, RunFixtures.EmptyBuild(content).Build);
            Assert.AreEqual(0, fromOld.RevivesLeft);

            // 负数是坏数据:恢复时明确拒绝。
            legacy["RevivesLeft"] = -1;
            CrossingCheckpoint bad = JsonConvert.DeserializeObject<CrossingCheckpoint>(legacy.ToString());
            Assert.Throws<System.InvalidOperationException>(() => bad.Restore(content, RunFixtures.EmptyBuild(content).Build));
        }
    }
}
