using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Build
{
    /// <summary>请求事件里"从哪里开始"的说法。规则核心不知道位置,只说明以谁为准。</summary>
    public enum EffectAnchor
    {
        /// <summary>以发起者为准:从发起者的位置出发,方向取当前视角档位的瞄准方向。</summary>
        Owner = 0,

        /// <summary>以另一个单位为准:从 AnchorUnit 所在的位置出发。</summary>
        Unit = 1,
    }

    /// <summary>投射物的运动方式。</summary>
    public enum ProjectileMotion
    {
        /// <summary>直线飞行,飞到最远距离后消失。</summary>
        Straight = 0,

        /// <summary>
        /// 直线飞到最远距离后折返,飞回发起者身边时消失。去程和回程各算一趟:
        /// 同一个目标在每一趟里最多被命中一次。
        /// </summary>
        Returning = 1,
    }

    /// <summary>一批投射物共用的飞行与表现参数。</summary>
    public sealed class ProjectileSpec
    {
        /// <summary><see cref="Pierce"/> 取这个值表示穿透所有目标。</summary>
        public const int PierceAll = -1;

        /// <summary>表现标识,游戏层按它选用外观;没有对应外观时用占位表现。</summary>
        public string Visual { get; set; }

        /// <summary>飞行速度(米/秒)。</summary>
        public float Speed { get; set; }

        /// <summary>最远飞行距离(米)。</summary>
        public float Range { get; set; }

        /// <summary>判定半径(米)。</summary>
        public float Radius { get; set; }

        /// <summary>命中第一个目标之后还能再穿过几个目标;<see cref="PierceAll"/> 表示全部穿透。</summary>
        public int Pierce { get; set; }

        public ProjectileMotion Motion { get; set; }

        /// <summary>轻追踪的转向速度(度/秒)。0 表示直线飞行,不追踪。</summary>
        public float HomingTurnRate { get; set; }

        /// <summary>按数据里的投射物参数生成,并加上额外的穿透数。</summary>
        public static ProjectileSpec From(ProjectileDef def, int extraPierce)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            return new ProjectileSpec
            {
                Visual = def.Visual,
                Speed = def.Speed,
                Range = def.Range,
                Radius = def.Radius,
                Pierce = def.Pierce + Math.Max(0, extraPierce),
                Motion = ProjectileMotion.Straight,
                HomingTurnRate = def.HomingTurnRate,
            };
        }
    }

    /// <summary>
    /// 请求生成投射物。规则核心在需要投射物时(开枪、蓄能弹、剑气、分裂出的小弹、掷出的飞刃……)把它发到事件总线上,
    /// 游戏层按缺省优先级订阅并把它变成场景里飞行的物体。游戏层不需要知道是哪件物品引起的:
    /// <list type="bullet">
    /// <item>每个 <see cref="Projectiles"/> 元素生成一发,从 <see cref="Anchor"/> 说明的位置出发;</item>
    /// <item>基准方向:<see cref="AlongProjectile"/> 不为空时取那发投射物此刻的飞行方向,否则取发起者当前的瞄准方向;</item>
    /// <item>第 i 发在基准方向上偏转 <see cref="GetAngleOffset"/> 度,再加上不超过 <see cref="Deviation"/> 度的随机偏移;</item>
    /// <item>按 <see cref="Spec"/> 飞行;碰到单位时用那一发的 <see cref="ProjectileState.CreateHit"/> 生成命中参数并交给命中结算,
    /// 结果的 AttackContinues 为 true 时不计入穿透也不消失;</item>
    /// <item><see cref="IgnoreUnit"/> 不为空时,这批投射物不与它发生碰撞。</item>
    /// </list>
    /// </summary>
    public sealed class SpawnProjectileRequest
    {
        public SpawnProjectileRequest(CombatUnit owner, ProjectileSpec spec, IReadOnlyList<ProjectileState> projectiles)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            if (projectiles == null || projectiles.Count == 0)
            {
                throw new ArgumentException("至少要有一发投射物。", nameof(projectiles));
            }

            Owner = owner;
            Spec = spec;
            Projectiles = projectiles;
        }

        /// <summary>发起者。</summary>
        public CombatUnit Owner { get; }

        /// <summary>飞行与表现参数。物品可以在游戏层处理之前修改它。</summary>
        public ProjectileSpec Spec { get; }

        /// <summary>每一发的规则部分(归属、伤害参数、命中时附带的状态),各有自己的攻击编号。</summary>
        public IReadOnlyList<ProjectileState> Projectiles { get; }

        /// <summary>从哪里出发。</summary>
        public EffectAnchor Anchor { get; set; }

        /// <summary><see cref="Anchor"/> 为 <see cref="EffectAnchor.Unit"/> 时,从这个单位所在的位置出发。</summary>
        public CombatUnit AnchorUnit { get; set; }

        /// <summary>基准方向沿用这发投射物此刻的飞行方向;为 null 时用发起者当前的瞄准方向。</summary>
        public ProjectileState AlongProjectile { get; set; }

        /// <summary>这批投射物不与这个单位碰撞(例如刚被命中、从它身上分裂出小弹的那个单位)。</summary>
        public CombatUnit IgnoreUnit { get; set; }

        /// <summary>多发时整体展开的扇形张角(度),各发在其中均匀分布。</summary>
        public float FanAngle { get; set; }

        /// <summary>每一发随机偏移的上限(度),体现武器的精度。</summary>
        public float Deviation { get; set; }

        /// <summary>发出这批投射物的武器实例;不是武器打出的为 null。</summary>
        public object Weapon
        {
            get { return Projectiles[0].Weapon; }
        }

        /// <summary>这批投射物来自哪一种操作。</summary>
        public AttackAction Action
        {
            get { return Projectiles[0].Action; }
        }

        /// <summary>这批投射物是否是由别的攻击派生出来的。</summary>
        public bool IsDerived
        {
            get { return Projectiles[0].IsDerived; }
        }

        public int Count
        {
            get { return Projectiles.Count; }
        }

        /// <summary>第 index 发相对基准方向的偏转角(度)。只有一发时为 0;多发时在 <see cref="FanAngle"/> 内均匀分布。</summary>
        public float GetAngleOffset(int index)
        {
            if (index < 0 || index >= Projectiles.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            if (Projectiles.Count == 1)
            {
                return 0f;
            }

            return -FanAngle * 0.5f + FanAngle * index / (Projectiles.Count - 1);
        }
    }

    /// <summary>
    /// 请求一次范围效果:以某个位置为圆心、对范围内的单位各结算一次(冲击波、爆炸、给周围敌人附加状态……)。
    /// 游戏层按缺省优先级订阅,查出圆内的单位,对每个单位调用一次 <see cref="ApplyTo"/>;
    /// 伤害、硬直、击退、状态和友伤规则都由规则核心结算,游戏层按返回的结果做表现(击退方向取"从圆心指向目标")。
    /// </summary>
    public sealed class AreaEffectRequest
    {
        private readonly HashSet<CombatUnit> _applied = new HashSet<CombatUnit>();

        public AreaEffectRequest(CombatUnit owner, float radius)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            Owner = owner;
            Radius = radius;
            AttackId = owner.Context.NextAttackId();
        }

        /// <summary>发起者。范围效果按它的阵营结算,不会伤到同阵营的单位。</summary>
        public CombatUnit Owner { get; }

        /// <summary>半径(米)。</summary>
        public float Radius { get; }

        /// <summary>这次范围效果的攻击编号。</summary>
        public long AttackId { get; }

        /// <summary>圆心在哪里。</summary>
        public EffectAnchor Anchor { get; set; }

        /// <summary><see cref="Anchor"/> 为 <see cref="EffectAnchor.Unit"/> 时,圆心在这个单位所在的位置。</summary>
        public CombatUnit AnchorUnit { get; set; }

        /// <summary>表现标识,游戏层按它选用外观;没有对应外观时用占位表现。</summary>
        public string Visual { get; set; }

        /// <summary>基础伤害;0 表示只附加状态、不造成伤害。</summary>
        public float BaseDamage { get; set; }

        public AttackKind Kind { get; set; } = AttackKind.Skill;

        public AttackAction Action { get; set; }

        /// <summary>硬直值。</summary>
        public float Stagger { get; set; }

        /// <summary>击退值(米)。</summary>
        public float Knockback { get; set; }

        public bool CanCrit { get; set; }

        /// <summary>命中时附带施加的状态;没有时为 null。</summary>
        public List<StatusApplication> Statuses { get; set; }

        /// <summary>结算用的攻击方属性表;为 null 时用发起者的角色属性表。</summary>
        public StatSheet AttackerStats { get; set; }

        /// <summary>发出这次范围效果的武器实例;不是武器引起的为 null。</summary>
        public object Weapon { get; set; }

        /// <summary>
        /// 对范围内的一个单位结算。同一个单位只结算一次;圆心所在的那个单位(<see cref="AnchorUnit"/>)不结算。
        /// 不结算时返回 null。
        /// </summary>
        public HitResult ApplyTo(CombatUnit target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (ReferenceEquals(target, AnchorUnit) || !_applied.Add(target))
            {
                return null;
            }

            return Owner.Context.Hits.Resolve(new HitRequest
            {
                Attacker = Owner,
                Target = target,
                BaseDamage = BaseDamage,
                Kind = Kind,
                Action = Action,
                AttackId = AttackId,
                AttackerStats = AttackerStats,
                Weapon = Weapon,
                CanCrit = CanCrit,
                Stagger = Stagger,
                Knockback = Knockback,
                OnHitStatuses = Statuses,
            });
        }
    }

    /// <summary>
    /// 请求一次落在瞄准处的范围效果(法杖蓄力松开)。圆心由游戏层取当前视角档位的瞄准落点,
    /// 规则核心只给出范围与结算参数;伤害、硬直、击退、状态和友伤规则都由规则核心结算。
    /// </summary>
    public sealed class PointAreaRequest
    {
        private readonly HashSet<CombatUnit> _applied = new HashSet<CombatUnit>();

        public PointAreaRequest(CombatUnit owner, float radius)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            Owner = owner;
            Radius = radius;
            AttackId = owner.Context.NextAttackId();
        }

        /// <summary>发起者。范围效果按它的阵营结算,不会伤到同阵营的单位。</summary>
        public CombatUnit Owner { get; }

        /// <summary>半径(米)。</summary>
        public float Radius { get; }

        /// <summary>这次范围效果的攻击编号。</summary>
        public long AttackId { get; }

        /// <summary>表现标识,游戏层按它选用外观;没有对应外观时用占位表现。</summary>
        public string Visual { get; set; }

        /// <summary>基础伤害;0 表示只附加状态、不造成伤害。</summary>
        public float BaseDamage { get; set; }

        public AttackKind Kind { get; set; } = AttackKind.Ranged;

        public AttackAction Action { get; set; }

        /// <summary>硬直值。</summary>
        public float Stagger { get; set; }

        /// <summary>击退值(米)。</summary>
        public float Knockback { get; set; }

        public bool CanCrit { get; set; }

        /// <summary>命中时附带施加的状态;没有时为 null。</summary>
        public List<StatusApplication> Statuses { get; set; }

        /// <summary>结算用的攻击方属性表;为 null 时用发起者的角色属性表。</summary>
        public StatSheet AttackerStats { get; set; }

        /// <summary>发出这次范围效果的武器实例;不是武器引起的为 null。</summary>
        public object Weapon { get; set; }

        /// <summary>对范围内的一个单位结算。同一个单位只结算一次;不结算时返回 null。</summary>
        public HitResult ApplyTo(CombatUnit target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (ReferenceEquals(target, Owner) || !_applied.Add(target))
            {
                return null;
            }

            return Owner.Context.Hits.Resolve(new HitRequest
            {
                Attacker = Owner,
                Target = target,
                BaseDamage = BaseDamage,
                Kind = Kind,
                Action = Action,
                AttackId = AttackId,
                AttackerStats = AttackerStats,
                Weapon = Weapon,
                CanCrit = CanCrit,
                Stagger = Stagger,
                Knockback = Knockback,
                OnHitStatuses = Statuses,
            });
        }
    }

    /// <summary>持续范围法阵开始:游戏层据此记下法阵位置并建外观(位置由当前视角档位的瞄准落点或施放者位置决定)。</summary>
    public sealed class AreaFieldStartedEvent
    {
        public AreaFieldStartedEvent(long fieldId, CombatUnit owner, object weapon, float radius, float duration, float tickInterval, string visual, bool placeAtAim)
        {
            FieldId = fieldId;
            Owner = owner;
            Weapon = weapon;
            Radius = radius;
            Duration = duration;
            TickInterval = tickInterval;
            Visual = visual;
            PlaceAtAim = placeAtAim;
        }

        public long FieldId { get; }

        public CombatUnit Owner { get; }

        public object Weapon { get; }

        public float Radius { get; }

        public float Duration { get; }

        public float TickInterval { get; }

        public string Visual { get; }

        public bool PlaceAtAim { get; }
    }

    /// <summary>持续范围法阵结束(到时、武器离开构筑或离开房间)。</summary>
    public sealed class AreaFieldEndedEvent
    {
        public AreaFieldEndedEvent(long fieldId, CombatUnit owner)
        {
            FieldId = fieldId;
            Owner = owner;
        }

        public long FieldId { get; }

        public CombatUnit Owner { get; }
    }

    /// <summary>
    /// 持续范围法阵的一次结算请求。游戏层按 <see cref="FieldId"/> 取法阵位置,查出半径内的敌人,
    /// 逐个交给 <see cref="ApplyTo"/> 结算;法阵范围外的目标不受影响。
    /// </summary>
    public sealed class AreaFieldTickRequest
    {
        private readonly HashSet<CombatUnit> _applied = new HashSet<CombatUnit>();

        public AreaFieldTickRequest(long fieldId, CombatUnit owner, long attackId, float radius, float baseDamage, float stagger, float knockback)
        {
            FieldId = fieldId;
            Owner = owner;
            AttackId = attackId;
            Radius = radius;
            BaseDamage = baseDamage;
            Stagger = stagger;
            Knockback = knockback;
        }

        public long FieldId { get; }

        public CombatUnit Owner { get; }

        public long AttackId { get; }

        public float Radius { get; }

        public float BaseDamage { get; }

        public float Stagger { get; }

        public float Knockback { get; }

        public AttackKind Kind { get; set; } = AttackKind.Ranged;

        public AttackAction Action { get; set; } = AttackAction.WeaponSkill;

        public string Visual { get; set; }

        public StatSheet AttackerStats { get; set; }

        public object Weapon { get; set; }

        public bool CanCrit { get; set; }

        public List<StatusApplication> Statuses { get; set; }

        /// <summary>对法阵范围内的一个单位结算。同一个单位每次结算只算一次;不结算时返回 null。</summary>
        public HitResult ApplyTo(CombatUnit target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (ReferenceEquals(target, Owner) || !_applied.Add(target))
            {
                return null;
            }

            return Owner.Context.Hits.Resolve(new HitRequest
            {
                Attacker = Owner,
                Target = target,
                BaseDamage = BaseDamage,
                Kind = Kind,
                Action = Action,
                AttackId = AttackId,
                AttackerStats = AttackerStats,
                Weapon = Weapon,
                CanCrit = CanCrit,
                Stagger = Stagger,
                Knockback = Knockback,
                OnHitStatuses = Statuses,
            });
        }
    }
}
