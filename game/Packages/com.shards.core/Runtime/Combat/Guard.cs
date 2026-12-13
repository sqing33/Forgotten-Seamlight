using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>格挡与弹反的调优参数(combat.json 的 guard 一节)。</summary>
    public sealed class GuardConfig
    {
        /// <summary>弹反窗口(秒):按下格挡后这段时间内到来的可弹反攻击判定为弹反成功。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ParryWindow { get; set; }

        /// <summary>窗口之外按住格挡时,正面伤害的减免比例,0 到 1。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BlockDamageReduction { get; set; }

        /// <summary>格挡落空(松开前既没有弹反也没有挡下任何攻击)后的冷却(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float WhiffCooldown { get; set; }

        /// <summary>弹反成功后下一次攻击的伤害加成幅度,0.5 表示提高 50%。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ParryBonus { get; set; }

        /// <summary>弹反加成保留多久(秒),超时未用则失效。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ParryBonusDuration { get; set; }

        /// <summary>弹反成功时给攻击者施加的状态(失衡)。</summary>
        [JsonProperty(Required = Required.Always)]
        public string ParryAttackerStatus { get; set; }

        /// <summary>
        /// 不可弹反的攻击是否也无视普通格挡的减伤。为 true 时这类攻击只能躲避。
        /// </summary>
        [JsonProperty(Required = Required.Always)]
        public bool UnparryableIgnoresBlock { get; set; }

        public void CollectReferences(ContentReferenceCollector references)
        {
            references.Add(ContentTables.Statuses, ParryAttackerStatus, "guard.parryAttackerStatus");
        }

        public void Validate(ContentIssueReporter issues)
        {
            issues.RequirePositive("guard.parryWindow", ParryWindow);
            issues.RequireRange("guard.blockDamageReduction", BlockDamageReduction, 0f, 1f);
            issues.RequireNonNegative("guard.whiffCooldown", WhiffCooldown);
            issues.RequireNonNegative("guard.parryBonus", ParryBonus);
            issues.RequirePositive("guard.parryBonusDuration", ParryBonusDuration);
            if (string.IsNullOrEmpty(ParryAttackerStatus))
            {
                issues.Invalid("guard.parryAttackerStatus", "必须指定弹反成功时给攻击者施加的状态");
            }
        }
    }

    /// <summary>格挡对一次来袭攻击的反应。</summary>
    public enum GuardReaction
    {
        /// <summary>格挡不起作用。</summary>
        None = 0,

        /// <summary>普通格挡:伤害减少。</summary>
        Blocked = 1,

        /// <summary>弹反成功。</summary>
        Parried = 2,
    }

    /// <summary>
    /// 一个单位的格挡状态。按下格挡后的弹反窗口内到来的可弹反攻击被弹反;
    /// 窗口之外继续按住只减少正面受到的伤害;松开时如果什么都没挡到,进入落空冷却。
    /// "是否来自正面"是空间判断,由游戏层在命中参数里给出。
    /// </summary>
    public sealed class GuardState
    {
        private readonly CombatUnit _owner;
        private bool _engaged;

        internal GuardState(CombatUnit owner, GuardConfig config)
        {
            _owner = owner;
            Config = config;
            WhiffCooldown = new Cooldown(CooldownKeys.GuardWhiff, config.WhiffCooldown);
        }

        public GuardConfig Config { get; }

        /// <summary>是否正在格挡。</summary>
        public bool IsGuarding { get; private set; }

        /// <summary>这次格挡已经按住多久(秒)。</summary>
        public float HeldTime { get; private set; }

        /// <summary>当前是否处于弹反窗口内。</summary>
        public bool IsInParryWindow
        {
            get { return IsGuarding && HeldTime <= Config.ParryWindow; }
        }

        /// <summary>落空冷却。冷却中不能再次格挡。</summary>
        public Cooldown WhiffCooldown { get; }

        /// <summary>
        /// 按下格挡。落空冷却中、已经在格挡、或单位当前不能行动时返回 false。
        /// </summary>
        public bool TryPress()
        {
            if (IsGuarding || !_owner.CanAct)
            {
                return false;
            }

            if (!WhiffCooldown.IsReady)
            {
                _owner.Context.Bus.Publish(new CooldownRejectedEvent(_owner, WhiffCooldown));
                return false;
            }

            IsGuarding = true;
            HeldTime = 0f;
            _engaged = false;
            return true;
        }

        /// <summary>
        /// 松开格挡。这次格挡期间既没有弹反也没有挡下任何攻击时算落空,开始落空冷却。
        /// </summary>
        public void Release()
        {
            if (!IsGuarding)
            {
                return;
            }

            IsGuarding = false;
            if (_engaged)
            {
                return;
            }

            WhiffCooldown.Start();
            _owner.Context.Bus.Publish(new GuardWhiffedEvent(_owner));
            _owner.Context.Bus.Publish(new CooldownStartedEvent(_owner, WhiffCooldown));
        }

        /// <summary>判断格挡对一次来袭攻击的反应,并记下这次格挡没有落空。</summary>
        internal GuardReaction React(HitRequest hit)
        {
            if (!IsGuarding || hit.Kind == AttackKind.Status)
            {
                return GuardReaction.None;
            }

            GuardReaction reaction;
            if (!hit.Parryable)
            {
                // 不可弹反:按格挡不会触发弹反;按配置决定普通格挡的减伤是否还有效。
                reaction = !Config.UnparryableIgnoresBlock && hit.FromFront ? GuardReaction.Blocked : GuardReaction.None;
            }
            else if (HeldTime <= Config.ParryWindow)
            {
                reaction = GuardReaction.Parried;
            }
            else
            {
                reaction = hit.FromFront ? GuardReaction.Blocked : GuardReaction.None;
            }

            if (reaction != GuardReaction.None)
            {
                _engaged = true;
            }

            return reaction;
        }

        internal void Tick(float dt)
        {
            if (WhiffCooldown.Tick(dt))
            {
                _owner.Context.Bus.Publish(new CooldownReadyEvent(_owner, WhiffCooldown));
            }

            if (!IsGuarding)
            {
                return;
            }

            if (!_owner.CanAct)
            {
                // 被硬直或冻结时格挡中断,按松开处理。
                Release();
                return;
            }

            HeldTime += dt;
        }
    }

    /// <summary>
    /// 弹反成功后"下一次攻击"的伤害加成。加成绑定到之后第一次命中的那次攻击(按攻击编号),
    /// 同一次攻击命中的多个目标都享受加成;换成别的攻击或超时后失效。
    /// </summary>
    public sealed class NextAttackBonus
    {
        private bool _bound;
        private long _boundAttackId;

        /// <summary>是否还有加成可用。</summary>
        public bool IsActive { get; private set; }

        /// <summary>伤害倍率。</summary>
        public float Multiplier { get; private set; }

        /// <summary>还能保留多久(秒)。</summary>
        public float Remaining { get; private set; }

        internal void Grant(float multiplier, float duration)
        {
            IsActive = true;
            Multiplier = multiplier;
            Remaining = duration;
            _bound = false;
            _boundAttackId = 0;
        }

        /// <summary>一次攻击结算时取用加成,返回这次命中应乘的倍率(没有加成时为 1)。</summary>
        internal float Consume(long attackId)
        {
            if (!IsActive)
            {
                return 1f;
            }

            if (!_bound)
            {
                _bound = true;
                _boundAttackId = attackId;
                if (attackId == 0)
                {
                    // 没有编号的攻击只算这一次命中。
                    IsActive = false;
                }

                return Multiplier;
            }

            if (attackId == _boundAttackId)
            {
                return Multiplier;
            }

            IsActive = false;
            return 1f;
        }

        internal void Tick(float dt)
        {
            if (!IsActive)
            {
                return;
            }

            Remaining -= dt;
            if (Remaining <= 0f)
            {
                IsActive = false;
            }
        }
    }

    /// <summary>
    /// 投射物的规则部分:归属、阵营、携带的伤害参数。飞行与碰撞检测在游戏层。
    /// 被弹反后归属和阵营改为弹反者,于是它可以伤害原来一方的单位。
    /// </summary>
    public sealed class ProjectileState
    {
        /// <param name="owner">发射者。</param>
        /// <param name="attackId">这发投射物的攻击编号,见 <see cref="CombatContext.NextAttackId"/>。</param>
        public ProjectileState(CombatUnit owner, long attackId)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            Owner = owner;
            OriginalOwner = owner;
            Faction = owner.Faction;
            AttackId = attackId;
        }

        /// <summary>当前归属。</summary>
        public CombatUnit Owner { get; private set; }

        /// <summary>最初的发射者。</summary>
        public CombatUnit OriginalOwner { get; }

        /// <summary>当前阵营。</summary>
        public Faction Faction { get; private set; }

        public long AttackId { get; }

        /// <summary>是否已被弹反。</summary>
        public bool IsReflected { get; private set; }

        /// <summary>能否被弹反。</summary>
        public bool Parryable { get; set; } = true;

        public float BaseDamage { get; set; }

        public float Stagger { get; set; }

        public float Knockback { get; set; }

        public AttackAction Action { get; set; }

        /// <summary>攻击的种类。武器打出的投射物是远程攻击;主动技能等不属于武器的投射物填 <see cref="AttackKind.Skill"/>。</summary>
        public AttackKind Kind { get; set; } = AttackKind.Ranged;

        /// <summary>这发投射物是否参与暴击判定。</summary>
        public bool CanCrit { get; set; } = true;

        /// <summary>普攻开火时本匣已消耗的比例(包含本发),其他攻击为 0。</summary>
        public float MagazineSpentFraction { get; set; }

        /// <summary>是否在瞄准状态下打出。</summary>
        public bool IsAimed { get; set; }

        /// <summary>
        /// 是否是由别的攻击派生出来的投射物(分裂出的小弹、额外的小斩击等)。
        /// 派生的投射物不再触发"命中后再派生"的效果,避免连锁。
        /// </summary>
        public bool IsDerived { get; set; }

        /// <summary>发射时所用武器的属性表;被弹反后清空,改用新归属者的角色属性表。</summary>
        public StatSheet AttackerStats { get; set; }

        /// <summary>发射它的武器实例。</summary>
        public object Weapon { get; set; }

        /// <summary>命中时附带施加的状态。</summary>
        public List<StatusApplication> OnHitStatuses { get; set; }

        /// <summary>被弹反:归属和阵营改为弹反者。</summary>
        public void Reflect(CombatUnit newOwner)
        {
            if (newOwner == null)
            {
                throw new ArgumentNullException(nameof(newOwner));
            }

            Owner = newOwner;
            Faction = newOwner.Faction;
            IsReflected = true;
            AttackerStats = null;
            Weapon = null;
        }

        /// <summary>这发投射物碰到一个单位时,生成交给命中结算的参数。</summary>
        public HitRequest CreateHit(CombatUnit target)
        {
            return new HitRequest
            {
                Attacker = Owner,
                AttackFaction = Faction,
                Target = target,
                BaseDamage = BaseDamage,
                Kind = Kind,
                Action = Action,
                AttackId = AttackId,
                AttackerStats = AttackerStats,
                Weapon = Weapon,
                CanCrit = CanCrit,
                MagazineSpentFraction = MagazineSpentFraction,
                IsAimed = IsAimed,
                Stagger = Stagger,
                Knockback = Knockback,
                Parryable = Parryable,
                Projectile = this,
                OnHitStatuses = OnHitStatuses,
            };
        }
    }

    /// <summary>友伤规则。</summary>
    public static class FriendlyFire
    {
        /// <summary>
        /// 这次攻击能否伤害目标。同阵营的攻击不造成伤害(玩家不伤自己,敌人不误伤同伴),
        /// 除非命中参数明确声明无视阵营(世界规则或物品说明规定的情况)。
        /// 被弹反的投射物阵营已经改变,所以可以伤害原来一方。中立攻击对所有单位有效。
        /// </summary>
        public static bool CanDamage(HitRequest hit)
        {
            if (hit.IgnoreFactionRule)
            {
                return true;
            }

            Faction attackFaction = hit.ResolveAttackFaction();
            if (attackFaction == Faction.Neutral)
            {
                return true;
            }

            return attackFaction != hit.Target.Faction;
        }
    }

    /// <summary>弹反成功。</summary>
    public sealed class ParrySucceededEvent
    {
        public ParrySucceededEvent(CombatUnit defender, CombatUnit attacker, HitRequest hit, bool projectileReflected)
        {
            Defender = defender;
            Attacker = attacker;
            Hit = hit;
            ProjectileReflected = projectileReflected;
        }

        /// <summary>弹反者。</summary>
        public CombatUnit Defender { get; }

        /// <summary>被弹反的攻击的发起者;没有时为 null。</summary>
        public CombatUnit Attacker { get; }

        public HitRequest Hit { get; }

        /// <summary>被弹反的是否是投射物(已改变阵营,应沿新的方向飞回去)。</summary>
        public bool ProjectileReflected { get; }
    }

    /// <summary>普通格挡挡下了一次攻击(伤害已减少)。</summary>
    public sealed class GuardBlockedEvent
    {
        public GuardBlockedEvent(CombatUnit defender, HitResult result)
        {
            Defender = defender;
            Result = result;
        }

        public CombatUnit Defender { get; }

        public HitResult Result { get; }
    }

    /// <summary>格挡落空,进入冷却。</summary>
    public sealed class GuardWhiffedEvent
    {
        public GuardWhiffedEvent(CombatUnit unit)
        {
            Unit = unit;
        }

        public CombatUnit Unit { get; }
    }
}
