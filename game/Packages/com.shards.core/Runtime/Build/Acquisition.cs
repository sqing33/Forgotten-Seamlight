using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>一次"获得物品"的结果种类。</summary>
    public enum AcquireStatus
    {
        /// <summary>已获得并生效。</summary>
        Acquired = 0,

        /// <summary>已拥有的加成升了一级。</summary>
        Upgraded = 1,

        /// <summary>
        /// 没有空位:什么都还没有改变,需要玩家决定替换(或丢弃)哪一件现有物品,或者放弃新物品。
        /// 见 <see cref="AcquireResult.Pending"/>。
        /// </summary>
        NeedsDecision = 2,

        /// <summary>不能获得(原因见 <see cref="AcquireResult.Rejection"/>),什么都没有改变。</summary>
        Rejected = 3,

        /// <summary>玩家放弃了新物品,什么都没有改变。</summary>
        Abandoned = 4,
    }

    /// <summary>不能获得的原因。</summary>
    public enum AcquireRejection
    {
        None = 0,

        /// <summary>已经拥有,且这类物品不能重复持有。</summary>
        AlreadyOwned = 1,

        /// <summary>加成已经满级。</summary>
        MaxLevel = 2,

        /// <summary>选择的替换对象或位置无效(不在候选里,或此刻不允许)。</summary>
        InvalidChoice = 3,

        /// <summary>这个待决定的获得已经处理过了。</summary>
        AlreadyResolved = 4,
    }

    /// <summary>一次"获得物品"的结果。</summary>
    public sealed class AcquireResult
    {
        private AcquireResult()
        {
        }

        public AcquireStatus Status { get; private set; }

        /// <summary>要获得的物品的定义。</summary>
        public ContentDef Def { get; private set; }

        /// <summary>获得后玩家手里的物品实例(武器、模组、遗物、加成或技能的实例);没有获得时为 null。</summary>
        public object Item { get; private set; }

        /// <summary>因为这次获得而被替换或丢弃的现有物品;没有时为 null。</summary>
        public object Removed { get; private set; }

        public AcquireRejection Rejection { get; private set; }

        /// <summary>需要玩家决定时的待决定项;其余情况为 null。</summary>
        public PendingAcquisition Pending { get; private set; }

        /// <summary>物品是否已经到了玩家手里(获得或升级)。</summary>
        public bool Succeeded
        {
            get { return Status == AcquireStatus.Acquired || Status == AcquireStatus.Upgraded; }
        }

        internal static AcquireResult Acquired(ContentDef def, object item)
        {
            return new AcquireResult { Status = AcquireStatus.Acquired, Def = def, Item = item };
        }

        internal static AcquireResult Replaced(ContentDef def, object item, object removed)
        {
            return new AcquireResult { Status = AcquireStatus.Acquired, Def = def, Item = item, Removed = removed };
        }

        internal static AcquireResult Upgraded(ContentDef def, object item)
        {
            return new AcquireResult { Status = AcquireStatus.Upgraded, Def = def, Item = item };
        }

        internal static AcquireResult NeedsDecision(PendingAcquisition pending)
        {
            return new AcquireResult { Status = AcquireStatus.NeedsDecision, Def = pending.Def, Pending = pending };
        }

        internal static AcquireResult Rejected(ContentDef def, AcquireRejection reason)
        {
            return new AcquireResult { Status = AcquireStatus.Rejected, Def = def, Rejection = reason };
        }

        internal static AcquireResult Abandoned(ContentDef def)
        {
            return new AcquireResult { Status = AcquireStatus.Abandoned, Def = def };
        }
    }

    /// <summary>
    /// 一次需要玩家决定的获得:武器栏位、遗物、主动技能槽已满,或模组储备已满。
    /// 界面把新物品和 <see cref="Candidates"/> 里可以被替换的现有物品并列展示,由玩家明确选择:
    /// <see cref="Replace"/> 换掉其中一件,(模组还可以)<see cref="PlaceInSlot"/> 装进一个空槽,或 <see cref="Abandon"/> 放弃新物品。
    /// 在玩家做出选择之前,构筑没有任何改变;规则核心不会替玩家丢弃任何物品。
    /// </summary>
    public sealed class PendingAcquisition
    {
        private static readonly ModSlotRef[] NoSlots = new ModSlotRef[0];

        private readonly PlayerBuild _build;

        internal PendingAcquisition(PlayerBuild build, ItemKind kind, ContentDef def, WeaponInstance weapon, List<object> candidates, List<ModSlotRef> emptySlots)
        {
            _build = build;
            Kind = kind;
            Def = def;
            Weapon = weapon;
            Candidates = candidates;
            EmptySlots = emptySlots != null ? (IReadOnlyList<ModSlotRef>)emptySlots : NoSlots;
        }

        /// <summary>新物品的种类。</summary>
        public ItemKind Kind { get; }

        /// <summary>新物品的定义。</summary>
        public ContentDef Def { get; }

        /// <summary>新物品是武器时,那把待拾取的武器;否则为 null。</summary>
        public WeaponInstance Weapon { get; }

        /// <summary>
        /// 可以被替换(模组是丢弃)的现有物品:<see cref="WeaponInstance"/>、<see cref="RelicInstance"/>、
        /// <see cref="SkillInstance"/> 或 <see cref="ModInstance"/>。
        /// </summary>
        public IReadOnlyList<object> Candidates { get; }

        /// <summary>新物品是模组时,可以直接装进去的空槽(当前房间有存活敌人时为空,因为战斗中不能装模组)。</summary>
        public IReadOnlyList<ModSlotRef> EmptySlots { get; }

        /// <summary>是否已经处理过(替换、装入空槽或放弃)。</summary>
        public bool IsResolved { get; private set; }

        /// <summary>
        /// 用新物品替换一件现有物品。武器:旧武器掉在房间里,它的模组回到储备;遗物、主动技能:旧的失效;
        /// 模组:丢弃选中的模组,新模组进入它原来的位置(储备,或它所在的那个槽)。
        /// 选择无效时返回 <see cref="AcquireStatus.Rejected"/>,待决定项保持未处理。
        /// </summary>
        public AcquireResult Replace(object existing, IReadOnlyList<ModInstance> discards = null)
        {
            if (IsResolved)
            {
                return AcquireResult.Rejected(Def, AcquireRejection.AlreadyResolved);
            }

            if (existing == null || !Contains(existing))
            {
                return AcquireResult.Rejected(Def, AcquireRejection.InvalidChoice);
            }

            if (Kind != ItemKind.Weapon && discards?.Count > 0)
                return AcquireResult.Rejected(Def, AcquireRejection.InvalidChoice);
            AcquireResult result = _build.ResolveReplace(this, existing, discards);
            if (result.Succeeded)
            {
                IsResolved = true;
            }

            return result;
        }

        /// <summary>把新模组直接装进一个空槽(只对模组有效)。</summary>
        public AcquireResult PlaceInSlot(WeaponInstance weapon, int slot)
        {
            if (IsResolved)
            {
                return AcquireResult.Rejected(Def, AcquireRejection.AlreadyResolved);
            }

            if (Kind != ItemKind.Mod)
            {
                return AcquireResult.Rejected(Def, AcquireRejection.InvalidChoice);
            }

            AcquireResult result = _build.ResolvePlace(this, weapon, slot);
            if (result.Succeeded)
            {
                IsResolved = true;
            }

            return result;
        }

        /// <summary>放弃新物品。构筑保持原样。</summary>
        public AcquireResult Abandon()
        {
            if (IsResolved)
            {
                return AcquireResult.Rejected(Def, AcquireRejection.AlreadyResolved);
            }

            IsResolved = true;
            return AcquireResult.Abandoned(Def);
        }

        private bool Contains(object existing)
        {
            for (int i = 0; i < Candidates.Count; i++)
            {
                if (ReferenceEquals(Candidates[i], existing))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>构筑发生了哪一种变化。</summary>
    public enum BuildChangeKind
    {
        WeaponPickedUp = 0,
        WeaponReplaced = 1,
        WeaponCapacityRaised = 2,
        ModAcquired = 3,
        ModInstalled = 4,
        ModUninstalled = 5,
        ModDiscarded = 6,
        RelicAcquired = 7,
        RelicRemoved = 8,
        BoonAcquired = 9,
        BoonUpgraded = 10,
        SkillEquipped = 11,
        SkillRemoved = 12,
    }

    /// <summary>构筑发生了变化。界面(HUD、构筑面板)据此刷新。</summary>
    public sealed class BuildChangedEvent
    {
        public BuildChangedEvent(PlayerBuild build, BuildChangeKind kind, object item)
        {
            Build = build;
            Kind = kind;
            Item = item;
        }

        public PlayerBuild Build { get; }

        public BuildChangeKind Kind { get; }

        /// <summary>发生变化的物品实例;与具体物品无关时为 null。</summary>
        public object Item { get; }
    }
}
