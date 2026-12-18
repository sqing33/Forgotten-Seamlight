using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Run;

namespace Shards.Core.Tests.Enemies
{
    /// <summary>WP-12a 首领池：第 1–2 层候选与牧钟数据、首领战力对照。</summary>
    public class WP12aBossPoolTests
    {
        private const string Scarecrow = "enemy.boss.scarecrow";
        private const string MuZhong = "enemy.boss.mu_zhong";

        private static ContentDatabase Db() => TestData.RealContent().Database;

        [Test]
        public void 第1层首领候选是二选一_稻草人与牧钟同世界同档()
        {
            LayerPlanDef layer = Db().Run.Layers[0];
            Assert.That(layer.BossCandidates, Is.Not.Null);
            Assert.That(layer.BossCandidates.Count, Is.EqualTo(2), "第 1 层首领候选按 D02 为二选一");
            CollectionAssert.AreEquivalent(new[] { Scarecrow, MuZhong }, layer.BossCandidates.Select(c => c.Enemy).ToArray());
            foreach (BossCandidateDef candidate in layer.BossCandidates)
            {
                Assert.AreEqual("world.pastoral", candidate.World);
                Assert.AreEqual(ViewMode.OverShoulder, candidate.ViewMode);
            }

            EnemyDef mu = Db().Enemies.Get(MuZhong);
            Assert.IsTrue(mu.IsBoss);
            Assert.IsTrue(mu.AppearsIn("world.pastoral", ViewMode.OverShoulder));
            Assert.IsFalse(mu.AppearsIn("world.pastoral", ViewMode.FirstPerson));
            Assert.IsFalse(mu.AppearsIn("world.ink", ViewMode.OverShoulder));
            CollectionAssert.AreEqual(new[] { ViewMode.OverShoulder }, mu.ViewModes, "牧钟只开田园 S 一档");
        }

