using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Game.Characters;
using Shards.Game.Save;

namespace Shards.Game.Progress
{
    /// <summary>
    /// 局外结算、解锁、永久天赋、图鉴与历史的纯规则(C02/C03/C04/D05/J06)。
    /// 不读写文件、不碰场景;持久化由 CrossingProgress 负责。
    /// </summary>
    public static class MetaRules
    {
        /// <summary>最近局历史的容量,界面需明示。</summary>
        public const int HistoryCapacity = 20;

        /// <summary>直接伤害与生命增幅合计上限(百分比)。</summary>
        public const int MaxDirectAmplificationPercent = 20;

        /// <summary>未指定版本号时的默认版本文字。</summary>
        public const string DefaultVersion = "1.0.0";

        // 局外成长币的四类来源(C02),数值集中在这里便于 WP-22 调整。
        public const int LayerCoins = 10;
        public const int RoomCoins = 2;
        public const int EliteCoins = 15;
        public const int BossCoins = 25;
        public const int HardRoomCoins = 12;

        /// <summary>到达第 2 层起点的里程碑键(仅五层完整旅程授予)。</summary>
        public const string MilestoneLayerTwo = "reach.layer2";

        /// <summary>首次通关五层完整旅程的里程碑键(J06)。</summary>
        public const string MilestoneVictory = "clear.victory";

        /// <summary>首次通关一次性解锁的内容(之后重复胜利不重复发放;也可用成长币独立解锁,条件与货币两路可达)。</summary>
        public const string FirstClearUnlockId = "unlock.character.cloak-woman";

        /// <summary>浮世绘的解锁键;与 run.json worldEligibility.unlockKey 一致。</summary>
        public const string UkiyoUnlockId = "unlock.world.ukiyo";

        /// <summary>D01 首发六世界(图鉴完成率只统计这六个;储备世界不占完成率)。</summary>
        public static readonly string[] ReleaseWorlds =
        {
            "world.pastoral", "world.ink", "world.papercut", "world.stainedglass", "world.pixel", "world.ukiyo",
        };

