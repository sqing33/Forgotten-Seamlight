using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Combat
{
    /// <summary>攻击时间轴的阶段(D8)。</summary>
    public enum AttackPhase
    {
        None = 0,

        /// <summary>起手。敌人的攻击在这一段显示预警。</summary>
        Windup = 1,

        /// <summary>生效窗口。游戏层在这一段里做判定形状的重叠查询。</summary>
        Active = 2,

        /// <summary>收招。</summary>
        Recovery = 3,
    }

    /// <summary>判定形状的种类。</summary>
    public enum HitShapeKind
    {
        /// <summary>扇形:radius、angle。</summary>
        Sector = 0,

        /// <summary>盒:length、width。</summary>
        Box = 1,

        /// <summary>球:radius。</summary>
        Sphere = 2,

        /// <summary>线:length,radius 为线的粗细。</summary>
        Line = 3,
    }

    /// <summary>
    /// 生效窗口内的判定形状参数。长度单位是米,角度单位是度,形状以攻击者为原点、朝攻击方向摆放。
    /// 规则核心只保存这些参数;实际的重叠查询在游戏层。
    /// </summary>
    public sealed class HitShapeDef
    {
        [JsonProperty(Required = Required.Always)]
        public HitShapeKind Kind { get; set; }

        /// <summary>半径(扇形、球),或线的粗细(线)。</summary>
        public float Radius { get; set; }

        /// <summary>扇形的张角(度)。</summary>
        public float Angle { get; set; }

        /// <summary>沿攻击方向的长度(盒、线)。</summary>
        public float Length { get; set; }

        /// <summary>垂直于攻击方向的宽度(盒)。</summary>
        public float Width { get; set; }

        /// <summary>竖直方向的高度。0 表示用游戏层的缺省高度;2D 俯视档位下不使用。</summary>
        public float Height { get; set; }

        /// <summary>形状原点沿攻击方向离攻击者多远。</summary>
        public float Offset { get; set; }

        /// <summary>沿攻击方向能够到的最远距离。</summary>
        [JsonIgnore]
        public float Reach
        {
            get
            {
                switch (Kind)
                {
                    case HitShapeKind.Box:
                    case HitShapeKind.Line:
                        return Offset + Length;
                    default:
                        return Offset + Radius;
                }
            }
        }

        /// <summary>形状在活动平面上覆盖的面积,用来比较两个判定范围的大小。</summary>
        [JsonIgnore]
        public float Coverage
        {
            get
            {
                switch (Kind)
                {
                    case HitShapeKind.Sector:
                        return (float)(Math.PI * Radius * Radius * (Angle / 360.0));
                    case HitShapeKind.Sphere:
                        return (float)(Math.PI * Radius * Radius);
                    case HitShapeKind.Box:
                        return Length * Width;
                    default:
                        return Length * Math.Max(2f * Radius, 0.01f);
                }
            }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireNonNegative(prefix + ".offset", Offset);
            issues.RequireNonNegative(prefix + ".height", Height);
            switch (Kind)
            {
                case HitShapeKind.Sector:
                    issues.RequirePositive(prefix + ".radius", Radius);
                    if (!(Angle > 0f && Angle <= 360f))
                    {
                        issues.Invalid(prefix + ".angle", "扇形的张角必须大于 0 且不超过 360 度");
                    }

                    break;
                case HitShapeKind.Sphere:
                    issues.RequirePositive(prefix + ".radius", Radius);
                    break;
                case HitShapeKind.Box:
                    issues.RequirePositive(prefix + ".length", Length);
                    issues.RequirePositive(prefix + ".width", Width);
                    break;
                default:
                    issues.RequirePositive(prefix + ".length", Length);
                    issues.RequireNonNegative(prefix + ".radius", Radius);
                    break;
            }
        }
    }

    /// <summary>
    /// 一次攻击的时间轴(D8):起手、生效窗口、收招各多长,生效窗口内的判定形状、伤害系数、
    /// 硬直与击退、是否可弹反、哪一段可以被闪避取消。玩家和敌人的攻击用同一种数据。
    /// 动画按时间轴的阶段去播放,不反过来用动画事件触发判定。
    /// </summary>
    public sealed class AttackTimelineDef
    {
        /// <summary>这条时间轴的标识,用于日志、调试显示和表现绑定;可以不填。</summary>
        public string Id { get; set; }

        /// <summary>起手时长(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Windup { get; set; }

        /// <summary>生效窗口时长(秒)。0 表示瞬时生效(例如开一枪)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Active { get; set; }

        /// <summary>收招时长(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Recovery { get; set; }

        /// <summary>生效窗口内的判定形状。</summary>
        [JsonProperty(Required = Required.Always)]
        public HitShapeDef Shape { get; set; }

        /// <summary>伤害系数,乘在武器的基础伤害上。</summary>
        [JsonProperty(Required = Required.Always)]
        public float DamageScale { get; set; }

        /// <summary>硬直值。</summary>
        public float Stagger { get; set; }

        /// <summary>击退值(米)。</summary>
        public float Knockback { get; set; }

        /// <summary>能否被弹反。不可弹反的攻击在预警上带专门的标识。</summary>
        public bool Parryable { get; set; } = true;

        /// <summary>可以被闪避取消的阶段。例如普攻的收招写作 ["recovery"]。</summary>
        public List<AttackPhase> DodgeCancel { get; set; } = new List<AttackPhase>();

        /// <summary>
        /// 进入收招多少秒之后可以接下一段连击(取消剩余的收招)。不填表示必须等收招结束。
        /// </summary>
        public float? ChainFrom { get; set; }

        /// <summary>执行这次攻击期间角色移动速度的倍率,1 表示不减速。</summary>
        public float MoveSpeedScale { get; set; } = 1f;

        /// <summary>攻击带的突进距离(米),例如突进斩。位移本身在游戏层完成。</summary>
        public float Lunge { get; set; }

        /// <summary>整条时间轴的总时长(秒)。</summary>
        [JsonIgnore]
        public float TotalDuration
        {
            get { return Windup + Active + Recovery; }
        }

        /// <summary>某个阶段的时长(秒)。</summary>
        public float GetDuration(AttackPhase phase)
        {
            switch (phase)
            {
                case AttackPhase.Windup: return Windup;
                case AttackPhase.Active: return Active;
                case AttackPhase.Recovery: return Recovery;
                default: return 0f;
            }
        }

        /// <summary>某个阶段是否标成了可以被闪避取消。</summary>
        public bool CanDodgeCancel(AttackPhase phase)
        {
            return DodgeCancel != null && DodgeCancel.Contains(phase);
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireNonNegative(prefix + ".windup", Windup);
            issues.RequireNonNegative(prefix + ".active", Active);
            issues.RequireNonNegative(prefix + ".recovery", Recovery);
            if (!(TotalDuration > 0f))
            {
                issues.Invalid(prefix, "时间轴的总时长必须大于 0");
            }

            issues.RequireNonNegative(prefix + ".damageScale", DamageScale);
            issues.RequireNonNegative(prefix + ".stagger", Stagger);
            issues.RequireNonNegative(prefix + ".knockback", Knockback);
            issues.RequireNonNegative(prefix + ".lunge", Lunge);
            if (!(MoveSpeedScale >= 0f && MoveSpeedScale <= 1f))
            {
                issues.Invalid(prefix + ".moveSpeedScale", "移动速度倍率必须在 0 到 1 之间");
            }

            if (ChainFrom.HasValue && !(ChainFrom.Value >= 0f && ChainFrom.Value <= Recovery))
            {
                issues.Invalid(prefix + ".chainFrom", "接下一段连击的时间点必须落在收招阶段内(0 到 recovery)");
            }

            if (DodgeCancel != null && DodgeCancel.Contains(AttackPhase.None))
            {
                issues.Invalid(prefix + ".dodgeCancel", "可取消的阶段只能是 windup、active、recovery");
            }

            if (Shape != null)
            {
                Shape.Validate(issues, prefix + ".shape");
            }
        }
    }

    /// <summary>一次攻击结束的方式。</summary>
    public enum AttackEndReason
    {
        /// <summary>时间轴走完。</summary>
        Completed = 0,

        /// <summary>被闪避或下一段连击取消。</summary>
        Cancelled = 1,

        /// <summary>被硬直、冻结或死亡打断。</summary>
        Interrupted = 2,
    }

    /// <summary>
    /// 按时间轴推进一次攻击的纯状态机。它只管阶段和时间;生效窗口里碰到了谁由游戏层查询,
    /// 查到之后用 <see cref="TryRegisterHit"/> 保证每个目标每次攻击只结算一次。
    /// 攻击进行期间它是持有者的 <see cref="CombatUnit.CurrentAction"/>,因此会被硬直打断、可以按时间轴的标记被闪避取消。
    /// </summary>
    public sealed class AttackRunner : ICancelableAction
    {
        private readonly HashSet<CombatUnit> _hitTargets = new HashSet<CombatUnit>();

        public AttackRunner(CombatUnit owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            Owner = owner;
        }

        public CombatUnit Owner { get; }

        /// <summary>当前(或最近一次)攻击的时间轴。</summary>
        public AttackTimelineDef Def { get; private set; }

        public AttackPhase Phase { get; private set; }

        /// <summary>当前阶段已经进行了多久(秒)。</summary>
        public float PhaseTime { get; private set; }

        /// <summary>这次攻击的编号。</summary>
        public long AttackId { get; private set; }

        public bool IsRunning
        {
            get { return Phase != AttackPhase.None; }
        }

        /// <summary>是否处于生效窗口。</summary>
        public bool IsActiveWindow
        {
            get { return Phase == AttackPhase.Active; }
        }

        /// <summary>收招时长的倍率,1 表示不变;在 <see cref="Start"/> 之前设置,对之后的攻击生效。</summary>
        public float RecoveryScale { get; set; } = 1f;

        /// <summary>最近一次攻击是怎么结束的。</summary>
        public AttackEndReason LastEndReason { get; private set; }

        /// <summary>当前阶段的时长(秒),已计入收招倍率。</summary>
        public float PhaseDuration
        {
            get { return Def == null ? 0f : DurationOf(Phase); }
        }

        /// <summary>当前阶段的进度,0 到 1。供调试显示的阶段条使用。</summary>
        public float PhaseProgress
        {
            get
            {
                float duration = PhaseDuration;
                return duration > 0f ? Math.Min(1f, PhaseTime / duration) : 1f;
            }
        }

        /// <summary>执行攻击期间持有者的移动速度倍率;没有攻击在进行时为 1。</summary>
        public float MoveSpeedScale
        {
            get { return IsRunning ? Def.MoveSpeedScale : 1f; }
        }

        /// <summary>
        /// 开始一次攻击。持有者当前不能行动、已有别的动作在进行、或这个状态机还在跑上一次攻击时返回 false。
        /// </summary>
        public bool Start(AttackTimelineDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (IsRunning || !Owner.CanAct || Owner.CurrentAction != null)
            {
                return false;
            }

            Def = def;
            AttackId = Owner.Context.NextAttackId();
            _hitTargets.Clear();
            Owner.CurrentAction = this;
            Owner.Context.Bus.Publish(new AttackStartedEvent(this));
            Enter(AttackPhase.Windup);
            SkipEmptyPhases();
            return true;
        }

        /// <summary>经过 dt 秒游戏时间。一步跨过多个阶段时,每个阶段的进入事件都会依次发出。</summary>
        public void Tick(float dt)
        {
            float remaining = dt;
            while (IsRunning && remaining > 0f)
            {
                float left = DurationOf(Phase) - PhaseTime;
                if (remaining < left)
                {
                    PhaseTime += remaining;
                    return;
                }

                remaining -= Math.Max(0f, left);
                Advance();
                SkipEmptyPhases();
            }
        }

        /// <summary>
        /// 登记一次命中。这个目标在本次攻击里还没有被结算过时返回 true;已经结算过返回 false。
        /// </summary>
        public bool TryRegisterHit(CombatUnit target)
        {
            return target != null && _hitTargets.Add(target);
        }

        /// <summary>按这条时间轴的参数生成一次命中的结算参数;伤害 = 基础伤害 × 伤害系数。</summary>
        public HitRequest CreateHit(CombatUnit target, float weaponBaseDamage, AttackKind kind, AttackAction action)
        {
            return new HitRequest
            {
                Attacker = Owner,
                Target = target,
                BaseDamage = weaponBaseDamage * Def.DamageScale,
                Kind = kind,
                Action = action,
                AttackId = AttackId,
                Stagger = Def.Stagger,
                Knockback = Def.Knockback,
                Parryable = Def.Parryable,
            };
        }

        public bool CanCancel(ActionCancelKind kind)
        {
            if (!IsRunning)
            {
                return false;
            }

            if (kind == ActionCancelKind.Dodge)
            {
                return Def.CanDodgeCancel(Phase);
            }

            return Phase == AttackPhase.Recovery && Def.ChainFrom.HasValue && PhaseTime >= Def.ChainFrom.Value;
        }

        public void Cancel(ActionCancelKind kind)
        {
            End(AttackEndReason.Cancelled);
        }

        public void Interrupt(InterruptReason reason)
        {
            End(AttackEndReason.Interrupted);
        }

        private float DurationOf(AttackPhase phase)
        {
            float duration = Def.GetDuration(phase);
            return phase == AttackPhase.Recovery ? duration * Math.Max(0f, RecoveryScale) : duration;
        }

        private void Advance()
        {
            switch (Phase)
            {
                case AttackPhase.Windup:
                    Enter(AttackPhase.Active);
                    break;
                case AttackPhase.Active:
                    Enter(AttackPhase.Recovery);
                    break;
                default:
                    End(AttackEndReason.Completed);
                    break;
            }
        }

        /// <summary>时长为 0 的阶段照样"进入"一次(事件照发),然后立刻走到下一阶段。</summary>
        private void SkipEmptyPhases()
        {
            while (IsRunning && !(DurationOf(Phase) > 0f))
            {
                Advance();
            }
        }

        private void Enter(AttackPhase phase)
        {
            AttackPhase previous = Phase;
            Phase = phase;
            PhaseTime = 0f;
            Owner.Context.Bus.Publish(new AttackPhaseChangedEvent(this, previous, phase));
        }

        private void End(AttackEndReason reason)
        {
            if (!IsRunning)
            {
                return;
            }

            AttackPhase previous = Phase;
            Phase = AttackPhase.None;
            PhaseTime = 0f;
            LastEndReason = reason;
            if (ReferenceEquals(Owner.CurrentAction, this))
            {
                Owner.CurrentAction = null;
            }

            Owner.Context.Bus.Publish(new AttackEndedEvent(this, previous, reason));
        }
    }

    /// <summary>一次攻击开始。</summary>
    public sealed class AttackStartedEvent
    {
        public AttackStartedEvent(AttackRunner attack)
        {
            Attack = attack;
        }

        public AttackRunner Attack { get; }
    }

    /// <summary>攻击进入一个新阶段。进入生效窗口时游戏层开始做判定,动画按阶段对齐。</summary>
    public sealed class AttackPhaseChangedEvent
    {
        public AttackPhaseChangedEvent(AttackRunner attack, AttackPhase previous, AttackPhase current)
        {
            Attack = attack;
            Previous = previous;
            Current = current;
        }

        public AttackRunner Attack { get; }

        public AttackPhase Previous { get; }

        public AttackPhase Current { get; }
    }

    /// <summary>一次攻击结束(走完、被取消或被打断)。</summary>
    public sealed class AttackEndedEvent
    {
        public AttackEndedEvent(AttackRunner attack, AttackPhase lastPhase, AttackEndReason reason)
        {
            Attack = attack;
            LastPhase = lastPhase;
            Reason = reason;
        }

        public AttackRunner Attack { get; }

        /// <summary>结束时所在的阶段。</summary>
        public AttackPhase LastPhase { get; }

        public AttackEndReason Reason { get; }
    }
}
