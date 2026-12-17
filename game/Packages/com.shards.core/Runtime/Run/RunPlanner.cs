using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;

namespace Shards.Core.Run
{
    /// <summary>
    /// 局编排器(D13):生成起始房间和每一次提供的门,每扇门携带一份已经定稿的 <see cref="RoomPlan"/>。
    /// <para>
    /// 一层的编排:起始房间 → N 个战斗类房间 → 休整 → Boss(N 来自 run.json)。
    /// 起始房间、最后一个战斗类房间、休整房间之后各只有一扇门;其间的每个选择点提供 2 到 3 扇门:
    /// </para>
    /// <list type="bullet">
    /// <item>各扇门的奖励类别互不相同;至少有一扇是普通的战斗门。</item>
    /// <item>尽量通向不同的房间类别;同一个视角档位不会连续出现超过上限(存在其他可用档位时)。</item>
    /// <item>模板不与玩家刚经过的房间重复(该类别只有一个模板时除外)。</item>
    /// <item>每层至少提供一次精英门:到最后一个选择点还没出现过,就必定出现一扇。</item>
    /// <item>战力高于下一个位置的预期战力时,按概率额外出现一扇高难门,领先越多概率越高;
    /// 高难门占用最少门数之外的名额,所以同时总有普通门。</item>
    /// <item>敌人编组按生成门时的战力定稿,写进门携带的计划。</item>
    /// </list>
    /// 全部随机来自按"用途 + 房间位置 + 门的序号"派生的子流:门的构成用 <see cref="SeedPurposes.Doors"/>,
    /// 模板用 <see cref="SeedPurposes.Template"/>,敌人编组用 <see cref="SeedPurposes.Enemies"/>。
    /// 所以结果只取决于种子、玩家走过的门和当时的构筑,与战斗内随机无关。
    /// </summary>
    public static class RunPlanner
    {
        private sealed class DoorDraft
        {
            public RoomFunction Function;
            public RewardCategory Reward;
            public HardRewardBonus Bonus;
        }

        /// <summary>某一层的起始房间。它是这一层的第 0 个位置,没有敌人也没有奖励。</summary>
        /// <param name="roomIndex">它是一局里的第几个房间(第一层的起始房间是 0)。</param>
        public static RoomPlan PlanStart(ContentDatabase content, RunRandom random, int layer, int roomIndex, float playerPower, IReadOnlyCollection<string> lockedWorlds = null)
        {
            RunConfig config = ConfigOf(content);
            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            LayerPlanDef layerDef = LayerOf(config, layer);
            Rng stream = random.CreateStream(SeedPurposes.Template, roomIndex, 0);
            List<RoomCategory> categories = CategoriesFor(content, layerDef, RoomFunction.Start, lockedWorlds);
            if (categories.Count == 0)
            {
                throw new InvalidOperationException("第 " + layer + " 层的房间类别里没有起始房间的模板。");
            }

            RoomCategory category = stream.Pick(categories);
            string template = stream.Pick(RoomTemplates.For(content, category, RoomFunction.Start)).Id;
            return new RoomPlan(layer, 0, roomIndex, 0, RoomFunction.Start, category, template, RewardCategory.None, HardRewardBonus.None,
                playerPower, 0f, null, random.DeriveSeed(SeedPurposes.Room, roomIndex, 0));
        }

