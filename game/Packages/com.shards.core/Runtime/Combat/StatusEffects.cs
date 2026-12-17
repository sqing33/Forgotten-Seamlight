using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>规则核心内置的状态效果 id,与 statuses.json 里的 id 对应。</summary>
    public static class StatusIds
    {
        /// <summary>燃烧:持续伤害。</summary>
        public const string Burn = "status.burn";

        /// <summary>冰冻:减速,叠满后冻结。</summary>
        public const string Freeze = "status.freeze";

        /// <summary>失衡:短时间内受到的伤害提高。</summary>
        public const string OffBalance = "status.offbalance";

        /// <summary>感电:受到武器命中时把伤害传导给附近的敌人。</summary>
        public const string Shock = "status.shock";

        /// <summary>中毒:可叠加的持续伤害,随时间衰减层数。</summary>
        public const string Poison = "status.poison";
    }

    /// <summary>状态效果被移除的原因。</summary>
    public enum StatusRemoveReason
    {
        /// <summary>持续时间结束。</summary>
        Expired = 0,

        /// <summary>被主动清除。</summary>
        Removed = 1,

        /// <summary>持有者死亡。</summary>
        OwnerDied = 2,
    }

    /// <summary>
    /// 状态效果的行为。每个状态实例有自己的一个行为对象,可以在字段里保存这个实例的运行状态。
    /// </summary>
    public interface IStatusBehavior : IBehaviorValidation
    {
        /// <summary>状态第一次加到单位上。</summary>
        void OnApplied(StatusInstance status);

        /// <summary>已有的状态是否接受再次施加(例如冻结期间不再叠层)。</summary>
        bool AcceptsReapply(StatusInstance status);

        /// <summary>已有的状态被再次施加:层数已更新、持续时间已刷新。</summary>
        void OnReapplied(StatusInstance status, int previousStacks);

        /// <summary>经过 dt 秒游戏时间。</summary>
        void OnTick(StatusInstance status, float dt);

        /// <summary>状态被移除。通过 <see cref="StatusInstance.Scope"/> 加的修正器会自动撤销。</summary>
        void OnRemoved(StatusInstance status, StatusRemoveReason reason);
    }

    /// <summary>行为类的基类,默认什么都不做。</summary>
    public abstract class StatusBehavior : IStatusBehavior
    {
        public virtual void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        public virtual void OnApplied(StatusInstance status)
        {
        }

        public virtual bool AcceptsReapply(StatusInstance status)
        {
            return true;
        }

        public virtual void OnReapplied(StatusInstance status, int previousStacks)
        {
        }

        public virtual void OnTick(StatusInstance status, float dt)
        {
        }

        public virtual void OnRemoved(StatusInstance status, StatusRemoveReason reason)
        {
        }

        /// <summary>要求定义里有某个数值字段且大于 0。</summary>
        protected static void RequirePositiveValue(ContentDef def, ContentIssueReporter issues, string key)
        {
            if (!def.HasValue(key))
            {
                issues.Invalid("values." + key, "行为 " + def.Behavior + " 需要这个数值字段");
                return;
            }

            issues.RequirePositive("values." + key, def.GetValue(key));
        }
    }

    /// <summary>单位身上的一个状态效果实例。</summary>
    public sealed class StatusInstance
    {
        internal StatusInstance(StatusDef def, CombatUnit owner, CombatUnit source, CombatContext context, IStatusBehavior behavior)
        {
            Def = def;
            Owner = owner;
            Source = source;
            Context = context;
            Behavior = behavior;
            Scope = new EffectScope(this, context.Bus);
            IsActive = true;
        }

        public StatusDef Def { get; }

        public string Id
        {
            get { return Def.Id; }
        }

        /// <summary>带着这个状态的单位。</summary>
        public CombatUnit Owner { get; }

        /// <summary>施加者;没有施加者时为 null。再次施加时更新为最近一次的施加者。</summary>
        public CombatUnit Source { get; internal set; }

        public CombatContext Context { get; }

        /// <summary>当前层数。</summary>
        public int Stacks { get; internal set; }

        /// <summary>剩余持续时间(秒)。行为类可以改写它(例如冻结开始时改成冻结时长)。</summary>
        public float Remaining { get; set; }

        /// <summary>这个状态名下的修正器和订阅;状态移除时一并撤销。</summary>
        public EffectScope Scope { get; }

        /// <summary>是否还在单位身上。</summary>
        public bool IsActive { get; internal set; }

        internal IStatusBehavior Behavior { get; }
    }

    /// <summary>一个单位身上的全部状态效果。</summary>
    public sealed class StatusController
    {
        private readonly CombatUnit _owner;
        private readonly CombatContext _context;
        private readonly List<StatusInstance> _active = new List<StatusInstance>();

        internal StatusController(CombatUnit owner, CombatContext context)
        {
            _owner = owner;
            _context = context;
        }

        /// <summary>当前身上的全部状态,按施加先后。界面据此显示状态图标与层数。</summary>
        public IReadOnlyList<StatusInstance> Active
        {
            get { return _active; }
        }

        public StatusInstance Get(string statusId)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                if (string.Equals(_active[i].Def.Id, statusId, StringComparison.Ordinal))
                {
                    return _active[i];
                }
            }

            return null;
        }

        public bool Has(string statusId)
        {
            return Get(statusId) != null;
        }

        /// <summary>某个状态当前的层数;没有时为 0。</summary>
        public int GetStacks(string statusId)
        {
            StatusInstance status = Get(statusId);
            return status == null ? 0 : status.Stacks;
        }

        /// <summary>
        /// 施加状态。已有同一状态时叠加层数(不超过上限)并刷新持续时间。
        /// 返回单位身上的状态实例;没有施加成功(单位已死亡、被订阅者取消)时返回 null。
        /// </summary>
        /// <param name="statusId">状态 id,见 statuses.json。</param>
        /// <param name="stacks">施加的层数。</param>
        /// <param name="source">施加者,可以为 null。</param>
        public StatusInstance Apply(string statusId, int stacks, CombatUnit source)
        {
            if (_owner.IsDead || stacks <= 0)
            {
                return null;
            }

            StatusDef def = _context.Content.Statuses.Get(statusId);
            var applying = new StatusApplyingEvent(_owner, def, stacks, source);
            _context.Bus.Publish(applying);
            if (applying.Cancel || applying.Stacks <= 0)
            {
                return null;
            }

            StatusInstance status = Get(statusId);
            if (status == null)
            {
                var behavior = _context.Behaviors.Create<IStatusBehavior>(def.Behavior);
                status = new StatusInstance(def, _owner, source, _context, behavior);
                status.Stacks = Math.Min(def.MaxStacks, applying.Stacks);
                status.Remaining = def.Duration;
                _active.Add(status);
                behavior.OnApplied(status);
                _context.Bus.Publish(new StatusAppliedEvent(status, 0));
                return status;
            }

            if (!status.Behavior.AcceptsReapply(status))
            {
                return status;
            }

            int previous = status.Stacks;
            status.Stacks = Math.Min(def.MaxStacks, previous + applying.Stacks);
            status.Remaining = def.Duration;
            if (source != null)
            {
                status.Source = source;
            }

            status.Behavior.OnReapplied(status, previous);
            _context.Bus.Publish(new StatusAppliedEvent(status, previous));
            return status;
        }

        /// <summary>清除一个状态。身上没有时返回 false。</summary>
        public bool Remove(string statusId)
        {
            StatusInstance status = Get(statusId);
            if (status == null)
            {
                return false;
            }

            Remove(status, StatusRemoveReason.Removed);
            return true;
        }

        /// <summary>清除全部状态。</summary>
        public void Clear(StatusRemoveReason reason)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (i < _active.Count)
                {
                    Remove(_active[i], reason);
                }
            }
        }

        /// <summary>经过 dt 秒游戏时间。</summary>
        public void Tick(float dt)
        {
            if (!(dt > 0f) || _active.Count == 0)
            {
                return;
            }

            StatusInstance[] snapshot = _active.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                StatusInstance status = snapshot[i];
                if (!status.IsActive)
                {
                    continue;
                }

                status.Behavior.OnTick(status, dt);
                if (!status.IsActive)
                {
                    continue;
                }

                status.Remaining -= dt;
                if (status.Remaining <= 0f)
                {
                    Remove(status, StatusRemoveReason.Expired);
                }
            }
        }

        private void Remove(StatusInstance status, StatusRemoveReason reason)
        {
            if (!status.IsActive)
            {
                return;
            }

            status.IsActive = false;
            _active.Remove(status);
            status.Behavior.OnRemoved(status, reason);
            status.Scope.Revoke();
            _context.Bus.Publish(new StatusRemovedEvent(status, reason));
        }
    }

    /// <summary>
    /// 燃烧:持续时间内按固定间隔造成状态伤害。数值:tickInterval(间隔秒数)、damagePerTick(每层每跳伤害)。
    /// 伤害走伤害管线,种类为状态伤害,不暴击;施加者的"状态伤害倍率"属性对它生效。
    /// </summary>
    public sealed class BurnBehavior : StatusBehavior
    {
        public const string BehaviorId = "status.burn";
        public const string TickInterval = "tickInterval";
        public const string DamagePerTick = "damagePerTick";

        // 浮点累加的容差:避免最后一跳因为 1e-6 量级的误差落到持续时间之外。
        private const float Epsilon = 1e-4f;

        private float _untilNextTick;

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            RequirePositiveValue(def, issues, TickInterval);
            RequirePositiveValue(def, issues, DamagePerTick);
        }

        public override void OnApplied(StatusInstance status)
        {
            _untilNextTick = status.Def.GetValue(TickInterval);
        }

        public override void OnTick(StatusInstance status, float dt)
        {
            float interval = status.Def.GetValue(TickInterval);
            float step = Math.Min(dt, Math.Max(0f, status.Remaining));
            _untilNextTick -= step;
            while (_untilNextTick <= Epsilon && status.IsActive && !status.Owner.IsDead)
            {
                _untilNextTick += interval;
                status.Context.Hits.Resolve(new HitRequest
                {
                    Attacker = status.Source,
                    AttackFaction = status.Source != null ? status.Source.Faction : Faction.Neutral,
                    Target = status.Owner,
                    BaseDamage = status.Def.GetValue(DamagePerTick) * status.Stacks,
                    Kind = AttackKind.Status,
                    StatusId = status.Def.Id,
                    CanCrit = false,
                });
            }
        }
    }

    /// <summary>
    /// 冰冻:每层降低移动速度;叠到层数上限时冻结一小段时间,期间不能行动,之后层数清空。
    /// 数值:slowPerStack(每层降低的移动速度比例)、freezeDuration(冻结秒数)。
    /// 施加者的"冻结持续时间倍率"属性对冻结时长生效。冻结期间不再接受新的层数。
    /// </summary>
    public sealed class FreezeBehavior : StatusBehavior
    {
        public const string BehaviorId = "status.freeze";
        public const string SlowPerStack = "slowPerStack";
        public const string FreezeDuration = "freezeDuration";

        private StatModifier _slow;
        private bool _frozen;

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            RequirePositiveValue(def, issues, SlowPerStack);
            RequirePositiveValue(def, issues, FreezeDuration);
            var status = def as StatusDef;
            if (status != null && def.HasValue(SlowPerStack) && def.GetValue(SlowPerStack) * (status.MaxStacks - 1) >= 1f)
            {
                issues.Invalid("values." + SlowPerStack, "冻结前的最大减速必须小于 100%(slowPerStack × (maxStacks − 1) < 1)");
            }
        }

        public override void OnApplied(StatusInstance status)
        {
            Refresh(status);
        }

        public override bool AcceptsReapply(StatusInstance status)
        {
            return !_frozen;
        }

        public override void OnReapplied(StatusInstance status, int previousStacks)
        {
            Refresh(status);
        }

        public override void OnRemoved(StatusInstance status, StatusRemoveReason reason)
        {
            if (_frozen)
            {
                _frozen = false;
                status.Owner.SetFrozen(false);
                status.Context.Bus.Publish(new UnitThawedEvent(status.Owner));
            }
        }

        private void Refresh(StatusInstance status)
        {
            if (_slow != null)
            {
                status.Owner.Stats.Remove(_slow);
                _slow = null;
            }

            if (status.Stacks >= status.Def.MaxStacks)
            {
                float scale = status.Source != null ? status.Source.Stats.Get(StatIds.FreezeDurationDealt) : 1f;
                float duration = status.Owner.LimitControlLoss(status.Def.GetValue(FreezeDuration) * scale);
                if (!(duration > 0f))
                {
                    // 已经到连续失控上限:这次不冻结,层数清空。
                    status.Remaining = 0f;
                    return;
                }

                _frozen = true;
                status.Remaining = duration;
                status.Owner.SetFrozen(true);
                status.Context.Bus.Publish(new UnitFrozenEvent(status.Owner, status.Source, duration));
                return;
            }

            float factor = 1f - status.Def.GetValue(SlowPerStack) * status.Stacks;
            _slow = status.Scope.AddModifier(status.Owner.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, Math.Max(0f, factor));
        }
    }

    /// <summary>
    /// 失衡:持续时间内受到的伤害提高。数值:damageTakenMultiplier(受到伤害的倍率)。
    /// </summary>
    public sealed class OffBalanceBehavior : StatusBehavior
    {
        public const string BehaviorId = "status.offbalance";
        public const string DamageTakenMultiplier = "damageTakenMultiplier";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            RequirePositiveValue(def, issues, DamageTakenMultiplier);
            if (def.HasValue(DamageTakenMultiplier) && def.GetValue(DamageTakenMultiplier) <= 1f)
            {
                issues.Invalid("values." + DamageTakenMultiplier, "失衡必须提高受到的伤害(倍率大于 1)");
            }
        }

        public override void OnApplied(StatusInstance status)
        {
            status.Scope.AddModifier(status.Owner.Stats, StatIds.DamageTaken, ModifierKind.Multiply, status.Def.GetValue(DamageTakenMultiplier));
        }
    }


    /// <summary>
    /// 感电:受到武器直接命中时,将伤害传导给附近的敌人,并给它们附加感电层数。
    /// 数值:radius(传导半径)、damage(每层传导的基础伤害)、conductStacks(传导附加的层数)。
    /// 传导本身是范围效果,不会再次引发传导,避免两个感电单位之间无限回响。
    /// </summary>
    public sealed class ShockBehavior : StatusBehavior
    {
        public const string BehaviorId = "status.shock";
        public const string Radius = "radius";
        public const string Damage = "damage";
        public const string ConductStacks = "conductStacks";
        public const string ConductVisual = "burst_shock";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            RequirePositiveValue(def, issues, Radius);
            RequirePositiveValue(def, issues, Damage);
            RequirePositiveValue(def, issues, ConductStacks);
        }

        public override void OnApplied(StatusInstance status)
        {
            status.Scope.Subscribe<AfterHitEvent>(evt => Conduct(status, evt));
        }

        private static void Conduct(StatusInstance status, AfterHitEvent evt)
        {
            if (!status.IsActive || evt == null || evt.Result == null || !ReferenceEquals(evt.Hit.Target, status.Owner))
            {
                return;
            }

            // 只有武器的直接命中触发传导;感电自身的范围伤害是技能类,不会再触发。
            if (evt.Hit.Kind != AttackKind.Melee && evt.Hit.Kind != AttackKind.Ranged)
            {
                return;
            }

            if (evt.Result.Outcome != HitOutcome.Damaged || !(evt.Result.HealthLost > 0f) || status.Owner.IsDead)
            {
                return;
            }

            CombatUnit source = status.Source ?? status.Owner;
            int stacks = Math.Max(1, (int)Math.Round(status.Def.GetValue(ConductStacks)));
            status.Context.Bus.Publish(new AreaEffectRequest(source, status.Def.GetValue(Radius))
            {
                Anchor = EffectAnchor.Unit,
                AnchorUnit = status.Owner,
                BaseDamage = status.Def.GetValue(Damage) * status.Stacks,
                Visual = ConductVisual,
                Statuses = new List<StatusApplication> { new StatusApplication(status.Def.Id, stacks) },
            });
        }
    }

    /// <summary>
    /// 中毒:持续时间内按固定间隔造成每层伤害,并每隔一段时间衰减一层;层数减到 0 时状态结束。
    /// 数值:tickInterval(伤害间隔秒数)、damagePerStack(每层每跳伤害)、decayInterval(衰减间隔秒数)。
    /// 伤害走伤害管线,种类为状态伤害,不暴击;施加者的"状态伤害倍率"属性对它生效。
    /// </summary>
    public sealed class PoisonBehavior : StatusBehavior
    {
        public const string BehaviorId = "status.poison";
        public const string TickInterval = "tickInterval";
        public const string DamagePerStack = "damagePerStack";
        public const string DecayInterval = "decayInterval";

        private const float Epsilon = 1e-4f;

        private float _untilDamage;
        private float _untilDecay;

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            RequirePositiveValue(def, issues, TickInterval);
            RequirePositiveValue(def, issues, DamagePerStack);
            RequirePositiveValue(def, issues, DecayInterval);
        }

        public override void OnApplied(StatusInstance status)
        {
            _untilDamage = status.Def.GetValue(TickInterval);
            _untilDecay = status.Def.GetValue(DecayInterval);
        }

        public override void OnReapplied(StatusInstance status, int previousStacks)
        {
            // 再次施加刷新持续时间,同时让衰减计时重新开始,方便重新叠毒。
            _untilDecay = status.Def.GetValue(DecayInterval);
        }

        public override void OnTick(StatusInstance status, float dt)
        {
            float damageInterval = Math.Max(Epsilon, status.Def.GetValue(TickInterval));
            float decayInterval = Math.Max(Epsilon, status.Def.GetValue(DecayInterval));
            float step = Math.Min(dt, Math.Max(0f, status.Remaining));

            _untilDamage -= step;
            while (_untilDamage <= Epsilon && status.IsActive && !status.Owner.IsDead)
            {
                _untilDamage += damageInterval;
                status.Context.Hits.Resolve(new HitRequest
                {
                    Attacker = status.Source,
                    AttackFaction = status.Source != null ? status.Source.Faction : Faction.Neutral,
                    Target = status.Owner,
                    BaseDamage = status.Def.GetValue(DamagePerStack) * status.Stacks,
                    Kind = AttackKind.Status,
                    StatusId = status.Def.Id,
                    CanCrit = false,
                });
            }

            if (!status.IsActive || status.Owner.IsDead)
            {
                return;
            }

            _untilDecay -= step;
            while (_untilDecay <= Epsilon && status.IsActive)
            {
                _untilDecay += decayInterval;
                if (status.Stacks > 0)
                {
                    status.Stacks--;
                }

                if (status.Stacks <= 0)
                {
                    status.Remaining = 0f;
                    break;
                }
            }
        }
    }

    /// <summary>状态效果行为的注册。</summary>
    public static class StatusBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IStatusBehavior>(BurnBehavior.BehaviorId, () => new BurnBehavior());
            registry.Register<IStatusBehavior>(FreezeBehavior.BehaviorId, () => new FreezeBehavior());
            registry.Register<IStatusBehavior>(OffBalanceBehavior.BehaviorId, () => new OffBalanceBehavior());
            registry.Register<IStatusBehavior>(ShockBehavior.BehaviorId, () => new ShockBehavior());
            registry.Register<IStatusBehavior>(PoisonBehavior.BehaviorId, () => new PoisonBehavior());
        }
    }

    /// <summary>即将施加状态。订阅者可以改层数,或把 <see cref="Cancel"/> 设为 true 阻止施加。</summary>
    public sealed class StatusApplyingEvent
    {
        public StatusApplyingEvent(CombatUnit target, StatusDef def, int stacks, CombatUnit source)
        {
            Target = target;
            Def = def;
            Stacks = stacks;
            Source = source;
        }

        public CombatUnit Target { get; }

        public StatusDef Def { get; }

        public CombatUnit Source { get; }

        public int Stacks { get; set; }

        public bool Cancel { get; set; }
    }

    /// <summary>状态已施加或已叠层。界面据此显示状态图标与层数。</summary>
    public sealed class StatusAppliedEvent
    {
        public StatusAppliedEvent(StatusInstance status, int previousStacks)
        {
            Status = status;
            PreviousStacks = previousStacks;
        }

        public StatusInstance Status { get; }

        /// <summary>施加前的层数;0 表示这是新加上的状态。</summary>
        public int PreviousStacks { get; }

        public bool IsNew
        {
            get { return PreviousStacks == 0; }
        }
    }

    /// <summary>状态已移除。</summary>
    public sealed class StatusRemovedEvent
    {
        public StatusRemovedEvent(StatusInstance status, StatusRemoveReason reason)
        {
            Status = status;
            Reason = reason;
        }

        public StatusInstance Status { get; }

        public StatusRemoveReason Reason { get; }
    }

    /// <summary>单位被冻结。</summary>
    public sealed class UnitFrozenEvent
    {
        public UnitFrozenEvent(CombatUnit unit, CombatUnit source, float duration)
        {
            Unit = unit;
            Source = source;
            Duration = duration;
        }

        public CombatUnit Unit { get; }

        public CombatUnit Source { get; }

        /// <summary>冻结时长(秒)。</summary>
        public float Duration { get; }
    }

    /// <summary>单位解冻。</summary>
    public sealed class UnitThawedEvent
    {
        public UnitThawedEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
    }
}
