using System.Collections.Generic;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>攻击的种类。</summary>
    public enum AttackKind
    {
        /// <summary>近战武器攻击。</summary>
        Melee = 0,

        /// <summary>远程武器攻击(含投射物)。</summary>
        Ranged = 1,

        /// <summary>角色主动技能等不属于武器的攻击。</summary>
        Skill = 2,

        /// <summary>状态效果造成的持续伤害。</summary>
        Status = 3,

        /// <summary>场景与世界规则造成的伤害。</summary>
        Environment = 4,
    }

    /// <summary>这次攻击来自哪一种操作。</summary>
    public enum AttackAction
    {
        None = 0,

        /// <summary>普攻。</summary>
        Normal = 1,

        /// <summary>专属动作。</summary>
        Special = 2,

        /// <summary>武器技能。</summary>
        WeaponSkill = 3,

        /// <summary>角色主动技能。</summary>
        ActiveSkill = 4,
    }

    /// <summary>伤害数字的样式。界面层按它选用不同的显示样式。</summary>
    public enum DamageNumberKind
    {
        Normal = 0,
        Crit = 1,
        WeakPoint = 2,
        Status = 3,
    }

    /// <summary>一次命中的结果种类。</summary>
    public enum HitOutcome
    {
        /// <summary>造成了伤害(可能被格挡减免)。</summary>
        Damaged = 0,

        /// <summary>没有任何效果(目标已死亡,或被订阅者取消)。</summary>
        NoEffect = 1,

        /// <summary>目标处于无敌状态:不受伤害、不硬直、不击退,攻击穿过目标继续存在。</summary>
        PassedThrough = 2,

        /// <summary>被弹反:目标不受伤害,攻击者进入失衡;投射物改变阵营。</summary>
        Parried = 3,

        /// <summary>友伤规则不允许这次攻击伤害目标:没有任何效果,攻击穿过目标继续存在。</summary>
        IgnoredFriendly = 4,
    }

    /// <summary>
    /// 一次命中的全部输入。游戏层在物理检测确认"这次攻击碰到了这个单位"之后填好它,交给
    /// <see cref="HitResolver"/> 结算。空间上的判断(是否命中弱点、是否来自正面)由游戏层给出。
    /// </summary>
    public sealed class HitRequest
    {
        /// <summary>攻击者;场景伤害等没有攻击者时为 null。</summary>
        public CombatUnit Attacker { get; set; }

        /// <summary>
        /// 这次攻击的阵营。不填时取攻击者的阵营,没有攻击者时为中立。
        /// 投射物被弹反后阵营会改变,所以攻击的阵营不一定等于最初发射者的阵营。
        /// </summary>
        public Faction? AttackFaction { get; set; }

        public CombatUnit Target { get; set; }

        /// <summary>攻击的基础伤害(武器基础伤害 × 这一段的伤害系数)。</summary>
        public float BaseDamage { get; set; }

        public AttackKind Kind { get; set; }

        public AttackAction Action { get; set; }

        /// <summary>
        /// 这次攻击的编号(一次挥砍、一发投射物各一个),见 <see cref="CombatContext.NextAttackId"/>。
        /// 同一次攻击命中多个目标时编号相同。
        /// </summary>
        public long AttackId { get; set; }

        /// <summary>
        /// 攻击方用于结算的属性表。武器攻击传这把武器的属性表(挂在角色属性表下),
        /// 这样只装在这把武器上的模组才参与结算。为 null 时用攻击者的角色属性表。
        /// </summary>
        public StatSheet AttackerStats { get; set; }

        /// <summary>发起攻击的武器实例(由武器系统定义),供订阅者判断作用范围;没有时为 null。</summary>
        public object Weapon { get; set; }

        /// <summary>这次命中是否参与暴击判定。</summary>
        public bool CanCrit { get; set; } = true;

        /// <summary>是否命中了目标的弱点(部位或朝向,由游戏层判断)。</summary>
        public bool HitWeakPoint { get; set; }

        /// <summary>连击段序号,从 0 起;不是连击时为 0。</summary>
        public int ComboStage { get; set; }

        /// <summary>是否是连击的终结段。</summary>
        public bool IsFinisher { get; set; }

        /// <summary>普攻开火时本匣已消耗的比例(包含本发),其他攻击为 0。</summary>
        public float MagazineSpentFraction { get; set; }

        /// <summary>是否在瞄准状态下打出。</summary>
        public bool IsAimed { get; set; }

        /// <summary>攻击是否来自目标的正面(相对目标的朝向,由游戏层判断)。普通格挡只减少正面的伤害。</summary>
        public bool FromFront { get; set; } = true;

        /// <summary>攻击来自的方向与目标正面朝向的夹角(度):0 是正前方,180 是正后方。由游戏层填写。</summary>
        public float HitAngleFromFacing { get; set; }

        /// <summary>能否被弹反。不可弹反的攻击在预警上带专门的标识,按格挡不会触发弹反。</summary>
        public bool Parryable { get; set; } = true;

        /// <summary>这次命中来自哪一发投射物;不是投射物时为 null。弹反成功时它会改变阵营。</summary>
        public ProjectileState Projectile { get; set; }

        /// <summary>
        /// 无视友伤规则。只在当前世界的专属规则或物品说明明确规定"会伤到自己人"时设置。
        /// </summary>
        public bool IgnoreFactionRule { get; set; }

        /// <summary>硬直值。目标累计受到的硬直值超过其韧性时进入硬直。</summary>
        public float Stagger { get; set; }

        /// <summary>击退值(距离,游戏层的长度单位)。方向由游戏层按攻击方向决定。</summary>
        public float Knockback { get; set; }

        /// <summary>状态伤害来自哪个状态(<see cref="AttackKind.Status"/> 时填写)。</summary>
        public string StatusId { get; set; }

        /// <summary>这次攻击命中时附带施加的状态;没有时为 null。</summary>
        public List<StatusApplication> OnHitStatuses { get; set; }

        /// <summary>这次攻击实际的阵营。</summary>
        public Faction ResolveAttackFaction()
        {
            if (AttackFaction.HasValue)
            {
                return AttackFaction.Value;
            }

            return Attacker != null ? Attacker.Faction : Faction.Neutral;
        }

        /// <summary>实际用于结算的攻击方属性表。</summary>
        public StatSheet ResolveAttackerStats()
        {
            if (AttackerStats != null)
            {
                return AttackerStats;
            }

            return Attacker != null ? Attacker.Stats : null;
        }
    }

    /// <summary>一次命中的结算结果。</summary>
    public sealed class HitResult
    {
        public HitRequest Hit { get; internal set; }

        public HitOutcome Outcome { get; internal set; }

        /// <summary>管线算出的伤害(目标剩余生命不足时,实际扣掉的可能更少)。</summary>
        public float Damage { get; internal set; }

        /// <summary>实际从目标生命里扣掉的量。</summary>
        public float HealthLost { get; internal set; }

        public bool IsCrit { get; internal set; }

        /// <summary>是否按弱点结算。</summary>
        public bool IsWeakPoint { get; internal set; }

        /// <summary>这次命中是否击杀了目标。</summary>
        public bool Killed { get; internal set; }

        /// <summary>是否被普通格挡减少了伤害。</summary>
        public bool Blocked { get; internal set; }

        /// <summary>被弹反的投射物是否已改变阵营(游戏层应让它沿新的方向飞回去)。</summary>
        public bool ProjectileReflected { get; internal set; }

        /// <summary>这次命中是否享受了弹反后的"下一击加成"。</summary>
        public bool EmpoweredByParry { get; internal set; }

        /// <summary>这次命中是否让目标进入了硬直。</summary>
        public bool Staggered { get; internal set; }

        /// <summary>目标应被击退的距离(已乘上目标的受击退倍率);0 表示不击退。</summary>
        public float Knockback { get; internal set; }

        /// <summary>
        /// 攻击是否穿过目标继续存在。为 true 时投射物不应因为这次接触而消失(目标无敌,或友伤规则不允许)。
        /// </summary>
        public bool AttackContinues
        {
            get { return Outcome == HitOutcome.PassedThrough || Outcome == HitOutcome.IgnoredFriendly; }
        }

        /// <summary>这次命中给目标施加(或叠加)成功的状态 id;没有时为空列表。</summary>
        public IReadOnlyList<string> AppliedStatuses
        {
            get { return _appliedStatuses != null ? (IReadOnlyList<string>)_appliedStatuses : NoStatuses; }
        }

        private static readonly string[] NoStatuses = new string[0];
        private List<string> _appliedStatuses;

        internal void AddAppliedStatus(string statusId)
        {
            if (_appliedStatuses == null)
            {
                _appliedStatuses = new List<string>();
            }

            _appliedStatuses.Add(statusId);
        }

        /// <summary>伤害数字应使用的样式:状态伤害、暴击、弱点依次优先于普通。</summary>
        public DamageNumberKind NumberKind
        {
            get
            {
                if (Hit != null && Hit.Kind == AttackKind.Status)
                {
                    return DamageNumberKind.Status;
                }

                if (IsCrit)
                {
                    return DamageNumberKind.Crit;
                }

                return IsWeakPoint ? DamageNumberKind.WeakPoint : DamageNumberKind.Normal;
            }
        }

        /// <summary>目标是否受到了伤害。</summary>
        public bool DealtDamage
        {
            get { return Outcome == HitOutcome.Damaged && Damage > 0f; }
        }
    }
}