        /// <summary>
        /// 生成从当前房间通向下一个房间的门。Boss 房间之后没有门(返回空列表)。
        /// </summary>
        /// <param name="content">已通过启动校验的内容数据。</param>
        /// <param name="random">这一局的随机源。</param>
        /// <param name="build">玩家的构筑:用来判断各奖励类别现在还有没有可发的物品。</param>
        /// <param name="context">生成门时的局面。</param>
        public static List<RoomPlan> PlanDoors(ContentDatabase content, RunRandom random, PlayerBuild build, DoorContext context)
        {
            RunConfig config = ConfigOf(content);
            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            RoomPlan current = context.Current;
            if (current == null)
            {
                throw new ArgumentException("生成门需要玩家所在的房间。", nameof(context));
            }

            if (!(context.PlayerPower >= 0f) || float.IsInfinity(context.PlayerPower))
            {
                throw new ArgumentOutOfRangeException(nameof(context), "战力评分不能为负,也不能是无穷大。");
            }

            LayerPlanDef layer = LayerOf(config, current.Layer);
            var doors = new List<RoomPlan>();
            if (current.Function == RoomFunction.Boss)
            {
                if (context.FullJourney && current.Layer < config.Layers.Count)
                {
                    doors.Add(PlanStart(content, random, current.Layer + 1, current.RoomIndex + 1, context.PlayerPower, context.LockedWorlds));
                }

                return doors;
            }

            int nextStep = current.Step + 1;
            Rng stream = random.CreateStream(SeedPurposes.Doors, current.RoomIndex, 0);
            List<DoorDraft> drafts;
            if (nextStep > layer.CombatRooms)
            {
                // 最后一个战斗类房间之后是休整,休整之后是 Boss:各只有一扇门。
                RoomFunction nextFunction = nextStep == layer.CombatRooms + 1 ? RoomFunction.Rest : RoomFunction.Boss;
                var gate = new DoorDraft { Function = nextFunction };
                if (nextFunction == RoomFunction.Boss && context.FullJourney && current.Layer < config.Layers.Count && layer.BossReward != null)
                {
                    gate.Reward = layer.BossReward.Category;
                    gate.Bonus = layer.BossReward.Bonus;
                    if (gate.Reward != RewardCategory.None && !IsOfferable(content, build, context, gate.Reward))
                    {
                        // 配置的首领奖励类别被领空时，退到同类价值(保留多选/提档)的其余可兑现三选一类别。
                        RewardCategory fallback = RewardCategory.None;
                        for (int i = 0; i < RewardCategories.All.Length; i++)
                        {
                            RewardCategory category = RewardCategories.All[i];
                            if (RewardCategories.IsChoice(category) && IsOfferable(content, build, context, category))
                            {
                                fallback = category;
                                break;
                            }
                        }

                        if (fallback == RewardCategory.None)
                        {
                            throw new InvalidOperationException("第 " + layer.Layer + " 层首领奖励没有任何可兑现的三选一类别。");
                        }

                        gate.Reward = fallback;
                    }
                }

                drafts = new List<DoorDraft> { gate };
            }
            else if (nextStep == 1)
            {
                drafts = DraftFirstDoor(content, build, context, stream);
            }
            else
            {
                drafts = DraftChoice(content, build, context, layer, nextStep, stream);
            }

            var usedCategories = new List<RoomCategory>();
            var usedTemplates = new List<string>();
            for (int i = 0; i < drafts.Count; i++)
            {
                RoomPlan plan = Resolve(content, random, context, layer, nextStep, i, drafts[i], stream, usedCategories, usedTemplates);
                usedCategories.Add(plan.Category);
                usedTemplates.Add(plan.TemplateId);
                doors.Add(plan);
            }

            return doors;
        }

        /// <summary>
        /// 这个奖励类别现在能不能标在门上:权重大于 0,并且扣掉当前房间还没领的奖励之后,
        /// 候选数要够本次选择。治疗不抽卡。
        /// </summary>
        public static bool IsOfferable(ContentDatabase content, PlayerBuild build, DoorContext context, RewardCategory category)
        {
            RunConfig config = ConfigOf(content);
            if (!(config.Rewards.CategoryWeights.Get(category) > 0f))
            {
                return false;
            }

            return category == RewardCategory.Heal || Available(build, context, category) >= config.Rewards.Choices;
        }

