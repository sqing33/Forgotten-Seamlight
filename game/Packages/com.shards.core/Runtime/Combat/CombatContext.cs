using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 一场战斗共用的规则环境:内容数据、调优参数、事件总线、战斗随机流、伤害管线和命中结算。
    /// 游戏层每进一个房间(或每一局)建一个,所有战斗单位都从它创建。
    /// </summary>
    public sealed class CombatContext
    {
        private long _nextAttackId;

        /// <param name="content">已通过启动校验的内容数据。</param>
        /// <param name="behaviors">行为注册表,通常是 <see cref="CoreBehaviors.CreateRegistry"/>。</param>
        /// <param name="combatRng">战斗内随机使用的流,见 <see cref="RunRandom.Combat"/>。</param>
        /// <param name="bus">事件总线;为 null 时新建一个。</param>
        public CombatContext(ContentDatabase content, BehaviorRegistry behaviors, Rng combatRng, CombatEventBus bus)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (content.Combat == null)
            {
                throw new ArgumentException("内容数据里没有战斗调优参数(combat.json 没有加载成功)。", nameof(content));
            }

            if (behaviors == null)
            {
                throw new ArgumentNullException(nameof(behaviors));
            }

            if (combatRng == null)
            {
                throw new ArgumentNullException(nameof(combatRng));
            }

            Content = content;
            Behaviors = behaviors;
            Config = content.Combat;
            Rng = combatRng;
            Bus = bus ?? new CombatEventBus();
            Damage = new DamagePipeline(Bus, Rng);
            Hits = new HitResolver(this);
        }

        public ContentDatabase Content { get; }

        public BehaviorRegistry Behaviors { get; }

        /// <summary>战斗调优参数(combat.json)。</summary>
        public CombatConfig Config { get; }

        /// <summary>战斗内随机流。不参与种子复现保证。</summary>
        public Rng Rng { get; }

        public CombatEventBus Bus { get; }

        /// <summary>伤害管线。</summary>
        public DamagePipeline Damage { get; }

        /// <summary>命中结算。</summary>
        public HitResolver Hits { get; }

        /// <summary>取一个新的攻击编号。每次挥砍、每发投射物各取一个。</summary>
        public long NextAttackId()
        {
            _nextAttackId++;
            return _nextAttackId;
        }

        /// <summary>创建一个不会被硬直的战斗单位(场景物件、靶子等)。</summary>
        public CombatUnit CreateUnit(string id, Faction faction, float maxHealth)
        {
            return CreateUnit(id, faction, maxHealth, null);
        }

        /// <summary>创建一个战斗单位,通用的基础属性取自调优参数。</summary>
        /// <param name="poise">韧性与硬直参数;为 null 时这个单位不会被硬直。</param>
        public CombatUnit CreateUnit(string id, Faction faction, float maxHealth, PoiseDef poise)
        {
            var unit = new CombatUnit(this, id, faction, maxHealth, poise);
            unit.Stats.SetBase(StatIds.CritMultiplier, Config.Damage.CritMultiplier);
            unit.Stats.SetBase(StatIds.WeakPointDamageTaken, Config.Damage.WeakPointMultiplier);
            return unit;
        }

        /// <summary>创建玩家角色的战斗单位,在通用基础属性之上加上玩家专有的参数。</summary>
        public CombatUnit CreatePlayer(string id, float maxHealth)
        {
            CombatUnit unit = CreateUnit(id, Faction.Player, maxHealth, Config.Player.Poise);
            unit.Stats.SetBase(StatIds.CritChance, Config.Player.CritChance);
            unit.MaxControlLoss = Config.Player.MaxControlLoss;
            unit.HurtProtectionDuration = Config.Player.HurtProtection;
            unit.EnableGuard(Config.Guard);
            unit.EnableDodge(Config.Dodge);
            return unit;
        }
    }

    /// <summary>
    /// 命中结算:把一次已经确认碰到目标的攻击变成结果(伤害、状态、击杀等),并发出对应的战斗事件。
    /// </summary>
    public sealed class HitResolver
    {
        private readonly CombatContext _context;

        internal HitResolver(CombatContext context)
        {
            _context = context;
        }

        /// <summary>结算一次命中。</summary>
        public HitResult Resolve(HitRequest hit)
        {
            if (hit == null)
            {
                throw new ArgumentNullException(nameof(hit));
            }

            CombatUnit target = hit.Target;
            if (target == null)
            {
                throw new ArgumentException("命中必须有目标。", nameof(hit));
            }

            var result = new HitResult { Hit = hit };
            if (target.IsDead)
            {
                result.Outcome = HitOutcome.NoEffect;
                return result;
            }

            // 友伤规则:同阵营的攻击没有任何效果,并且穿过目标。
            if (!FriendlyFire.CanDamage(hit))
            {
                result.Outcome = HitOutcome.IgnoredFriendly;
                return result;
            }

            // 无敌:不受伤害、不硬直、不击退,攻击穿过单位而不消失。
            if (target.IsInvincible)
            {
                result.Outcome = HitOutcome.PassedThrough;
                if (target.Invincibility.Has(InvincibilitySources.Dodge) && hit.Kind != AttackKind.Status)
                {
                    _context.Bus.Publish(new AttackEvadedEvent(target, hit));
                }

                _context.Bus.Publish(new AfterHitEvent(result));
                return result;
            }

            // 格挡与弹反。
            GuardReaction reaction = target.Guard != null ? target.Guard.React(hit) : GuardReaction.None;
            if (reaction == GuardReaction.Parried)
            {
                ResolveParry(hit, result);
                return result;
            }

            bool blocked = reaction == GuardReaction.Blocked;

            var before = new BeforeHitEvent(hit);
            _context.Bus.Publish(before);
            if (before.Cancel)
            {
                result.Outcome = HitOutcome.NoEffect;
                _context.Bus.Publish(new AfterHitEvent(result));
                return result;
            }

            DamageContext damage = _context.Damage.Evaluate(hit, blocked);
            result.Outcome = HitOutcome.Damaged;
            result.Blocked = blocked;
            result.EmpoweredByParry = damage.EmpoweredByParry;
            result.Damage = damage.Amount;
            result.IsCrit = damage.IsCrit;
            result.IsWeakPoint = damage.IsWeakPoint;
            result.HealthLost = target.TakeDamage(damage.Amount);
            result.Killed = target.IsDead;

            if (!result.Killed)
            {
                ApplyStaggerAndKnockback(hit, damage, result);
                ApplyOnHitStatuses(hit, result);

                // 受击保护:受到一次伤害后短暂无敌。状态的持续伤害不触发它,否则燃烧会让角色一直无敌。
                if (target.HurtProtectionDuration > 0f && result.HealthLost > 0f && hit.Kind != AttackKind.Status)
                {
                    target.Invincibility.Add(InvincibilitySources.HurtProtection, target.HurtProtectionDuration);
                }
            }

            if (blocked)
            {
                _context.Bus.Publish(new GuardBlockedEvent(target, result));
            }

            _context.Bus.Publish(new AfterHitEvent(result));
            if (result.Killed)
            {
                _context.Bus.Publish(new UnitKilledEvent(target, hit.Attacker, result));
                target.CleanUpAfterDeath();
            }

            return result;
        }

        /// <summary>
        /// 弹反成功:目标不受这次伤害,攻击者进入失衡,目标随后的一次攻击获得加成;
        /// 被弹反的投射物改变归属与阵营。
        /// </summary>
        private void ResolveParry(HitRequest hit, HitResult result)
        {
            CombatUnit defender = hit.Target;
            GuardConfig config = defender.Guard.Config;
            result.Outcome = HitOutcome.Parried;

            CombatUnit attacker = hit.Attacker;
            if (attacker != null && !attacker.IsDead && attacker != defender)
            {
                attacker.Statuses.Apply(config.ParryAttackerStatus, 1, defender);
            }

            float bonus = 1f + config.ParryBonus * defender.Stats.Get(StatIds.ParryBonusScale);
            defender.NextAttackBonus.Grant(bonus, config.ParryBonusDuration);

            if (hit.Projectile != null)
            {
                hit.Projectile.Reflect(defender);
                result.ProjectileReflected = true;
            }

            _context.Bus.Publish(new ParrySucceededEvent(defender, attacker, hit, result.ProjectileReflected));
            _context.Bus.Publish(new AfterHitEvent(result));
        }

        /// <summary>硬直累计与击退量。状态伤害不带硬直和击退。</summary>
        private static void ApplyStaggerAndKnockback(HitRequest hit, DamageContext damage, HitResult result)
        {
            if (hit.Kind == AttackKind.Status)
            {
                return;
            }

            CombatUnit target = hit.Target;
            if (hit.Stagger > 0f && target.Poise != null)
            {
                float stagger = hit.Stagger;
                if (damage.AttackerStats != null)
                {
                    stagger *= damage.AttackerStats.Get(StatIds.StaggerDealt);
                }

                result.Staggered = target.Poise.AddStagger(stagger, hit.Attacker);
            }

            if (hit.Knockback > 0f)
            {
                result.Knockback = Math.Max(0f, hit.Knockback * target.Stats.Get(StatIds.KnockbackTaken));
            }
        }

        /// <summary>命中时附带的状态:这次攻击自带的,加上攻击者的附魔(只对武器攻击生效)。</summary>
        private void ApplyOnHitStatuses(HitRequest hit, HitResult result)
        {
            if (hit.Kind == AttackKind.Status)
            {
                return;
            }

            if (hit.OnHitStatuses != null)
            {
                for (int i = 0; i < hit.OnHitStatuses.Count; i++)
                {
                    StatusApplication application = hit.OnHitStatuses[i];
                    TryApply(hit, result, application.StatusId, application.Stacks, application.Chance);
                }
            }

            bool weaponAttack = hit.Kind == AttackKind.Melee || hit.Kind == AttackKind.Ranged;
            if (weaponAttack && hit.Attacker != null)
            {
                IReadOnlyList<Enchant> enchants = hit.Attacker.Enchants.Items;
                for (int i = 0; i < enchants.Count; i++)
                {
                    Enchant enchant = enchants[i];
                    TryApply(hit, result, enchant.StatusId, enchant.Stacks, enchant.Chance);
                }
            }
        }

        private void TryApply(HitRequest hit, HitResult result, string statusId, int stacks, float chance)
        {
            if (chance < 1f && !_context.Rng.Chance(chance))
            {
                return;
            }

            if (hit.Target.Statuses.Apply(statusId, stacks, hit.Attacker) != null)
            {
                result.AddAppliedStatus(statusId);
            }
        }
    }
}
