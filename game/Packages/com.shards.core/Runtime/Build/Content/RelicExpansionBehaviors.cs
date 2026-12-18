using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// WP-09b 遗物扩池(8 → 60):52 件新遗物的行为类。
    /// 每件一个独立行为(BehaviorId = 遗物 id),数值从遗物定义的 values 读取;
    /// 只通过 ItemEffects 添加修正器与订阅,遗物被换下时随 ItemEffects.Revoke 一并撤销。
    /// </summary>
    public static class RelicExpansionBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IRelicBehavior>(FinisherEchoRelicBehavior.BehaviorId, () => new FinisherEchoRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherWeightRelicBehavior.BehaviorId, () => new FinisherWeightRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherEmberRelicBehavior.BehaviorId, () => new FinisherEmberRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherMendRelicBehavior.BehaviorId, () => new FinisherMendRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherStrideRelicBehavior.BehaviorId, () => new FinisherStrideRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherRimeRelicBehavior.BehaviorId, () => new FinisherRimeRelicBehavior());
            registry.Register<IRelicBehavior>(FinisherBreakerRelicBehavior.BehaviorId, () => new FinisherBreakerRelicBehavior());
            registry.Register<IRelicBehavior>(QuickReloadRelicBehavior.BehaviorId, () => new QuickReloadRelicBehavior());
            registry.Register<IRelicBehavior>(SteadyAimRelicBehavior.BehaviorId, () => new SteadyAimRelicBehavior());
            registry.Register<IRelicBehavior>(WeakpointHunterRelicBehavior.BehaviorId, () => new WeakpointHunterRelicBehavior());
            registry.Register<IRelicBehavior>(WeakpointBreakRelicBehavior.BehaviorId, () => new WeakpointBreakRelicBehavior());
            registry.Register<IRelicBehavior>(AimGuardRelicBehavior.BehaviorId, () => new AimGuardRelicBehavior());
            registry.Register<IRelicBehavior>(LastRoundRelicBehavior.BehaviorId, () => new LastRoundRelicBehavior());
            registry.Register<IRelicBehavior>(FirstShotRelicBehavior.BehaviorId, () => new FirstShotRelicBehavior());
            registry.Register<IRelicBehavior>(EmberSpreadRelicBehavior.BehaviorId, () => new EmberSpreadRelicBehavior());
            registry.Register<IRelicBehavior>(FrostBurstRelicBehavior.BehaviorId, () => new FrostBurstRelicBehavior());
            registry.Register<IRelicBehavior>(ShockConduitRelicBehavior.BehaviorId, () => new ShockConduitRelicBehavior());
            registry.Register<IRelicBehavior>(PoisonMasteryRelicBehavior.BehaviorId, () => new PoisonMasteryRelicBehavior());
            registry.Register<IRelicBehavior>(OffbalancePunishRelicBehavior.BehaviorId, () => new OffbalancePunishRelicBehavior());
            registry.Register<IRelicBehavior>(FrozenFeastRelicBehavior.BehaviorId, () => new FrozenFeastRelicBehavior());
            registry.Register<IRelicBehavior>(StatusOverflowRelicBehavior.BehaviorId, () => new StatusOverflowRelicBehavior());
            registry.Register<IRelicBehavior>(DeepFreezeRelicBehavior.BehaviorId, () => new DeepFreezeRelicBehavior());
            registry.Register<IRelicBehavior>(IronHideRelicBehavior.BehaviorId, () => new IronHideRelicBehavior());
            registry.Register<IRelicBehavior>(ThornShellRelicBehavior.BehaviorId, () => new ThornShellRelicBehavior());
            registry.Register<IRelicBehavior>(VitalRootRelicBehavior.BehaviorId, () => new VitalRootRelicBehavior());
            registry.Register<IRelicBehavior>(ScabMossRelicBehavior.BehaviorId, () => new ScabMossRelicBehavior());
            registry.Register<IRelicBehavior>(DodgeWardRelicBehavior.BehaviorId, () => new DodgeWardRelicBehavior());
            registry.Register<IRelicBehavior>(ParryMendRelicBehavior.BehaviorId, () => new ParryMendRelicBehavior());
            registry.Register<IRelicBehavior>(GuardPlateRelicBehavior.BehaviorId, () => new GuardPlateRelicBehavior());
            registry.Register<IRelicBehavior>(LastBreathRelicBehavior.BehaviorId, () => new LastBreathRelicBehavior());
            registry.Register<IRelicBehavior>(KillHealRelicBehavior.BehaviorId, () => new KillHealRelicBehavior());
            registry.Register<IRelicBehavior>(KillBlastRelicBehavior.BehaviorId, () => new KillBlastRelicBehavior());
            registry.Register<IRelicBehavior>(KillCritRelicBehavior.BehaviorId, () => new KillCritRelicBehavior());
            registry.Register<IRelicBehavior>(KillWardRelicBehavior.BehaviorId, () => new KillWardRelicBehavior());
            registry.Register<IRelicBehavior>(KillRegenRelicBehavior.BehaviorId, () => new KillRegenRelicBehavior());
            registry.Register<IRelicBehavior>(FeatherBootsRelicBehavior.BehaviorId, () => new FeatherBootsRelicBehavior());
            registry.Register<IRelicBehavior>(LightStepRelicBehavior.BehaviorId, () => new LightStepRelicBehavior());
            registry.Register<IRelicBehavior>(DodgeHasteRelicBehavior.BehaviorId, () => new DodgeHasteRelicBehavior());
            registry.Register<IRelicBehavior>(EvadeBlastRelicBehavior.BehaviorId, () => new EvadeBlastRelicBehavior());
            registry.Register<IRelicBehavior>(DodgeCritRelicBehavior.BehaviorId, () => new DodgeCritRelicBehavior());
            registry.Register<IRelicBehavior>(DodgeHealRelicBehavior.BehaviorId, () => new DodgeHealRelicBehavior());
            registry.Register<IRelicBehavior>(KeenEyeRelicBehavior.BehaviorId, () => new KeenEyeRelicBehavior());
            registry.Register<IRelicBehavior>(CruelEdgeRelicBehavior.BehaviorId, () => new CruelEdgeRelicBehavior());
            registry.Register<IRelicBehavior>(CritMendRelicBehavior.BehaviorId, () => new CritMendRelicBehavior());
            registry.Register<IRelicBehavior>(CritEmberRelicBehavior.BehaviorId, () => new CritEmberRelicBehavior());
            registry.Register<IRelicBehavior>(CritOffbalanceRelicBehavior.BehaviorId, () => new CritOffbalanceRelicBehavior());
            registry.Register<IRelicBehavior>(CritBlastRelicBehavior.BehaviorId, () => new CritBlastRelicBehavior());
            registry.Register<IRelicBehavior>(WeaponSkillPowerRelicBehavior.BehaviorId, () => new WeaponSkillPowerRelicBehavior());
            registry.Register<IRelicBehavior>(SpecialPowerRelicBehavior.BehaviorId, () => new SpecialPowerRelicBehavior());
            registry.Register<IRelicBehavior>(NormalPowerRelicBehavior.BehaviorId, () => new NormalPowerRelicBehavior());
            registry.Register<IRelicBehavior>(WeaponSkillFlowRelicBehavior.BehaviorId, () => new WeaponSkillFlowRelicBehavior());
            registry.Register<IRelicBehavior>(SkillFlowRelicBehavior.BehaviorId, () => new SkillFlowRelicBehavior());
        }
    }


    public sealed class FinisherEchoRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_echo";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damageScale");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float damageScale = context.Value("damageScale");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind != AttackKind.Melee || !hit.IsFinisher || !ReferenceEquals(hit.Attacker, player)
                    || evt.Result.Outcome != HitOutcome.Damaged)
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = hit.Target,
                    BaseDamage = evt.Result.Damage * damageScale, Visual = EffectVisuals.Shockwave,
                });
            });
        }
    }

    public sealed class FinisherWeightRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_weight";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "staggerBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind == AttackKind.Melee && hit.IsFinisher && ReferenceEquals(hit.Attacker, player))
                {
                    hit.Stagger += bonus;
                }
            });
        }
    }

    public sealed class FinisherEmberRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_ember";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "burnStacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("burnStacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind == AttackKind.Melee && hit.IsFinisher && ReferenceEquals(hit.Attacker, player))
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.Burn, stacks);
                }
            });
        }
    }

    public sealed class FinisherMendRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_mend";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind == AttackKind.Melee && hit.IsFinisher && ReferenceEquals(hit.Attacker, player)
                    && evt.Result.Outcome == HitOutcome.Damaged && evt.Result.HealthLost > 0f)
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class FinisherStrideRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_stride";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "speedBonus", "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier haste = context.Effects.AddTimedModifier(player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("speedBonus"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind == AttackKind.Melee && hit.IsFinisher && ReferenceEquals(hit.Attacker, player)
                    && evt.Result.Outcome == HitOutcome.Damaged)
                {
                    haste.Start(duration);
                }
            });
        }
    }

    public sealed class FinisherRimeRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_rime";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "freezeStacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("freezeStacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.Kind == AttackKind.Melee && hit.IsFinisher && ReferenceEquals(hit.Attacker, player))
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.Freeze, stacks);
                }
            });
        }
    }

    public sealed class FinisherBreakerRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.finisher_breaker";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(hit.Attacker, player)
                    || hit.Kind != AttackKind.Melee || !hit.IsFinisher)
                {
                    return;
                }

                evt.Context.Amount *= 1f + bonus;
            });
        }
    }

    public sealed class QuickReloadRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.quick_reload";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "reloadBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, BuildStatIds.ReloadRate, ModifierKind.Multiply, 1f + context.Value("reloadBonus"));
        }
    }

    public sealed class SteadyAimRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.steady_aim";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player) && hit.IsAimed
                    && hit.Kind != AttackKind.Status && hit.Kind != AttackKind.Environment)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class WeakpointHunterRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.weakpoint_hunter";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player) && hit.HitWeakPoint
                    && hit.Kind != AttackKind.Status && hit.Kind != AttackKind.Environment)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class WeakpointBreakRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.weakpoint_break";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (hit.HitWeakPoint && ReferenceEquals(hit.Attacker, player))
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.OffBalance, stacks);
                }
            });
        }
    }

    public sealed class AimGuardRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.aim_guard";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float reduction = context.Value("damageReduction");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Target || !ReferenceEquals(evt.Context.Target, player))
                {
                    return;
                }

                WeaponInstance held = context.Build.Weapons.Held;
                if (held != null && held.IsAiming)
                {
                    evt.Context.Amount *= 1f - reduction;
                }
            });
        }
    }

    public sealed class LastRoundRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.last_round";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.MagazineSpentFraction >= 0.999f)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class FirstShotRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.first_shot";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            long firstAttackId = -1;
            context.Effects.Subscribe<ShotFiredEvent>(evt =>
            {
                float first = 1f / evt.Gun.Magazine.Capacity;
                if (Math.Abs(evt.MagazineSpentFraction - first) < 1e-4f)
                {
                    firstAttackId = evt.AttackId;
                }
            });
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.AttackId == firstAttackId)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class EmberSpreadRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.ember_spread";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius");
            ItemValues.RequireCount(def, issues, "stacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, player) || evt.Unit.Faction == player.Faction
                    || !evt.Unit.Statuses.Has(StatusIds.Burn))
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = evt.Unit,
                    Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Burn, stacks) },
                    Visual = EffectVisuals.FireBurst,
                });
            });
        }
    }

    public sealed class FrostBurstRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.frost_burst";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, player) || evt.Unit.Faction == player.Faction
                    || !evt.Unit.Statuses.Has(StatusIds.Freeze))
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = evt.Unit,
                    BaseDamage = damage, Visual = EffectVisuals.FrostBurst,
                });
            });
        }
    }

    public sealed class ShockConduitRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.shock_conduit";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "extraStacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int extra = ItemValues.Count(context.Value("extraStacks"));
            context.Effects.Subscribe<StatusApplyingEvent>(evt =>
            {
                if (ReferenceEquals(evt.Source, player) && string.Equals(evt.Def.Id, StatusIds.Shock, StringComparison.Ordinal))
                {
                    evt.Stacks += extra;
                }
            });
        }
    }

    public sealed class PoisonMasteryRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.poison_mastery";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.Target != null && hit.Target.Statuses.Has(StatusIds.Poison))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class OffbalancePunishRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.offbalance_punish";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.Target != null && hit.Target.Statuses.Has(StatusIds.OffBalance))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class FrozenFeastRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.frozen_feast";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, player) && evt.Unit.Faction != player.Faction
                    && evt.Unit.Statuses.Has(StatusIds.Freeze))
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class StatusOverflowRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.status_overflow";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "statusDamageBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.StatusDamageDealt, ModifierKind.Multiply, 1f + context.Value("statusDamageBonus"));
        }
    }

    public sealed class DeepFreezeRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.deep_freeze";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "freezeDurationBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.FreezeDurationDealt, ModifierKind.Multiply, 1f + context.Value("freezeDurationBonus"));
        }
    }

    public sealed class IronHideRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.iron_hide";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
        }
    }

    public sealed class ThornShellRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.thorn_shell";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (!ReferenceEquals(result.Hit.Target, player) || result.Outcome != HitOutcome.Damaged
                    || !(result.HealthLost > 0f))
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Owner, BaseDamage = damage, Visual = EffectVisuals.Shockwave,
                });
            });
        }
    }

    public sealed class VitalRootRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.vital_root";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "maxHealth");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, context.Value("maxHealth"));
        }
    }

    public sealed class ScabMossRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.scab_moss";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<RoomClearedEvent>(evt => player.Heal(heal));
        }
    }

    public sealed class DodgeWardRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.dodge_ward";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
            ItemValues.RequirePositive(def, issues, "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier ward = context.Effects.AddTimedModifier(player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (ReferenceEquals(evt.Unit, player) && evt.Completed)
                {
                    ward.Start(duration);
                }
            });
        }
    }

    public sealed class ParryMendRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.parry_mend";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<ParrySucceededEvent>(evt =>
            {
                if (ReferenceEquals(evt.Defender, player))
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class GuardPlateRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.guard_plate";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "blockBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.BlockDamageReduction, ModifierKind.Add, context.Value("blockBonus"));
        }
    }

    public sealed class LastBreathRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.last_breath";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "threshold", "damageReduction");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float threshold = context.Value("threshold");
            float reduction = context.Value("damageReduction");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Target || !ReferenceEquals(evt.Context.Target, player))
                {
                    return;
                }

                if (player.Health <= player.MaxHealth * threshold)
                {
                    evt.Context.Amount *= 1f - reduction;
                }
            });
        }
    }

    public sealed class KillHealRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.kill_heal";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, player) && evt.Unit.Faction != player.Faction)
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class KillBlastRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.kill_blast";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, player) || evt.Unit.Faction == player.Faction)
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = evt.Unit,
                    BaseDamage = damage, Visual = EffectVisuals.Shockwave,
                });
            });
        }
    }

    public sealed class KillCritRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.kill_crit";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "critBonus");
            ItemValues.RequirePositive(def, issues, "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier focus = context.Effects.AddTimedModifier(player.Stats, StatIds.CritChance, ModifierKind.Add, context.Value("critBonus"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, player) && evt.Unit.Faction != player.Faction)
                {
                    focus.Start(duration);
                }
            });
        }
    }

    public sealed class KillWardRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.kill_ward";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
            ItemValues.RequirePositive(def, issues, "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier ward = context.Effects.AddTimedModifier(player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, player) && evt.Unit.Faction != player.Faction)
                {
                    ward.Start(duration);
                }
            });
        }
    }

    public sealed class KillRegenRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.kill_regen";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "healFraction");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float fraction = context.Value("healFraction");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, player) && evt.Unit.Faction != player.Faction)
                {
                    player.Heal(player.MaxHealth * fraction);
                }
            });
        }
    }

    public sealed class FeatherBootsRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.feather_boots";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "speedBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("speedBonus"));
        }
    }

    public sealed class LightStepRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.light_step";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "recoveryReduction");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DodgeRecovery, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }
    }

    public sealed class DodgeHasteRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.dodge_haste";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "speedBonus", "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier haste = context.Effects.AddTimedModifier(player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("speedBonus"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (ReferenceEquals(evt.Unit, player) && evt.Completed)
                {
                    haste.Start(duration);
                }
            });
        }
    }

    public sealed class EvadeBlastRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.evade_blast";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            context.Effects.Subscribe<AttackEvadedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, player) || evt.Hit.Attacker == null || evt.Hit.Attacker.Faction == player.Faction)
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = evt.Hit.Attacker,
                    BaseDamage = damage, Visual = EffectVisuals.Shockwave,
                });
            });
        }
    }

    public sealed class DodgeCritRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.dodge_crit";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "critBonus");
            ItemValues.RequirePositive(def, issues, "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            TimedModifier focus = context.Effects.AddTimedModifier(player.Stats, StatIds.CritChance, ModifierKind.Add, context.Value("critBonus"));
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (ReferenceEquals(evt.Unit, player) && evt.Completed)
                {
                    focus.Start(duration);
                }
            });
        }
    }

    public sealed class DodgeHealRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.dodge_heal";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (ReferenceEquals(evt.Unit, player) && evt.Completed)
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class KeenEyeRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.keen_eye";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "critBonus");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.CritChance, ModifierKind.Add, context.Value("critBonus"));
        }
    }

    public sealed class CruelEdgeRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.cruel_edge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "critMultiplier");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.CritMultiplier, ModifierKind.Multiply, 1f + context.Value("critMultiplier"));
        }
    }

    public sealed class CritMendRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.crit_mend";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float heal = context.Value("heal");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (result.IsCrit && ReferenceEquals(result.Hit.Attacker, player) && result.HealthLost > 0f)
                {
                    player.Heal(heal);
                }
            });
        }
    }

    public sealed class CritEmberRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.crit_ember";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (result.IsCrit && ReferenceEquals(result.Hit.Attacker, player) && result.Hit.Target != null)
                {
                    result.Hit.Target.Statuses.Apply(StatusIds.Burn, stacks, player);
                }
            });
        }
    }

    public sealed class CritOffbalanceRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.crit_offbalance";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (result.IsCrit && ReferenceEquals(result.Hit.Attacker, player) && result.Hit.Target != null)
                {
                    result.Hit.Target.Statuses.Apply(StatusIds.OffBalance, stacks, player);
                }
            });
        }
    }

    public sealed class CritBlastRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.crit_blast";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damageScale");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            float scale = context.Value("damageScale");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (!result.IsCrit || !ReferenceEquals(result.Hit.Attacker, player) || result.Hit.Target == null)
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit, AnchorUnit = result.Hit.Target,
                    BaseDamage = result.Damage * scale, Visual = EffectVisuals.Shockwave,
                });
            });
        }
    }

    public sealed class WeaponSkillPowerRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.weapon_skill_power";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.Action == AttackAction.WeaponSkill)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class SpecialPowerRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.special_power";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.Action == AttackAction.Special)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class NormalPowerRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.normal_power";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player)
                    && hit.Action == AttackAction.Normal)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    public sealed class WeaponSkillFlowRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.weapon_skill_flow";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "cooldownReduction");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.WeaponSkillCooldown, ModifierKind.Multiply, 1f - context.Value("cooldownReduction"));
        }
    }

    public sealed class SkillFlowRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.skill_flow";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "cooldownReduction");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.ActiveSkillCooldown, ModifierKind.Multiply, 1f - context.Value("cooldownReduction"));
        }
    }
}