        /// <summary>起始房间之后唯一的一扇门:通向第一个战斗类房间,普通的战斗门。</summary>
        private static List<DoorDraft> DraftFirstDoor(ContentDatabase content, PlayerBuild build, DoorContext context, Rng stream)
        {
            List<RewardCategory> pool = OfferableCategories(content, build, context);
            if (pool.Count == 0)
            {
                throw new InvalidOperationException("没有任何奖励类别可以标在门上:检查 run.json 的 rewards.categoryWeights 和物品表。");
            }

            // 开局时玩家是满血的,第一个房间不发治疗(只要还有三选一的类别可发)。
            return new List<DoorDraft>
            {
                new DoorDraft { Function = RoomFunction.Combat, Reward = TakeCategory(content, pool, CountChoices(pool) > 0, stream) },
            };
        }

        /// <summary>一个选择点上的门:决定门数、哪些是精英门、有没有高难门,以及各自的奖励类别。</summary>
        private static List<DoorDraft> DraftChoice(ContentDatabase content, PlayerBuild build, DoorContext context, LayerPlanDef layer, int nextStep, Rng stream)
        {
            RunConfig config = content.Run;
            DoorRulesConfig rules = config.Doors;
            DifficultyConfig difficulty = DifficultyOf(content);

            var pool = new List<RewardCategory>();
            List<RewardCategory> valid = OfferableCategories(content, build, context, pool);
            if (valid.Count == 0)
            {
                throw new InvalidOperationException("没有任何奖励类别可以标在门上:检查 run.json 的 rewards.categoryWeights 和物品表。");
            }

            int choiceCategories = CountChoices(valid);
            bool canElite = CategoriesFor(content, layer, RoomFunction.Elite, context.LockedWorlds).Count > 0;
            bool canHard = CategoriesFor(content, layer, RoomFunction.Hard, context.LockedWorlds).Count > 0;
            bool needElite = nextStep == layer.CombatRooms && !context.EliteDoorOffered && canElite;

            // 高难门:战力高于下一个位置的预期战力时按概率出现,占用最少门数之外的名额。固定难度不生成高难门。
            float expected = DifficultyCalculator.ExpectedPower(difficulty, RoomPosition.Combat(layer.Layer, nextStep));
            bool hardRoll = stream.Chance(DifficultyCalculator.HardDoorChance(difficulty, context.PlayerPower, expected));
            bool hard = hardRoll && !context.FixedDifficulty;
            int count = rules.MinDoors;
            for (int i = rules.MinDoors; i < rules.MaxDoors; i++)
            {
                if (stream.Chance(rules.ExtraDoorChance))
                {
                    count++;
                }
            }

            hard = hard && canHard && choiceCategories > 0;
            if (hard)
            {
                count = Math.Min(rules.MaxDoors, Math.Max(count, rules.MinDoors + 1));
            }

            // 各扇门的奖励类别互不相同:可以标在门上的类别不够时,宁可少给门。
            count = Math.Min(count, valid.Count);
            if (choiceCategories < count)
            {
                // 必须用到治疗时,直接从可兑现的类别里抽,避免精英门或高难门补选时只剩治疗。
                pool = new List<RewardCategory>(valid);
            }

            int normal = hard ? count - 1 : count;
            if (hard && (normal < 1 || (needElite && normal < 2)))
            {
                // 高难门不能挤掉普通门,也不能挤掉这一层必须出现的精英门。
                hard = false;
                normal = count;
            }

            // 第一扇非高难的门总是普通的战斗门;其余的按概率成为精英门。
            int elites = 0;
            for (int slot = 1; slot < normal; slot++)
            {
                if (stream.Chance(rules.EliteDoorChance) && canElite && elites < rules.MaxEliteDoors)
                {
                    elites++;
                }
            }

            if (needElite && elites == 0 && normal >= 2)
            {
                elites = 1;
            }

            // 精英门和高难门只发三选一的奖励;三选一的类别不够时,先保必须出现的精英门,再保高难门。
            int requiredElites = needElite && normal >= 2 ? 1 : 0;
            while (elites + (hard ? 1 : 0) > choiceCategories)
            {
                if (elites > requiredElites)
                {
                    elites--;
                }
                else if (hard)
                {
                    hard = false;
                    normal = count;
                }
                else
                {
                    elites--;
                }
            }

            var drafts = new List<DoorDraft>();
            for (int i = 0; i < elites; i++)
            {
                drafts.Add(new DoorDraft { Function = RoomFunction.Elite, Reward = TakeCategory(content, pool, true, stream) });
            }

            if (hard)
            {
                var draft = new DoorDraft { Function = RoomFunction.Hard, Reward = TakeCategory(content, pool, true, stream) };
                draft.Bonus = HardRewardBonuses.Roll(config, stream);
                drafts.Add(draft);
            }

            for (int i = elites; i < normal; i++)
            {
                drafts.Add(new DoorDraft { Function = RoomFunction.Combat, Reward = TakeCategory(content, pool, false, stream) });
            }

            // 先保留原种子抽中的有效类别,只补抽候选不足的门。用快照避免影响洗牌、模板和视角。
            Rng replacement = null;
            foreach (DoorDraft draft in drafts)
            {
                if (!valid.Contains(draft.Reward))
                {
                    if (replacement == null)
                    {
                        pool.RemoveAll(category => !valid.Contains(category));
                        replacement = Rng.FromState(stream.State);
                    }

                    draft.Reward = TakeCategory(content, pool, draft.Function != RoomFunction.Combat, replacement);
                }

                if (draft.Function == RoomFunction.Hard)
                {
                    draft.Bonus = ResolveBonus(config.Rewards, build, context, draft.Reward, draft.Bonus);
                    if (draft.Bonus == HardRewardBonus.None)
                    {
                        draft.Function = RoomFunction.Combat;
                    }
                }
            }

            // 门的排列顺序也由种子决定,高难门和精英门不固定在某一个位置。
            stream.Shuffle(drafts);
            return drafts;
        }