        [Test]
        public void 牧钟是两阶段多招不可弹反的首领()
        {
            EnemyDef mu = Db().Enemies.Get(MuZhong);
            Assert.IsTrue(mu.IsBoss);
            Assert.AreEqual(2, mu.Boss.PhaseCount);
            Assert.That(mu.Boss.TransitionDuration, Is.GreaterThan(0f));
            Assert.That(mu.Attacks.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(mu.Attacks.Any(a => !a.Parryable), Is.True, "首领必须包含不可弹反的攻击");
            Assert.That(new HashSet<string>(mu.Boss.Phases[0].Attacks).SetEquals(mu.Boss.Phases[1].Attacks), Is.False,
                "进入新阶段必须改变攻击集合");
            foreach (BossPhaseDef phase in mu.Boss.Phases)
            {
                Assert.That(phase.Attacks, Is.Not.Empty);
                foreach (string attackId in phase.Attacks)
                {
                    EnemyAttackDef attack = mu.FindAttack(attackId);
                    Assert.That(attack, Is.Not.Null, attackId);
                    Assert.That(attack.Warning * phase.WindupScale, Is.GreaterThanOrEqualTo(0.4f), attackId);
                }
            }

            Assert.That(mu.Boss.Phases[1].Summon, Is.Not.Null, "二阶段召来絮团");
            Assert.AreEqual("enemy.fluff", mu.Boss.Phases[1].Summon.Enemy);
        }

        [Test]
        public void 第1层首领候选都能被种子抽到_同层档位不变()
        {
            ContentDatabase db = Db();
            var seen = new HashSet<string>();
            for (ulong seed = 1; seed <= 40; seed++)
            {
                RunState run = StartFullJourney(seed);
                PlayOut(run);
                RoomPlan boss = run.History.First(r => r.Layer == 1 && r.Function == RoomFunction.Boss);
                Assert.AreEqual("world.pastoral", boss.WorldId);
                Assert.AreEqual(ViewMode.OverShoulder, boss.ViewMode);
                seen.Add(boss.Encounter.Waves[0].Enemies[0].EnemyId);
            }

            CollectionAssert.AreEquivalent(new[] { Scarecrow, MuZhong }, seen.ToArray(), "第 1 层两位候选都要能被种子实际抽到");
        }

        [Test]
        public void 首领战力只折算成生命与伤害_跟随弱于常规房()
        {
            DifficultyConfig config = Db().Difficulty;
            float bossExpected = config.FindLayer(1).Boss.ExpectedPower;
            RoomDifficulty strong = DifficultyCalculator.Evaluate(config, bossExpected * 1.5f, RoomPosition.Boss(1), DifficultyTier.Normal);
            RoomDifficulty weak = DifficultyCalculator.Evaluate(config, bossExpected * 0.7f, RoomPosition.Boss(1), DifficultyTier.Normal);
            Assert.AreEqual(1f + 0.3f * 0.5f, strong.Multiplier, 1e-4f);
            Assert.That(weak.Multiplier, Is.LessThan(1f));

            float roomExpected = config.FindLayer(1).Rooms[0].ExpectedPower;
            RoomDifficulty roomStrong = DifficultyCalculator.Evaluate(config, roomExpected * 1.5f, RoomPosition.Combat(1, 1), DifficultyTier.Normal);
            Assert.That(System.Math.Abs(strong.Multiplier - 1f), Is.LessThan(System.Math.Abs(roomStrong.Multiplier - 1f)),
                "首领的跟随系数 0.3 弱于常规房的 0.6");

            var request = new EncounterRequest
            {
                PlayerPower = bossExpected * 1.5f,
                Position = RoomPosition.Boss(1),
                Function = RoomFunction.Boss,
                WorldId = "world.pastoral",
                ViewMode = ViewMode.OverShoulder,
                BossId = MuZhong,
            };
            EncounterPlan plan = EncounterPlanner.Plan(Db(), request, new Rng(1));
            Assert.AreEqual(1, plan.EnemyCount, "首领房只有首领自己");
            Assert.AreEqual(MuZhong, plan.Waves[0].Enemies[0].EnemyId);
            Assert.That(plan.Waves[0].Enemies[0].HealthMultiplier, Is.GreaterThan(1f));
            Assert.That(plan.Waves[0].Enemies[0].DamageMultiplier, Is.GreaterThan(1f));
            Assert.AreEqual(2, Db().Enemies.Get(MuZhong).Boss.PhaseCount, "战力不增加阶段数");
        }

        [Test]
        public void 第1层首领奖励只发一次_过层后不再出现()
        {
            ContentDatabase db = Db();
            for (ulong seed = 1; seed <= 12; seed++)
            {
                RunState run = StartFullJourney(seed);
                int guard = 0;
                while (!(run.CurrentRoom.Layer == 1 && run.CurrentRoom.Function == RoomFunction.Boss) && guard++ < 200)
                {
                    if (run.Reward != null) run.Reward.Skip();
                    if (run.CurrentRoom.HasEnemies) run.CompleteRoom();
                    if (run.Doors.Count > 0) run.EnterDoor(0);
                }

                Assert.AreEqual(RoomFunction.Boss, run.CurrentRoom.Function);
                if (run.CurrentRoom.HasEnemies) run.CompleteRoom();
                Assert.IsNotNull(run.Reward, "第 1 层首领清房后应发一次奖励:种子 " + seed);
                run.Reward.Skip();
                Assert.AreEqual(1, run.Doors.Count, "首领奖励后只有通往下一层起点的门");
                run.EnterDoor(0);
                Assert.AreEqual(2, run.CurrentRoom.Layer, "首领之后应进入第 2 层起点");
                Assert.IsNull(run.Reward, "过层后首领奖励不再出现");
                Assert.AreEqual(1, run.History.Count(x => x.Layer == 1 && x.Function == RoomFunction.Boss), "第 1 层首领奖励只发一次");
            }
        }

        [Test]
        public void 第2层水墨F候选在独立数据里_主表run还没登记()
        {
            string path = Path.Combine(TestData.DataDirectory, "wp12a", "boss_pool_handoff.json");
            Assert.That(File.Exists(path), Is.True, path);
            JObject root = JObject.Parse(File.ReadAllText(path));
            JArray layer2 = (JArray)root["bossCandidates"]["layer2"];
            CollectionAssert.AreEquivalent(new[] { "enemy.boss.ink_tide", "enemy.boss.liu_bai" },
                layer2.Select(x => (string)x["enemy"]).ToArray());
            foreach (JToken c in layer2)
            {
                Assert.AreEqual("world.ink", (string)c["world"]);
                Assert.AreEqual("firstPerson", (string)c["viewMode"]);
            }

            // 主表世界还没有 world.ink，run.json 第 2 层仍是原占位；等 WP-15/WP-23 登记后再写。
            Assert.That(Db().Worlds.Contains("world.ink"), Is.False);
            Assert.That(Db().Run.Layers[1].BossCandidates.Select(c => c.Enemy), Does.Not.Contain("enemy.boss.liu_bai"));
            Assert.That(Db().Enemies.Contains("enemy.boss.liu_bai"), Is.False);
        }

        private static RunState StartFullJourney(ulong seed)
        {
            return RunState.StartJourney(Db(), seed, RunFixtures.EmptyBuild(Db()).Build);
        }

        private static void PlayOut(RunState run)
        {
            int guard = 0;
            while (!run.IsEnded && guard++ < 200)
            {
                if (run.Reward != null) run.Reward.Skip();
                if (run.CurrentRoom.HasEnemies) run.CompleteRoom();
                if (run.IsEnded) break;
                if (run.Doors.Count > 0) run.EnterDoor(0);
            }

            Assert.IsTrue(run.IsEnded, "一局应在有限步内结束");
        }
    }
}
