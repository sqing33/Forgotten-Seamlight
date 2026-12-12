using System;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>阵营。友伤规则按攻击的阵营与目标的阵营判定。</summary>
    public enum Faction
    {
        Player = 0,
        Enemy = 1,

        /// <summary>中立(场景机关等)。中立攻击对双方都有效。</summary>
        Neutral = 2,
    }

    /// <summary>
    /// 一个战斗单位的规则状态:阵营、属性、生命、状态效果、附魔。
    /// 它不知道自己在场景里的位置和朝向;空间上的事情由游戏层判断后以参数传入。
    /// 通过 <see cref="CombatContext.CreateUnit"/> 或 <see cref="CombatContext.CreatePlayer"/> 创建。
    /// </summary>
    public sealed class CombatUnit
    {
        private float _controlLossElapsed;

        internal CombatUnit(CombatContext context, string id, Faction faction, float maxHealth, PoiseDef poise)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("单位 id 不能为空。", nameof(id));
            }

            if (!(maxHealth > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth), "生命上限必须大于 0。");
            }

            Context = context;
            Id = id;
            Faction = faction;
            Stats = new StatSheet();
            Stats.SetBase(StatIds.MaxHealth, maxHealth);
            Health = maxHealth;
            Statuses = new StatusController(this, context);
            Enchants = new EnchantSet();
            Invincibility = new InvincibilityState();
            if (poise != null)
            {
                Stats.SetBase(StatIds.Toughness, poise.Toughness);
                Poise = new PoiseState(this, poise);
            }
        }

        /// <summary>所属的战斗环境。</summary>
        public CombatContext Context { get; }

        /// <summary>这一场战斗里的单位标识,用于日志和调试。</summary>
        public string Id { get; }

        public Faction Faction { get; }

        /// <summary>角色层的属性表。</summary>
        public StatSheet Stats { get; }

        /// <summary>身上的状态效果。</summary>
        public StatusController Statuses { get; }

        /// <summary>对这个单位的所有武器攻击都生效的附魔(例如附魔类加成)。</summary>
        public EnchantSet Enchants { get; }

        /// <summary>无敌标记。</summary>
        public InvincibilityState Invincibility { get; }

        /// <summary>硬直状态;创建时没有给韧性参数的单位为 null,不会被硬直。</summary>
        public PoiseState Poise { get; }

        /// <summary>格挡状态;不能格挡的单位为 null。能否格挡还取决于手持的武器,由武器系统决定何时调用。</summary>
        public GuardState Guard { get; private set; }

        /// <summary>闪避状态;不能闪避的单位为 null。</summary>
        public DodgeState Dodge { get; private set; }

        /// <summary>
        /// 受击保护的时长(秒):受到一次伤害后获得这么久的无敌,期间不再受到新的伤害。0 表示没有。
        /// </summary>
        public float HurtProtectionDuration { get; set; }

        /// <summary>弹反成功后的"下一击加成"。</summary>
        public NextAttackBonus NextAttackBonus { get; } = new NextAttackBonus();

        /// <summary>
        /// 当前正在进行、可以被打断的动作(例如一次攻击)。由发起动作的一方设置和清除;
        /// 单位进入硬直、被冻结或死亡时它会被打断并清空。
        /// </summary>
        public IInterruptibleAction CurrentAction { get; set; }

        /// <summary>
        /// 连续失去控制(硬直、冻结)的时间上限(秒);0 表示不限制。
        /// 玩家角色设为数据里的值,保证不会因为连续受击而长时间完全失去控制。
        /// </summary>
        public float MaxControlLoss { get; set; }

        /// <summary>游戏层挂在这个单位上的对象(例如场景里的实体),规则核心不读它。</summary>
        public object UserData { get; set; }

        public float Health { get; private set; }

        public float MaxHealth
        {
            get { return Stats.Get(StatIds.MaxHealth); }
        }

        public bool IsDead { get; private set; }

        /// <summary>是否处于冻结中。</summary>
        public bool IsFrozen { get; private set; }

        /// <summary>是否处于硬直中。</summary>
        public bool IsStaggered
        {
            get { return Poise != null && Poise.IsStaggered; }
        }

        /// <summary>是否处于无敌状态。</summary>
        public bool IsInvincible
        {
            get { return Invincibility.IsActive; }
        }

        /// <summary>当前能否行动(移动、出招)。死亡、冻结或硬直时不能。</summary>
        public bool CanAct
        {
            get { return !IsDead && !IsFrozen && !IsStaggered; }
        }

        /// <summary>经过 dt 秒游戏时间:推进这个单位身上所有随时间变化的规则状态。</summary>
        public void Tick(float dt)
        {
            if (IsDead || !(dt > 0f))
            {
                return;
            }

            // 先记下这一段时间里是否处于失控状态,再推进各个计时。
            if (CanAct)
            {
                _controlLossElapsed = 0f;
            }
            else
            {
                _controlLossElapsed += dt;
            }

            Invincibility.Tick(dt);
            if (Poise != null)
            {
                Poise.Tick(dt);
            }

            Statuses.Tick(dt);
            NextAttackBonus.Tick(dt);
            if (Guard != null)
            {
                Guard.Tick(dt);
            }

            if (Dodge != null)
            {
                Dodge.Tick(dt);
            }
        }

        /// <summary>让这个单位可以闪避。</summary>
        internal void EnableDodge(DodgeConfig config)
        {
            Dodge = new DodgeState(this, config);
        }

        /// <summary>让这个单位可以格挡与弹反。</summary>
        internal void EnableGuard(GuardConfig config)
        {
            Stats.SetBase(StatIds.BlockDamageReduction, config.BlockDamageReduction);
            Guard = new GuardState(this, config);
        }

        /// <summary>
        /// 按"连续失控时间上限"裁剪一段新的失控时长(硬直或冻结),返回实际允许的时长;
        /// 已经到上限时返回 0。没有设置上限的单位原样返回。
        /// </summary>
        internal float LimitControlLoss(float duration)
        {
            if (!(MaxControlLoss > 0f))
            {
                return duration;
            }

            return Math.Max(0f, Math.Min(duration, MaxControlLoss - _controlLossElapsed));
        }

        /// <summary>打断当前动作。</summary>
        internal void InterruptAction(InterruptReason reason)
        {
            IInterruptibleAction action = CurrentAction;
            if (action == null)
            {
                return;
            }

            CurrentAction = null;
            action.Interrupt(reason);
        }

        /// <summary>恢复生命,不超过生命上限,返回实际恢复的量。已死亡的单位不能被治疗。</summary>
        public float Heal(float amount)
        {
            if (IsDead || !(amount > 0f))
            {
                return 0f;
            }

            float before = Health;
            Health = Math.Min(MaxHealth, Health + amount);
            return Health - before;
        }

        /// <summary>直接设置当前生命(开局、调试、测试用),夹在 0 到生命上限之间;设为 0 即死亡。</summary>
        public void SetHealth(float value)
        {
            Health = Math.Max(0f, Math.Min(MaxHealth, value));
            IsDead = Health <= 0f;
        }

        /// <summary>扣除生命,返回实际扣掉的量。生命降到零时单位死亡。由命中结算调用。</summary>
        internal float TakeDamage(float amount)
        {
            if (IsDead || !(amount > 0f))
            {
                return 0f;
            }

            float dealt = Math.Min(amount, Health);
            Health -= dealt;
            if (Health <= 0f)
            {
                Health = 0f;
                IsDead = true;
            }

            return dealt;
        }

        /// <summary>由冰冻状态调用。</summary>
        internal void SetFrozen(bool frozen)
        {
            IsFrozen = frozen;
            if (frozen)
            {
                InterruptAction(InterruptReason.Freeze);
            }
        }

        /// <summary>死亡后的收尾:清掉身上的状态。在击杀事件发出之后调用,订阅者还能看到死亡瞬间的状态。</summary>
        internal void CleanUpAfterDeath()
        {
            InterruptAction(InterruptReason.Death);
            Statuses.Clear(StatusRemoveReason.OwnerDied);
            if (Poise != null)
            {
                Poise.Reset();
            }
        }
    }
}