        /// <summary>先沿用抽到的回报;不可兑现时只改用权重大于零的另一种,不额外消耗随机数。</summary>
        private static HardRewardBonus ResolveBonus(RewardsConfig rewards, PlayerBuild build, DoorContext context, RewardCategory category, HardRewardBonus rolled)
        {
            List<ContentDef> pool = RewardGenerator.Eligible(build, category);
            int available = pool.Count - PendingPicks(build, context, category);
            HardBonusConfig bonus = rewards.HardBonus;
            bool extra = bonus.ExtraPickWeight > 0f && Math.Min(available, rewards.Choices) > bonus.ExtraPicks;
            if (rolled == HardRewardBonus.ExtraPick && extra)
            {
                return HardRewardBonus.ExtraPick;
            }

            if (bonus.RarityUpWeight > 0f && CanRaiseRarity(build, category, pool, available, rewards.Choices))
            {
                return HardRewardBonus.RarityUp;
            }

            return extra ? HardRewardBonus.ExtraPick : HardRewardBonus.None;
        }

        private static bool CanRaiseRarity(PlayerBuild build, RewardCategory category, List<ContentDef> pool, int available, int choices)
        {
            // 武器单独抽品质。固定稀有度的物品若全数入选,改变权重只能改变顺序。
            if (category != RewardCategory.Weapon && available <= choices)
            {
                return false;
            }

            var counts = new Dictionary<Rarity, int>();
            foreach (ContentDef def in pool)
            {
                // 可抽多档品质的武器不会锁在某一档,其余武器只能给最高品质。
                if (def is WeaponDef weapon && RewardGenerator.AllowedQualities(build, weapon).Count > 1)
                {
                    continue;
                }

                // 同一档足以占满剩余池时,领走当前奖励后可能再也无法提档。
                Rarity rarity = def.Rarity ?? Rarity.Common;
                int count;
                counts.TryGetValue(rarity, out count);
                if (count + 1 >= available)
                {
                    return false;
                }

                counts[rarity] = count + 1;
            }

            return true;
        }

