using System;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Events;
using Shards.Core.Stats;
using Shards.Core.Tests.Build;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Difficulty
{
    /// <summary>
    /// 任务 4.1:战力评分(D14)。对应 dynamic-difficulty 规格的"战力评分":
    /// 只由携带的物品决定,不读生命、表现和局外天赋。全部用正式数据表。
    /// </summary>
    public class PowerScoreTests
    {
        private const string IronBlade = "weapon.iron_blade";
        private const string Rifle = "weapon.rifle";
        private const string Rapier = "weapon.rapier";

        private static ContentDatabase Db()
        {
            return TestData.RealContent().Database;
        }

        private static PowerScoreConfig Scores()
        {
            return Db().Difficulty.PowerScore;
        }

        /// <summary>正式数据上的一局:空的构筑。</summary>
        private static BuildHarness NewRun(ContentDatabase content)
        {
            return new BuildHarness(content, CoreBehaviors.CreateRegistry(), 20261212UL);
        }

        /// <summary>开局的携带:普通品质的铁刃和步枪,别的什么都没有。</summary>
        private static BuildHarness StartingLoadout()
        {
            BuildHarness run = NewRun(Db());
            run.Give(IronBlade, Rarity.Common);
            run.Give(Rifle, Rarity.Common);
            return run;
        }

        private static float Power(BuildHarness run)
        {
            return PowerScore.Evaluate(run.Build);
        }

        private static void Acquire(BuildHarness run, string id)
        {
            AcquireResult result = run.Acquire(id);
            Assert.IsTrue(result.Succeeded, "获得 " + id + " 应当直接成功,实际为 " + result.Status);
        }

        [Test]
        public void 场景_获得物品提高战力_史诗遗物的提高幅度大于普通遗物()
        {
            BuildHarness withEpic = StartingLoadout();
            BuildHarness withCommon = StartingLoadout();
            float before = Power(withEpic);
            Assert.AreEqual(before, Power(withCommon), 0f);

            Acquire(withEpic, "relic.riposte_badge");
            Acquire(withCommon, "relic.sewing_kit");
            Assert.AreEqual(Rarity.Epic, Db().Relics.Get("relic.riposte_badge").Rarity.Value);
            Assert.AreEqual(Rarity.Common, Db().Relics.Get("relic.sewing_kit").Rarity.Value);

            float epicGain = Power(withEpic) - before;
            float commonGain = Power(withCommon) - before;

            Assert.That(epicGain, Is.GreaterThan(0f));
            Assert.That(commonGain, Is.GreaterThan(0f));
            Assert.That(epicGain, Is.GreaterThan(commonGain));
            Assert.AreEqual(Scores().Relic.Epic, epicGain, 1e-4f);
            Assert.AreEqual(Scores().Relic.Common, commonGain, 1e-4f);
        }

        [Test]
        public void 场景_卸下模组不降低战力()
        {
            BuildHarness run = StartingLoadout();
            WeaponInstance sword = run.Weapons.Slots[0];
            ModInstance mod = run.GiveModOn("mod.overload", sword);
            Assert.IsTrue(mod.IsInstalled);
            float installed = Power(run);

            // 把模组从武器上卸下放进模组储备。
            Assert.AreEqual(ModChangeResult.Ok, run.Build.Mods.Uninstall(mod));
            Assert.IsFalse(mod.IsInstalled);
            Assert.AreEqual(1, run.Build.Mods.Reserve.Count);

            Assert.AreEqual(installed, Power(run), 0f);

            // 再装到另一把武器上也一样。
            Assert.AreEqual(ModChangeResult.Ok, run.Build.Mods.Install(mod, run.Weapons.Slots[1], 0));
            Assert.AreEqual(installed, Power(run), 0f);
        }

        [Test]
        public void 场景_残血不影响战力()
        {
            BuildHarness run = StartingLoadout();
            Acquire(run, "relic.ember_charm");
            Acquire(run, "boon.normal_damage");
            float full = Power(run);
            Assert.AreEqual(run.Player.MaxHealth, run.Player.Health, 1e-4f);

            run.Player.SetHealth(1f);

            Assert.AreEqual(1f, run.Player.Health, 1e-4f);
            Assert.AreEqual(full, Power(run), 0f);
        }

        [Test]
        public void 开局携带两把普通武器时战力等于第一个房间的预期战力()
        {
            BuildHarness run = StartingLoadout();

            float expectedAtFirstRoom = Db().Difficulty.FindLayer(1).Rooms[0].ExpectedPower;
            Assert.AreEqual(expectedAtFirstRoom, Power(run), 1e-4f);
            Assert.AreEqual(2f * Scores().Weapon.Common, Power(run), 1e-4f);

            // 所以开局时第一个房间的难度正好是基准难度。
            RoomDifficulty difficulty = DifficultyCalculator.Evaluate(Db().Difficulty, Power(run), RoomPosition.Combat(1, 1), DifficultyTier.Normal);
            Assert.AreEqual(1f, difficulty.Multiplier, 1e-6f);
        }

        [Test]
        public void 空的构筑战力为零()
        {
            Assert.AreEqual(0f, Power(NewRun(Db())), 0f);
        }

        [Test]
        public void 武器按品质计分_品质越高战力越高()
        {
            float previous = 0f;
            foreach (Rarity quality in new[] { Rarity.Common, Rarity.Rare, Rarity.Epic })
            {
                BuildHarness run = NewRun(Db());
                run.Give(IronBlade, quality);
                float power = Power(run);

                Assert.AreEqual(Scores().Weapon.Get(quality), power, 1e-4f);
                Assert.AreEqual(PowerScore.ScoreOfWeapon(Db(), quality), power, 1e-4f);
                Assert.That(power, Is.GreaterThan(previous));
                previous = power;
            }
        }

        [Test]
        public void 全部模组都计入_不论装在武器上还是放在储备里()
        {
            BuildHarness run = StartingLoadout();
            float start = Power(run);

            run.GiveModOn("mod.pierce", run.Weapons.Slots[0]);
            float afterInstalled = Power(run);
            Assert.AreEqual(start + Scores().Mod.Common, afterInstalled, 1e-4f);

            // 第二个模组留在储备里:带的标签和第一个不同,不会激活共鸣。
            run.GiveMod("mod.ember_core");
            Assert.AreEqual(afterInstalled + Scores().Mod.Rare, Power(run), 1e-4f);
            Assert.AreEqual(0, run.Build.Resonances.GetActive().Count);
        }

        [Test]
        public void 加成按等级计分_每升一级战力都提高()
        {
            BuildHarness run = StartingLoadout();
            float start = Power(run);
            BoonDef boon = Db().Boons.Get("boon.fire_enchant");
            float perLevel = Scores().BoonLevel.Get(boon.Rarity.Value);

            for (int level = 1; level <= boon.MaxLevel; level++)
            {
                Assert.IsTrue(run.Build.AcquireBoon(boon).Succeeded);
                Assert.AreEqual(start + perLevel * level, Power(run), 1e-3f, "等级 " + level);
            }

            // 已满级:再选不到,战力也不再变。
            Assert.AreEqual(AcquireStatus.Rejected, run.Build.AcquireBoon(boon).Status);
            Assert.AreEqual(start + perLevel * boon.MaxLevel, Power(run), 1e-3f);
        }

        [Test]
        public void 装着的主动技能计入战力_替换成同稀有度的技能战力不变()
        {
            BuildHarness run = StartingLoadout();
            float start = Power(run);

            Acquire(run, "skill.shockwave");
            float withSkill = Power(run);
            Assert.AreEqual(start + PowerScore.ScoreOfItem(Db(), Db().Skills.Get("skill.shockwave")), withSkill, 1e-4f);

            AcquireResult pending = run.Acquire("skill.flying_blade");
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.AreEqual(withSkill, Power(run), 0f, "还没有决定时什么都没变");
            Assert.IsTrue(pending.Pending.Replace(pending.Pending.Candidates[0]).Succeeded);

            Assert.AreEqual(withSkill, Power(run), 1e-4f);
        }

        [Test]
        public void 已激活的共鸣计入战力_失去共鸣时战力随之降低()
        {
            // 模组储备上限改成 1,方便用"储备已满时替换"丢掉一个模组。
            InMemoryContentSource source = EncounterTestData.FullSource();
            JObject buildJson = JObject.Parse(source.ReadText(BuildConfig.FileName));
            buildJson["mods"]["reserveLimit"] = 1;
            ContentLoadResult content = ContentLoader.Load(source.Set(BuildConfig.FileName, buildJson.ToString()));
            Assert.IsTrue(content.Ok, EncounterTestData.Describe(content));

            BuildHarness run = NewRun(content.Database);
            run.Give(IronBlade, Rarity.Common);
            run.Give(Rifle, Rarity.Common);
            float start = Power(run);

            // 两件火焰标签的物品:激活火焰一级共鸣。
            Acquire(run, "relic.ember_charm");
            float one = Power(run);
            Assert.AreEqual(start + Scores().Relic.Rare, one, 1e-4f);
            Assert.AreEqual(0, run.Build.Resonances.GetActive().Count);

            ModInstance fireMod = run.GiveMod("mod.ember_core");
            Assert.IsTrue(run.Build.Resonances.IsActive("tag.fire"));
            float two = Power(run);
            Assert.AreEqual(one + Scores().Mod.Rare + Scores().ResonanceTier, two, 1e-4f);

            PowerBreakdown breakdown = PowerScore.Breakdown(run.Build);
            Assert.AreEqual(2f * Scores().Weapon.Common, breakdown.Weapons, 1e-4f);
            Assert.AreEqual(Scores().Mod.Rare, breakdown.Mods, 1e-4f);
            Assert.AreEqual(Scores().Relic.Rare, breakdown.Relics, 1e-4f);
            Assert.AreEqual(0f, breakdown.Boons, 0f);
            Assert.AreEqual(0f, breakdown.Skills, 0f);
            Assert.AreEqual(Scores().ResonanceTier, breakdown.Resonances, 1e-4f);
            Assert.AreEqual(two, breakdown.Total, 1e-4f);

            // 用一个同稀有度的冰霜模组换掉火焰模组:火焰标签只剩一件,共鸣失效,它的分值也没有了。
            AcquireResult pending = run.Acquire("mod.frost_pattern");
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.IsTrue(pending.Pending.Replace(fireMod).Succeeded);
            Assert.IsFalse(run.Build.Resonances.IsActive("tag.fire"));
            Assert.AreEqual(one + Scores().Mod.Rare, Power(run), 1e-4f);
        }

        [Test]
        public void 被替换后掉在房间里的武器不再计入()
        {
            BuildHarness run = NewRun(Db());
            run.Give(IronBlade, Rarity.Epic);
            run.Give(Rifle, Rarity.Common);
            float before = Power(run);

            AcquireResult pending = run.Build.AcquireWeapon(Db().Weapons.Get(Rapier), Rarity.Common);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.IsTrue(pending.Pending.Replace(run.Weapons.Slots[0]).Succeeded);

            Assert.AreEqual(1, run.Weapons.DroppedInRoom.Count);
            Assert.AreEqual(before - Scores().Weapon.Epic + Scores().Weapon.Common, Power(run), 1e-4f);
        }

        [Test]
        public void 战力是携带物品的纯函数_不受角色属性生命上限冷却和战斗过程影响()
        {
            BuildHarness plain = StartingLoadout();
            BuildHarness other = StartingLoadout();
            foreach (BuildHarness run in new[] { plain, other })
            {
                Acquire(run, "relic.tailwind_charm");
                Acquire(run, "boon.max_health");
                run.GiveModOn("mod.split", run.Weapons.Slots[1]);
                Acquire(run, "skill.shockwave");
            }

            float reference = Power(plain);

            // 另一名玩家带着完全相同的物品,但有局外天赋式的数值加成(生命上限、伤害),
            // 打过架、受过伤、技能在冷却、手里换了一把武器。
            var talents = new EffectScope("meta talents", other.Bus);
            talents.AddModifier(other.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, 50f);
            talents.AddModifier(other.Player.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1.2f);
            CombatUnit enemy = other.Enemy();
            other.Slash(enemy);
            other.Slash(enemy);
            other.Player.SetHealth(5f);
            Assert.IsTrue(other.Build.Skills.TryUse(0));
            Assert.IsTrue(other.Weapons.SwitchNext());
            other.Advance(1f);

            Assert.AreEqual(reference, Power(other), 0f);

            // 同一份构筑反复评分,结果不变,评分本身也不改变构筑。
            Assert.AreEqual(Power(other), Power(other), 0f);
        }

        [Test]
        public void 评分表来自数据表_改表后战力随之变化()
        {
            ContentLoadResult edited = EncounterTestData.LoadWithDifficulty(root =>
            {
                root["powerScore"]["weapon"]["common"] = 40;
                root["powerScore"]["relic"]["epic"] = 60;
                root["powerScore"]["resonanceTier"] = 30;
            });
            Assert.IsTrue(edited.Ok, EncounterTestData.Describe(edited));

            BuildHarness run = NewRun(edited.Database);
            run.Give(IronBlade, Rarity.Common);
            run.Give(Rifle, Rarity.Common);
            Assert.AreEqual(80f, Power(run), 1e-4f);

            Acquire(run, "relic.riposte_badge");
            Assert.AreEqual(140f, Power(run), 1e-4f);

            // 第二件火焰标签的物品带来共鸣。
            Acquire(run, "relic.ember_charm");
            Assert.AreEqual(140f + Scores().Relic.Rare + 30f, Power(run), 1e-4f);
        }

        [TestCase("weapon")]
        [TestCase("mod")]
        [TestCase("relic")]
        [TestCase("boonLevel")]
        [TestCase("skill")]
        public void 稀有度越高分值不更高的评分表被校验拒绝(string kind)
        {
            ContentLoadResult result = EncounterTestData.LoadWithDifficulty(root =>
            {
                root["powerScore"][kind]["epic"] = root["powerScore"][kind]["common"];
            });

            Assert.IsFalse(result.Ok);
            StringAssert.Contains("powerScore." + kind + ".epic", EncounterTestData.Describe(result));
        }

        [Test]
        public void 分值不为正或缺少评分表时被校验拒绝()
        {
            ContentLoadResult zero = EncounterTestData.LoadWithDifficulty(root => root["powerScore"]["resonanceTier"] = 0);
            Assert.IsFalse(zero.Ok);
            StringAssert.Contains("powerScore.resonanceTier", EncounterTestData.Describe(zero));

            ContentLoadResult negative = EncounterTestData.LoadWithDifficulty(root => root["powerScore"]["mod"]["common"] = -1);
            Assert.IsFalse(negative.Ok);
            StringAssert.Contains("powerScore.mod.common", EncounterTestData.Describe(negative));

            ContentLoadResult missing = EncounterTestData.LoadWithDifficulty(root => ((JObject)root).Remove("powerScore"));
            Assert.IsFalse(missing.Ok);
            StringAssert.Contains("powerScore", EncounterTestData.Describe(missing));
        }

        [Test]
        public void 物品用到的稀有度在评分表里没有分值时被校验拒绝()
        {
            // 把一件遗物改成传说:第一阶段的评分表没有传说这一档。
            ContentLoadResult result = EncounterTestData.LoadWithDef("relics.json", "relic.riposte_badge", def => def["rarity"] = "legendary");

            Assert.IsFalse(result.Ok);
            StringAssert.Contains("powerScore.relic.legendary", EncounterTestData.Describe(result));

            // 配上传说的分值之后就可以了。
            InMemoryContentSource source = EncounterTestData.FullSource();
            JArray relics = JArray.Parse(source.ReadText("relics.json"));
            foreach (JToken relic in relics)
            {
                if ((string)relic["id"] == "relic.riposte_badge")
                {
                    relic["rarity"] = "legendary";
                }
            }

            JObject difficulty = JObject.Parse(source.ReadText(DifficultyConfig.FileName));
            difficulty["powerScore"]["relic"]["legendary"] = 48;
            ContentLoadResult fixedUp = ContentLoader.Load(source.Set("relics.json", relics.ToString()).Set(DifficultyConfig.FileName, difficulty.ToString()));
            Assert.IsTrue(fixedUp.Ok, EncounterTestData.Describe(fixedUp));
            Assert.AreEqual(48f, PowerScore.ScoreOfItem(fixedUp.Database, fixedUp.Database.Relics.Get("relic.riposte_badge")), 1e-4f);
        }

        [Test]
        public void 正式数据里每一件物品和每一档武器品质都有分值()
        {
            ContentDatabase db = Db();
            foreach (ModDef def in db.Mods.Items)
            {
                Assert.That(PowerScore.ScoreOfItem(db, def), Is.GreaterThan(0f), def.Id);
            }

            foreach (RelicDef def in db.Relics.Items)
            {
                Assert.That(PowerScore.ScoreOfItem(db, def), Is.GreaterThan(0f), def.Id);
            }

            foreach (BoonDef def in db.Boons.Items)
            {
                Assert.That(PowerScore.ScoreOfItem(db, def), Is.GreaterThan(0f), def.Id);
            }

            foreach (SkillDef def in db.Skills.Items)
            {
                Assert.That(PowerScore.ScoreOfItem(db, def), Is.GreaterThan(0f), def.Id);
            }

            foreach (Rarity quality in new[] { Rarity.Common, Rarity.Rare, Rarity.Epic })
            {
                Assert.IsNotNull(db.Build.Weapons.Qualities.Get(quality));
                Assert.That(PowerScore.ScoreOfWeapon(db, quality), Is.GreaterThan(0f));
            }

            Assert.Throws<ArgumentException>(() => PowerScore.ScoreOfItem(db, db.Weapons.Get(IronBlade)));
            Assert.Throws<ArgumentNullException>(() => PowerScore.Evaluate(null));
        }
    }
}
