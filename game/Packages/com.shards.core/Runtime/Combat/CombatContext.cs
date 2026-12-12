using System;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 一场战斗共用的规则环境:调优参数、事件总线、战斗随机流、伤害管线和命中结算。
    /// 游戏层每进一个房间(或每一局)建一个,所有战斗单位都从它创建。
    /// </summary>
    public sealed class CombatContext
    {
        private long _nextAttackId;

        /// <param name="config">战斗调优参数(combat.json)。</param>
        /// <param name="combatRng">战斗内随机使用的流,见 <see cref="RunRandom.Combat"/>。</param>
        /// <param name="bus">事件总线;为 null 时新建一个。</param>
        public CombatContext(CombatConfig config, Rng combatRng, CombatEventBus bus)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (combatRng == null)
            {
                throw new ArgumentNullException(nameof(combatRng));
            }

            Config = config;
            Rng = combatRng;
            Bus = bus ?? new CombatEventBus();
            Damage = new DamagePipeline(Bus, Rng);
            Hits = new HitResolver(this);
        }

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

        /// <summary>创建一个战斗单位,通用的基础属性取自调优参数。</summary>
        public CombatUnit CreateUnit(string id, Faction faction, float maxHealth)
        {
            var unit = new CombatUnit(id, faction, maxHealth);
            unit.Stats.SetBase(StatIds.CritMultiplier, Config.Damage.CritMultiplier);
            unit.Stats.SetBase(StatIds.WeakPointDamageTaken, Config.Damage.WeakPointMultiplier);
            return unit;
        }

        /// <summary>创建玩家角色的战斗单位,在通用基础属性之上加上玩家专有的参数。</summary>
        public CombatUnit CreatePlayer(string id, float maxHealth)
        {
            CombatUnit unit = CreateUnit(id, Faction.Player, maxHealth);
            unit.Stats.SetBase(StatIds.CritChance, Config.Player.CritChance);
            return unit;
        }
    }

    /// <summary>
    /// 命中结算:把一次已经确认碰到目标的攻击变成结果(伤害、击杀等),并发出对应的战斗事件。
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

            var before = new BeforeHitEvent(hit);
            _context.Bus.Publish(before);
            if (before.Cancel)
            {
                result.Outcome = HitOutcome.NoEffect;
                _context.Bus.Publish(new AfterHitEvent(result));
                return result;
            }

            DamageContext damage = _context.Damage.Evaluate(hit);
            result.Outcome = HitOutcome.Damaged;
            result.Damage = damage.Amount;
            result.IsCrit = damage.IsCrit;
            result.IsWeakPoint = damage.IsWeakPoint;
            result.HealthLost = target.TakeDamage(damage.Amount);
            result.Killed = target.IsDead;

            _context.Bus.Publish(new AfterHitEvent(result));
            if (result.Killed)
            {
                _context.Bus.Publish(new UnitKilledEvent(target, hit.Attacker, result));
            }

            return result;
        }
    }
}