        /// <summary>把一扇门定稿:选房间类别和模板,按当时的战力编组敌人。</summary>
        private static RoomPlan Resolve(ContentDatabase content, RunRandom random, DoorContext context, LayerPlanDef layer, int nextStep, int doorIndex,
            DoorDraft draft, Rng stream, List<RoomCategory> usedCategories, List<string> usedTemplates)
        {
            RoomPlan current = context.Current;
            int roomIndex = current.RoomIndex + 1;
            string bossId = null;
            RoomCategory category;
            if (draft.Function == RoomFunction.Boss && layer.BossCandidates != null && layer.BossCandidates.Count > 0)
            {
                BossCandidateDef candidate = PickBossCandidate(content, context, layer, usedCategories, stream);
                category = candidate.ToCategory();
                bossId = candidate.Enemy;
            }
            else
            {
                category = PickCategory(content, context, layer, nextStep, draft.Function, usedCategories, stream);
            }

            string template = PickTemplate(content, category, draft.Function, current.TemplateId, usedTemplates,
                random.CreateStream(SeedPurposes.Template, roomIndex, doorIndex));

            EncounterPlan encounter = null;
            float expected = 0f;
            if (RoomFunctions.HasEnemies(draft.Function))
            {
                RoomPosition position = draft.Function == RoomFunction.Boss ? RoomPosition.Boss(layer.Layer) : RoomPosition.Combat(layer.Layer, nextStep);
                expected = DifficultyCalculator.ExpectedPower(DifficultyOf(content), position);
                var request = new EncounterRequest
                {
                    PlayerPower = context.PlayerPower,
                    Position = position,
                    Function = draft.Function,
                    WorldId = category.WorldId,
                    ViewMode = category.ViewMode,
                    BossId = bossId,
                    FixedDifficulty = context.FixedDifficulty,
                };
                encounter = EncounterPlanner.Plan(content, request, random.CreateStream(SeedPurposes.Enemies, roomIndex, doorIndex));
            }

            return new RoomPlan(layer.Layer, nextStep, roomIndex, doorIndex, draft.Function, category, template, draft.Reward, draft.Bonus,
                context.PlayerPower, expected, encounter, random.DeriveSeed(SeedPurposes.Room, roomIndex, doorIndex));
        }

        /// <summary>为 Boss 门从本层显式配置的首领候选里按同一视角连续上限挑选。</summary>
        private static BossCandidateDef PickBossCandidate(ContentDatabase content, DoorContext context, LayerPlanDef layer, List<RoomCategory> usedCategories, Rng stream)
        {
            var candidates = new List<BossCandidateDef>();
            for (int i = 0; i < layer.BossCandidates.Count; i++)
            {
                BossCandidateDef candidate = layer.BossCandidates[i];
                if (candidate != null && IsWorldEligible(candidate.World, context.LockedWorlds)
                    && RoomTemplates.Any(content, candidate.ToCategory(), RoomFunction.Boss))
                {
                    candidates.Add(candidate);
                }
            }

            if (candidates.Count == 0)
            {
                throw new InvalidOperationException("第 " + layer.Layer + " 层配置的首领候选都没有可用的 Boss 模板。");
            }

            int limit = content.Run.Doors.MaxViewModeStreak;
            var allowed = new List<BossCandidateDef>();
            for (int i = 0; i < candidates.Count; i++)
            {
                bool ok = context.FullJourney
                    ? IsPlacementFeasible(content, context, layer, layer.CombatRooms + 2, candidates[i].ViewMode)
                    : StreakIfChosen(content, context, layer, layer.CombatRooms + 2, candidates[i].ViewMode) <= limit;
                if (ok) allowed.Add(candidates[i]);
            }

            if (allowed.Count == 0) allowed = candidates;
            var fresh = new List<BossCandidateDef>();
            for (int i = 0; i < allowed.Count; i++)
            {
                if (!usedCategories.Contains(allowed[i].ToCategory())) fresh.Add(allowed[i]);
            }

            return stream.Pick(fresh.Count > 0 ? fresh : allowed);
        }

