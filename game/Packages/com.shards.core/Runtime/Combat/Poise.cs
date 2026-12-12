using System;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 一类单位的韧性与硬直参数。玩家的在 combat.json 里,敌人的在各自的数据里。
    /// 精英和 Boss 用明显更高的韧性,并设置硬直后的免疫时间。
    /// </summary>
    public sealed class PoiseDef
    {
        /// <summary>韧性:累计受到的硬直值超过它时进入硬直。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Toughness { get; set; }

        /// <summary>一次硬直持续多久(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float StaggerDuration { get; set; }

        /// <summary>硬直结束后多长时间内不会再次硬直(秒)。普通敌人为 0。</summary>
        [JsonProperty(Required = Required.Always)]
        public float StaggerImmunity { get; set; }

        /// <summary>多久没有受到硬直值之后,累计值开始消退(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float RecoveryDelay { get; set; }

        /// <summary>累计值每秒消退多少。</summary>
        [JsonProperty(Required = Required.Always)]
        public float RecoveryPerSecond { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".toughness", Toughness);
            issues.RequirePositive(prefix + ".staggerDuration", StaggerDuration);
            issues.RequireNonNegative(prefix + ".staggerImmunity", StaggerImmunity);
            issues.RequireNonNegative(prefix + ".recoveryDelay", RecoveryDelay);
            issues.RequireNonNegative(prefix + ".recoveryPerSecond", RecoveryPerSecond);
        }
    }

    /// <summary>动作被打断的原因。</summary>
    public enum InterruptReason
    {
        /// <summary>进入硬直。</summary>
        Stagger = 0,

        /// <summary>被冻结。</summary>
        Freeze = 1,

        /// <summary>死亡。</summary>
        Death = 2,
    }

    /// <summary>
    /// 可以被打断的动作(正在进行的攻击等)。单位进入硬直、被冻结或死亡时,
    /// 它当前的动作(<see cref="CombatUnit.CurrentAction"/>)会被打断。
    /// </summary>
    public interface IInterruptibleAction
    {
        void Interrupt(InterruptReason reason);
    }

    /// <summary>一个单位的硬直状态:累计值、硬直中、硬直后的免疫时间。</summary>
    public sealed class PoiseState
    {
        private readonly CombatUnit _owner;
        private float _sinceLastStagger;

        internal PoiseState(CombatUnit owner, PoiseDef def)
        {
            _owner = owner;
            Def = def;
        }

        public PoiseDef Def { get; }

        /// <summary>当前的韧性(属性值,可被修正器改变)。</summary>
        public float Toughness
        {
            get { return _owner.Stats.Get(StatIds.Toughness); }
        }

        /// <summary>已累计的硬直值。</summary>
        public float Accumulated { get; private set; }

        public bool IsStaggered
        {
            get { return StaggerRemaining > 0f; }
        }

        /// <summary>硬直还剩多久(秒)。</summary>
        public float StaggerRemaining { get; private set; }

        /// <summary>是否处于硬直后的免疫时间内。</summary>
        public bool IsImmune
        {
            get { return ImmunityRemaining > 0f; }
        }

        /// <summary>免疫时间还剩多久(秒)。</summary>
        public float ImmunityRemaining { get; private set; }

        /// <summary>
        /// 受到一份硬直值。累计值超过韧性时进入硬直并返回 true。
        /// 硬直中和硬直后的免疫时间内不累计。
        /// </summary>
        internal bool AddStagger(float value, CombatUnit attacker)
        {
            if (!(value > 0f) || _owner.IsDead || IsStaggered || IsImmune)
            {
                return false;
            }

            Accumulated += value;
            _sinceLastStagger = 0f;
            if (!(Accumulated > Toughness))
            {
                return false;
            }

            float duration = _owner.LimitControlLoss(Def.StaggerDuration);
            Accumulated = 0f;
            if (!(duration > 0f))
            {
                return false;
            }

            StaggerRemaining = duration;
            _owner.InterruptAction(InterruptReason.Stagger);
            _owner.Context.Bus.Publish(new UnitStaggeredEvent(_owner, attacker, duration));
            return true;
        }

        internal void Tick(float dt)
        {
            if (IsStaggered)
            {
                StaggerRemaining -= dt;
                if (StaggerRemaining <= 0f)
                {
                    StaggerRemaining = 0f;
                    ImmunityRemaining = Def.StaggerImmunity;
                    _owner.Context.Bus.Publish(new UnitRecoveredEvent(_owner));
                }

                return;
            }

            if (IsImmune)
            {
                ImmunityRemaining = Math.Max(0f, ImmunityRemaining - dt);
            }

            if (Accumulated > 0f)
            {
                _sinceLastStagger += dt;
                if (_sinceLastStagger >= Def.RecoveryDelay)
                {
                    Accumulated = Math.Max(0f, Accumulated - Def.RecoveryPerSecond * dt);
                }
            }
        }

        /// <summary>立即结束硬直并清空累计(死亡、转阶段等)。</summary>
        internal void Reset()
        {
            Accumulated = 0f;
            StaggerRemaining = 0f;
            ImmunityRemaining = 0f;
        }
    }

    /// <summary>单位进入硬直。它当前的动作已被打断。</summary>
    public sealed class UnitStaggeredEvent
    {
        public UnitStaggeredEvent(CombatUnit unit, CombatUnit attacker, float duration)
        {
            Unit = unit;
            Attacker = attacker;
            Duration = duration;
        }

        public CombatUnit Unit { get; }

        public CombatUnit Attacker { get; }

        /// <summary>硬直时长(秒)。</summary>
        public float Duration { get; }
    }

    /// <summary>单位从硬直中恢复。</summary>
    public sealed class UnitRecoveredEvent
    {
        public UnitRecoveredEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
    }
}
