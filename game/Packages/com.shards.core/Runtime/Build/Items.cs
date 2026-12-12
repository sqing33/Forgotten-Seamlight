using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Build
{
    /// <summary>
    /// 遗物的行为。遗物作用于角色:获得后立即并持续生效,不需要装配。
    /// 实现里只通过 <see cref="ItemContext.Effects"/> 添加修正器和订阅;遗物被替换掉时这些效果自动撤销。
    /// </summary>
    public interface IRelicBehavior : IBehaviorValidation
    {
        /// <summary>遗物开始生效。</summary>
        void Activate(RelicContext context);
    }

    /// <summary>遗物行为类拿到的环境。</summary>
    public sealed class RelicContext : ItemContext
    {
        internal RelicContext(PlayerBuild build, RelicInstance relic, ItemEffects effects) : base(build, effects)
        {
            Relic = relic;
        }

        public RelicInstance Relic { get; }

        public RelicDef Def
        {
            get { return Relic.Def; }
        }

        public override float Value(string key)
        {
            return Relic.Def.GetValue(key);
        }
    }

    /// <summary>玩家携带的一件遗物。</summary>
    public sealed class RelicInstance
    {
        internal RelicInstance(RelicDef def)
        {
            Def = def;
        }

        public RelicDef Def { get; }

        internal ItemEffects Effects { get; set; }
    }

    /// <summary>玩家携带的全部遗物。数量有上限;达到上限后获得新遗物要替换一件现有的,或放弃。</summary>
    public sealed class RelicCollection
    {
        private readonly PlayerBuild _build;
        private readonly List<RelicInstance> _items = new List<RelicInstance>();

        internal RelicCollection(PlayerBuild build)
        {
            _build = build;
            Limit = build.Config.Relics.CarryLimit;
        }

        /// <summary>遗物携带上限。</summary>
        public int Limit { get; }

        /// <summary>携带的遗物,按获得先后。</summary>
        public IReadOnlyList<RelicInstance> Items
        {
            get { return _items; }
        }

        public bool IsFull
        {
            get { return _items.Count >= Limit; }
        }

        /// <summary>是否携带着某件遗物(按定义 id)。</summary>
        public bool Has(string relicDefId)
        {
            return Find(relicDefId) != null;
        }

        public RelicInstance Find(string relicDefId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Def.Id, relicDefId, StringComparison.Ordinal))
                {
                    return _items[i];
                }
            }

            return null;
        }

        /// <summary>加入一件遗物并立即生效。index 小于 0 时加在末尾。</summary>
        internal RelicInstance Add(RelicDef def, int index)
        {
            var relic = new RelicInstance(def);
            if (index >= 0 && index <= _items.Count)
            {
                _items.Insert(index, relic);
            }
            else
            {
                _items.Add(relic);
            }

            relic.Effects = new ItemEffects(relic, _build.Context.Bus);
            var behavior = _build.Context.Behaviors.Create<IRelicBehavior>(def.Behavior);
            behavior.Activate(new RelicContext(_build, relic, relic.Effects));
            return relic;
        }

        /// <summary>移除一件遗物,它的效果随之撤销。返回它原来的位置。</summary>
        internal int Remove(RelicInstance relic)
        {
            int index = _items.IndexOf(relic);
            if (index < 0)
            {
                return -1;
            }

            _items.RemoveAt(index);
            if (relic.Effects != null)
            {
                relic.Effects.Revoke();
                relic.Effects = null;
            }

            return index;
        }

        internal void Tick(float dt)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Effects != null)
                {
                    _items[i].Effects.Tick(dt);
                }
            }
        }
    }

    /// <summary>
    /// 加成的行为。加成强化角色的某一种操作,对携带的所有武器生效,所以效果加在角色这一层
    /// (角色的属性表、角色的附魔、按"攻击者是玩家"过滤的事件订阅),而不是某一把武器上。
    /// 升级时旧等级的效果整体撤销,再按新等级重新启用。
    /// </summary>
    public interface IBoonBehavior : IBehaviorValidation
    {
        /// <summary>加成按 <see cref="BoonContext.Level"/> 开始生效。</summary>
        void Apply(BoonContext context);
    }

    /// <summary>加成行为类拿到的环境。</summary>
    public sealed class BoonContext : ItemContext
    {
        internal BoonContext(PlayerBuild build, BoonInstance boon, int previousLevel, ItemEffects effects) : base(build, effects)
        {
            Boon = boon;
            PreviousLevel = previousLevel;
        }

        public BoonInstance Boon { get; }

        public BoonDef Def
        {
            get { return Boon.Def; }
        }

        /// <summary>当前等级,从 1 起。</summary>
        public int Level
        {
            get { return Boon.Level; }
        }

        /// <summary>这次生效之前的等级;刚获得时为 0。</summary>
        public int PreviousLevel { get; }

        /// <summary>当前等级下的数值。</summary>
        public override float Value(string key)
        {
            return Boon.Def.GetLevelValue(Boon.Level, key);
        }

        /// <summary>某一等级下的数值;等级为 0(还没有获得)时返回 0。</summary>
        public float ValueAt(int level, string key)
        {
            return level <= 0 ? 0f : Boon.Def.GetLevelValue(level, key);
        }
    }

    /// <summary>玩家拥有的一个加成及其等级。</summary>
    public sealed class BoonInstance
    {
        internal BoonInstance(BoonDef def)
        {
            Def = def;
        }

        public BoonDef Def { get; }

        /// <summary>当前等级,从 1 起。</summary>
        public int Level { get; internal set; }

        public bool IsMaxLevel
        {
            get { return Level >= Def.MaxLevel; }
        }

        internal ItemEffects Effects { get; set; }
    }

    /// <summary>玩家拥有的全部加成。没有携带上限;再次选到已拥有的加成时升一级,直到最高等级。</summary>
    public sealed class BoonCollection
    {
        private readonly PlayerBuild _build;
        private readonly List<BoonInstance> _items = new List<BoonInstance>();

        internal BoonCollection(PlayerBuild build)
        {
            _build = build;
        }

        /// <summary>拥有的加成,按获得先后。</summary>
        public IReadOnlyList<BoonInstance> Items
        {
            get { return _items; }
        }

        public BoonInstance Find(string boonDefId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Def.Id, boonDefId, StringComparison.Ordinal))
                {
                    return _items[i];
                }
            }

            return null;
        }

        /// <summary>某个加成当前的等级;没有时为 0。</summary>
        public int LevelOf(string boonDefId)
        {
            BoonInstance boon = Find(boonDefId);
            return boon == null ? 0 : boon.Level;
        }

        /// <summary>获得一个加成,或把已有的升一级。已满级时返回 null,什么都不改变。</summary>
        internal BoonInstance AddOrUpgrade(BoonDef def)
        {
            BoonInstance boon = Find(def.Id);
            if (boon == null)
            {
                boon = new BoonInstance(def);
                _items.Add(boon);
            }
            else if (boon.IsMaxLevel)
            {
                return null;
            }

            int previous = boon.Level;
            if (boon.Effects != null)
            {
                boon.Effects.Revoke();
            }

            boon.Level = previous + 1;
            boon.Effects = new ItemEffects(boon, _build.Context.Bus);
            var behavior = _build.Context.Behaviors.Create<IBoonBehavior>(def.Behavior);
            behavior.Apply(new BoonContext(_build, boon, previous, boon.Effects));
            return boon;
        }

        internal void Tick(float dt)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Effects != null)
                {
                    _items[i].Effects.Tick(dt);
                }
            }
        }
    }

    /// <summary>
    /// 主动技能的行为。主动技能是角色自身的招式:效果和冷却都不依赖手持的武器。
    /// 需要在场景里生成东西(冲击波的范围、掷出的刃)时,发出请求事件,由游戏层去实现。
    /// </summary>
    public interface ISkillBehavior : IBehaviorValidation
    {
        /// <summary>技能释放。冷却已经由技能槽开始计时。</summary>
        void Use(SkillContext context);
    }

    /// <summary>主动技能行为类拿到的环境。</summary>
    public sealed class SkillContext : ItemContext
    {
        internal SkillContext(PlayerBuild build, SkillInstance skill) : base(build, null)
        {
            Skill = skill;
        }

        public SkillInstance Skill { get; }

        public SkillDef Def
        {
            get { return Skill.Def; }
        }

        public override float Value(string key)
        {
            return Skill.Def.GetValue(key);
        }
    }

    /// <summary>装在主动技能槽里的一个技能。</summary>
    public sealed class SkillInstance
    {
        internal SkillInstance(SkillDef def, int slot)
        {
            Def = def;
            Slot = slot;
        }

        public SkillDef Def { get; }

        /// <summary>所在的技能槽,从 0 起。</summary>
        public int Slot { get; }

        /// <summary>冷却的键。</summary>
        public string CooldownKey
        {
            get { return CooldownKeys.ActiveSkill(Slot); }
        }

        internal ISkillBehavior Behavior { get; set; }
    }

    /// <summary>
    /// 角色的主动技能槽。每个槽装一个技能,对应一个固定按键,以冷却限制使用。
    /// 冷却登记在构筑的冷却簿里,和手持哪把武器无关:换武不会重置或暂停它。
    /// </summary>
    public sealed class SkillLoadout
    {
        private readonly PlayerBuild _build;
        private readonly SkillInstance[] _slots;

        internal SkillLoadout(PlayerBuild build)
        {
            _build = build;
            _slots = new SkillInstance[build.Config.Skills.Slots];
        }

        /// <summary>主动技能槽的数量。</summary>
        public int SlotCount
        {
            get { return _slots.Length; }
        }

        /// <summary>各槽里的技能;空槽为 null。</summary>
        public IReadOnlyList<SkillInstance> Slots
        {
            get { return _slots; }
        }

        /// <summary>已装的技能,按槽位顺序。</summary>
        public List<SkillInstance> GetEquipped()
        {
            var list = new List<SkillInstance>();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null)
                {
                    list.Add(_slots[i]);
                }
            }

            return list;
        }

        public SkillInstance Get(int slot)
        {
            return slot >= 0 && slot < _slots.Length ? _slots[slot] : null;
        }

        /// <summary>是否装着某个技能(按定义 id)。</summary>
        public bool Has(string skillDefId)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null && string.Equals(_slots[i].Def.Id, skillDefId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>第一个空槽;没有空槽时为 -1。</summary>
        public int FirstEmptySlot()
        {
            return Array.IndexOf(_slots, null);
        }

        /// <summary>某个槽里技能的冷却;空槽返回 null。界面据此显示主动技能冷却。</summary>
        public Cooldown CooldownOf(int slot)
        {
            SkillInstance skill = Get(slot);
            return skill == null ? null : _build.Cooldowns.Get(skill.CooldownKey);
        }

        /// <summary>
        /// 按下某个槽的主动技能键。技能不在冷却中且角色能行动时释放并进入冷却;
        /// 冷却中会发出"仍在冷却"的事件并返回 false。
        /// </summary>
        public bool TryUse(int slot)
        {
            SkillInstance skill = Get(slot);
            if (skill == null || !_build.Player.CanAct)
            {
                return false;
            }

            float scale = _build.Player.Stats.Get(StatIds.ActiveSkillCooldown);
            if (!_build.Cooldowns.TryTrigger(skill.CooldownKey, scale))
            {
                return false;
            }

            skill.Behavior.Use(new SkillContext(_build, skill));
            _build.Context.Bus.Publish(new ActiveSkillUsedEvent(skill));
            return true;
        }

        /// <summary>把一个技能装进某个槽(替换掉原来的)。新技能立即可用。</summary>
        internal SkillInstance Equip(SkillDef def, int slot)
        {
            var skill = new SkillInstance(def, slot);
            skill.Behavior = _build.Context.Behaviors.Create<ISkillBehavior>(def.Behavior);
            _slots[slot] = skill;
            _build.Cooldowns.Register(skill.CooldownKey, def.Cooldown).Reset();
            return skill;
        }
    }

    /// <summary>释放了主动技能。</summary>
    public sealed class ActiveSkillUsedEvent
    {
        public ActiveSkillUsedEvent(SkillInstance skill)
        {
            Skill = skill;
        }

        public SkillInstance Skill { get; }
    }
}
