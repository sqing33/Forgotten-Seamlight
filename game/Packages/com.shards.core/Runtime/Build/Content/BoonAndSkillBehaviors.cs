using System;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>加成行为类的基类。</summary>
    public abstract class BoonBehavior : IBoonBehavior
    {
        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            var boon = def as BoonDef;
            if (boon == null || boon.Levels == null)
            {
                return;
            }

            string[] keys = RequiredValues;
            for (int k = 0; k < keys.Length; k++)
            {
                for (int level = 1; level <= boon.MaxLevel; level++)
                {
                    if (boon.Levels[level - 1] == null)
                    {
                        continue;
                    }

                    if (!boon.HasLevelValue(level, keys[k]))
                    {
                        issues.Invalid("levels[" + (level - 1) + "]." + keys[k], "行为 " + def.Behavior + " 需要这个数值字段(写在各等级里,或写在 values 里)");
                    }
                    else
                    {
                        issues.RequirePositive("levels[" + (level - 1) + "]." + keys[k], boon.GetLevelValue(level, keys[k]));
                    }
                }
            }
        }

        /// <summary>每一级都必须有(且大于 0)的数值字段。</summary>
        protected abstract string[] RequiredValues { get; }

        public abstract void Apply(BoonContext context);
    }

    /// <summary>
    /// 剑气:近战武器普攻的终结段向瞄准方向发出一道可飞行的斩击,穿过并伤害路径上的敌人。
    /// 对携带的每一把近战武器都生效。数值:waveDamageScale(相对武器基础伤害)、waveRange、waveSpeed、waveRadius。
    /// </summary>
    public sealed class SwordWaveBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.sword_wave";

        protected override string[] RequiredValues
        {
            get { return new[] { "waveDamageScale", "waveRange", "waveSpeed", "waveRadius" }; }
        }

        public override void Apply(BoonContext context)
        {
            float damageScale = context.Value("waveDamageScale");
            float range = context.Value("waveRange");
            float speed = context.Value("waveSpeed");
            float radius = context.Value("waveRadius");

            // 终结段进入生效窗口时发出斩击。
            context.Effects.Subscribe<AttackPhaseChangedEvent>(evt =>
            {
                if (evt.Current != AttackPhase.Active)
                {
                    return;
                }

                WeaponInstance weapon = context.Build.Weapons.FindByRunner(evt.Attack);
                if (weapon == null || weapon.Category != WeaponCategory.Melee || weapon.Combo == null
                    || !ReferenceEquals(evt.Attack, weapon.Combo.Runner) || !weapon.Combo.IsFinisher)
                {
                    return;
                }

                ProjectileState wave = weapon.CreateProjectile(context.Combat.NextAttackId(), damageScale, AttackAction.Normal);
                wave.Kind = AttackKind.Melee;
                wave.IsDerived = true;
                var spec = new ProjectileSpec
                {
                    Visual = EffectVisuals.SwordWave,
                    Speed = speed,
                    Range = range,
                    Radius = radius,
                    Pierce = ProjectileSpec.PierceAll,
                };
                context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, new[] { wave })
                {
                    Anchor = EffectAnchor.Owner,
                });
            });
        }
    }

    /// <summary>
    /// 附魔:武器攻击命中时有几率施加对应元素的状态,近战和远程武器都生效;表现层据此更换攻击轨迹的外观。
    /// 数值:chance;stacks 可选,不填为 1 层。
    /// </summary>
    public sealed class EnchantBoonBehavior : BoonBehavior
    {
        public const string FireBehaviorId = "boon.enchant.fire";
        public const string FrostBehaviorId = "boon.enchant.frost";

        private readonly string _element;
        private readonly string _statusId;

        public EnchantBoonBehavior(string element, string statusId)
        {
            _element = element;
            _statusId = statusId;
        }

        protected override string[] RequiredValues
        {
            get { return new[] { "chance" }; }
        }

        public override void Apply(BoonContext context)
        {
            int stacks = context.Def.HasLevelValue(context.Level, "stacks") ? ItemValues.Count(context.Value("stacks")) : 1;
            context.Effects.AddEnchant(context.Player.Enchants, _element, _statusId, Math.Max(1, stacks), context.Value("chance"));
        }
    }

    /// <summary>
    /// 普攻伤害:普攻造成的伤害提高,包括普攻派生出的斩击和子弹。
    /// 数值:damageBonus。
    /// </summary>
    public sealed class NormalDamageBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.normal_damage";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Attacker, player) && hit.Action == AttackAction.Normal
                    && (hit.Kind == AttackKind.Melee || hit.Kind == AttackKind.Ranged))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>
    /// 专属动作强化:格挡时正面伤害的减免比例提高(加算);瞄准状态下打出的攻击命中弱点时伤害再提高。
    /// 数值:blockBonus、aimWeakPointBonus。
    /// </summary>
    public sealed class SpecialMasteryBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.special_mastery";

        protected override string[] RequiredValues
        {
            get { return new[] { "blockBonus", "aimWeakPointBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            CombatUnit player = context.Player;
            float aimBonus = context.Value("aimWeakPointBonus");
            context.Effects.AddModifier(player.Stats, StatIds.BlockDamageReduction, ModifierKind.Add, context.Value("blockBonus"));
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Target && ReferenceEquals(hit.Attacker, player) && hit.IsAimed && hit.HitWeakPoint)
                {
                    evt.Context.Amount *= 1f + aimBonus;
                }
            });
        }
    }

    /// <summary>
    /// 冷却类加成:把角色的某一个"冷却时长倍率"属性按比例缩短(武器技能、主动技能)。
    /// 数值:cooldownReduction。
    /// </summary>
    public sealed class CooldownBoonBehavior : BoonBehavior
    {
        public const string WeaponSkillBehaviorId = "boon.cooldown.weaponSkill";
        public const string ActiveSkillBehaviorId = "boon.cooldown.activeSkill";

        private readonly string _stat;

        public CooldownBoonBehavior(string stat)
        {
            _stat = stat;
        }

        protected override string[] RequiredValues
        {
            get { return new[] { "cooldownReduction" }; }
        }

        public override void Apply(BoonContext context)
        {
            float reduction = Math.Max(0f, Math.Min(1f, context.Value("cooldownReduction")));
            context.Effects.AddModifier(context.Player.Stats, _stat, ModifierKind.Multiply, 1f - reduction);
        }
    }

    /// <summary>
    /// 闪避后摇缩短:把角色的"闪避后摇时长倍率"按比例缩短。闪避没有冷却,动作一结束就能再闪,
    /// 所以后摇越短,连续闪避的间隔越短、闪避之后越早能出招。
    /// 数值:recoveryReduction。
    /// </summary>
    public sealed class DodgeRecoveryBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.dodge_recovery";

        protected override string[] RequiredValues
        {
            get { return new[] { "recoveryReduction" }; }
        }

        public override void Apply(BoonContext context)
        {
            float reduction = Math.Max(0f, Math.Min(1f, context.Value("recoveryReduction")));
            context.Effects.AddModifier(context.Player.Stats, StatIds.DodgeRecovery, ModifierKind.Multiply, 1f - reduction);
        }
    }

    /// <summary>
    /// 生命上限:生命上限提高;获得或升级时立即恢复这次新增的那部分生命。
    /// 数值:maxHealthBonus。
    /// </summary>
    public sealed class MaxHealthBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.max_health";

        protected override string[] RequiredValues
        {
            get { return new[] { "maxHealthBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("maxHealthBonus");
            float gained = bonus - context.ValueAt(context.PreviousLevel, "maxHealthBonus");
            context.Effects.AddModifier(context.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, bonus);
            float healed = context.Player.Heal(gained);
            if (healed > 0f)
            {
                context.Bus.Publish(new UnitHealedEvent(context.Player, healed, context.Def));
            }
        }
    }

    /// <summary>主动技能行为类的基类。</summary>
    public abstract class SkillBehavior : ISkillBehavior
    {
        public virtual void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        public abstract void Use(SkillContext context);
    }

    /// <summary>
    /// 震荡:以自身为中心的冲击波,对范围内的敌人造成伤害、硬直并击退。
    /// 数值:radius、damage、stagger、knockback。
    /// </summary>
    public sealed class ShockwaveSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.shockwave";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage", "stagger", "knockback");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new AreaEffectRequest(context.Player, context.Value("radius"))
            {
                Anchor = EffectAnchor.Owner,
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

    /// <summary>
    /// 飞刃:沿当前瞄准方向掷出一把刃,飞到最远处后返回;去程和回程各对路径上的敌人造成一次伤害。
    /// 数值:damage、range、bladeSpeed、bladeRadius。
    /// </summary>
    public sealed class FlyingBladeSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.flying_blade";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damage", "range", "bladeSpeed", "bladeRadius");
        }

        public override void Use(SkillContext context)
        {
            var blade = new ProjectileState(context.Player, context.Combat.NextAttackId())
            {
                BaseDamage = context.Value("damage"),
                Kind = AttackKind.Skill,
                Action = AttackAction.ActiveSkill,
            };
            var spec = new ProjectileSpec
            {
                Visual = EffectVisuals.FlyingBlade,
                Speed = context.Value("bladeSpeed"),
                Range = context.Value("range"),
                Radius = context.Value("bladeRadius"),
                Pierce = ProjectileSpec.PierceAll,
                Motion = ProjectileMotion.Returning,
            };
            context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, new[] { blade })
            {
                Anchor = EffectAnchor.Owner,
            });
        }
    }

    /// <summary>护身:独立的限时无敌来源,不触发闪避效果。</summary>
    public sealed class WardSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.ward";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "duration");
        }

        public override void Use(SkillContext context)
        {
            context.Player.Invincibility.Add(BehaviorId, context.Value("duration"));
        }
    }

    /// <summary>疾步:由游戏层按施放者当前的水平瞄准方向执行一次受碰撞约束的位移。</summary>
    public sealed class DashRequest
    {
        public DashRequest(CombatUnit owner, float distance)
        {
            Owner = owner;
            Distance = distance;
        }

        public CombatUnit Owner { get; }
        public float Distance { get; }
    }

    public sealed class DashSkillBehavior : SkillBehavior
    {
        public const string BehaviorId = "skill.dash";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "distance");
        }

        public override void Use(SkillContext context)
        {
            context.Bus.Publish(new DashRequest(context.Player, context.Value("distance")));
        }
    }

    /// <summary>加成与主动技能行为的注册。</summary>
    public static class BoonAndSkillBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IBoonBehavior>(SwordWaveBoonBehavior.BehaviorId, () => new SwordWaveBoonBehavior());
            registry.Register<IBoonBehavior>(EnchantBoonBehavior.FireBehaviorId, () => new EnchantBoonBehavior(Elements.Fire, StatusIds.Burn));
            registry.Register<IBoonBehavior>(EnchantBoonBehavior.FrostBehaviorId, () => new EnchantBoonBehavior(Elements.Frost, StatusIds.Freeze));
            registry.Register<IBoonBehavior>(NormalDamageBoonBehavior.BehaviorId, () => new NormalDamageBoonBehavior());
            registry.Register<IBoonBehavior>(SpecialMasteryBoonBehavior.BehaviorId, () => new SpecialMasteryBoonBehavior());
            registry.Register<IBoonBehavior>(CooldownBoonBehavior.WeaponSkillBehaviorId, () => new CooldownBoonBehavior(StatIds.WeaponSkillCooldown));
            registry.Register<IBoonBehavior>(DodgeRecoveryBoonBehavior.BehaviorId, () => new DodgeRecoveryBoonBehavior());
            registry.Register<IBoonBehavior>(CooldownBoonBehavior.ActiveSkillBehaviorId, () => new CooldownBoonBehavior(StatIds.ActiveSkillCooldown));
            registry.Register<IBoonBehavior>(MaxHealthBoonBehavior.BehaviorId, () => new MaxHealthBoonBehavior());

            registry.Register<ISkillBehavior>(ShockwaveSkillBehavior.BehaviorId, () => new ShockwaveSkillBehavior());
            registry.Register<ISkillBehavior>(FlyingBladeSkillBehavior.BehaviorId, () => new FlyingBladeSkillBehavior());
            registry.Register<ISkillBehavior>(WardSkillBehavior.BehaviorId, () => new WardSkillBehavior());
            registry.Register<ISkillBehavior>(DashSkillBehavior.BehaviorId, () => new DashSkillBehavior());
        }
    }
}
