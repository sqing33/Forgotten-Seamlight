using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>闪避的调优参数(combat.json 的 dodge 一节)。</summary>
    public sealed class DodgeConfig
    {
        /// <summary>一次闪避动作持续多久(秒)。位移本身由游戏层按这个时长完成。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Duration { get; set; }

        /// <summary>闪避开始后的无敌时间(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float InvincibleDuration { get; set; }

        /// <summary>闪避的冷却(秒),按统一的冷却规则从闪避释放时开始计时。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Cooldown { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            issues.RequirePositive("dodge.duration", Duration);
            issues.RequirePositive("dodge.invincibleDuration", InvincibleDuration);
            issues.RequirePositive("dodge.cooldown", Cooldown);
            if (InvincibleDuration > Duration)
            {
                issues.Invalid("dodge.invincibleDuration", "无敌时间不能超过闪避动作的时长 dodge.duration");
            }

            if (Cooldown <= Duration)
            {
                issues.Invalid("dodge.cooldown", "冷却必须长于闪避动作的时长 dodge.duration,否则闪避结束时已经没有冷却");
            }
        }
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

        /// <summary>冷却中。</summary>
        OnCooldown = 1,

        /// <summary>已经在闪避。</summary>
        AlreadyDodging = 2,

        /// <summary>当前不能行动(硬直、冻结、死亡)。</summary>
        CannotAct = 3,

        /// <summary>正在进行的动作此刻不能被闪避取消。</summary>
        ActionNotCancelable = 4,
    }

    /// <summary>
    /// 闪避的规则部分:无敌时间、冷却、能否取消当前动作。位移的方向与距离在游戏层。
    /// </summary>
    public sealed class DodgeState
    {
        private readonly CombatUnit _owner;

        internal DodgeState(CombatUnit owner, DodgeConfig config)
        {
            _owner = owner;
            Config = config;
            Cooldown = new Cooldown(CooldownKeys.Dodge, config.Cooldown);
        }

        public DodgeConfig Config { get; }

        /// <summary>闪避的冷却。界面据此显示闪避冷却。</summary>
        public Cooldown Cooldown { get; }

        /// <summary>是否正在闪避动作中。</summary>
        public bool IsDodging { get; private set; }

        /// <summary>这次闪避已经进行了多久(秒)。</summary>
        public float Elapsed { get; private set; }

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

            if (!Cooldown.IsReady)
            {
                return DodgeResult.OnCooldown;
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
        /// 按下闪避。成功时:取消当前可取消的动作、开始无敌时间、冷却开始计时。
        /// </summary>
        public DodgeResult TryStart()
        {
            DodgeResult result = Check();
            if (result != DodgeResult.Started)
            {
                if (result == DodgeResult.OnCooldown)
                {
                    _owner.Context.Bus.Publish(new CooldownRejectedEvent(_owner, Cooldown));
                }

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

            IsDodging = true;
            Elapsed = 0f;
            Cooldown.Start(_owner.Stats.Get(StatIds.DodgeCooldown));
            _owner.Invincibility.Add(InvincibilitySources.Dodge, Config.InvincibleDuration);
            _owner.Context.Bus.Publish(new DodgeStartedEvent(_owner));
            _owner.Context.Bus.Publish(new CooldownStartedEvent(_owner, Cooldown));
            return DodgeResult.Started;
        }

        internal void Tick(float dt)
        {
            if (Cooldown.Tick(dt))
            {
                _owner.Context.Bus.Publish(new CooldownReadyEvent(_owner, Cooldown));
            }

            if (!IsDodging)
            {
                return;
            }

            Elapsed += dt;
            if (Elapsed >= Config.Duration || !_owner.CanAct)
            {
                IsDodging = false;
                _owner.Context.Bus.Publish(new DodgeEndedEvent(_owner));
            }
        }
    }

    /// <summary>闪避开始。</summary>
    public sealed class DodgeStartedEvent
    {
        public DodgeStartedEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
    }

    /// <summary>闪避动作结束。</summary>
    public sealed class DodgeEndedEvent
    {
        public DodgeEndedEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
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
