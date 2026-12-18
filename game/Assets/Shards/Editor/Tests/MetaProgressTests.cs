using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Narrative;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Game.Combat;
using Shards.Game.Progress;
using Shards.Game.Save;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>WP-03 局外结算、解锁、天赋、图鉴、历史、C01 交易与存档 schema 的纯规则验证。</summary>
    [TestFixture]
    public sealed class MetaProgressTests
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "shards-meta-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { }
        }

        private string ProgressPath => Path.Combine(_dir, CrossingProgress.FileName);

        private static ContentDatabase MainContent() =>
            GameContent.Load(Path.Combine(Application.streamingAssetsPath, "Data")).Database;

        private static string Envelope(string payload)
        {
            string sha;
            using (var hash = SHA256.Create()) sha = Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(payload)));
            return new JObject { ["storageVersion"] = 2, ["sha256"] = sha, ["payload"] = payload }.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static string Payload(string json)
        {
            JObject envelope = JObject.Parse(json);
            return (string)envelope["payload"];
        }

        private static ProgressProfile ProfileWithCoins(int coins)
        {
            return new ProgressProfile { GrowthCoins = coins };
        }

        [Test]
        public void Settlement_Breakdown_CountsFourSources_AndAbandonPaysNothing()
        {
            // 到达第 2 层、到达 5 房、击败 1 精英、击败 1 首领、进入 2 个高难房。
            var settlement = MetaRules.EvaluateSettlement(RunOutcome.Death, 2, 5, 1, 1, 2);
            Assert.That(settlement.LayerCoins, Is.EqualTo(20), "到达层来源");
            Assert.That(settlement.RoomCoins, Is.EqualTo(10), "到达房来源");
            Assert.That(settlement.EliteCoins, Is.EqualTo(15), "精英来源");
            Assert.That(settlement.BossCoins, Is.EqualTo(25), "首领来源");
            Assert.That(settlement.HardCoins, Is.EqualTo(24), "高难房来源");
            Assert.That(settlement.Total, Is.EqualTo(94), "四类来源合计");

            var extraElite = MetaRules.EvaluateSettlement(RunOutcome.Death, 2, 5, 2, 1, 2);
            Assert.That(extraElite.Total - settlement.Total, Is.EqualTo(15), "多击败一个精英应多 15 币");

            var abandoned = MetaRules.EvaluateSettlement(RunOutcome.Abandoned, 2, 5, 1, 1, 2);
            Assert.That(abandoned.Total, Is.Zero, "主动放弃不发局外成长币(D06)");
            Assert.That(abandoned.Abandoned, Is.True);
        }

        [Test]
        public void Settlement_Profile_AppliesOnce_BalanceHistoryCodexAndMilestonesConsistent()
        {
            var progress = new CrossingProgress(ProgressPath);
            Assert.That(progress.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Missing));
            var profile = progress.EnsureProfile();
            profile.GrowthCoins = 7;
            MetaRules.RecordDiscovered(profile, "world.pastoral");
            MetaRules.RecordMilestone(profile, MetaRules.MilestoneLayerTwo);
            var result = new RunHistoryEntry
            {
                RunId = "fj-one", Outcome = "Death", CharacterId = "knight", Layer = 1, TotalLayers = 5,
                RoomsReached = 2, ElapsedSeconds = 12f, Kills = 3, FixedDifficulty = false, Version = "v-test", Seed = 123UL,
                Build = new HistoryBuild(),
            };
            var pending = new PendingSettlement
            {
                RunId = "fj-one", Outcome = "Death", Coins = 34, History = result,
                Seen = new List<string> { "world.pastoral", "enemy.fluff" },
                Discovered = new List<string> { "world.pastoral", "enemy.fluff", "weapon.iron_blade" },
                Combinations = new List<string> { "combo.frostfire" },
                Milestones = new List<string> { MetaRules.MilestoneLayerTwo },
            };
            // 第一次入账。
            progress.EnsureProfile();
            MetaRules.ApplyPendingSettlement(progress.EnsureProfile(), pending);
            Assert.That(progress.Document.Profile.GrowthCoins, Is.EqualTo(41), "余额=旧额 7 + 本局 34");
            Assert.That(progress.Document.Profile.SettledRuns, Does.Contain("fj-one"));
            Assert.That(progress.Document.Profile.History, Has.Count.EqualTo(1));
            Assert.That(progress.Document.Profile.History[0].Seed, Is.EqualTo(123UL));
            Assert.That(progress.Document.Profile.CodexDiscovered, Does.Contain("combo.frostfire"));
            Assert.That(progress.Document.Profile.CodexCombinations, Does.Contain("combo.frostfire"));

            // 同一局重复入账不得再加余额或历史。
            MetaRules.ApplyPendingSettlement(progress.Document.Profile, pending);
            Assert.That(progress.Document.Profile.GrowthCoins, Is.EqualTo(41), "同一局只入账一次");
            Assert.That(progress.Document.Profile.History, Has.Count.EqualTo(1));
            Assert.That(progress.Document.Profile.SettledRuns.Count(id => id == "fj-one"), Is.EqualTo(1));
        }

        [Test]
        public void PendingSettlement_OnDisk_IsCompletedOnOpen_AndNeverDoubled()
        {
            var profile = new ProgressProfile { GrowthCoins = 5 };
            profile.PendingSettlement = new PendingSettlement
            {
                RunId = "fj-pending", Outcome = "Death", Coins = 25,
                History = new RunHistoryEntry { RunId = "fj-pending", Outcome = "Death", CharacterId = "knight", Layer = 1, TotalLayers = 5, Seed = 9UL, Version = "v-test" },
                Discovered = new List<string> { "enemy.fluff" },
            };
            string json = new JObject
            {
                ["schema"] = 2,
                ["profile"] = JToken.FromObject(profile),
                ["checkpoint"] = JValue.CreateNull(),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath, Envelope(json), Utf8);

            var opened = new CrossingProgress(ProgressPath);
            Assert.That(opened.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready));
            Assert.That(opened.Document.Profile.GrowthCoins, Is.EqualTo(30), "打开时完成待处理结算:5+25");
            Assert.That(opened.Document.Profile.SettledRuns, Does.Contain("fj-pending"));
            Assert.That(opened.Document.Profile.PendingSettlement, Is.Null);
            Assert.That(opened.Document.Profile.History, Has.Count.EqualTo(1));

            var reopened = new CrossingProgress(ProgressPath);
            reopened.Open();
            Assert.That(reopened.Document.Profile.GrowthCoins, Is.EqualTo(30), "再次打开不得重复入账");
            Assert.That(reopened.Document.Profile.History, Has.Count.EqualTo(1));
        }

        [Test]
        public void Schema_V1LegacyAndV2Envelope_Migrate_AndFutureSchemaIsRejectedWithoutOverwrite()
        {
            // v2 旧档:storageVersion=2 信封 + 业务 schema=1(无 WP-03 新字段)。
            string oldV2 = "{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-v2\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            byte[] oldBytes = Utf8.GetBytes(Envelope(oldV2));
            File.WriteAllBytes(ProgressPath, oldBytes);
            var progress = new CrossingProgress(ProgressPath);
            Assert.That(progress.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready), "schema=1 旧档可读");
            Assert.That(progress.Document.Profile.SettledRuns, Does.Contain("cx-v2"));
            Assert.That(progress.Document.Profile.GrowthCoins, Is.Zero);
            Assert.That(progress.Save(null), Is.EqualTo(Shards.Game.Progress.ProgressWrite.Saved));
            string migrated = Payload(File.ReadAllText(ProgressPath));
            Assert.That((int)JObject.Parse(migrated)["schema"], Is.EqualTo(2), "下次保存迁移为 schema=2");
            Assert.That(JObject.Parse(migrated)["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-v2"), "旧数据不丢");

            // v1 旧档:裸 version=1。
            string v1 = "{\"version\":1,\"profile\":{\"settledRuns\":[\"cx-v1\"],\"lastOutcome\":\"Death\"},\"checkpoint\":null}";
            File.WriteAllBytes(ProgressPath, Utf8.GetBytes(v1));
            var legacy = new CrossingProgress(ProgressPath);
            Assert.That(legacy.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready), "v1 旧档可读");
            Assert.That(legacy.Document.Profile.SettledRuns, Does.Contain("cx-v1"));
            Assert.That(legacy.Save(null), Is.EqualTo(Shards.Game.Progress.ProgressWrite.Saved));
            string migratedV1 = Payload(File.ReadAllText(ProgressPath));
            Assert.That((int)JObject.Parse(migratedV1)["schema"], Is.EqualTo(2));
            Assert.That(JObject.Parse(migratedV1)["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-v1"));

            // 未来 schema:明确拒读，原件字节不变。
            string futurePayload = "{\"schema\":3,\"profile\":{\"settledRuns\":[\"cx-future\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            byte[] futureBytes = Utf8.GetBytes(Envelope(futurePayload));
            File.WriteAllBytes(ProgressPath, futureBytes);
            var future = new CrossingProgress(ProgressPath);
            Assert.That(future.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Incompatible), "未来业务 schema 拒读");
            Assert.That(File.ReadAllBytes(ProgressPath), Is.EqualTo(futureBytes), "未来版本原件不得改写");
        }

        [Test]
        public void Unlocks_DefaultPartial_PurchaseIsAtomic_IdempotentAndPersists()
        {
            var content = MainContent();
            var profile = new ProgressProfile();
            var locked = MetaRules.LockedWorlds(content, profile);
            Assert.That(locked, Does.Contain("world.ukiyo"), "新档锁定浮世绘");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.weapon.rapier"), Is.False, "新档只开放部分武器");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.weapon.iron_blade"), Is.True, "初始武器已开放");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.skill.ward"), Is.False, "新档只开放部分主动技能");

            profile.GrowthCoins = 30;
            Assert.That(MetaRules.TryUnlock(profile, "unlock.weapon.rapier", out int paid), Is.EqualTo(UnlockPurchase.Short), "余额不足");
            Assert.That(paid, Is.Zero);
            Assert.That(profile.GrowthCoins, Is.EqualTo(30), "不足余额不扣费");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.weapon.rapier"), Is.False);

            profile.GrowthCoins = 100;
            Assert.That(MetaRules.TryUnlock(profile, "unlock.weapon.rapier", out paid), Is.EqualTo(UnlockPurchase.Bought));
            Assert.That(paid, Is.EqualTo(40), "细剑花费 40");
            Assert.That(profile.GrowthCoins, Is.EqualTo(60));
            Assert.That(MetaRules.TryUnlock(profile, "unlock.weapon.rapier", out int again), Is.EqualTo(UnlockPurchase.AlreadyOwned), "重复购买");
            Assert.That(again, Is.Zero);
            Assert.That(profile.GrowthCoins, Is.EqualTo(60), "重复购买不扣费");

            // 经 CrossingProgress 落盘后重启仍保留解锁与余额。
            var progress = new CrossingProgress(ProgressPath);
            progress.Open();
            progress.EnsureProfile().GrowthCoins = 100;
            Assert.That(progress.TryUnlock("unlock.mod.overload", out var write), Is.EqualTo(UnlockPurchase.Bought));
            Assert.That(write, Is.EqualTo(Shards.Game.Progress.ProgressWrite.Saved));
            var reopened = new CrossingProgress(ProgressPath);
            reopened.Open();
            Assert.That(reopened.Document.Profile.GrowthCoins, Is.EqualTo(70), "100-30");
            Assert.That(MetaRules.IsUnlocked(reopened.Document.Profile, "unlock.mod.overload"), Is.True);

            // 解锁前后对应奖励池:未解锁物品不进入新局奖励池，解锁后加入。
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var fresh = new ProgressProfile();
            var pooled = new PlayerBuild(context, context.CreatePlayer("pool-fresh", 100f));
            pooled.UnlockedFilter = def => MetaRules.IsItemUnlocked(fresh, def);
            Assert.That(RewardGenerator.Eligible(pooled, RewardCategory.Weapon).Select(d => d.Id), Does.Not.Contain("weapon.rapier").And.Contain("weapon.iron_blade"));
            Assert.That(RewardGenerator.Eligible(pooled, RewardCategory.Mod).Select(d => d.Id), Does.Not.Contain("mod.overload"));
            Assert.That(RewardGenerator.Eligible(pooled, RewardCategory.Relic).Select(d => d.Id), Does.Not.Contain("relic.frost_shield"));
            Assert.That(RewardGenerator.Eligible(pooled, RewardCategory.Boon).Select(d => d.Id), Does.Not.Contain("boon.skill_cooldown"));
            Assert.That(RewardGenerator.Eligible(pooled, RewardCategory.Skill).Select(d => d.Id), Does.Not.Contain("skill.ward"));

            var unlocked = new ProgressProfile { Unlocks = new List<string> { "unlock.weapon.rapier", "unlock.mod.overload", "unlock.skill.ward" } };
            var after = new PlayerBuild(context, context.CreatePlayer("pool-unlocked", 100f));
            after.UnlockedFilter = def => MetaRules.IsItemUnlocked(unlocked, def);
            Assert.That(RewardGenerator.Eligible(after, RewardCategory.Weapon).Select(d => d.Id), Does.Contain("weapon.rapier"), "解锁后加入武器池");
            Assert.That(RewardGenerator.Eligible(after, RewardCategory.Mod).Select(d => d.Id), Does.Contain("mod.overload"), "解锁后加入模组池");
            Assert.That(RewardGenerator.Eligible(after, RewardCategory.Skill).Select(d => d.Id), Does.Contain("skill.ward"), "解锁后加入技能池");
        }

        [Test]
        public void Talents_AtMost12_MaxLevel_DirectCap20_AndEffectsApplyToStats()
        {
            Assert.That(MetaRules.Talents.Count, Is.LessThanOrEqualTo(12), "永久天赋不超过 12 项");
            Assert.That(MetaRules.Talents.Select(t => t.Id).Distinct().Count(), Is.EqualTo(MetaRules.Talents.Count));
            foreach (var talent in MetaRules.Talents)
            {
                Assert.That(talent.MaxLevel, Is.GreaterThanOrEqualTo(1));
                Assert.That(talent.Costs.Length, Is.EqualTo(talent.MaxLevel), "每级都有花费");
            }

            var profile = new ProgressProfile { GrowthCoins = 500 };
            for (int guard = 0; guard < 10; guard++)
            {
                if (MetaRules.TryUpgradeTalent(profile, "talent.edge", out _) != TalentPurchase.Bought) break;
            }
            for (int guard = 0; guard < 10; guard++)
            {
                if (MetaRules.TryUpgradeTalent(profile, "talent.vigor", out _) != TalentPurchase.Bought) break;
            }
            var effects = MetaRules.TalentEffectsFor(profile);
            Assert.That(effects.DirectDamagePercent, Is.EqualTo(10));
            Assert.That(effects.MaxHealthPercent, Is.EqualTo(10));
            Assert.That(effects.TotalDirectPercent, Is.EqualTo(20), "满级伤害与生命直接增幅合计 20%");
            Assert.That(effects.TotalDirectPercent, Is.LessThanOrEqualTo(20), "合计不超过 20%");
            Assert.That(MetaRules.TryUpgradeTalent(profile, "talent.edge", out int free), Is.EqualTo(TalentPurchase.Maxed), "满级不再升级");
            Assert.That(free, Is.Zero);

            // 余额不足不扣费。
            var poor = ProfileWithCoins(5);
            Assert.That(MetaRules.TryUpgradeTalent(poor, "talent.edge", out int none), Is.EqualTo(TalentPurchase.Short));
            Assert.That(none, Is.Zero);
            Assert.That(poor.GrowthCoins, Is.EqualTo(5));
            Assert.That(MetaRules.TalentLevel(poor, "talent.edge"), Is.Zero);

            // 额外重掷 / 初始币。
            var utility = new ProgressProfile { GrowthCoins = 500 };
            Assert.That(MetaRules.TryUpgradeTalent(utility, "talent.reroll", out _), Is.EqualTo(TalentPurchase.Bought));
            Assert.That(MetaRules.TryUpgradeTalent(utility, "talent.purse", out _), Is.EqualTo(TalentPurchase.Bought));
            var utilityEffects = MetaRules.TalentEffectsFor(utility);
            Assert.That(utilityEffects.StartingRerolls, Is.EqualTo(1));
            Assert.That(utilityEffects.StartingCoins, Is.EqualTo(8));

            // 属性直接增幅生效:基础 100 生命 + 10% = 110,伤害倍率 1.1。
            var content = MainContent();
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var unit = context.CreatePlayer("meta-test", 100f);
            float beforeMax = unit.MaxHealth;
            float beforeDamage = unit.Stats.Get(Shards.Core.Stats.StatIds.DamageDealt);
            MetaRules.ApplyTalentModifiers(unit, effects, typeof(MetaProgressTests));
            Assert.That(unit.MaxHealth, Is.EqualTo(beforeMax * 1.1f).Within(0.01f), "生命上限 +10%");
            Assert.That(unit.Stats.Get(Shards.Core.Stats.StatIds.DamageDealt), Is.EqualTo(beforeDamage * 1.1f).Within(0.001f), "直接伤害 +10%");
        }

        [Test]
        public void FirstClear_GrantsVictoryMilestoneAndUnlockOnce_RepeatedVictoryDoesNotReGrant()
        {
            var profile = new ProgressProfile();
            var first = new PendingSettlement
            {
                RunId = "fj-win-1", Outcome = "Victory", Coins = 0,
                History = new RunHistoryEntry { RunId = "fj-win-1", Outcome = "Victory", CharacterId = "knight", Layer = 5, TotalLayers = 5, Seed = 1UL, Version = "v-test" },
            };
            MetaRules.ApplyPendingSettlement(profile, first);
            Assert.That(profile.Milestones, Does.Contain("clear.victory"), "首次通关记录里程碑");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.character.cloak-woman"), Is.True, "首次通关解锁披风女子");
            Assert.That(profile.Unlocks.Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1));
            Assert.That(MetaRules.GrantFirstClear(profile), Is.False, "已通关后再次记录不构成首次");

            var second = new PendingSettlement
            {
                RunId = "fj-win-2", Outcome = "Victory", Coins = 0,
                History = new RunHistoryEntry { RunId = "fj-win-2", Outcome = "Victory", CharacterId = "knight", Layer = 5, TotalLayers = 5, Seed = 2UL, Version = "v-test" },
            };
            MetaRules.ApplyPendingSettlement(profile, second);
            Assert.That(profile.History, Has.Count.EqualTo(2), "两次通关都进历史");
            Assert.That(profile.History.Count(e => e.Outcome == "Victory"), Is.EqualTo(2));
            Assert.That(profile.Unlocks.Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1), "重复胜利不重复发首次解锁");
            Assert.That(profile.Milestones.Count(m => m == "clear.victory"), Is.EqualTo(1), "通关里程碑只记一次");

            // 走磁盘待处理结算路径:首次胜利落盘后重启完成,重复胜利不重复发解锁。
            string pending1 = new JObject
            {
                ["schema"] = 2,
                ["profile"] = JToken.FromObject(new ProgressProfile
                {
                    PendingSettlement = new PendingSettlement
                    {
                        RunId = "fj-disk-win", Outcome = "Victory", Coins = 0,
                        History = new RunHistoryEntry { RunId = "fj-disk-win", Outcome = "Victory", CharacterId = "knight", Layer = 5, TotalLayers = 5, Seed = 3UL, Version = "v-test" },
                    },
                }),
                ["checkpoint"] = JValue.CreateNull(),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath, Envelope(pending1), Utf8);
            var progress = new CrossingProgress(ProgressPath);
            Assert.That(progress.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready));
            Assert.That(progress.Document.Profile.Milestones, Does.Contain("clear.victory"));
            Assert.That(progress.Document.Profile.Unlocks, Does.Contain("unlock.character.cloak-woman"));
            // 再写入同一胜利的待处理结算(模拟重试/重复完成),打开后解锁仍只有一条、不重复发放。
            JObject reopened = JObject.Parse(File.ReadAllText(ProgressPath));
            JObject payload2 = JObject.Parse((string)reopened["payload"]);
            var profile2 = payload2["profile"].ToObject<ProgressProfile>();
            profile2.PendingSettlement = new PendingSettlement
            {
                RunId = "fj-disk-win-2", Outcome = "Victory", Coins = 0,
                History = new RunHistoryEntry { RunId = "fj-disk-win-2", Outcome = "Victory", CharacterId = "knight", Layer = 5, TotalLayers = 5, Seed = 4UL, Version = "v-test" },
            };
            payload2["profile"] = JToken.FromObject(profile2);
            File.WriteAllText(ProgressPath, Envelope(payload2.ToString(Newtonsoft.Json.Formatting.None)), Utf8);
            var again = new CrossingProgress(ProgressPath);
            again.Open();
            Assert.That(again.Document.Profile.Unlocks.Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1), "重复胜利不重复发首次解锁(磁盘路径)");
            Assert.That(again.Document.Profile.History.Count(e => e.Outcome == "Victory"), Is.EqualTo(2));
        }

        [Test]
        public void UkiyoUnlock_RequiresReachingLayerTwo_FreeClaimOnce_ThenUnlockedForNewRuns()
        {
            var content = MainContent();
            var profile = new ProgressProfile { GrowthCoins = 25 };
            Assert.That(MetaRules.IsConditionMet(profile, MetaRules.UkiyoUnlockId), Is.False, "未到第 2 层不可领取");
            Assert.That(MetaRules.TryUnlock(profile, MetaRules.UkiyoUnlockId, out int first), Is.EqualTo(UnlockPurchase.Locked));
            Assert.That(first, Is.Zero);
            Assert.That(profile.GrowthCoins, Is.EqualTo(25), "条件不足不扣费");
            Assert.That(MetaRules.LockedWorlds(content, profile), Does.Contain("world.ukiyo"));

            Assert.That(MetaRules.RecordReachedLayer(profile, 1), Is.False, "第 1 层不构成里程碑");
            Assert.That(MetaRules.IsConditionMet(profile, MetaRules.UkiyoUnlockId), Is.False);
            Assert.That(MetaRules.RecordReachedLayer(profile, 2), Is.True, "首次抵达第 2 层起点记录里程碑");
            Assert.That(MetaRules.IsConditionMet(profile, MetaRules.UkiyoUnlockId), Is.True);

            Assert.That(MetaRules.TryUnlock(profile, MetaRules.UkiyoUnlockId, out int cost), Is.EqualTo(UnlockPurchase.Bought), "达标后免费领取");
            Assert.That(cost, Is.Zero, "浮世绘不花成长币");
            Assert.That(profile.GrowthCoins, Is.EqualTo(25), "余额不变");
            Assert.That(MetaRules.TryUnlock(profile, MetaRules.UkiyoUnlockId, out _), Is.EqualTo(UnlockPurchase.AlreadyOwned), "一次性领取");
            Assert.That(MetaRules.LockedWorlds(content, profile), Does.Not.Contain("world.ukiyo"), "领取后新局不再锁定浮世绘");
        }

        [Test]
        public void Codex_StateOnlyCountsOnce_AndReserveWorldsDoNotCount()
        {
            var profile = new ProgressProfile();
            Assert.That(MetaRules.RecordSeen(profile, "enemy.fluff"), Is.True, "未知→初见");
            Assert.That(MetaRules.RecordSeen(profile, "enemy.fluff"), Is.False, "初见只计一次");
            Assert.That(MetaRules.RecordDiscovered(profile, "enemy.fluff"), Is.True, "初见→发现");
            Assert.That(MetaRules.RecordDiscovered(profile, "enemy.fluff"), Is.False, "发现只计一次");
            Assert.That(MetaRules.RecordCombination(profile, "combo.frostfire"), Is.True);
            Assert.That(MetaRules.RecordCombination(profile, "combo.frostfire"), Is.False);
            Assert.That(profile.CodexCombinations, Does.Contain("combo.frostfire"));

            var content = GameContent.LoadCrossing(Path.Combine(Application.streamingAssetsPath, "Data")).Database;
            var codex = MetaRules.BuildCodex(content, profile);
            var worlds = codex.Categories.Single(c => c.Key == "worlds");
            var ids = worlds.Entries.Select(e => e.Id).ToList();
            Assert.That(ids, Does.Contain("world.pastoral").And.Contain("world.ukiyo").And.Contain("world.pixel"));
            foreach (string reserve in new[] { "world.cyberpunk", "world.comic", "world.clay", "world.dunhuang", "world.woodcut", "world.watercolor", "world.sketch" })
                Assert.That(ids, Does.Not.Contain(reserve), "储备世界不占图鉴完成率: " + reserve);
            var enemies = codex.Categories.Single(c => c.Key == "enemies");
            Assert.That(enemies.Entries.Select(e => e.Id), Does.Not.Contain("enemy.overload_wasp"), "储备世界独占敌人不计入");
            Assert.That(enemies.Entries.Select(e => e.Id), Does.Contain("enemy.fluff").And.Contain("enemy.boss.scarecrow"));
            Assert.That(enemies.Entries.Single(e => e.Id == "enemy.fluff").State, Is.EqualTo(CodexState.Discovered));
            var combos = codex.Categories.Single(c => c.Key == "combinations");
            Assert.That(combos.Entries.Single(e => e.Id == "combo.frostfire").State, Is.EqualTo(CodexState.Discovered));
            Assert.That(codex.Total, Is.GreaterThan(30), "图鉴包含角色/武器/构筑/敌人/世界/组合");
        }

        [Test]
        public void History_TrimsOldestAtCapacity_AndSeedReplayKeepsOriginal()
        {
            var profile = new ProgressProfile();
            for (int i = 0; i < 21; i++)
            {
                Assert.That(MetaRules.AddHistory(profile, new RunHistoryEntry
                {
                    RunId = "fj-" + i, Outcome = "Death", CharacterId = "knight", Layer = 1, TotalLayers = 5,
                    RoomsReached = i, Seed = (ulong)(1000 + i), Version = "v-test",
                }), Is.True);
            }

            Assert.That(profile.History, Has.Count.EqualTo(20), "明示容量 20");
            Assert.That(profile.History[0].RunId, Is.EqualTo("fj-20"), "最新在最前");
            Assert.That(profile.History.Any(e => e.RunId == "fj-0"), Is.False, "超限移出最早");
            Assert.That(profile.History[profile.History.Count - 1].RunId, Is.EqualTo("fj-1"));

            // 同种子重开产生新局号的新历史条目，原记录保留。
            Assert.That(MetaRules.AddHistory(profile, new RunHistoryEntry
            {
                RunId = "fj-replay", Outcome = "Death", CharacterId = "knight", Layer = 1, TotalLayers = 5,
                RoomsReached = 2, Seed = profile.History[0].Seed, Version = "v-test",
            }), Is.True);
            Assert.That(profile.History.Select(e => e.Seed).Count(s => s == 1020UL), Is.EqualTo(2), "种子重开不覆盖原历史");

            var duplicate = MetaRules.AddHistory(profile, new RunHistoryEntry { RunId = "fj-replay", Seed = 5UL });
            Assert.That(duplicate, Is.False, "同一局号不重复进历史");
        }


        private static StoryCatalog LoadStoryCatalog()
        {
            return StoryCatalog.Load(new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Data")), "zh-Hans");
        }

        private static RunResult JourneyResult(bool victory)
        {
            var content = MainContent();
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("story-result", 100f));
            RunState run = RunState.StartJourney(content, 7UL, build);
            int guard = 0;
            while (!run.IsEnded && guard++ < 200)
            {
                if (run.Phase == RunPhase.InRoom)
                {
                    bool finalBoss = run.CurrentRoom.Layer == run.TotalLayers && run.CurrentRoom.Function == RoomFunction.Boss;
                    if (finalBoss)
                    {
                        if (victory) run.CompleteRoom();
                        else run.PlayerDied();
                        break;
                    }
                    run.CompleteRoom();
                    continue;
                }
                if (run.Phase == RunPhase.RoomCleared)
                {
                    run.EnterDoor(0);
                    continue;
                }
                Assert.Fail("意外的局阶段: " + run.Phase);
            }
            Assert.That(run.IsEnded, Is.True);
            return run.Result;
        }

        private static string FullJourneyStory(StoryCatalog catalog, bool victory, bool dismissAll)
        {
            var journal = new StoryJournal(catalog);
            journal.BeginRun(StoryRunMode.FullJourney, 5UL);
            journal.Dismiss("open");
            for (int layer = 1; layer <= 5; layer++)
            {
                journal.Observe(new StorySnapshot(layer, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared));
                journal.Observe(new StorySnapshot(layer, 7, StoryRoomKind.Rest, "world.pastoral", StoryObservation.Cleared));
                journal.Observe(new StorySnapshot(layer, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Entered));
                if (layer < 5)
                    journal.Observe(new StorySnapshot(layer, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Cleared));
                else if (victory)
                    journal.Observe(new StorySnapshot(layer, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Victory));
                else
                    journal.Observe(new StorySnapshot(layer, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Defeat));
            }
            if (dismissAll)
                while (journal.Pending.Count > 0) journal.Dismiss(journal.Pending[0].Id);
            return journal.ExportState();
        }

        [Test]
        public void Story_RiftDefeatSettlesOnce_KeepsClues_NoVictoryReward_AndLegacyStoryStateMigrates()
        {
            var catalog = LoadStoryCatalog();
            string defeatStory = FullJourneyStory(catalog, victory: false, dismissAll: true);
            Assert.That(defeatStory, Does.Not.Contain("story.ending."));
            Assert.That(defeatStory, Does.Contain("story.clue.cost"));

            // 旧档 v1 叙事能通过当前目录校验并打开；读取不改写。
            string legacyStory = "{\"version\":1,\"attempts\":1,\"lastResult\":1,\"lastReachedLayer\":1," +
                "\"seenKeys\":[\"story.open.first\",\"story.clue.crack\",\"story.prototype.return\"],\"run\":{\"mode\":0," +
                "\"seed\":9,\"attempt\":1,\"openingKey\":\"story.open.first\",\"triggered\":[\"open\"],\"pending\":[]," +
                "\"witnesses\":[],\"sawInk\":false,\"ended\":true,\"result\":1,\"campEmitted\":false}}";
            string legacyPayload = new JObject
            {
                ["schema"] = 2,
                ["profile"] = new JObject { ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = legacyStory },
                ["checkpoint"] = JValue.CreateNull(),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath, Envelope(legacyPayload), Utf8);
            byte[] before = File.ReadAllBytes(ProgressPath);
            var legacy = new CrossingProgress(ProgressPath, MainContent(), catalog);
            Assert.That(legacy.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready), "v1 叙事旧档应可打开");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(ProgressPath), "启动读取不应改写旧档");
            var migrated = new StoryJournal(catalog);
            migrated.ImportState(legacy.Document.Profile.StoryState);
            Assert.That(JObject.Parse(migrated.ExportState())["version"].Value<int>(), Is.EqualTo(2), "旧剧情读到后升级为 v2");

            // 裂源战败：进入失败结算、保留线索，不授予通关里程碑或首次通关解锁。
            var progress = new CrossingProgress(ProgressPath, MainContent(), catalog);
            Assert.That(progress.Open().Status, Is.EqualTo(Shards.Game.Progress.ProgressStatus.Ready));
            var defeatResult = JourneyResult(false);
            Assert.That(defeatResult.Outcome, Is.EqualTo(RunOutcome.Death));
            Assert.That(defeatResult.Layer, Is.EqualTo(5));
            var first = progress.Settle("fj-rift-death", defeatResult, "knight", "v-test", defeatStory);
            Assert.That(first.Completed, Is.True);
            var profile = progress.Document.Profile;
            Assert.That(profile.SettledRuns.Count(id => id == "fj-rift-death"), Is.EqualTo(1));
            Assert.That(profile.Milestones, Does.Not.Contain("clear.victory"), "战败不授予通关标志");
            Assert.That(MetaRules.IsUnlocked(profile, "unlock.character.cloak-woman"), Is.False, "战败不授予通关解锁");
            Assert.That(profile.History.Count(entry => entry.Outcome == "Death"), Is.EqualTo(1));
            Assert.That(JObject.Parse(profile.StoryState)["run"]["result"].Value<int>(), Is.EqualTo((int)StoryRunResult.Failed), "叙事结果保持 Failed");
            Assert.That((string)profile.StoryState, Does.Not.Contain("story.ending."));
            Assert.That((string)profile.StoryState, Does.Contain("story.clue.cost"), "保留已见线索");

            int coinsAfterDefeat = profile.GrowthCoins;
            var repeatDefeat = progress.Settle("fj-rift-death", defeatResult, "knight", "v-test", defeatStory);
            Assert.That(repeatDefeat.AlreadySettled, Is.True);
            Assert.That(progress.Document.Profile.GrowthCoins, Is.EqualTo(coinsAfterDefeat), "同一局重复结算不重复入账");
            Assert.That(progress.Document.Profile.History.Count, Is.EqualTo(1));

            // 终战胜利：结局与结算只入账一次；跳过/继续结局只更新叙事状态，不再发币或追加历史。
            string victoryStory = FullJourneyStory(catalog, victory: true, dismissAll: false);
            var winResult = JourneyResult(true);
            Assert.That(winResult.Outcome, Is.EqualTo(RunOutcome.Victory));
            Assert.That(winResult.Layer, Is.EqualTo(5));
            var win = progress.Settle("fj-rift-win", winResult, "knight", "v-test", victoryStory);
            Assert.That(win.Completed, Is.True);
            profile = progress.Document.Profile;
            int coinsAfterWin = profile.GrowthCoins;
            Assert.That(profile.SettledRuns.Count(id => id == "fj-rift-win"), Is.EqualTo(1));
            Assert.That(profile.Milestones.Count(m => m == "clear.victory"), Is.EqualTo(1));
            Assert.That(profile.Unlocks.Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1));
            Assert.That(profile.History.Count(entry => entry.Outcome == "Victory"), Is.EqualTo(1));
            Assert.That(JObject.Parse(profile.StoryState)["seenKeys"].Select(t => (string)t), Does.Contain("story.ending.road"));

            string skippedStory = FullJourneyStory(catalog, victory: true, dismissAll: true);
            var again = progress.Settle("fj-rift-win", winResult, "knight", "v-test", skippedStory);
            Assert.That(again.AlreadySettled, Is.True);
            Assert.That(progress.Document.Profile.GrowthCoins, Is.EqualTo(coinsAfterWin), "跳过结局后重看/继续不重复发币");
            Assert.That(progress.Document.Profile.History.Count(entry => entry.Outcome == "Victory"), Is.EqualTo(1));
            Assert.That(progress.Document.Profile.Milestones.Count(m => m == "clear.victory"), Is.EqualTo(1));
            Assert.That(progress.Document.Profile.Unlocks.Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1));
            Assert.That(progress.Document.Profile.StoryState, Is.EqualTo(skippedStory), "跳过只更新叙事排队，不入账");
        }

        [Test]
        public void TradeC01_FiveGoodsOnAllLayers_EventsHaveTwoPaidOptionsAndFreeLeave_CoinsResetPerRun()
        {
            var content = MainContent();
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("trade-test", 100f));
            for (int layer = 1; layer <= 5; layer++)
            {
                var market = new RunMarket(build, () => true, _ => true, null);
                var visit = market.Open("L" + layer + "-r1-d0", TradeSite.Market, layer);
                Assert.That(visit, Is.Not.Null);
                Assert.That(visit.Lines.Select(l => l.Kind), Is.EquivalentTo(new[]
                {
                    Goods.Heal, Goods.Mod, Goods.Reroll, Goods.Relic, Goods.Weapon,
                }), "第 " + layer + " 层五种商品都可用");
                Assert.That(visit.Lines.All(l => l.Price > 0 && !string.IsNullOrEmpty(l.NameKey) && (l.Item != null || !string.IsNullOrEmpty(l.DescKey))), Is.True,
                    "每种商品标明成本与收益说明");
                visit.Leave();
                market.EndRun();
            }

            for (int layer = 1; layer <= 5; layer++)
            {
                var market = new RunMarket(build, () => true, _ => true, null);
                Assert.That(market.Coins, Is.Zero, "新局局内币从 0 开始");
                Assert.That(market.Rerolls, Is.Zero);
                market.Credit("test", 20);
                var stall = market.Open("L" + layer + "-r5-d1", TradeSite.InkStall, layer);
                Assert.That(stall, Is.Not.Null, "第 " + layer + " 层事件可用");
                var paid = stall.Lines.Where(l => l.Price > 0).ToList();
                Assert.That(paid.Count, Is.GreaterThanOrEqualTo(2), "事件至少两种有成本与收益的参与选项");
                Assert.That(paid.All(l => !string.IsNullOrEmpty(l.NameKey) && !string.IsNullOrEmpty(l.DescKey)), Is.True);
                Assert.That(stall.Coins, Is.EqualTo(20));
                stall.Leave();
                Assert.That(market.Coins, Is.EqualTo(20), "无代价离开不扣币");
                market.EndRun();
                Assert.That(market.Coins, Is.Zero, "局终局内币清零");
            }
        }
    }
}
