using System;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>伤害管线的阶段,按固定顺序执行(D10)。</summary>
    public enum DamageStage
    {
        /// <summary>基础伤害。</summary>
        Base = 0,

        /// <summary>攻击方修正。</summary>
        Attacker = 1,

        /// <summary>暴击。</summary>
        Crit = 2,

        /// <summary>目标减免(含弱点、失衡、格挡减伤)。</summary>
        Target = 3,

        /// <summary>世界规则修正。</summary>
        World = 4,
    }

    /// <summary>一次伤害结算在管线里流转的数据。订阅者在各阶段之后可以修改 <see cref="Amount"/>。</summary>
    public sealed class DamageContext
    {
        internal DamageContext(HitRequest hit)
        {
            Hit = hit;
            AttackerStats = hit.ResolveAttackerStats();
        }

        public HitRequest Hit { get; }

        public CombatUnit Attacker
        {
            get { return Hit.Attacker; }
        }

        public CombatUnit Target
        {
            get { return Hit.Target; }
        }

        /// <summary>攻击方用于结算的属性表;没有攻击者时为 null。</summary>
        public StatSheet AttackerStats { get; }

        /// <summary>刚走完的阶段。</summary>
        public DamageStage Stage { get; internal set; }

        /// <summary>当前的伤害值。</summary>
        public float Amount { get; set; }

        /// <summary>是否暴击。暴击阶段之后才有意义。</summary>
        public bool IsCrit { get; internal set; }

        /// <summary>是否按弱点结算。目标阶段之后才有意义。</summary>
        public bool IsWeakPoint { get; internal set; }

        /// <summary>目标是否用普通格挡挡下了这次攻击(目标阶段按格挡减伤结算)。</summary>
        public bool IsBlocked { get; internal set; }

        /// <summary>是否享受了弹反后的"下一击加成"。攻击方阶段之后才有意义。</summary>
        public bool EmpoweredByParry { get; internal set; }
    }

    /// <summary>
    /// 伤害管线:基础伤害 → 攻击方修正 → 暴击 → 目标减免 → 世界规则修正。
    /// 每个阶段先做内置的计算,再发出 <see cref="DamageStageEvent"/> 让订阅者介入。
    /// 暴击判定是唯一的随机因素;关闭暴击或暴击率为零时不消耗随机数,相同输入得到相同结果。
    /// </summary>
    public sealed class DamagePipeline
    {
        private readonly CombatEventBus _bus;
        private readonly Rng _rng;

        public DamagePipeline(CombatEventBus bus, Rng combatRng)
        {
            if (bus == null)
            {
                throw new ArgumentNullException(nameof(bus));
            }

            if (combatRng == null)
            {
                throw new ArgumentNullException(nameof(combatRng));
            }

            _bus = bus;
            _rng = combatRng;
        }

        /// <summary>是否进行暴击判定。关闭后任何命中都不会暴击(用于测试和调试)。</summary>
        public bool CritEnabled { get; set; } = true;

        /// <summary>算出一次命中的伤害。只计算,不扣生命。</summary>
        public DamageContext Evaluate(HitRequest hit)
        {
            return Evaluate(hit, false);
        }

        /// <summary>算出一次命中的伤害。只计算,不扣生命。</summary>
        /// <param name="blocked">目标是否用普通格挡挡下了这次攻击。</param>
        public DamageContext Evaluate(HitRequest hit, bool blocked)
        {
            if (hit == null)
            {
                throw new ArgumentNullException(nameof(hit));
            }

            if (hit.Target == null)
            {
                throw new ArgumentException("命中必须有目标。", nameof(hit));
            }

            var context = new DamageContext(hit);
            context.IsBlocked = blocked;
            var stageEvent = new DamageStageEvent(context);
            StatSheet attacker = context.AttackerStats;
            StatSheet target = hit.Target.Stats;

            // 基础伤害
            context.Amount = hit.BaseDamage;
            Finish(context, stageEvent, DamageStage.Base);

            // 攻击方修正
            if (attacker != null)
            {
                string dealtStat = hit.Kind == AttackKind.Status ? StatIds.StatusDamageDealt : StatIds.DamageDealt;
                context.Amount *= attacker.Get(dealtStat);
            }

            // 弹反后的下一击加成:只对攻击者自己发起的直接攻击生效,被弹回的投射物不占用它。
            bool direct = hit.Kind != AttackKind.Status && hit.Kind != AttackKind.Environment;
            bool reflected = hit.Projectile != null && hit.Projectile.IsReflected;
            if (direct && !reflected && hit.Attacker != null && hit.Attacker.NextAttackBonus.IsActive)
            {
                float bonus = hit.Attacker.NextAttackBonus.Consume(hit.AttackId);
                if (bonus != 1f)
                {
                    context.EmpoweredByParry = true;
                    context.Amount *= bonus;
                }
            }

            Finish(context, stageEvent, DamageStage.Attacker);

            // 暴击
            if (CritEnabled && hit.CanCrit && attacker != null)
            {
                float chance = attacker.Get(StatIds.CritChance);
                if (chance > 0f && _rng.NextFloat() < chance)
                {
                    context.IsCrit = true;
                    context.Amount *= attacker.Get(StatIds.CritMultiplier);
                }
            }

            Finish(context, stageEvent, DamageStage.Crit);

            // 目标减免
            context.Amount *= target.Get(StatIds.DamageTaken);
            if (hit.HitWeakPoint)
            {
                context.IsWeakPoint = true;
                context.Amount *= target.Get(StatIds.WeakPointDamageTaken);
                if (attacker != null)
                {
                    context.Amount *= attacker.Get(StatIds.WeakPointDamageDealt);
                }
            }

            if (context.IsBlocked)
            {
                float reduction = Math.Max(0f, Math.Min(1f, target.Get(StatIds.BlockDamageReduction)));
                context.Amount *= 1f - reduction;
            }

            Finish(context, stageEvent, DamageStage.Target);

            // 世界规则修正:没有内置计算,完全由当前世界的规则对象订阅介入。
            Finish(context, stageEvent, DamageStage.World);

            if (!(context.Amount > 0f))
            {
                context.Amount = 0f;
            }

            return context;
        }

        private void Finish(DamageContext context, DamageStageEvent stageEvent, DamageStage stage)
        {
            context.Stage = stage;
            _bus.Publish(stageEvent);
        }
    }
}
