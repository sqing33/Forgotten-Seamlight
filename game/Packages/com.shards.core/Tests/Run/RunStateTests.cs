using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Build;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Run
{
    /// <summary>
    /// 任务 4.6:一局的状态与结算数据,以及"再来一局"的重置。
    /// 对应 run-structure 规格的"死亡与结算""开局准备",meta-progression 规格的"第一阶段不含局外成长",
    /// 以及 player-character 规格里休整房间恢复点的规则部分。
    /// </summary>
    public class RunStateTests
    {
        private const float Frame = 1f / 60f;

        private static ContentDatabase Db()
        {
            return RunFixtures.Db();
        }

        /// <summary>玩家击败 count 个敌人。</summary>
        private static void Kill(RunSim sim, int count)
        {
            for (int i = 0; i < count; i++)
            {
                CombatUnit enemy = sim.Harness.Enemy(10f);
                HitResult hit = sim.Harness.Combat.Hits.Resolve(new HitRequest
                {
                    Attacker = sim.Harness.Player,
                    Target = enemy,
                    BaseDamage = 1000f,
                    Kind = AttackKind.Melee,
                    AttackId = sim.Harness.Combat.NextAttackId(),
                });
                Assert.IsTrue(hit.Killed);
            }
        }

        /// <summary>一个敌人把玩家打死。</summary>
        private static void KillPlayer(RunSim sim)
        {
            CombatUnit enemy = sim.Harness.Enemy();
            sim.Harness.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy,
                Target = sim.Harness.Player,
                BaseDamage = 100000f,
                Kind = AttackKind.Melee,
                AttackId = sim.Harness.Combat.NextAttackId(),
            });
            Assert.IsTrue(sim.Harness.Player.IsDead);
        }

        /// <summary>经过一段游戏时间。</summary>
        private static void Advance(RunSim sim, float seconds)
        {
            int frames = (int)Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                sim.Run.Tick(Frame);
            }
        }

        private static List<string> CarriedWeapons(PlayerBuild build)
        {
            var list = new List<string>();
            foreach (WeaponInstance weapon in build.Weapons.GetCarried())
            {
                list.Add(weapon.Def.Id + "/" + weapon.Quality);
            }

            return list;
        }

        /// <summary>开局时的状态:角色、武器、构筑、战力和各类奖励的物品池。</summary>
        private static string InitialState(RunSim sim)
        {
            PlayerBuild build = sim.Build;
            var parts = new List<string>
            {
                "health=" + build.Player.Health + "/" + build.Player.MaxHealth,
                "weapons=" + string.Join(",", CarriedWeapons(build).ToArray()),
                "held=" + build.Weapons.HeldIndex,
                "capacity=" + build.Weapons.Capacity,
                "mods=" + build.Mods.GetAll().Count,
                "relics=" + build.Relics.Items.Count,
                "boons=" + build.Boons.Items.Count,
                "skills=" + build.Skills.GetEquipped().Count,
                "resonances=" + build.Resonances.GetActive().Count,
                "power=" + sim.Run.PowerScore,
                "room=" + sim.Run.CurrentRoom.Function + "/" + sim.Run.CurrentRoom.TemplateId,
                "phase=" + sim.Run.Phase,
                "kills=" + sim.Run.Kills + " time=" + sim.Run.ElapsedSeconds + " reached=" + sim.Run.RoomsReached,
            };
            foreach (RewardCategory category in RewardCategories.Choices)
            {
                var ids = new List<string>();
                foreach (ContentDef def in RewardGenerator.Eligible(build, category))
                {
                    ids.Add(def.Id);
                }

                parts.Add(category + "=" + string.Join(",", ids.ToArray()));
            }

            return string.Join("\n", parts.ToArray());
        }

        [Test]
        public void 场景_第一阶段直接开始_带着一把剑和一把枪出现在起始房间()
        {
            RunSim sim = RunSim.Start(20261212UL);
            RunState run = sim.Run;

            CollectionAssert.AreEqual(new[] { "weapon.iron_blade/Common", "weapon.rifle/Common" }, CarriedWeapons(sim.Build));
            List<WeaponInstance> carried = sim.Build.Weapons.GetCarried();
            Assert.AreEqual(WeaponType.Sword, carried[0].Type);
            Assert.AreEqual(WeaponType.Gun, carried[1].Type);
            Assert.AreSame(carried[0], sim.Build.Weapons.Held);
            Assert.AreEqual(sim.Build.Weapons.Capacity, carried.Count, "开局武器的数量等于武器携带上限");

            Assert.AreEqual(RoomFunction.Start, run.CurrentRoom.Function);
            Assert.AreEqual(20261212UL, run.Seed);
            Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
            Assert.AreEqual(RunOutcome.None, run.Outcome);
            Assert.IsNull(run.Result);
            Assert.AreEqual(0, run.RoomsReached);
            Assert.AreEqual(0, run.Kills);
            Assert.AreEqual(0f, run.ElapsedSeconds, 0f);

            // 开局武器来自数据表。
            ContentLoadResult edited = RunFixtures.LoadWithRun(root =>
            {
                root["startingWeapons"][0]["weapon"] = "weapon.rapier";
                root["startingWeapons"][1]["weapon"] = "weapon.hand_cannon";
                root["startingWeapons"][1]["quality"] = "rare";
            });
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));
            RunSim other = RunSim.Start(edited.Database, 1UL, 1UL);
            CollectionAssert.AreEqual(new[] { "weapon.rapier/Common", "weapon.hand_cannon/Rare" }, CarriedWeapons(other.Build));
        }

        [Test]
        public void 场景_死亡后结算()
        {
            RunSim sim = RunSim.Start(4242UL);
            RunState run = sim.Run;
            int kills = 0;

            // 打过前三个房间:每个房间花一些时间、击败几个敌人、领奖。
            for (int room = 1; room <= 3; room++)
            {
                run.EnterDoor(0);
                Advance(sim, 20f);
                Kill(sim, 3 + room);
                kills += 3 + room;
                run.CompleteRoom();
                sim.Claim(RewardPolicy.Best);
            }

            // 玩家在第 4 个房间死亡。
            RoomPlan fourth = run.EnterDoor(0);
            Advance(sim, 7.5f);
            Kill(sim, 2);
            kills += 2;
            float powerAtDeath = run.PowerScore;
            List<string> weaponsAtDeath = CarriedWeapons(sim.Build);
            KillPlayer(sim);

            // 一局结束,显示结算:列出到达的房间数、用时、击败数和本局构筑。
            Assert.IsTrue(run.IsEnded);
            Assert.AreEqual(RunPhase.Ended, run.Phase);
            Assert.AreEqual(RunOutcome.Death, run.Outcome);
            RunResult result = run.Result;
            Assert.IsNotNull(result);
            Assert.AreEqual(RunOutcome.Death, result.Outcome);
            Assert.IsFalse(result.IsVictory);
            Assert.AreEqual(1, result.Layer);
            Assert.AreEqual(4, result.RoomsReached);
            Assert.AreEqual(3, result.RoomsCleared);
            Assert.AreSame(fourth, result.LastRoom);
            Assert.AreEqual(67.5f, result.ElapsedSeconds, 0.05f);
            Assert.AreEqual(kills, result.Kills);
            Assert.AreEqual(4242UL, result.Seed);
            Assert.AreEqual("0000-0000-0000-1092", result.SeedText);
            Assert.AreEqual(powerAtDeath, result.PowerScore, 1e-4f);

            // 本局的武器与构筑。
            var weapons = new List<string>();
            foreach (WeaponSummary weapon in result.Weapons)
            {
                weapons.Add(weapon.Def.Id + "/" + weapon.Quality);
            }

            CollectionAssert.AreEqual(weaponsAtDeath, weapons);
            int installed = 0;
            foreach (WeaponSummary weapon in result.Weapons)
            {
                installed += weapon.Mods.Count;
            }

            Assert.AreEqual(sim.Build.Mods.GetAll().Count, installed + result.ReserveMods.Count);
            Assert.AreEqual(sim.Build.Relics.Items.Count, result.Relics.Count);
            Assert.AreEqual(sim.Build.Boons.Items.Count, result.Boons.Count);
            Assert.AreEqual(sim.Build.Skills.GetEquipped().Count, result.Skills.Count);
            Assert.AreEqual(sim.Build.Resonances.GetActive().Count, result.Resonances.Count);
            Assert.That(installed + result.ReserveMods.Count + result.Relics.Count + result.Boons.Count + result.Skills.Count, Is.GreaterThan(0),
                "领了三份奖励,构筑里应当有东西");

            // 结束之后:没有门,不能再推进,统计不再变化。
            Assert.AreEqual(0, run.Doors.Count);
            Assert.Throws<InvalidOperationException>(() => run.CompleteRoom());
            Assert.Throws<InvalidOperationException>(() => run.EnterDoor(0));
            Advance(sim, 5f);
            Kill(sim, 2);
            Assert.AreEqual(67.5f, run.ElapsedSeconds, 0.05f);
            Assert.AreEqual(kills, run.Kills);
            Assert.AreSame(result, run.Result);
        }

        [Test]
        public void 场景_再来一局()
        {
            RunSim first = RunSim.Start(11UL).PlayToEnd(DoorPolicy.Random, RewardPolicy.Best);
            Assert.AreEqual(RunOutcome.Victory, first.Run.Outcome);
            Assert.That(first.Run.PowerScore, Is.GreaterThan(150f), "上一局攒了不少东西");
            RunResult firstResult = first.Run.Result;
            int firstBoons = firstResult.Boons.Count;

            // 在结算界面选择"再来一局":新的一局开始,上一局的武器和构筑不保留。
            BuildHarness fresh = RunFixtures.EmptyBuild();
            RunState second = first.Run.PlayAgain(12UL, fresh.Build);

            Assert.AreNotSame(first.Run, second);
            Assert.AreEqual(12UL, second.Seed);
            Assert.AreEqual(RunPhase.RoomCleared, second.Phase);
            Assert.AreEqual(RoomFunction.Start, second.CurrentRoom.Function);
            Assert.AreEqual(RunOutcome.None, second.Outcome);
            Assert.IsNull(second.Result);
            CollectionAssert.AreEqual(new[] { "weapon.iron_blade/Common", "weapon.rifle/Common" }, CarriedWeapons(second.Build));
            Assert.AreEqual(0, second.Build.Mods.GetAll().Count);
            Assert.AreEqual(0, second.Build.Relics.Items.Count);
            Assert.AreEqual(0, second.Build.Boons.Items.Count);
            Assert.AreEqual(0, second.Build.Skills.GetEquipped().Count);
            Assert.AreEqual(Db().Difficulty.FindLayer(1).Rooms[0].ExpectedPower, second.PowerScore, 1e-4f);
            Assert.AreEqual(0, second.Kills);
            Assert.AreEqual(0f, second.ElapsedSeconds, 0f);
            Assert.AreEqual(0, second.RoomsReached);

            // 上一局的结算不受新一局影响。
            Assert.AreSame(firstResult, first.Run.Result);
            Assert.AreEqual(firstBoons, firstResult.Boons.Count);
            Assert.AreEqual(RunOutcome.Victory, firstResult.Outcome);

            // 不能把上一局的构筑带进新的一局;一局还没结束时也不能"再来一局"。
            Assert.Throws<ArgumentException>(() => first.Run.PlayAgain(13UL, first.Build));
            Assert.Throws<ArgumentException>(() => RunState.Start(Db(), 13UL, first.Build));
            Assert.Throws<InvalidOperationException>(() => second.PlayAgain(13UL, RunFixtures.EmptyBuild().Build));

            // 已经带着东西的构筑同样不能用来开局。
            BuildHarness used = RunFixtures.EmptyBuild();
            Assert.IsTrue(used.Acquire("boon.max_health").Succeeded);
            Assert.Throws<ArgumentException>(() => RunState.Start(Db(), 13UL, used.Build));
        }

        [Test]
        public void 场景_每局初始状态相同()
        {
            // 连续进行两局:第一局打到通关,拿了一身装备。
            RunSim first = RunSim.Start(101UL);
            string firstInitial = InitialState(first);
            first.PlayToEnd(DoorPolicy.Hardest, RewardPolicy.Best);
            Assert.IsTrue(first.Run.IsEnded);

            // 第二局开始时的角色、武器和可出现的物品池与第一局开始时相同。
            RunSim second = RunSim.Start(202UL);
            Assert.AreEqual(firstInitial, InitialState(second));

            // 全部第一阶段内容默认可用:没有需要解锁的物品。
            Assert.AreEqual(Db().Mods.Count, RewardGenerator.CountEligible(second.Build, RewardCategory.Mod));
            Assert.AreEqual(Db().Relics.Count, RewardGenerator.CountEligible(second.Build, RewardCategory.Relic));
            Assert.AreEqual(Db().Boons.Count, RewardGenerator.CountEligible(second.Build, RewardCategory.Boon));
            Assert.AreEqual(Db().Skills.Count, RewardGenerator.CountEligible(second.Build, RewardCategory.Skill));
            Assert.AreEqual(Db().Weapons.Count, RewardGenerator.CountEligible(second.Build, RewardCategory.Weapon));

            // 换成同一个种子再开一局:连第一扇门都一样,说明没有任何东西从上一局带过来。
            RunSim again = RunSim.Start(101UL);
            Assert.AreEqual(firstInitial, InitialState(again));
            RunSim reference = RunSim.Start(101UL);
            Assert.AreEqual(reference.Trace, again.Trace);
            Assert.AreEqual(reference.Run.Doors[0].ToString(), again.Run.Doors[0].ToString());
        }

        [Test]
        public void 通关的结算列出本局的武器与构筑_并且是结束那一刻的快照()
        {
            RunSim sim = RunSim.Start(77UL).PlayToEnd(DoorPolicy.Random, RewardPolicy.Best);

            RunResult result = sim.Run.Result;
            Assert.IsTrue(result.IsVictory);
            Assert.AreEqual(RunOutcome.Victory, result.Outcome);
            Assert.AreEqual(8, result.RoomsReached, "六个战斗类房间、休整、Boss");
            Assert.AreEqual(7, result.RoomsCleared, "六个战斗类房间和 Boss");
            Assert.AreEqual(RoomFunction.Boss, result.LastRoom.Function);
            Assert.AreEqual(RunSeeds.Format(77UL), result.SeedText);

            PlayerBuild build = sim.Build;
            Assert.AreEqual(build.Weapons.GetCarried().Count, result.Weapons.Count);
            for (int i = 0; i < result.Weapons.Count; i++)
            {
                WeaponInstance weapon = build.Weapons.GetCarried()[i];
                Assert.AreSame(weapon.Def, result.Weapons[i].Def);
                Assert.AreEqual(weapon.Quality, result.Weapons[i].Quality);
                Assert.AreEqual(weapon.IsHeld, result.Weapons[i].IsHeld);
                Assert.AreEqual(weapon.InstalledModCount, result.Weapons[i].Mods.Count);
            }

            Assert.AreEqual(build.Mods.Reserve.Count, result.ReserveMods.Count);
            for (int i = 0; i < result.Relics.Count; i++)
            {
                Assert.AreSame(build.Relics.Items[i].Def, result.Relics[i]);
            }

            for (int i = 0; i < result.Boons.Count; i++)
            {
                Assert.AreSame(build.Boons.Items[i].Def, result.Boons[i].Def);
                Assert.AreEqual(build.Boons.Items[i].Level, result.Boons[i].Level);
            }

            for (int i = 0; i < result.Skills.Count; i++)
            {
                Assert.AreSame(build.Skills.GetEquipped()[i].Def, result.Skills[i]);
            }

            List<ResonanceStatus> active = build.Resonances.GetActive();
            Assert.AreEqual(active.Count, result.Resonances.Count);
            for (int i = 0; i < active.Count; i++)
            {
                Assert.AreSame(active[i].Tag, result.Resonances[i].Tag);
                Assert.AreEqual(active[i].Tier, result.Resonances[i].Tier);
                Assert.AreEqual(active[i].Count, result.Resonances[i].Count);
            }

            Assert.AreEqual(PowerScore.Evaluate(build), result.PowerScore, 1e-4f);

            // 快照:结算之后构筑再变,结算数据不变。
            int boons = result.Boons.Count;
            float power = result.PowerScore;
            foreach (BoonDef boon in Db().Boons.Items)
            {
                if (build.CanAcquire(boon))
                {
                    build.AcquireBoon(boon);
                }
            }

            Assert.AreEqual(boons, result.Boons.Count);
            Assert.AreEqual(power, result.PowerScore, 0f);
            Assert.AreSame(result, sim.Run.Result);
        }

        [Test]
        public void 用时只在游戏时间前进时累计()
        {
            RunSim sim = RunSim.Start(5UL);
            RunState run = sim.Run;

            Advance(sim, 3f);
            Assert.AreEqual(3f, run.ElapsedSeconds, 0.01f);

            // 暂停时游戏时间不前进(dt 为 0);不合法的 dt 被忽略。
            run.Tick(0f);
            run.Tick(-1f);
            run.Tick(float.NaN);
            Assert.AreEqual(3f, run.ElapsedSeconds, 0.01f);

            run.EnterDoor(0);
            Advance(sim, 12f);
            run.CompleteRoom();
            Advance(sim, 1.5f);
            Assert.AreEqual(16.5f, run.ElapsedSeconds, 0.02f);

            run.Abandon();
            Advance(sim, 10f);
            Assert.AreEqual(16.5f, run.ElapsedSeconds, 0.02f);
            Assert.AreEqual(16.5f, run.Result.ElapsedSeconds, 0.02f);
        }

        [Test]
        public void 击败数只统计被击败的敌人()
        {
            RunSim sim = RunSim.Start(6UL);
            RunState run = sim.Run;
            run.EnterDoor(0);

            Kill(sim, 4);
            Assert.AreEqual(4, run.Kills);

            // 打了没打死的不算;中立单位被打坏也不算。
            CombatUnit tough = sim.Harness.Enemy(100000f);
            sim.Harness.Combat.Hits.Resolve(new HitRequest { Attacker = sim.Harness.Player, Target = tough, BaseDamage = 5f, Kind = AttackKind.Melee, AttackId = sim.Harness.Combat.NextAttackId() });
            CombatUnit crate = sim.Harness.Combat.CreateUnit("crate", Faction.Neutral, 5f);
            HitResult broken = sim.Harness.Combat.Hits.Resolve(new HitRequest { Attacker = sim.Harness.Player, Target = crate, BaseDamage = 50f, Kind = AttackKind.Melee, AttackId = sim.Harness.Combat.NextAttackId() });
            Assert.IsTrue(broken.Killed);
            Assert.AreEqual(4, run.Kills);

            run.CompleteRoom();
            run.EnterDoor(0);
            Kill(sim, 2);
            Assert.AreEqual(6, run.Kills);

            // 一局结束之后不再统计,也不再订阅战斗事件。
            int subscribers = sim.Harness.Bus.SubscriberCount<UnitKilledEvent>();
            run.Abandon();
            Assert.AreEqual(subscribers - 1, sim.Harness.Bus.SubscriberCount<UnitKilledEvent>());
            Kill(sim, 3);
            Assert.AreEqual(6, run.Kills);
            Assert.AreEqual(6, run.Result.Kills);
        }

        [Test]
        public void 放弃本局以放弃结算_已经结束的局不会被改写()
        {
            RunSim sim = RunSim.Start(8UL);
            sim.Step(DoorPolicy.First);
            sim.Claim(RewardPolicy.Random);
            sim.Run.EnterDoor(0);

            sim.Run.Abandon();

            Assert.AreEqual(RunOutcome.Abandoned, sim.Run.Outcome);
            RunResult result = sim.Run.Result;
            Assert.AreEqual(RunOutcome.Abandoned, result.Outcome);
            Assert.IsFalse(result.IsVictory);
            Assert.AreEqual(2, result.RoomsReached);
            Assert.AreEqual(1, result.RoomsCleared);

            // 之后的死亡或再次放弃都不改变结局。
            sim.Run.PlayerDied();
            sim.Run.Abandon();
            Assert.AreEqual(RunOutcome.Abandoned, sim.Run.Outcome);
            Assert.AreSame(result, sim.Run.Result);

            // 通关之后玩家"死亡"也不改变结局。
            RunSim won = RunSim.Start(9UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip);
            won.Run.PlayerDied();
            Assert.AreEqual(RunOutcome.Victory, won.Run.Outcome);
        }

        [Test]
        public void 生命因为别的原因归零时由游戏层报告死亡()
        {
            RunSim sim = RunSim.Start(10UL);
            sim.Run.EnterDoor(0);

            // 不是被某次命中击杀(例如直接设置生命):总线上没有击杀事件,由游戏层报告。
            sim.Harness.Player.SetHealth(0f);
            Assert.IsTrue(sim.Harness.Player.IsDead);
            Assert.IsFalse(sim.Run.IsEnded);
            sim.Run.PlayerDied();

            Assert.AreEqual(RunOutcome.Death, sim.Run.Outcome);
            Assert.AreEqual(1, sim.Run.Result.RoomsReached);
        }

        [Test]
        public void 结束时没领的奖励作废()
        {
            RunSim sim = RunSim.Start(12UL);
            sim.Step(DoorPolicy.First);
            RewardOffer reward = sim.Run.Reward;
            Assert.IsTrue(reward.HasUnclaimed);

            sim.Run.Abandon();

            Assert.IsFalse(reward.HasUnclaimed);
            Assert.IsTrue(reward.IsSkipped);
            Assert.Throws<InvalidOperationException>(() => reward.Take(0));
        }

        [Test]
        public void 进门时没领的奖励视为放弃_掉在房间里的武器不再保留()
        {
            RunSim sim = RunSim.Start(13UL);
            RunState run = sim.Run;
            run.EnterDoor(0);
            run.CompleteRoom();
            RewardOffer reward = run.Reward;
            Assert.IsTrue(reward.HasUnclaimed, "游戏层据此在玩家走向门时提醒一次");

            // 这个房间里换过一把武器:旧武器掉在房间里。
            AcquireResult pending = sim.Build.AcquireWeapon(Db().Weapons.Get(RunFixtures.Rapier), Rarity.Rare);
            Assert.IsTrue(pending.Pending.Replace(sim.Build.Weapons.Slots[0]).Succeeded);
            Assert.AreEqual(1, sim.Build.Weapons.DroppedInRoom.Count);

            float power = run.PowerScore;
            run.EnterDoor(0);

            Assert.IsTrue(reward.IsSkipped);
            Assert.IsFalse(reward.HasUnclaimed);
            Assert.AreEqual(0, reward.PicksTaken);
            Assert.AreEqual(power, run.PowerScore, 0f);
            Assert.AreEqual(0, sim.Build.Weapons.DroppedInRoom.Count);
            Assert.IsNull(run.Reward);
        }

        [Test]
        public void 场景_休整房间恢复生命_同一个恢复点不能重复使用()
        {
            RunSim sim = RunSim.Start(14UL);
            RunState run = sim.Run;
            Assert.IsFalse(run.CanUseRestPoint, "起始房间没有恢复点");
            while (run.CurrentRoom.Function != RoomFunction.Rest)
            {
                Assert.IsFalse(run.CanUseRestPoint);
                Assert.Throws<InvalidOperationException>(() => run.UseRestPoint());
                sim.Step(DoorPolicy.First);
            }

            CombatUnit player = sim.Harness.Player;
            player.SetHealth(10f);
            float fraction = Db().Run.Rest.HealFraction;
            Assert.AreEqual(0.5f, fraction, 1e-6f);
            Assert.IsTrue(run.CanUseRestPoint);

            // 玩家在休整房间使用恢复点:恢复一部分生命……
            float healed = run.UseRestPoint();
            Assert.AreEqual(player.MaxHealth * fraction, healed, 1e-3f);
            Assert.AreEqual(10f + player.MaxHealth * fraction, player.Health, 1e-3f);

            // ……同一个恢复点不能重复使用。
            Assert.IsFalse(run.CanUseRestPoint);
            Assert.Throws<InvalidOperationException>(() => run.UseRestPoint());
            Assert.AreEqual(10f + player.MaxHealth * fraction, player.Health, 1e-3f);

            // 休整不改变战力,也不改变已经生成的 Boss 门。
            Assert.AreEqual(1, run.Doors.Count);
            Assert.AreEqual(RoomFunction.Boss, run.Doors[0].Function);
            run.EnterDoor(0);
            Assert.IsFalse(run.CanUseRestPoint);

            // 恢复量来自数据表。
            ContentLoadResult edited = RunFixtures.LoadWithRun(root => root["rest"]["healFraction"] = 0.25);
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));
            RunSim other = RunSim.Start(edited.Database, 14UL, 14UL);
            while (other.Run.CurrentRoom.Function != RoomFunction.Rest)
            {
                other.Step(DoorPolicy.First);
            }

            other.Harness.Player.SetHealth(10f);
            Assert.AreEqual(other.Harness.Player.MaxHealth * 0.25f, other.Run.UseRestPoint(), 1e-3f);
        }

        [Test]
        public void 种子的文字形式可以原样读回_同一个种子开出同一局()
        {
            foreach (ulong seed in new[] { 0UL, 1UL, 4242UL, 20261212UL, 0xDEADBEEFCAFEF00DUL, ulong.MaxValue })
            {
                string text = RunSeeds.Format(seed);
                Assert.AreEqual(19, text.Length);
                ulong parsed;
                Assert.IsTrue(RunSeeds.TryParse(text, out parsed), text);
                Assert.AreEqual(seed, parsed);
                Assert.IsTrue(RunSeeds.TryParse(text.Replace("-", string.Empty).ToLowerInvariant(), out parsed));
                Assert.AreEqual(seed, parsed);
            }

            Assert.AreEqual("DEAD-BEEF-CAFE-F00D", RunSeeds.Format(0xDEADBEEFCAFEF00DUL));
            ulong value;
            Assert.IsTrue(RunSeeds.TryParse(" 1092 ", out value));
            Assert.AreEqual(4242UL, value);
            Assert.IsFalse(RunSeeds.TryParse(null, out value));
            Assert.IsFalse(RunSeeds.TryParse(string.Empty, out value));
            Assert.IsFalse(RunSeeds.TryParse("----", out value));
            Assert.IsFalse(RunSeeds.TryParse("12G4", out value));
            Assert.IsFalse(RunSeeds.TryParse("1-0000-0000-0000-0000", out value));

            // 照着结算界面上的种子再开一局:房间、门和奖励候选都相同。
            RunSim original = RunSim.Start(987654321UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip);
            ulong seedFromScreen;
            Assert.IsTrue(RunSeeds.TryParse(original.Run.Result.SeedText, out seedFromScreen));
            RunSim replay = RunSim.Start(seedFromScreen).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip);
            Assert.AreEqual(original.Trace, replay.Trace);
        }

        [Test]
        public void 取值不合规的开局武器与休整参数被校验拒绝()
        {
            ContentLoadResult tooMany = RunFixtures.LoadWithRun(root =>
            {
                ((JArray)root["startingWeapons"]).Add(new JObject { ["weapon"] = "weapon.rapier", ["quality"] = "common" });
            });
            Assert.IsFalse(tooMany.Ok);
            StringAssert.Contains("startingWeapons", RunFixtures.Describe(tooMany));
            StringAssert.Contains("携带上限", RunFixtures.Describe(tooMany));

            ContentLoadResult unknown = RunFixtures.LoadWithRun(root => root["startingWeapons"][0]["weapon"] = "weapon.nothing");
            Assert.IsFalse(unknown.Ok);
            StringAssert.Contains("startingWeapons[0].weapon", RunFixtures.Describe(unknown));

            ContentLoadResult quality = RunFixtures.LoadWithRun(root => root["startingWeapons"][1]["quality"] = "legendary");
            Assert.IsFalse(quality.Ok);
            StringAssert.Contains("startingWeapons[1].quality", RunFixtures.Describe(quality));

            ContentLoadResult rest = RunFixtures.LoadWithRun(root => root["rest"]["healFraction"] = 0.0);
            Assert.IsFalse(rest.Ok);
            StringAssert.Contains("rest.healFraction", RunFixtures.Describe(rest));

            ContentLoadResult missing = RunFixtures.LoadWithRun(root => ((JObject)root).Remove("startingWeapons"));
            Assert.IsFalse(missing.Ok);
            StringAssert.Contains("startingWeapons", RunFixtures.Describe(missing));
        }
    }
}