        /// <summary>
        /// 为一扇门选房间类别:只在有对应模板的类别里选;排除会让同一视角档位连续出现超过上限的类别
        /// (全都会超过时不排除);尽量不与这一次已经生成的门重复。
        /// </summary>
        private static RoomCategory PickCategory(ContentDatabase content, DoorContext context, LayerPlanDef layer, int nextStep, RoomFunction function,
            List<RoomCategory> usedCategories, Rng stream)
        {
            List<RoomCategory> candidates = CategoriesFor(content, layer, function, context.LockedWorlds);
            if (candidates.Count == 0)
            {
                throw new InvalidOperationException("第 " + layer.Layer + " 层的房间类别里没有可用于 " + function + " 房间的模板。");
            }

            int limit = content.Run.Doors.MaxViewModeStreak;
            var allowed = new List<RoomCategory>();
            for (int i = 0; i < candidates.Count; i++)
            {
                bool ok = context.FullJourney
                    ? IsPlacementFeasible(content, context, layer, nextStep, candidates[i].ViewMode)
                    : StreakIfChosen(content, context, layer, nextStep, candidates[i].ViewMode) <= limit;
                if (ok) allowed.Add(candidates[i]);
            }

            if (allowed.Count == 0)
            {
                allowed = candidates;
            }

            var fresh = new List<RoomCategory>();
            for (int i = 0; i < allowed.Count; i++)
            {
                if (!usedCategories.Contains(allowed[i]))
                {
                    fresh.Add(allowed[i]);
                }
            }

            return stream.Pick(fresh.Count > 0 ? fresh : allowed);
        }

        /// <summary>
        /// 下一个房间用这个视角档位时,同一档位会连续出现几个房间:
        /// 已经连续的个数 + 这一个 + 紧跟其后、类别没有选择余地的房间(休整、Boss)里同档位的个数。
        /// </summary>
        private static int StreakIfChosen(ContentDatabase content, DoorContext context, LayerPlanDef layer, int nextStep, ViewMode mode)
        {
            int streak = context.Current.ViewMode == mode ? Math.Max(1, context.ViewModeStreak) : 0;
            streak++;

            // 最后一个战斗类房间之后是休整和 Boss;休整之后是 Boss。它们只有一种类别可选时,提前算进来。
            int step = nextStep;
            while (step >= layer.CombatRooms && step < layer.CombatRooms + 2)
            {
                step++;
                RoomFunction function = step == layer.CombatRooms + 1 ? RoomFunction.Rest : RoomFunction.Boss;
                List<RoomCategory> forced = CategoriesFor(content, layer, function, context.LockedWorlds);
                if (forced.Count != 1 || forced[0].ViewMode != mode)
                {
                    break;
                }

                streak++;
            }

            return streak;
        }

        /// <summary>
        /// 完整旅程的视角连续可行性:从给定房间(已放入 mode)起,后面各常规位可选异档、休整/Boss/下一层起点
        /// 可能强制同档,检查是否仍存在一条全路线不超过上限的选择序列。用记忆化避免多层重复展开。
        /// </summary>
        private static bool IsPlacementFeasible(ContentDatabase content, DoorContext context, LayerPlanDef layer, int step, ViewMode mode)
        {
            int limit = content.Run.Doors.MaxViewModeStreak;
            int streak = context.Current.ViewMode == mode ? Math.Max(1, context.ViewModeStreak) : 0;
            streak++;
            if (streak > limit) return false;
            var memo = new Dictionary<long, bool>();
            return FeasibleTail(content, context.FullJourney, layer.Layer, step, mode, streak, limit, memo, context.LockedWorlds);
        }

