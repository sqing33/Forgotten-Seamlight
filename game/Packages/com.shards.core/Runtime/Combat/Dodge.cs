using System;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 闪避的调优参数(combat.json 的 dodge 一节)。闪避是一个完整的动作:很短的前摇、带无敌的位移、后摇。
    /// 它不另设冷却:整个动作结束前不能再次闪避,动作一结束就可以再次闪避。
    /// </summary>
    public sealed class DodgeConfig
    {
        /// <summary>前摇时长(秒):按下闪避到位移开始之间。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Windup { get; set; }

        /// <summary>带无敌的位移的时长(秒)。位移本身由游戏层在这段时间里完成。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Active { get; set; }

        /// <summary>后摇时长(秒)。实际时长还要乘上角色的"闪避后摇时长倍率"属性。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Recovery { get; set; }

        /// <summary>前摇期间是否也无敌。为 false 时只有位移那一段无敌。</summary>
        [JsonProperty(Required = Required.Always)]
        public bool WindupInvincible { get; set; }

        /// <summary>后摇期间移动速度的倍率,0 到 1:1 表示不减速,0 表示站定。前摇期间角色站定,位移期间不受移动输入控制。</summary>
        [JsonProperty(Required = Required.Always)]
        public float RecoveryMoveSpeedScale { get; set; }

        /// <summary>
        /// 后摇期间能否出招(普攻、武器技能等)。为 false 时要等整个闪避动作结束;前摇和位移期间始终不能出招。
        /// 后摇期间不能再次闪避是规格的硬性规定,不在这里配置。
        /// </summary>
        [JsonProperty(Required = Required.Always)]
        public bool RecoveryAllowsAttack { get; set; }

        /// <summary>整个闪避动作的基础时长(秒),没有计入后摇缩短。</summary>
        [JsonIgnore]
        public float TotalDuration
        {
            get { return Windup + Active + Recovery; }
        }

        public void Validate(ContentIssueReporter issues)
        {
            issues.RequireNonNegative("dodge.windup", Windup);
            issues.RequirePositive("dodge.active", Active);
            issues.RequireNonNegative("dodge.recovery", Recovery);
            issues.RequireRange("dodge.recoveryMoveSpeedScale", RecoveryMoveSpeedScale, 0f, 1f);
        }
    }

    /// <summary>闪避动作的阶段。</summary>
    public enum DodgePhase
    {
        None = 0,

        /// <summary>前摇。</summary>
        Windup = 1,

        /// <summary>带无敌的位移。</summary>
        Active = 2,

        /// <summary>后摇。</summary>
        Recovery = 3,
    }

    /// <summary>可以取消正在进行的动作的操作。</summary>
    public enum ActionCancelKind
    {
        /// <summary>闪避。</summary>
        Dodge = 0,

        /// <summary>接下一段连击。</summary>
        Combo = 1,
    }

    /// <summary>
    /// 可以在特定阶段被取消的动作。攻击的时间轴标明哪一段可以被闪避取消(例如普攻的收招)。
    /// </summary>
    public interface ICancelableAction : IInterruptibleAction
    {
        /// <summary>此刻能否被这种操作取消。</summary>
        bool CanCancel(ActionCancelKind kind);

        /// <summary>被取消。只在 <see cref="CanCancel"/> 为 true 时调用。</summary>
        void Cancel(ActionCancelKind kind);
    }

    /// <summary>闪避请求的结果。</summary>
    public enum DodgeResult
    {
        /// <summary>闪避开始。</summary>
        Started = 0,

        /// <summary>上一次闪避的动作(前摇、位移、后摇)还没有结束。</summary>
        AlreadyDodging = 1,

        /// <summary>当前不能行动(硬直、冻结、死亡)。</summary>
        CannotAct = 2,

        /// <summary>正在进行的动作此刻不能被闪避取消。</summary>
        ActionNotCancelable = 3,
    }

    /// <summary>
    /// 闪避的规则部分:前摇、带无敌的位移、后摇三个阶段的计时,能否取消当前动作,以及动作期间能做什么。
    /// 位移的方向与距离在游戏层。闪避没有冷却:整个动作结束前不能再次闪避,动作一结束就可以再次闪避。
    /// </summary>
    /// <remarks>
    /// 前摇和位移期间(以及后摇期间,除非数据允许后摇出招)它是持有者的 <see cref="CombatUnit.CurrentAction"/>:
    /// 于是出招被挡住,硬直、冻结、死亡会打断它。它不是可取消的动作,所以闪避不能被另一次闪避取消。
    /// </remarks>
    public sealed class DodgeState : IInterruptibleAction
    {
        private readonly CombatUnit _owner;

        internal DodgeState(CombatUnit owner, DodgeConfig config)
        {
            _owner = owner;
            Config = config;
        }

        public DodgeConfig Config { get; }

        /// <summary>当前所在的阶段;没有在闪避时为 <see cref="DodgePhase.None"/>。</summary>
        public DodgePhase Phase { get; private set; }

        /// <summary>当前阶段已经进行了多久(秒)。</summary>
        public float PhaseTime { get; private set; }

        /// <summary>这次闪避已经进行了多久(秒)。</summary>
        public float Elapsed { get; private set; }

        /// <summary>这次闪避的后摇时长(秒):基础时长乘以开始闪避时角色的"闪避后摇时长倍率"。</summary>
        public float RecoveryDuration { get; private set; }

        /// <summary>是否正在闪避动作中(前摇、位移、后摇都算)。为真时不能再次闪避。</summary>
        public bool IsDodging
        {
            get { return Phase != DodgePhase.None; }
        }

        /// <summary>是否处于带无敌的位移阶段。游戏层在这一段里完成闪避的位移。</summary>
        public bool IsDisplacing
        {
            get { return Phase == DodgePhase.Active; }
        }

        /// <summary>是否处于后摇阶段。</summary>
        public bool IsRecovering
        {
            get { return Phase == DodgePhase.Recovery; }
        }

        /// <summary>当前阶段的时长(秒);没有在闪避时为 0。</summary>
        public float PhaseDuration
        {
            get { return DurationOf(Phase); }
        }

        /// <summary>当前阶段的进度,0 到 1。游戏层按位移阶段的进度走出闪避的距离。</summary>
        public float PhaseProgress
        {
            get
            {
                float duration = PhaseDuration;
                return duration > 0f ? Math.Min(1f, PhaseTime / duration) : 1f;
            }
        }

        /// <summary>这次闪避的总时长(秒),已计入后摇缩短;没有在闪避时为 0。</summary>
        public float TotalDuration
        {
            get { return IsDodging ? Config.Windup + Config.Active + RecoveryDuration : 0f; }
        }

        /// <summary>
        /// 闪避动作对移动速度的倍率:后摇期间取数据里的 <see cref="DodgeConfig.RecoveryMoveSpeedScale"/>,其余时候为 1。
        /// (前摇期间站定、位移期间由闪避的位移接管,这两段不走移动速度。)
        /// </summary>
        public float MoveSpeedScale
        {
            get { return Phase == DodgePhase.Recovery ? Config.RecoveryMoveSpeedScale : 1f; }
        }

        /// <summary>此刻闪避动作是否挡住出招。</summary>
        public bool BlocksAttacks
        {
            get { return IsDodging && !(Phase == DodgePhase.Recovery && Config.RecoveryAllowsAttack); }
        }

        /// <summary>此刻按下闪避会得到什么结果(不实际执行)。</summary>
        public DodgeResult Check()
        {
            if (!_owner.CanAct)
            {
                return DodgeResult.CannotAct;
            }

            if (IsDodging)
            {
                return DodgeResult.AlreadyDodging;
            }

            IInterruptibleAction action = _owner.CurrentAction;
            if (action != null)
            {
                var cancelable = action as ICancelableAction;
                if (cancelable == null || !cancelable.CanCancel(ActionCancelKind.Dodge))
                {
                    return DodgeResult.ActionNotCancelable;
                }
            }

            return DodgeResult.Started;
        }

        /// <summary>
        /// 按下闪避。成功时:取消当前可取消的动作,松开格挡,进入前摇;前摇走完进入带无敌的位移,然后是后摇。
        /// </summary>
        public DodgeResult TryStart()
        {
            DodgeResult result = Check();
            if (result != DodgeResult.Started)
            {
                return result;
            }

            var cancelable = _owner.CurrentAction as ICancelableAction;
            if (cancelable != null)
            {
                _owner.CurrentAction = null;
                cancelable.Cancel(ActionCancelKind.Dodge);
            }

            if (_owner.Guard != null)
            {
                _owner.Guard.Release();
            }

            Elapsed = 0f;
            RecoveryDuration = Config.Recovery * Math.Max(0f, _owner.Stats.Get(StatIds.DodgeRecovery));
            _owner.CurrentAction = this;
            _owner.Context.Bus.Publish(new DodgeStartedEvent(_owner));
            Enter(DodgePhase.Windup);
            SkipEmptyPhases();
            return DodgeResult.Started;
        }

        /// <summary>被硬直、冻结或死亡打断:闪避动作立即结束,无敌随之撤销。</summary>
        public void Interrupt(InterruptReason reason)
        {
            End(false);
        }

        internal void Tick(float dt)
        {
            if (!IsDodging)
            {
                return;
            }

            if (!_owner.CanAct)
            {
                End(false);
                return;
            }

            float remaining = dt;
            while (IsDodging && remaining > 0f)
            {
                float left = DurationOf(Phase) - PhaseTime;
                if (remaining < left)
                {
                    PhaseTime += remaining;
                    Elapsed += remaining;
                    return;
                }

                float used = Math.Max(0f, left);
                remaining -= used;
                Elapsed += used;
                Advance();
                SkipEmptyPhases();
            }
        }

        private float DurationOf(DodgePhase phase)
        {
            switch (phase)
            {
                case DodgePhase.Windup: return Config.Windup;
                case DodgePhase.Active: return Config.Active;
                case DodgePhase.Recovery: return RecoveryDuration;
                default: return 0f;
            }
        }

        private void Advance()
        {
            switch (Phase)
            {
                case DodgePhase.Windup:
                    Enter(DodgePhase.Active);
                    break;
                case DodgePhase.Active:
                    Enter(DodgePhase.Recovery);
                    break;
                default:
                    End(true);
                    break;
            }
        }

        /// <summary>时长为 0 的阶段照样"进入"一次(事件照发),然后立刻走到下一阶段。</summary>
        private void SkipEmptyPhases()
        {
            while (IsDodging && !(DurationOf(Phase) > 0f))
            {
                Advance();
            }
        }

        private void Enter(DodgePhase phase)
        {
            DodgePhase previous = Phase;
            Phase = phase;
            PhaseTime = 0f;
            ApplyInvincibility();

            // 数据允许后摇出招时,进入后摇就不再占着"当前动作"。
            if (phase == DodgePhase.Recovery && Config.RecoveryAllowsAttack && ReferenceEquals(_owner.CurrentAction, this))
            {
                _owner.CurrentAction = null;
            }

            _owner.Context.Bus.Publish(new DodgePhaseChangedEvent(_owner, previous, phase));
        }

        private void End(bool completed)
        {
            if (!IsDodging)
            {
                return;
            }

            DodgePhase previous = Phase;
            Phase = DodgePhase.None;
            PhaseTime = 0f;
            ApplyInvincibility();
            if (ReferenceEquals(_owner.CurrentAction, this))
            {
                _owner.CurrentAction = null;
            }

            _owner.Context.Bus.Publish(new DodgeEndedEvent(_owner, previous, completed));
        }

        /// <summary>无敌标记跟着阶段走:位移阶段无敌,前摇是否无敌看数据,后摇不无敌。</summary>
        private void ApplyInvincibility()
        {
            bool invincible = Phase == DodgePhase.Active || (Phase == DodgePhase.Windup && Config.WindupInvincible);
            if (invincible)
            {
                _owner.Invincibility.Add(InvincibilitySources.Dodge);
            }
            else
            {
                _owner.Invincibility.Remove(InvincibilitySources.Dodge);
            }
        }
    }

    /// <summary>闪避开始(进入前摇)。</summary>
    public sealed class DodgeStartedEvent
    {
        public DodgeStartedEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
    }

    /// <summary>闪避进入一个新阶段。进入位移阶段时游戏层开始位移,动画按阶段对齐。</summary>
    public sealed class DodgePhaseChangedEvent
    {
        public DodgePhaseChangedEvent(CombatUnit unit, DodgePhase previous, DodgePhase current)
        {
            Unit = unit;
            Previous = previous;
            Current = current;
        }

        public CombatUnit Unit { get; }

        public DodgePhase Previous { get; }

        public DodgePhase Current { get; }
    }

    /// <summary>闪避动作结束(后摇走完,或被硬直、冻结、死亡打断)。</summary>
    public sealed class DodgeEndedEvent
    {
        public DodgeEndedEvent(CombatUnit unit, DodgePhase lastPhase, bool completed)
        {
            Unit = unit;
            LastPhase = lastPhase;
            Completed = completed;
        }

        public CombatUnit Unit { get; }

        /// <summary>结束时所在的阶段。</summary>
        public DodgePhase LastPhase { get; }

        /// <summary>是否走完了整个动作;被打断时为 false。</summary>
        public bool Completed { get; }
    }

    /// <summary>一次攻击在闪避的无敌时间内碰到了单位,被躲开。</summary>
    public sealed class AttackEvadedEvent
    {
        public AttackEvadedEvent(CombatUnit unit, HitRequest hit)
        {
            Unit = unit;
            Hit = hit;
        }

        /// <summary>躲开攻击的单位。</summary>
        public CombatUnit Unit { get; }

        public HitRequest Hit { get; }
    }
}