        private static readonly Dictionary<string, int> UnlockCosts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "unlock.weapon.rapier", 40 },
            { "unlock.weapon.hand_cannon", 60 },
            { "unlock.mod.overload", 30 },
            { "unlock.mod.executioner", 30 },
            { "unlock.mod.septic_burst", 50 },
            { "unlock.mod.arc_wave", 60 },
            { "unlock.mod.shockwave_edge", 60 },
            { "unlock.relic.frost_shield", 50 },
            { "unlock.boon.skill_cooldown", 40 },
            { "unlock.boon.crit_weakpoint", 60 },
            { "unlock.boon.evade_crit", 50 },
            { "unlock.boon.weapon_skill_reset", 60 },
            { "unlock.boon.status_potency", 60 },
            { "unlock.skill.ward", 50 },
            { "unlock.skill.flame_wave", 40 },
            { "unlock.skill.frost_nova", 50 },
            { "unlock.skill.arcane_orb", 60 },
            { "unlock.skill.thunderbolt", 70 },
            { "unlock.character.cloak-woman", 80 },
            { "unlock.character.lampkeeper", 120 },
            { UkiyoUnlockId, 0 },
        };

        /// <summary>新档尚未开放的条目;其余内容默认开放(新档只开放部分,C03)。</summary>
        public static readonly HashSet<string> DefaultLocked = new HashSet<string>(UnlockCosts.Keys, StringComparer.Ordinal);

        /// <summary>永久天赋列表:不超过 12 项,各有等级上限;直接伤害与生命合计上限 20%。</summary>
        public static readonly IReadOnlyList<TalentDef> Talents = new List<TalentDef>
        {
            new TalentDef { Id = "talent.edge", NameKey = "meta.talent.edge.name", DescKey = "meta.talent.edge.desc",
                MaxLevel = 2, Costs = new[] { 25, 40 }, Effect = TalentEffect.DirectDamage, PerLevel = 5 },
            new TalentDef { Id = "talent.vigor", NameKey = "meta.talent.vigor.name", DescKey = "meta.talent.vigor.desc",
                MaxLevel = 2, Costs = new[] { 25, 40 }, Effect = TalentEffect.MaxHealth, PerLevel = 5 },
            new TalentDef { Id = "talent.fleet", NameKey = "meta.talent.fleet.name", DescKey = "meta.talent.fleet.desc",
                MaxLevel = 2, Costs = new[] { 20, 30 }, Effect = TalentEffect.MoveSpeed, PerLevel = 3 },
            new TalentDef { Id = "talent.guard", NameKey = "meta.talent.guard.name", DescKey = "meta.talent.guard.desc",
                MaxLevel = 2, Costs = new[] { 20, 30 }, Effect = TalentEffect.DamageTakenReduction, PerLevel = 2 },
            new TalentDef { Id = "talent.reroll", NameKey = "meta.talent.reroll.name", DescKey = "meta.talent.reroll.desc",
                MaxLevel = 1, Costs = new[] { 35 }, Effect = TalentEffect.StartingRerolls, PerLevel = 1 },
            new TalentDef { Id = "talent.purse", NameKey = "meta.talent.purse.name", DescKey = "meta.talent.purse.desc",
                MaxLevel = 2, Costs = new[] { 15, 25 }, Effect = TalentEffect.StartingCoins, PerLevel = 8 },
            new TalentDef { Id = "talent.revive", NameKey = "meta.talent.revive.name", DescKey = "meta.talent.revive.desc",
                MaxLevel = 1, Costs = new[] { 40 }, Effect = TalentEffect.Revive, PerLevel = 1 },
        };

        public static TalentDef FindTalent(string id)
        {
            for (int i = 0; i < Talents.Count; i++)
                if (string.Equals(Talents[i].Id, id, StringComparison.Ordinal)) return Talents[i];
            return null;
        }

        public static string UnlockIdFor(ContentDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return "unlock." + def.Id;
        }

        public static string UnlockIdForCharacter(string characterId) => "unlock.character." + characterId;

        /// <summary>这一条解锁是否已取得。未列入默认锁定表的条目视为新档即开放。</summary>
        public static bool IsUnlocked(ProgressProfile profile, string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return true;
            if (profile?.Unlocks != null && profile.Unlocks.Contains(unlockId)) return true;
            return !DefaultLocked.Contains(unlockId);
        }

        /// <summary>奖励池/交易候选用的过滤:被锁的武器、模组、遗物、加成、技能不进入池。</summary>
        public static bool IsItemUnlocked(ProgressProfile profile, ContentDef def)
        {
            if (def is WeaponDef || def is ModDef || def is RelicDef || def is BoonDef || def is SkillDef)
                return IsUnlocked(profile, UnlockIdFor(def));
            return true;
        }

        /// <summary>按 run.json 的 worldEligibility 计算本局应锁定的世界集合。</summary>
        public static List<string> LockedWorlds(ContentDatabase content, ProgressProfile profile)
        {
            var locked = new List<string>();
            if (content?.Run?.WorldEligibility == null) return locked;
            for (int i = 0; i < content.Run.WorldEligibility.Count; i++)
            {
                var entry = content.Run.WorldEligibility[i];
                if (entry == null || string.IsNullOrEmpty(entry.World)) continue;
                if (!IsUnlocked(profile, entry.UnlockKey) && !locked.Contains(entry.World)) locked.Add(entry.World);
            }

            return locked;
        }

        public static bool HasMilestone(ProgressProfile profile, string milestone) =>
            profile?.Milestones != null && profile.Milestones.Contains(milestone);

        public static bool RecordMilestone(ProgressProfile profile, string milestone)
        {
            if (profile == null || string.IsNullOrEmpty(milestone)) return false;
            if (profile.Milestones == null) profile.Milestones = new List<string>();
            if (profile.Milestones.Contains(milestone)) return false;
            profile.Milestones.Add(milestone);
            return true;
        }

        /// <summary>首次抵达第 2 层起点的里程碑;失败、放弃、保存退出均不撤销。</summary>
        public static bool RecordReachedLayer(ProgressProfile profile, int layer)
        {
            if (layer < 2) return false;
            return RecordMilestone(profile, MilestoneLayerTwo);
        }

        /// <summary>
        /// 首次通关(J06):记录 clear.victory 里程碑并一次性发放首次通关解锁。
        /// 返回 true 仅表示这是本档案的首次通关;重复胜利返回 false 且不会再发放解锁。
        /// </summary>
        public static bool GrantFirstClear(ProgressProfile profile)
        {
            if (profile == null) return false;
            bool first = RecordMilestone(profile, MilestoneVictory);
            if (profile.Unlocks == null) profile.Unlocks = new List<string>();
            if (first || !IsUnlocked(profile, FirstClearUnlockId))
            {
                if (!profile.Unlocks.Contains(FirstClearUnlockId)) profile.Unlocks.Add(FirstClearUnlockId);
            }

            return first;
        }

        public static bool IsConditionMet(ProgressProfile profile, string unlockId)
        {
            if (string.Equals(unlockId, UkiyoUnlockId, StringComparison.Ordinal))
                return HasMilestone(profile, MilestoneLayerTwo);
            return true;
        }

        public static int UnlockCost(string unlockId) =>
            unlockId != null && UnlockCosts.TryGetValue(unlockId, out int cost) ? cost : 0;

        /// <summary>可购买/可领取的解锁清单(只列默认锁定、可解锁的条目)。</summary>
        public static List<MetaUnlockDef> UnlockCatalog(ContentDatabase content)
        {
            var list = new List<MetaUnlockDef>();
            if (content == null) return list;
            void Add(UnlockKind kind, ContentDef def, string nameKey, string milestone = null)
            {
                if (def == null) return;
                string id = kind == UnlockKind.Character ? UnlockIdForCharacter(def.Id) : UnlockIdFor(def);
                if (!DefaultLocked.Contains(id)) return;
                list.Add(new MetaUnlockDef
                {
                    Id = id, Kind = kind, TargetId = def.Id, NameKey = nameKey, Cost = UnlockCost(id), RequiresMilestone = milestone,
                });
            }

            foreach (WeaponDef weapon in content.Weapons.Items) Add(UnlockKind.Weapon, weapon, weapon.NameKey);
            foreach (ModDef mod in content.Mods.Items) Add(UnlockKind.Mod, mod, mod.NameKey);
            foreach (RelicDef relic in content.Relics.Items) Add(UnlockKind.Relic, relic, relic.NameKey);
            foreach (BoonDef boon in content.Boons.Items) Add(UnlockKind.Boon, boon, boon.NameKey);
            foreach (SkillDef skill in content.Skills.Items) Add(UnlockKind.Skill, skill, skill.NameKey);
            if (content.Worlds.TryGet("world.ukiyo", out WorldDef ukiyo))
                Add(UnlockKind.World, ukiyo, ukiyo.NameKey, MilestoneLayerTwo);
            // 角色解锁(WP-13):凡在默认锁定表的角色都进目录;骑士是默认角色,不在表里。
            foreach (var character in PlayableCharacters.All)
            {
                string id = UnlockIdForCharacter(character.Id);
                if (!DefaultLocked.Contains(id)) continue;
                list.Add(new MetaUnlockDef
                {
                    Id = id, Kind = UnlockKind.Character, TargetId = character.Id, NameKey = character.NameKey, Cost = UnlockCost(id),
                });
            }

            return list;
        }

        public static MetaUnlockDef FindUnlock(ContentDatabase content, string unlockId)
        {
            foreach (var entry in UnlockCatalog(content))
                if (string.Equals(entry.Id, unlockId, StringComparison.Ordinal)) return entry;
            return null;
        }

        /// <summary>购买或领取一项解锁:重复购买、条件不足或余额不足都不扣费、不改档。</summary>
        public static UnlockPurchase TryUnlock(ProgressProfile profile, string unlockId, out int paid)
        {
            paid = 0;
            if (profile == null || string.IsNullOrEmpty(unlockId)) return UnlockPurchase.Invalid;
            if (!UnlockCosts.ContainsKey(unlockId) && !DefaultLocked.Contains(unlockId)) return UnlockPurchase.Invalid;
            if (IsUnlocked(profile, unlockId)) return UnlockPurchase.AlreadyOwned;
            if (!IsConditionMet(profile, unlockId)) return UnlockPurchase.Locked;
            int cost = UnlockCost(unlockId);
            if (cost > 0 && profile.GrowthCoins < cost) return UnlockPurchase.Short;
            profile.GrowthCoins -= cost;
            paid = cost;
            if (profile.Unlocks == null) profile.Unlocks = new List<string>();
            if (!profile.Unlocks.Contains(unlockId)) profile.Unlocks.Add(unlockId);
            return UnlockPurchase.Bought;
        }

        public static int TalentLevel(ProgressProfile profile, string talentId) =>
            profile?.Talents != null && profile.Talents.TryGetValue(talentId, out int level) ? level : 0;

        public static int TalentNextCost(ProgressProfile profile, string talentId)
        {
            TalentDef def = FindTalent(talentId);
            if (def == null) return -1;
            int level = TalentLevel(profile, talentId);
            if (level >= def.MaxLevel || def.Costs == null || level >= def.Costs.Length) return -1;
            return def.Costs[level];
        }

        /// <summary>升一级天赋:满级或余额不足不扣费。</summary>
        public static TalentPurchase TryUpgradeTalent(ProgressProfile profile, string talentId, out int paid)
        {
            paid = 0;
            TalentDef def = FindTalent(talentId);
            if (profile == null || def == null) return TalentPurchase.Invalid;
            int level = TalentLevel(profile, talentId);
            if (level >= def.MaxLevel) return TalentPurchase.Maxed;
            int cost = TalentNextCost(profile, talentId);
            if (cost < 0) return TalentPurchase.Maxed;
            if (profile.GrowthCoins < cost) return TalentPurchase.Short;
            profile.GrowthCoins -= cost;
            paid = cost;
            if (profile.Talents == null) profile.Talents = new Dictionary<string, int>(StringComparer.Ordinal);
            profile.Talents[talentId] = level + 1;
            return TalentPurchase.Bought;
        }

        /// <summary>汇总已购天赋的运行期效果(等级超上限按上限截断)。</summary>
        public static TalentEffects TalentEffectsFor(ProgressProfile profile)
        {
            var effects = new TalentEffects();
            for (int i = 0; i < Talents.Count; i++)
            {
                TalentDef def = Talents[i];
                int level = Math.Min(Math.Max(0, TalentLevel(profile, def.Id)), def.MaxLevel);
                if (level <= 0) continue;
                int amount = level * def.PerLevel;
                switch (def.Effect)
                {
                    case TalentEffect.DirectDamage: effects.DirectDamagePercent += amount; break;
                    case TalentEffect.MaxHealth: effects.MaxHealthPercent += amount; break;
                    case TalentEffect.MoveSpeed: effects.MoveSpeedPercent += amount; break;
                    case TalentEffect.DamageTakenReduction: effects.DamageTakenReductionPercent += amount; break;
                    case TalentEffect.StartingRerolls: effects.StartingRerolls += amount; break;
                    case TalentEffect.StartingCoins: effects.StartingCoins += amount; break;
                    case TalentEffect.Revive: effects.ReviveCharges += amount; break;
                }
            }

            return effects;
        }

        /// <summary>把天赋的永久增幅加到角色属性上;返回生命上限的增量供调用方补足当前生命。</summary>
        public static float ApplyTalentModifiers(CombatUnit player, TalentEffects effects, object source)
        {
            if (player == null) return 0f;
            if (source == null) source = typeof(MetaRules);
            float beforeMaxHealth = player.MaxHealth;
            if (effects.DirectDamagePercent > 0)
                player.Stats.Add(StatIds.DamageDealt, ModifierKind.Multiply, 1f + effects.DirectDamagePercent / 100f, source);
            if (effects.MaxHealthPercent > 0)
                player.Stats.Add(StatIds.MaxHealth, ModifierKind.Multiply, 1f + effects.MaxHealthPercent / 100f, source);
            if (effects.MoveSpeedPercent > 0)
                player.Stats.Add(StatIds.MoveSpeed, ModifierKind.Multiply, 1f + effects.MoveSpeedPercent / 100f, source);
            if (effects.DamageTakenReductionPercent > 0)
                player.Stats.Add(StatIds.DamageTaken, ModifierKind.Multiply, 1f - effects.DamageTakenReductionPercent / 100f, source);
            return Math.Max(0f, player.MaxHealth - beforeMaxHealth);
        }

        /// <summary>按 C02 结算来源口算:到达层、到达房、精英、首领、高难房;主动放弃不发成长币(D06)。</summary>
        public static SettlementBreakdown EvaluateSettlement(RunOutcome outcome, int layer, int roomsReached, int elitesCleared,
            int bossesCleared, int hardRoomsEntered)
        {
            var breakdown = new SettlementBreakdown
            {
                Outcome = outcome, Layer = Math.Max(0, layer), RoomsReached = Math.Max(0, roomsReached),
                ElitesCleared = Math.Max(0, elitesCleared), BossesCleared = Math.Max(0, bossesCleared),
                HardRoomsEntered = Math.Max(0, hardRoomsEntered),
            };
            if (outcome == RunOutcome.Abandoned) return breakdown;
            breakdown.LayerCoins = breakdown.Layer * LayerCoins;
            breakdown.RoomCoins = breakdown.RoomsReached * RoomCoins;
            breakdown.EliteCoins = breakdown.ElitesCleared * EliteCoins;
            breakdown.BossCoins = breakdown.BossesCleared * BossCoins;
            breakdown.HardCoins = breakdown.HardRoomsEntered * HardRoomCoins;
            return breakdown;
        }

        public static SettlementBreakdown EvaluateSettlement(RunResult result)
        {
            if (result == null) return new SettlementBreakdown();
            return EvaluateSettlement(result.Outcome, result.Layer, result.RoomsReached, result.ElitesCleared,
                result.BossesCleared, result.HardRoomsEntered);
        }

        public static HistoryBuild BuildHistory(RunResult result)
        {
            var build = new HistoryBuild();
            if (result == null) return build;
            if (result.Weapons != null)
                foreach (var weapon in result.Weapons)
                {
                    var mods = new List<string>();
                    if (weapon.Mods != null) foreach (var mod in weapon.Mods) mods.Add(mod.Id);
                    build.Weapons.Add(new HistoryWeapon { Id = weapon.Def.Id, Quality = weapon.Quality.ToString(), Mods = mods });
                }
            if (result.ReserveMods != null) foreach (var mod in result.ReserveMods) build.ReserveMods.Add(mod.Id);
            if (result.Relics != null) foreach (var relic in result.Relics) build.Relics.Add(relic.Id);
            if (result.Boons != null) foreach (var boon in result.Boons) build.Boons.Add(new HistoryBoon { Id = boon.Def.Id, Level = boon.Level });
            if (result.Skills != null) foreach (var skill in result.Skills) build.Skills.Add(skill.Id);
            if (result.Resonances != null)
                foreach (var resonance in result.Resonances)
                    build.Resonances.Add(new HistoryResonance { Tag = resonance.Tag.Id, Tier = resonance.Tier, Count = resonance.Count });
            return build;
        }

        public static HistoryBuild BuildHistory(CrossingCheckpoint checkpoint)
        {
            var build = new HistoryBuild();
            var snapshot = checkpoint?.Build;
            if (snapshot == null) return build;
            if (snapshot.Weapons != null)
                foreach (var weapon in snapshot.Weapons)
                {
                    if (weapon == null) continue;
                    build.Weapons.Add(new HistoryWeapon { Id = weapon.DefId, Quality = weapon.Quality.ToString(),
                        Mods = weapon.Mods == null ? new List<string>() : new List<string>(weapon.Mods) });
                }
            if (snapshot.ModReserve != null) build.ReserveMods.AddRange(snapshot.ModReserve);
            if (snapshot.Relics != null) build.Relics.AddRange(snapshot.Relics);
            if (snapshot.Boons != null)
                foreach (var boon in snapshot.Boons)
                    if (boon != null) build.Boons.Add(new HistoryBoon { Id = boon.DefId, Level = boon.Level });
            if (snapshot.Skills != null)
                foreach (var skill in snapshot.Skills)
                    if (skill != null) build.Skills.Add(skill.DefId);
            return build;
        }

        public static RunHistoryEntry BuildHistoryEntry(RunResult result, string runId, string characterId, string version)
        {
            if (result == null) return null;
            return new RunHistoryEntry
            {
                RunId = runId, Outcome = result.Outcome.ToString(), CharacterId = characterId,
                Layer = result.Layer, TotalLayers = result.TotalLayers, RoomsReached = result.RoomsReached,
                RoomsCleared = result.RoomsCleared, ElapsedSeconds = result.ElapsedSeconds, Kills = result.Kills,
                FixedDifficulty = result.FixedDifficulty, Version = string.IsNullOrEmpty(version) ? DefaultVersion : version,
                Seed = result.Seed, Build = BuildHistory(result),
            };
        }

        public static RunHistoryEntry BuildHistoryEntry(CrossingCheckpoint checkpoint, string runId, string characterId, string version)
        {
            if (checkpoint == null) return null;
            int layer = 1;
            if (checkpoint.History != null && checkpoint.History.Count > 0)
            {
                layer = checkpoint.History[checkpoint.History.Count - 1].Layer;
            }

            return new RunHistoryEntry
            {
                RunId = string.IsNullOrEmpty(runId) ? checkpoint.RunId : runId, Outcome = RunOutcome.Abandoned.ToString(),
                CharacterId = characterId, Layer = layer, TotalLayers = checkpoint.IsCrossing ? 2 : 5,
                RoomsReached = checkpoint.History == null ? 0 : Math.Max(0, checkpoint.History.Count - 1),
                RoomsCleared = checkpoint.RoomsCleared, ElapsedSeconds = checkpoint.ElapsedSeconds, Kills = checkpoint.Kills,
                FixedDifficulty = checkpoint.FixedDifficulty, Version = string.IsNullOrEmpty(version) ? DefaultVersion : version,
                Seed = checkpoint.Seed, Build = BuildHistory(checkpoint),
            };
        }

        /// <summary>把一条历史放进最近列表:同局号不重复;超容量移除最早(C04)。</summary>
        public static bool AddHistory(ProgressProfile profile, RunHistoryEntry entry)
        {
            if (profile == null || entry == null) return false;
            if (profile.History == null) profile.History = new List<RunHistoryEntry>();
            for (int i = 0; i < profile.History.Count; i++)
                if (string.Equals(profile.History[i]?.RunId, entry.RunId, StringComparison.Ordinal)) return false;
            profile.History.Insert(0, CloneHistory(entry));
            while (profile.History.Count > HistoryCapacity) profile.History.RemoveAt(profile.History.Count - 1);
            return true;
        }

        public static RunHistoryEntry CloneHistory(RunHistoryEntry entry)
        {
            if (entry == null) return null;
            return Newtonsoft.Json.Linq.JToken.FromObject(entry).ToObject<RunHistoryEntry>();
        }

        // ---- 图鉴 ----

        public static bool RecordSeen(ProgressProfile profile, string id)
        {
            if (profile == null || string.IsNullOrEmpty(id)) return false;
            if (profile.CodexSeen == null) profile.CodexSeen = new List<string>();
            if (profile.CodexSeen.Contains(id)) return false;
            profile.CodexSeen.Add(id);
            return true;
        }

        /// <summary>记一条“发现”:未知→初见→发现只计一次。</summary>
        public static bool RecordDiscovered(ProgressProfile profile, string id)
        {
            if (profile == null || string.IsNullOrEmpty(id)) return false;
            RecordSeen(profile, id);
            if (profile.CodexDiscovered == null) profile.CodexDiscovered = new List<string>();
            if (profile.CodexDiscovered.Contains(id)) return false;
            profile.CodexDiscovered.Add(id);
            return true;
        }

        /// <summary>指定组合首次达成:登记到图鉴并记为发现(供候选提示恢复)。</summary>
        public static bool RecordCombination(ProgressProfile profile, string combinationId)
        {
            if (profile == null || string.IsNullOrEmpty(combinationId)) return false;
            if (profile.CodexCombinations == null) profile.CodexCombinations = new List<string>();
            bool added = !profile.CodexCombinations.Contains(combinationId);
            if (added) profile.CodexCombinations.Add(combinationId);
            RecordDiscovered(profile, combinationId);
            return added;
        }

        private static readonly HashSet<string> ReleaseWorldSet = new HashSet<string>(ReleaseWorlds, StringComparer.Ordinal);

        /// <summary>发行内容清单内的图鉴:首发 6 世界及其可用内容;储备世界中独占的敌人不占完成率。</summary>
        public static CodexSummary BuildCodex(ContentDatabase content, ProgressProfile profile)
        {
            var summary = new CodexSummary();
            if (content == null) return summary;
            var seen = new HashSet<string>(profile?.CodexSeen ?? new List<string>(), StringComparer.Ordinal);
            var discovered = new HashSet<string>(profile?.CodexDiscovered ?? new List<string>(), StringComparer.Ordinal);

            CodexState State(string id) => discovered.Contains(id) ? CodexState.Discovered
                : seen.Contains(id) ? CodexState.Seen : CodexState.Unknown;

            CodexCategory Category(string key, string titleKey, IEnumerable<KeyValuePair<string, string>> entries)
            {
                var category = new CodexCategory { Key = key, TitleKey = titleKey };
                foreach (var pair in entries)
                {
                    CodexState state = State(pair.Key);
                    category.Entries.Add(new CodexEntry { Id = pair.Key, NameKey = pair.Value, State = state });
                    if (state == CodexState.Discovered) category.DiscoveredCount++;
                    else if (state == CodexState.Seen) category.SeenCount++;
                    else category.UnknownCount++;
                }

                summary.Categories.Add(category);
                summary.Total += category.Total;
                summary.SeenCount += category.SeenCount;
                summary.DiscoveredCount += category.DiscoveredCount;
                return category;
            }

            Category("characters", "meta.codex.characters", PlayableCharacters.All.Select(c =>
                new KeyValuePair<string, string>("character." + c.Id, c.NameKey)));
            Category("weapons", "meta.codex.weapons", content.Weapons.Items.Select(w =>
                new KeyValuePair<string, string>(w.Id, w.NameKey)));
            Category("mods", "meta.codex.mods", content.Mods.Items.Select(m =>
                new KeyValuePair<string, string>(m.Id, m.NameKey)));
            Category("relics", "meta.codex.relics", content.Relics.Items.Select(r =>
                new KeyValuePair<string, string>(r.Id, r.NameKey)));
            Category("boons", "meta.codex.boons", content.Boons.Items.Select(b =>
                new KeyValuePair<string, string>(b.Id, b.NameKey)));
            Category("skills", "meta.codex.skills", content.Skills.Items.Select(s =>
                new KeyValuePair<string, string>(s.Id, s.NameKey)));
            Category("enemies", "meta.codex.enemies", content.Enemies.Items
                .Where(e => IsReleaseEnemy(e, content))
                .Select(e => new KeyValuePair<string, string>(e.Id, e.NameKey)));
            Category("worlds", "meta.codex.worlds", content.Worlds.Items
                .Where(w => ReleaseWorldSet.Contains(w.Id))
                .Select(w => new KeyValuePair<string, string>(w.Id, w.NameKey)));
            Category("combinations", "meta.codex.combinations", content.Combinations.Items.Select(c =>
                new KeyValuePair<string, string>(c.Id, c.NameKey)));
            return summary;
        }

        private static bool IsReleaseEnemy(EnemyDef def, ContentDatabase content)
        {
            if (def == null) return false;
            if (def.Worlds == null || def.Worlds.Count == 0) return true;
            for (int i = 0; i < def.Worlds.Count; i++)
            {
                string world = def.Worlds[i];
                if (ReleaseWorldSet.Contains(world) && content.Worlds.Contains(world)) return true;
            }

            return false;
        }

        // ---- 待处理结算与档案复制 ----

        /// <summary>构造一笔待处理结算:包含来源总额、历史摘要,以及当前档案新增的图鉴/里程碑增量。</summary>
        public static PendingSettlement BuildPendingSettlement(ProgressProfile profile, string runId, RunResult result,
            string characterId, string version)
        {
            SettlementBreakdown breakdown = EvaluateSettlement(result);
            return new PendingSettlement
            {
                RunId = runId, Outcome = result?.Outcome.ToString() ?? RunOutcome.None.ToString(), Coins = breakdown.Total,
                History = BuildHistoryEntry(result, runId, characterId, version),
                Seen = profile?.CodexSeen == null ? new List<string>() : new List<string>(profile.CodexSeen),
                Discovered = profile?.CodexDiscovered == null ? new List<string>() : new List<string>(profile.CodexDiscovered),
                Combinations = profile?.CodexCombinations == null ? new List<string>() : new List<string>(profile.CodexCombinations),
                Milestones = profile?.Milestones == null ? new List<string>() : new List<string>(profile.Milestones),
            };
        }

        /// <summary>把待处理结算幂等入账:余额、历史、图鉴、里程碑与唯一结算记录一次到位。</summary>
        public static void ApplyPendingSettlement(ProgressProfile profile, PendingSettlement pending)
        {
            if (profile == null || pending == null) return;
            if (profile.SettledRuns == null) profile.SettledRuns = new List<string>();
            bool already = !string.IsNullOrEmpty(pending.RunId) && profile.SettledRuns.Contains(pending.RunId);
            if (!already)
            {
                if (!string.IsNullOrEmpty(pending.RunId)) profile.SettledRuns.Add(pending.RunId);
                profile.GrowthCoins += Math.Max(0, pending.Coins);
                if (!string.IsNullOrEmpty(pending.Outcome)) profile.LastOutcome = pending.Outcome;
                AddHistory(profile, pending.History);
                if (pending.Seen != null)
                    foreach (var id in pending.Seen) RecordSeen(profile, id);
                if (pending.Discovered != null)
                    foreach (var id in pending.Discovered) RecordDiscovered(profile, id);
                if (pending.Combinations != null)
                    foreach (var id in pending.Combinations) RecordCombination(profile, id);
                if (pending.Milestones != null)
                    foreach (var milestone in pending.Milestones) RecordMilestone(profile, milestone);
                if (string.Equals(pending.Outcome, RunOutcome.Victory.ToString(), StringComparison.Ordinal))
                    GrantFirstClear(profile);
            }
            profile.PendingSettlement = null;
        }

        /// <summary>深拷贝档案;所有列表/字典/历史都是独立实例。</summary>
        public static ProgressProfile CloneProfile(ProgressProfile source)
        {
            if (source == null) return new ProgressProfile();
            var clone = new ProgressProfile
            {
                SettledRuns = source.SettledRuns == null ? new List<string>() : new List<string>(source.SettledRuns),
                LastOutcome = source.LastOutcome,
                StoryState = source.StoryState,
                GrowthCoins = source.GrowthCoins,
                Unlocks = source.Unlocks == null ? new List<string>() : new List<string>(source.Unlocks),
                Milestones = source.Milestones == null ? new List<string>() : new List<string>(source.Milestones),
                Talents = source.Talents == null ? new Dictionary<string, int>(StringComparer.Ordinal)
                    : new Dictionary<string, int>(source.Talents, StringComparer.Ordinal),
                CodexSeen = source.CodexSeen == null ? new List<string>() : new List<string>(source.CodexSeen),
                CodexDiscovered = source.CodexDiscovered == null ? new List<string>() : new List<string>(source.CodexDiscovered),
                CodexCombinations = source.CodexCombinations == null ? new List<string>() : new List<string>(source.CodexCombinations),
                History = new List<RunHistoryEntry>(),
                PendingSettlement = source.PendingSettlement == null ? null
                    : Newtonsoft.Json.Linq.JToken.FromObject(source.PendingSettlement).ToObject<PendingSettlement>(),
            };
            if (source.History != null)
                foreach (var entry in source.History) clone.History.Add(CloneHistory(entry));
            return clone;
        }

        /// <summary>把存档里的待处理结算应用到新档案副本(用于打开时自动完成)。</summary>
        public static ProgressProfile ApplyPending(ProgressProfile source)
        {
            ProgressProfile next = CloneProfile(source);
            if (next.PendingSettlement != null) ApplyPendingSettlement(next, next.PendingSettlement);
            return next;
        }
    }
}