        private static bool FeasibleTail(ContentDatabase content, bool fullJourney, int layerNumber, int step, ViewMode mode, int streak, int limit, Dictionary<long, bool> memo, IReadOnlyCollection<string> lockedWorlds)
        {
            long key = (((long)layerNumber * 16 + step) * 8 + (int)mode) * 8 + streak;
            if (memo.TryGetValue(key, out bool cached)) return cached;
            LayerPlanDef layer = content.Run.FindLayer(layerNumber);
            if (layer == null) return true;
            int nextStep;
            List<RoomCategory> choices;
            int nextLayerNumber = layerNumber;
            if (step == layer.CombatRooms + 2)
            {
                // 已到本层 Boss:完整旅程进入下一层起点,否则路线结束。
                if (!fullJourney || layerNumber >= content.Run.Layers.Count)
                {
                    memo[key] = true;
                    return true;
                }

                nextLayerNumber = layerNumber + 1;
                LayerPlanDef nextLayer = content.Run.FindLayer(nextLayerNumber);
                if (nextLayer == null)
                {
                    memo[key] = true;
                    return true;
                }

                nextStep = 0;
                choices = CategoriesFor(content, nextLayer, RoomFunction.Start, lockedWorlds);
            }
            else
            {
                nextStep = step + 1;
                if (nextStep <= layer.CombatRooms)
                {
                    choices = new List<RoomCategory>();
                    foreach (RoomFunction function in new[] { RoomFunction.Combat, RoomFunction.Elite, RoomFunction.Hard })
                    {
                        foreach (RoomCategory category in CategoriesFor(content, layer, function, lockedWorlds))
                        {
                            if (!choices.Contains(category)) choices.Add(category);
                        }
                    }
                }
                else
                {
                    RoomFunction function = nextStep == layer.CombatRooms + 1 ? RoomFunction.Rest : RoomFunction.Boss;
                    choices = CategoriesFor(content, layer, function, lockedWorlds);
                }
            }

            if (choices.Count == 0)
            {
                memo[key] = true;
                return true;
            }

            var modes = new List<ViewMode>();
            for (int i = 0; i < choices.Count; i++)
            {
                if (!modes.Contains(choices[i].ViewMode)) modes.Add(choices[i].ViewMode);
            }

            for (int i = 0; i < modes.Count; i++)
            {
                ViewMode nextMode = modes[i];
                int nextStreak = nextMode == mode ? streak + 1 : 1;
                if (nextStreak <= limit && FeasibleTail(content, fullJourney, nextLayerNumber, nextStep, nextMode, nextStreak, limit, memo, lockedWorlds))
                {
                    memo[key] = true;
                    return true;
                }
            }

            memo[key] = false;
            return false;
        }

        /// <summary>
        /// 选模板:不与玩家刚经过的房间重复,也尽量不与这一次已经生成的门重复;
        /// 该类别只有一个模板时只能用它。
        /// </summary>
        private static string PickTemplate(ContentDatabase content, RoomCategory category, RoomFunction function, string previousTemplate,
            List<string> usedTemplates, Rng stream)
        {
            List<RoomTemplateDef> candidates = RoomTemplates.For(content, category, function);
            var notPrevious = new List<RoomTemplateDef>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!string.Equals(candidates[i].Id, previousTemplate, StringComparison.Ordinal))
                {
                    notPrevious.Add(candidates[i]);
                }
            }

            if (notPrevious.Count > 0)
            {
                candidates = notPrevious;
            }

