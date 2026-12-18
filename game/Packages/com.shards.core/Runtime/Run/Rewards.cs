using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Randomness;
using Shards.Core.Weapons;

namespace Shards.Core.Run
{
    /// <summary>
    /// 清房奖励的类别(run-structure"奖励类别")。这里只列第一阶段使用的六种;
    /// 局内货币、生命上限属于后续阶段,加入时在末尾追加新的取值。
    /// </summary>
    public enum RewardCategory
    {
        /// <summary>没有清房奖励(起始、休整、Boss 房间)。</summary>
        None = 0,

        Weapon = 1,
        Mod = 2,
        Relic = 3,
        Boon = 4,
        Skill = 5,

        /// <summary>治疗:不需要选择,领取时直接生效。</summary>
        Heal = 6,
    }

    public static class RewardCategories
    {
        /// <summary>第一阶段的全部奖励类别。</summary>
        public static readonly RewardCategory[] All =
        {
            RewardCategory.Weapon, RewardCategory.Mod, RewardCategory.Relic, RewardCategory.Boon, RewardCategory.Skill, RewardCategory.Heal,
        };

        /// <summary>以"三选一"形式发放的五类。</summary>
        public static readonly RewardCategory[] Choices =
        {
            RewardCategory.Weapon, RewardCategory.Mod, RewardCategory.Relic, RewardCategory.Boon, RewardCategory.Skill,
        };

        /// <summary>治疗奖励说明的本地化键;参数 fraction 是恢复的生命占生命上限的比例。</summary>
        public const string HealDescKey = "reward.heal.desc";

        /// <summary>这类奖励是否以"三选一"形式发放。</summary>
        public static bool IsChoice(RewardCategory category)
        {
            return category >= RewardCategory.Weapon && category <= RewardCategory.Skill;
        }

        /// <summary>奖励类别名称的本地化键,例如 reward.category.relic。</summary>
        public static string NameKey(RewardCategory category)
        {
            switch (category)
            {
                case RewardCategory.Weapon: return "reward.category.weapon";
                case RewardCategory.Mod: return "reward.category.mod";
                case RewardCategory.Relic: return "reward.category.relic";
                case RewardCategory.Boon: return "reward.category.boon";
                case RewardCategory.Skill: return "reward.category.skill";
                case RewardCategory.Heal: return "reward.category.heal";
                default: return "reward.category.none";
            }
        }

        /// <summary>"三选一"的类别对应的物品种类;其他类别为 null。</summary>
        public static ItemKind? KindOf(RewardCategory category)
        {
            switch (category)
            {
                case RewardCategory.Weapon: return ItemKind.Weapon;
                case RewardCategory.Mod: return ItemKind.Mod;
                case RewardCategory.Relic: return ItemKind.Relic;
                case RewardCategory.Boon: return ItemKind.Boon;
                case RewardCategory.Skill: return ItemKind.Skill;
                default: return null;
            }
        }
    }

    /// <summary>
    /// 高难房间额外回报的形式(dynamic-difficulty"高难门的回报")。在生成门时定下来,门上据此标明。
    /// </summary>
    public enum HardRewardBonus
    {
        /// <summary>没有额外回报(不是高难房间)。</summary>
        None = 0,

        /// <summary>候选物品的稀有度提高一档。</summary>
        RarityUp = 1,

        /// <summary>可以从候选中多选一件。</summary>
        ExtraPick = 2,
    }

    public static class HardRewardBonuses
    {
        /// <summary>回报形式名称的本地化键;没有额外回报时为 null。</summary>
        public static string NameKey(HardRewardBonus bonus)
        {
            switch (bonus)
            {
                case HardRewardBonus.RarityUp: return "reward.bonus.rarityUp";
                case HardRewardBonus.ExtraPick: return "reward.bonus.extraPick";
                default: return null;
            }
        }

        /// <summary>回报形式说明的本地化键(参数见 <see cref="DescArgs"/>);没有额外回报时为 null。</summary>
        public static string DescKey(HardRewardBonus bonus)
        {
            string name = NameKey(bonus);
            return name == null ? null : name + ".desc";
        }

