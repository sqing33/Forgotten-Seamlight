using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// WP-09d 主动技能扩池 4 → 15：新增 11 个主动技能的行为类。
    /// 只注册本包的 11 条；另 4 条(震荡、飞刃、护身、疾步)的实现在 BoonAndSkillBehaviors.cs。
    /// </summary>
    public sealed class FlameWaveSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.flame_wave";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
            ItemValues.RequireCount(def, issues, "burnStacks");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new PointAreaRequest(context.Player, context.Value("radius"))
            {
                Visual = EffectVisuals.FireBurst,
                BaseDamage = context.Value("damage"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
                CanCrit = true,
                Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Burn, ItemValues.Count(context.Value("burnStacks"))) },
            });
        }
    }

    /// <summary>霜环：以自身为中心的范围寒爆，造成伤害与硬直并附加冰冻。</summary>
    public sealed class FrostNovaSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.frost_nova";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage", "stagger");
            ItemValues.RequireCount(def, issues, "freezeStacks");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new AreaEffectRequest(context.Player, context.Value("radius"))
            {
                Anchor = EffectAnchor.Owner,
                Visual = EffectVisuals.FrostBurst,
                BaseDamage = context.Value("damage"),
                Stagger = context.Value("stagger"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
                CanCrit = true,
                Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Freeze, ItemValues.Count(context.Value("freezeStacks"))) },
            });
        }
    }

    /// <summary>落雷：在瞄准处降下一道雷，范围伤害并附加感电。</summary>
    public sealed class ThunderboltSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.thunderbolt";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
            ItemValues.RequireCount(def, issues, "shockStacks");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new PointAreaRequest(context.Player, context.Value("radius"))
            {
                Visual = EffectVisuals.Shockwave,
                BaseDamage = context.Value("damage"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
                CanCrit = true,
                Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Shock, ItemValues.Count(context.Value("shockStacks"))) },
            });
        }
    }

    /// <summary>毒雾：在瞄准处布下毒雾，造成少量伤害并附加中毒。</summary>
    public sealed class VenomCloudSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.venom_cloud";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
            ItemValues.RequireCount(def, issues, "poisonStacks");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new PointAreaRequest(context.Player, context.Value("radius"))
            {
                Visual = EffectVisuals.Shockwave,
                BaseDamage = context.Value("damage"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
                CanCrit = false,
                Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Poison, ItemValues.Count(context.Value("poisonStacks"))) },
            });
        }
    }

    /// <summary>奥术球：一颗会追踪的投射物，命中后继续穿透。</summary>
    public sealed class ArcaneOrbSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.arcane_orb";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damage", "range", "speed", "radius", "homingTurnRate");
            ItemValues.RequireCount(def, issues, "pierce");
        }

        public override void Use(SkillContext context)
        {
            var orb = new ProjectileState(context.Player, context.Combat.NextAttackId())
            {
                BaseDamage = context.Value("damage"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
            };
            var spec = new ProjectileSpec
            {
                Visual = EffectVisuals.ArcaneShard,
                Speed = context.Value("speed"),
                Range = context.Value("range"),
                Radius = context.Value("radius"),
                Pierce = ItemValues.Count(context.Value("pierce")),
                HomingTurnRate = context.Value("homingTurnRate"),
            };
            context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, new[] { orb })
            {
                Anchor = EffectAnchor.Owner,
            });
        }
    }

    /// <summary>刃雨：朝瞄准方向扇形掷出多把飞刃。</summary>
    public sealed class BladeFanSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.blade_fan";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damage", "fanAngle", "speed", "range", "radius");
            ItemValues.RequireCount(def, issues, "count");
        }

        public override void Use(SkillContext context)
        {
            int count = ItemValues.Count(context.Value("count"));
            var blades = new ProjectileState[count];
            for (int i = 0; i < count; i++)
            {
                blades[i] = new ProjectileState(context.Player, context.Combat.NextAttackId())
                {
                    BaseDamage = context.Value("damage"),
                    Kind = AttackKind.Skill,
                    Action = AttackAction.ActiveSkill,
                };
            }

            var spec = new ProjectileSpec
            {
                Visual = EffectVisuals.FlyingBlade,
                Speed = context.Value("speed"),
                Range = context.Value("range"),
                Radius = context.Value("radius"),
                Pierce = 0,
            };
            context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, blades)
            {
                Anchor = EffectAnchor.Owner,
                FanAngle = context.Value("fanAngle"),
            });
        }
    }

    /// <summary>掠影：朝瞄准方向突进一段距离，并强化下一击。</summary>
    public sealed class BlinkStepSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.blink_step";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "distance", "nextAttackMultiplier", "nextAttackDuration");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new DashRequest(context.Player, context.Value("distance")));
            context.Player.NextAttackBonus.Grant(context.Value("nextAttackMultiplier"), context.Value("nextAttackDuration"));
        }
    }

    /// <summary>蓄势：消耗一次冷却，强化下一击。</summary>
    public sealed class PowerChargeSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.power_charge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "nextAttackMultiplier", "nextAttackDuration");
        }

        public override void Use(SkillContext context)
        {
            context.Player.NextAttackBonus.Grant(context.Value("nextAttackMultiplier"), context.Value("nextAttackDuration"));
        }
    }

    /// <summary>回春：立即恢复少量生命。</summary>
    public sealed class MendSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.mend";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Use(SkillContext context)
        {
            float healed = context.Player.Heal(context.Value("heal"));
            if (healed > 0f)
            {
                context.Bus.Publish(new UnitHealedEvent(context.Player, healed, context.Def));
            }
        }
    }

    /// <summary>战备：立即重置所有携带武器的武器技能冷却。</summary>
    public sealed class WeaponSurgeSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.weapon_surge";

        public override void Use(SkillContext context)
        {
            List<WeaponInstance> carried = context.Build.Weapons.GetCarried();
            for (int i = 0; i < carried.Count; i++)
            {
                carried[i].SkillCooldown.Reset();
            }
        }
    }

    /// <summary>地裂：在瞄准处震击，造成伤害、硬直并击退。</summary>
    public sealed class EarthshakerSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.earthshaker";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage", "stagger", "knockback");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new PointAreaRequest(context.Player, context.Value("radius"))
            {
                Visual = EffectVisuals.Shockwave,
                BaseDamage = context.Value("damage"),
                Stagger = context.Value("stagger"),
                Knockback = context.Value("knockback"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
                CanCrit = true,
            });
        }
    }

    /// <summary>WP-09d 主动技能扩池的 11 个行为注册(只登记本包的条目)。</summary>
    public static class SkillExpansionBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<ISkillBehavior>(FlameWaveSkillBehavior.BehaviorId, () => new FlameWaveSkillBehavior());
            registry.Register<ISkillBehavior>(FrostNovaSkillBehavior.BehaviorId, () => new FrostNovaSkillBehavior());
            registry.Register<ISkillBehavior>(ThunderboltSkillBehavior.BehaviorId, () => new ThunderboltSkillBehavior());
            registry.Register<ISkillBehavior>(VenomCloudSkillBehavior.BehaviorId, () => new VenomCloudSkillBehavior());
            registry.Register<ISkillBehavior>(ArcaneOrbSkillBehavior.BehaviorId, () => new ArcaneOrbSkillBehavior());
            registry.Register<ISkillBehavior>(BladeFanSkillBehavior.BehaviorId, () => new BladeFanSkillBehavior());
            registry.Register<ISkillBehavior>(BlinkStepSkillBehavior.BehaviorId, () => new BlinkStepSkillBehavior());
            registry.Register<ISkillBehavior>(PowerChargeSkillBehavior.BehaviorId, () => new PowerChargeSkillBehavior());
            registry.Register<ISkillBehavior>(MendSkillBehavior.BehaviorId, () => new MendSkillBehavior());
            registry.Register<ISkillBehavior>(WeaponSurgeSkillBehavior.BehaviorId, () => new WeaponSurgeSkillBehavior());
            registry.Register<ISkillBehavior>(EarthshakerSkillBehavior.BehaviorId, () => new EarthshakerSkillBehavior());
        }
    }
}