            var fresh = new List<RoomTemplateDef>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!usedTemplates.Contains(candidates[i].Id))
                {
                    fresh.Add(candidates[i]);
                }
            }

            return stream.Pick(fresh.Count > 0 ? fresh : candidates).Id;
        }

        /// <summary>这一层的房间类别里,世界可用且可用于给定功能类型的模板的那些(按 run.json 里的顺序)。</summary>
        private static List<RoomCategory> CategoriesFor(ContentDatabase content, LayerPlanDef layer, RoomFunction function, IReadOnlyCollection<string> lockedWorlds = null)
        {
            var list = new List<RoomCategory>();
            for (int i = 0; i < layer.RoomCategories.Count; i++)
            {
                RoomCategory category = layer.RoomCategories[i].ToCategory();
                if (IsWorldEligible(category.WorldId, lockedWorlds) && RoomTemplates.Any(content, category, function))
                {
                    list.Add(category);
                }
            }

            return list;
        }

        private static bool IsWorldEligible(string world, IReadOnlyCollection<string> lockedWorlds)
        {
            if (lockedWorlds == null || lockedWorlds.Count == 0 || string.IsNullOrEmpty(world)) return true;
            foreach (string locked in lockedWorlds)
            {
                if (string.Equals(locked, world, StringComparison.Ordinal)) return false;
            }

            return true;
        }

        private static List<RewardCategory> OfferableCategories(ContentDatabase content, PlayerBuild build, DoorContext context, List<RewardCategory> drawPool = null)
        {
            var list = new List<RewardCategory>();
            for (int i = 0; i < RewardCategories.All.Length; i++)
            {
                RewardCategory category = RewardCategories.All[i];
                if (IsOfferable(content, build, context, category))
                {
                    list.Add(category);
                    drawPool?.Add(category);
                }
                else if (drawPool != null && content.Run.Rewards.CategoryWeights.Get(category) > 0f && Available(build, context, category) > 0)
                {
                    drawPool.Add(category);
                }
            }

            return list;
        }

        /// <summary>扣掉当前房间还没领的奖励之后,玩家还能从这个类别里获得几种物品。</summary>
        private static int Available(PlayerBuild build, DoorContext context, RewardCategory category)
        {
            return RewardGenerator.CountEligible(build, category) - PendingPicks(build, context, category);
        }

        private static int PendingPicks(PlayerBuild build, DoorContext context, RewardCategory category)
        {
            if (context.PendingReward != category) return 0;
            // 单槽技能被替换后，上一件重新入池，多取也只会额外占用一个空槽。
            int pending = Math.Max(0, context.PendingPicks);
            if (category == RewardCategory.Skill)
                return Math.Min(pending, build.Skills.Slots.Count - build.Skills.GetEquipped().Count);
            return pending;
        }

        private static int CountChoices(List<RewardCategory> pool)
        {
            int count = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (RewardCategories.IsChoice(pool[i]))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>按权重从还没用过的类别里取一个并移出池子;choicesOnly 时只取三选一的类别。</summary>
        private static RewardCategory TakeCategory(ContentDatabase content, List<RewardCategory> pool, bool choicesOnly, Rng stream)
        {
            RewardCategoryWeights weights = content.Run.Rewards.CategoryWeights;
            var candidates = new List<RewardCategory>();
            var list = new List<float>();
            for (int i = 0; i < pool.Count; i++)
            {
                if (!choicesOnly || RewardCategories.IsChoice(pool[i]))
                {
                    candidates.Add(pool[i]);
                    list.Add(weights.Get(pool[i]));
                }
            }

            RewardCategory picked = candidates[stream.PickWeightedIndex(list)];
            pool.Remove(picked);
            return picked;
        }

        private static RunConfig ConfigOf(ContentDatabase content)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (content.Run == null)
            {
                throw new ArgumentException("内容数据里没有局编排参数(run.json 没有加载成功)。", nameof(content));
            }

            return content.Run;
        }

        private static DifficultyConfig DifficultyOf(ContentDatabase content)
        {
            if (content.Difficulty == null)
            {
                throw new ArgumentException("内容数据里没有难度参数(difficulty.json 没有加载成功)。", nameof(content));
            }

            return content.Difficulty;
        }

        private static LayerPlanDef LayerOf(RunConfig config, int layer)
        {
            LayerPlanDef def = config.FindLayer(layer);
            if (def == null)
            {
                throw new ArgumentOutOfRangeException(nameof(layer), "run.json 里没有第 " + layer + " 层的编排。");
            }

            return def;
        }
    }
}