        /// <summary>
        /// 为一扇高难门定下额外回报的形式:按数据里的权重在"稀有度提升"和"多选一件"之间抽一种。
        /// 局编排器在生成门时调用,结果写进门携带的房间计划,门上据此标明。
        /// </summary>
        /// <param name="config">局编排参数。</param>
        /// <param name="rng">这次生成门的子流(用途 <see cref="SeedPurposes.Doors"/>)。</param>
        public static HardRewardBonus Roll(RunConfig config, Rng rng)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            HardBonusConfig bonus = config.Rewards.HardBonus;
            var weights = new[] { Math.Max(0f, bonus.RarityUpWeight), Math.Max(0f, bonus.ExtraPickWeight) };
            return rng.PickWeightedIndex(weights) == 0 ? HardRewardBonus.RarityUp : HardRewardBonus.ExtraPick;
        }

        /// <summary>回报形式说明的参数:extraPicks 是"多选一件"可以多选的件数。</summary>
        public static LocArgs DescArgs(RunConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            return new LocArgs().With("extraPicks", config.Rewards.HardBonus.ExtraPicks);
        }
    }

    /// <summary>"三选一"里的一个候选。</summary>
    public sealed class RewardCandidate
    {
        internal RewardCandidate(ContentDef def, ItemKind kind, Rarity rarity, WeaponInstance weapon)
        {
            Def = def;
            Kind = kind;
            Rarity = rarity;
            Weapon = weapon;
        }

        /// <summary>物品的定义。</summary>
        public ContentDef Def { get; }

        public ItemKind Kind { get; }

        /// <summary>稀有度;武器是这把候选武器的品质。</summary>
        public Rarity Rarity { get; }

        /// <summary>候选是武器时,那把还没有被拾取的武器;否则为 null。</summary>
        public WeaponInstance Weapon { get; }

        /// <summary>玩家是否已经选走了它。</summary>
        public bool IsTaken { get; internal set; }

        /// <summary>
        /// 这个候选在三选一界面上的卡片:名称、稀有度、标签、完整说明、"可升级"与"会激活共鸣"的标示;
        /// 武器带与当前手持武器的对比。
        /// </summary>
        public ItemCard CreateCard(PlayerBuild build)
        {
            return Weapon != null ? ItemCards.ForWeapon(Weapon) : ItemCards.ForOffer(Def, build);
        }
    }

    /// <summary>
    /// 一份清房奖励,以及它的领取进度。
    /// <para>
    /// "三选一"的五类:<see cref="Candidates"/> 是互不相同的候选,玩家可以选其中 <see cref="PicksAllowed"/> 个
    /// (高难房间"多选一件"时多于 1),也可以 <see cref="Skip"/> 全部放弃。选中的物品没有空位时
    /// (武器栏位、遗物、主动技能槽已满,或模组储备已满),<see cref="Take"/> 返回"需要玩家决定",
    /// 界面展示替换确认后调用 <see cref="ResolveReplace"/>、<see cref="ResolvePlaceInSlot"/> 或 <see cref="CancelPending"/>;
    /// 取消不消耗选择次数,玩家可以改选别的候选。
    /// </para>
    /// <para>治疗:没有候选,<see cref="ClaimHeal"/> 直接生效。</para>
    /// </summary>
    public sealed class RewardOffer
    {
        private readonly PlayerBuild _build;
        private readonly List<RewardCandidate> _candidates;
        private PendingAcquisition _pending;
        private RewardCandidate _pendingCandidate;
        private int _pendingOwnedBefore;

        internal RewardOffer(PlayerBuild build, RewardCategory category, RewardRoomTier roomTier, int floor, HardRewardBonus bonus,
            List<RewardCandidate> candidates, int picksAllowed, float healFraction, bool healClaimed = false, bool skipped = false)
        {
            _build = build;
            Category = category;
            RoomTier = roomTier;
            Floor = floor;
            Bonus = bonus;
            _candidates = candidates;
            PicksAllowed = picksAllowed;
            HealFraction = healFraction;
            IsHealClaimed = healClaimed;
            IsSkipped = skipped;
            PicksTaken = candidates.FindAll(c => c.IsTaken).Count;
            if (PicksTaken > picksAllowed || (healClaimed && category != RewardCategory.Heal))
            {
                throw new InvalidOperationException("清房奖励领取记录无效。");
            }
        }

        /// <summary>奖励类别,与门上标明的一致。</summary>
        public RewardCategory Category { get; }

        /// <summary>奖励所在房间的难度档(决定稀有度权重)。</summary>
        public RewardRoomTier RoomTier { get; }

        /// <summary>层数,从 1 起。</summary>
        public int Floor { get; }

        /// <summary>高难房间额外回报的形式;其他房间为 None。</summary>
        public HardRewardBonus Bonus { get; }

        /// <summary>是否以"三选一"形式发放。</summary>
        public bool IsChoice
        {
            get { return RewardCategories.IsChoice(Category); }
        }

        /// <summary>
        /// 候选,互不相同。通常是 3 个(数量来自数据);玩家还能获得的这类物品不足时,有几个就是几个,可能为空。
        /// 治疗奖励没有候选。
        /// </summary>
        public IReadOnlyList<RewardCandidate> Candidates
        {
            get { return _candidates; }
        }

        /// <summary>玩家一共可以选几个候选:通常 1 个,"多选一件"时更多;不超过候选数。</summary>
        public int PicksAllowed { get; }

        /// <summary>已经选走了几个。</summary>
        public int PicksTaken { get; private set; }

        /// <summary>还可以再选几个。放弃之后为 0。</summary>
        public int PicksRemaining
        {
            get
            {
                SyncPending();
                return IsSkipped ? 0 : PicksAllowed - PicksTaken;
            }
        }

        /// <summary>治疗奖励恢复的生命占生命上限的比例;其他类别为 0。</summary>
        public float HealFraction { get; }

        /// <summary>治疗奖励说明的参数(交给本地化查表,键是 <see cref="RewardCategories.HealDescKey"/>)。</summary>
        public LocArgs HealDescArgs
        {
            get { return new LocArgs().With("fraction", HealFraction); }
        }

        /// <summary>治疗奖励是否已经领取。</summary>
        public bool IsHealClaimed { get; private set; }

        /// <summary>玩家是否放弃了(剩下的)奖励。</summary>
        public bool IsSkipped { get; private set; }

        /// <summary>
        /// 这份奖励是否已经处理完:选满了、治疗已领取、已放弃,或本来就没有可选的候选。
        /// </summary>
        public bool IsResolved
        {
            get
            {
                if (IsSkipped)
                {
                    return true;
                }

                return IsChoice ? PicksRemaining <= 0 : IsHealClaimed;
            }
        }

        /// <summary>是否还有没领取的奖励。玩家带着它走向门时,游戏层据此提醒一次。</summary>
        public bool HasUnclaimed
        {
            get { return !IsResolved; }
        }

        /// <summary>选中的候选正在等玩家决定替换哪一件现有物品时的待决定项;没有时为 null。</summary>
        public PendingAcquisition Pending
        {
            get
            {
                SyncPending();
                return _pending;
            }
        }

        /// <summary>
        /// 选第 index 个候选。有空位时立即获得;没有空位时返回 <see cref="AcquireStatus.NeedsDecision"/>,
        /// 此时什么都还没有改变,也不消耗选择次数。
        /// </summary>
        public AcquireResult Take(int index)
        {
            SyncPending();
            if (!IsChoice)
            {
                throw new InvalidOperationException("这份奖励不是三选一,没有候选可选。");
            }

            if (index < 0 || index >= _candidates.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "没有第 " + index + " 个候选。");
            }

            if (_pending != null)
            {
                throw new InvalidOperationException("上一个选中的候选还在等玩家决定替换或取消。");
            }

            if (IsSkipped || PicksRemaining <= 0)
            {
                throw new InvalidOperationException("这份奖励已经领完或已放弃。");
            }

            RewardCandidate candidate = _candidates[index];
            if (candidate.IsTaken)
            {
                throw new InvalidOperationException("第 " + index + " 个候选已经被选走了。");
            }

            int ownedBefore = CountOwned(candidate);
            AcquireResult result = candidate.Weapon != null ? _build.Weapons.PickUp(candidate.Weapon) : _build.Acquire(candidate.Def);
            if (result.Succeeded)
            {
                MarkTaken(candidate);
            }
            else if (result.Status == AcquireStatus.NeedsDecision)
            {
                _pending = result.Pending;
                _pendingCandidate = candidate;
                _pendingOwnedBefore = ownedBefore;
            }

            return result;
        }

        /// <summary>待决定时:用选中的候选替换一件现有物品(<see cref="PendingAcquisition.Candidates"/> 之一)。</summary>
        public AcquireResult ResolveReplace(object existing, IReadOnlyList<ModInstance> discards = null)
        {
            PendingAcquisition pending = RequirePending();
            AcquireResult result = pending.Replace(existing, discards);
            FinishPending(result);
            return result;
        }

        /// <summary>待决定时:把选中的模组直接装进一个空槽。</summary>
        public AcquireResult ResolvePlaceInSlot(WeaponInstance weapon, int slot)
        {
            PendingAcquisition pending = RequirePending();
            AcquireResult result = pending.PlaceInSlot(weapon, slot);
            FinishPending(result);
            return result;
        }

        /// <summary>待决定时:取消这次选择。构筑保持原样,不消耗选择次数,这个候选仍然可以再选。</summary>
        public void CancelPending()
        {
            PendingAcquisition pending = RequirePending();
            pending.Abandon();
            _pending = null;
            _pendingCandidate = null;
        }

        /// <summary>
        /// 领取治疗奖励:立即恢复生命上限的 <see cref="HealFraction"/>,返回实际恢复的量。只能领一次。
        /// </summary>
        public float ClaimHeal()
        {
            if (Category != RewardCategory.Heal)
            {
                throw new InvalidOperationException("这份奖励不是治疗。");
            }

            if (IsHealClaimed || IsSkipped)
            {
                throw new InvalidOperationException("治疗奖励已经领取或已放弃。");
            }

            CombatUnit player = _build.Player;
            float healed = player.Heal(player.MaxHealth * HealFraction);
            IsHealClaimed = true;
            _build.Context.Bus.Publish(new UnitHealedEvent(player, healed, this));
            return healed;
        }

        /// <summary>放弃(剩下的)奖励。已经选走的不受影响;正在等待决定的选择一并取消。</summary>
        public void Skip()
        {
            SyncPending();
            if (_pending != null)
            {
                _pending.Abandon();
                _pending = null;
                _pendingCandidate = null;
            }

            IsSkipped = true;
        }

        private PendingAcquisition RequirePending()
        {
            SyncPending();
            if (_pending == null)
            {
                throw new InvalidOperationException("现在没有等待玩家决定的选择。");
            }

            return _pending;
        }

        private void FinishPending(AcquireResult result)
        {
            if (!result.Succeeded)
            {
                // 选择无效:待决定项保持未处理,玩家可以重新选。
                return;
            }

            MarkTaken(_pendingCandidate);
            _pending = null;
            _pendingCandidate = null;
        }

        private void MarkTaken(RewardCandidate candidate)
        {
            candidate.IsTaken = true;
            PicksTaken++;
        }

        /// <summary>
        /// 待决定项如果被界面绕过这里直接处理掉了(调用了它自己的替换或放弃),按构筑的实际变化补记:
        /// 物品到手了就算选走,否则算取消。
        /// </summary>
        private void SyncPending()
        {
            if (_pending == null || !_pending.IsResolved)
            {
                return;
            }

            if (CountOwned(_pendingCandidate) > _pendingOwnedBefore)
            {
                MarkTaken(_pendingCandidate);
            }

            _pending = null;
            _pendingCandidate = null;
        }

        /// <summary>玩家手里有几件这个候选(武器按这一把实例,其余按定义 id)。</summary>
        private int CountOwned(RewardCandidate candidate)
        {
            if (candidate.Weapon != null)
            {
                return candidate.Weapon.IsCarried ? 1 : 0;
            }

            string id = candidate.Def.Id;
            switch (candidate.Kind)
            {
                case ItemKind.Mod:
                {
                    int count = 0;
                    List<ModInstance> mods = _build.Mods.GetAll();
                    for (int i = 0; i < mods.Count; i++)
                    {
                        if (string.Equals(mods[i].Def.Id, id, StringComparison.Ordinal))
                        {
                            count++;
                        }
                    }

                    return count;
                }

                case ItemKind.Relic:
                    return _build.Relics.Has(id) ? 1 : 0;
                case ItemKind.Boon:
                    return _build.Boons.LevelOf(id);
                case ItemKind.Skill:
                    return _build.Skills.Has(id) ? 1 : 0;
                default:
                    return 0;
            }
        }
    }

    /// <summary>
    /// 奖励候选的生成(run-structure"三选一"、dynamic-difficulty"高难门的回报")。
    /// <list type="bullet">
    /// <item>候选互不相同,只包含玩家还能获得的物品:已满级的加成、已携带的遗物、已装着的主动技能不会出现;
    /// 已携带的武器只会以更高的品质出现。</item>
    /// <item>稀有度(武器是品质)按房间难度档与层数的权重抽取。</item>
    /// <item>高难房间的"稀有度提升"把每一档的权重挪到高一档;"多选一件"让玩家可以多选。</item>
    /// <item>玩家还能获得的这类物品不足候选数时,有几个给几个(可能为空),不拿别的类别凑数:
    /// 得到的必须是门上标明的类别。</item>
    /// </list>
    /// 随机只来自传入的子流(这个房间的奖励子流),所以候选只取决于种子、玩家的选择路径和当时的构筑。
    /// </summary>
    public static class RewardGenerator
    {
        private static readonly Rarity[] Order = { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };

        /// <summary>生成一份清房奖励。</summary>
        /// <param name="build">玩家的构筑(领取时的状态)。</param>
        /// <param name="category">门上标明的奖励类别。</param>
        /// <param name="roomTier">房间的难度档。</param>
        /// <param name="floor">层数,从 1 起。</param>
        /// <param name="bonus">高难房间额外回报的形式;其他房间为 None。</param>
        /// <param name="rng">这个房间的奖励子流(用途 <see cref="SeedPurposes.Rewards"/>)。</param>
        public static RewardOffer Generate(PlayerBuild build, RewardCategory category, RewardRoomTier roomTier, int floor, HardRewardBonus bonus, Rng rng)
        {
            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            RewardsConfig config = ConfigOf(build.Content);
            if (category == RewardCategory.Heal)
            {
                if (bonus != HardRewardBonus.None)
                {
                    throw new ArgumentException("治疗奖励没有候选,不能带高难房间的额外回报。", nameof(bonus));
                }

                return new RewardOffer(build, category, roomTier, floor, bonus, new List<RewardCandidate>(), 0, config.HealFraction);
            }

            if (!RewardCategories.IsChoice(category))
            {
                throw new ArgumentException("不能为类别 " + category + " 生成奖励。", nameof(category));
            }

            List<RewardCandidate> candidates = category == RewardCategory.Weapon
                ? PickWeapons(build, config.Choices, roomTier, floor, bonus, rng)
                : PickItems(build, category, config.Choices, roomTier, floor, bonus, rng);

            int picks = 1;
            if (bonus == HardRewardBonus.ExtraPick)
            {
                picks += config.HardBonus.ExtraPicks;
            }

            return new RewardOffer(build, category, roomTier, floor, bonus, candidates, Math.Min(picks, candidates.Count), 0f);
        }

        /// <summary>
        /// 玩家现在还能从这个类别里获得的物品(表里的顺序)。治疗和"没有奖励"返回空列表。
        /// </summary>
        public static List<ContentDef> Eligible(PlayerBuild build, RewardCategory category)
        {
            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            var eligible = new List<ContentDef>();
            ContentDatabase content = build.Content;
            switch (category)
            {
                case RewardCategory.Weapon:
                    foreach (WeaponDef weapon in content.Weapons.Items)
                    {
                        if (build.IsUnlocked(weapon) && AllowedQualities(build, weapon).Count > 0)
                        {
                            eligible.Add(weapon);
                        }
                    }

                    break;
                case RewardCategory.Mod:
                    AddAcquirable(build, content.Mods.Items, eligible);
                    break;
                case RewardCategory.Relic:
                    AddAcquirable(build, content.Relics.Items, eligible);
                    break;
                case RewardCategory.Boon:
                    AddAcquirable(build, content.Boons.Items, eligible);
                    break;
                case RewardCategory.Skill:
                    AddAcquirable(build, content.Skills.Items, eligible);
                    break;
            }

            return eligible;
        }

        /// <summary>玩家现在还能从这个类别里获得几种物品。</summary>
        public static int CountEligible(PlayerBuild build, RewardCategory category)
        {
            return Eligible(build, category).Count;
        }

        /// <summary>
        /// 一把武器可以以哪些品质作为候选(从低到高):build.json 里配置了的品质;
        /// 玩家已经携带这种武器时,只能是比手里那把更高的品质(否则就是"已拥有且无法再升级")。
        /// </summary>
        public static List<Rarity> AllowedQualities(PlayerBuild build, WeaponDef def)
        {
            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            int carriedBest = -1;
            List<WeaponInstance> carried = build.Weapons.GetCarried();
            for (int i = 0; i < carried.Count; i++)
            {
                if (string.Equals(carried[i].Def.Id, def.Id, StringComparison.Ordinal))
                {
                    carriedBest = Math.Max(carriedBest, (int)carried[i].Quality);
                }
            }

            var allowed = new List<Rarity>();
            for (int i = 0; i < Order.Length; i++)
            {
                if (build.Config.Weapons.Qualities.Get(Order[i]) != null && (int)Order[i] > carriedBest)
                {
                    allowed.Add(Order[i]);
                }
            }

            return allowed;
        }

        private static void AddAcquirable<T>(PlayerBuild build, IReadOnlyList<T> defs, List<ContentDef> eligible) where T : ContentDef
        {
            for (int i = 0; i < defs.Count; i++)
            {
                if (build.IsUnlocked(defs[i]) && build.CanAcquire(defs[i]))
                {
                    eligible.Add(defs[i]);
                }
            }
        }

        private static List<RewardCandidate> PickItems(PlayerBuild build, RewardCategory category, int choices, RewardRoomTier roomTier, int floor, HardRewardBonus bonus, Rng rng)
        {
            RarityWeightsConfig rarity = build.Config.RarityWeights;
            RarityWeightSet weights = rarity.GetWeights(roomTier, floor);
            List<ContentDef> pool = Eligible(build, category);
            ItemKind kind = RewardCategories.KindOf(category).Value;
            var candidates = new List<RewardCandidate>();
            while (candidates.Count < choices && pool.Count > 0)
            {
                RarityWeightSet effective = bonus == HardRewardBonus.RarityUp ? weights.ShiftedUp(HighestRarity(pool)) : weights;
                ContentDef picked = rarity.Pick(rng, pool, effective);
                pool.Remove(picked);
                candidates.Add(new RewardCandidate(picked, kind, RarityOf(picked), null));
            }

            return candidates;
        }

        private static List<RewardCandidate> PickWeapons(PlayerBuild build, int choices, RewardRoomTier roomTier, int floor, HardRewardBonus bonus, Rng rng)
        {
            RarityWeightSet weights = build.Config.RarityWeights.GetWeights(roomTier, floor);
            if (bonus == HardRewardBonus.RarityUp)
            {
                weights = weights.ShiftedUp(HighestConfiguredQuality(build));
            }

            List<ContentDef> pool = Eligible(build, RewardCategory.Weapon);
            var candidates = new List<RewardCandidate>();
            while (candidates.Count < choices && pool.Count > 0)
            {
                // 武器的定义没有稀有度:先均匀取一种武器,再按权重在它可用的品质里抽品质。
                var def = (WeaponDef)rng.Pick(pool);
                pool.Remove(def);
                Rarity quality = RollQuality(AllowedQualities(build, def), weights, rng);
                candidates.Add(new RewardCandidate(def, ItemKind.Weapon, quality, build.Weapons.Create(def, quality)));
            }

            return candidates;
        }

        private static Rarity RollQuality(List<Rarity> allowed, RarityWeightSet weights, Rng rng)
        {
            var list = new float[allowed.Count];
            bool any = false;
            for (int i = 0; i < allowed.Count; i++)
            {
                list[i] = Math.Max(0f, weights.Get(allowed[i]));
                any |= list[i] > 0f;
            }

            // 可用的品质权重全是 0(例如只剩一档权重为 0 的品质):给其中最低的一档,奖励不落空。
            return any ? allowed[rng.PickWeightedIndex(list)] : allowed[0];
        }

        private static Rarity HighestRarity(List<ContentDef> pool)
        {
            Rarity highest = Rarity.Common;
            for (int i = 0; i < pool.Count; i++)
            {
                Rarity rarity = RarityOf(pool[i]);
                if (rarity > highest)
                {
                    highest = rarity;
                }
            }

            return highest;
        }

        private static Rarity HighestConfiguredQuality(PlayerBuild build)
        {
            Rarity highest = Rarity.Common;
            for (int i = 0; i < Order.Length; i++)
            {
                if (build.Config.Weapons.Qualities.Get(Order[i]) != null)
                {
                    highest = Order[i];
                }
            }

            return highest;
        }

        private static Rarity RarityOf(ContentDef def)
        {
            return def.Rarity.HasValue ? def.Rarity.Value : Rarity.Common;
        }

        private static RewardsConfig ConfigOf(ContentDatabase content)
        {
            if (content.Run == null || content.Run.Rewards == null)
            {
                throw new ArgumentException("内容数据里没有局编排参数(run.json 没有加载成功)。", nameof(content));
            }

            return content.Run.Rewards;
        }
    }
}
