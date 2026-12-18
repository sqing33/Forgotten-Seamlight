using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>行为类检查自己所用数值字段的小工具。</summary>
    public static class ItemValues
    {
        /// <summary>要求定义里有这些数值字段,且都大于 0。</summary>
        public static void RequirePositive(ContentDef def, ContentIssueReporter issues, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!def.HasValue(keys[i]))
                {
                    issues.Invalid("values." + keys[i], "行为 " + def.Behavior + " 需要这个数值字段");
                    continue;
                }

                issues.RequirePositive("values." + keys[i], def.GetValue(keys[i]));
            }
        }

        /// <summary>要求定义里有这些数值字段,且都在 0 到 1 之间(不含两端):用于"缩短百分之几"这类比例。</summary>
        public static void RequireFraction(ContentDef def, ContentIssueReporter issues, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!def.HasValue(keys[i]))
                {
                    issues.Invalid("values." + keys[i], "行为 " + def.Behavior + " 需要这个数值字段");
                    continue;
                }

                float value = def.GetValue(keys[i]);
                if (!(value > 0f && value < 1f))
                {
                    issues.Invalid("values." + keys[i], "必须在 0 到 1 之间(不含两端)");
                }
            }
        }

        /// <summary>要求定义里有这些数值字段,且都是不小于 1 的整数:用于个数、层数。</summary>
        public static void RequireCount(ContentDef def, ContentIssueReporter issues, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!def.HasValue(keys[i]))
                {
                    issues.Invalid("values." + keys[i], "行为 " + def.Behavior + " 需要这个数值字段");
                    continue;
                }

                float value = def.GetValue(keys[i]);
                if (value < 1f || value != (float)Math.Round(value))
                {
                    issues.Invalid("values." + keys[i], "必须是不小于 1 的整数");
                }
            }
        }

        /// <summary>把一个数值字段读成整数(个数、层数)。</summary>
        public static int Count(float value)
        {
            return Math.Max(0, (int)Math.Round(value));
        }

        /// <summary>给一次命中加上"命中时附带施加的状态"。</summary>
        public static void AddOnHitStatus(HitRequest hit, string statusId, int stacks)
        {
            if (hit.OnHitStatuses == null)
            {
                hit.OnHitStatuses = new List<StatusApplication>();
            }

            hit.OnHitStatuses.Add(new StatusApplication(statusId, stacks));
        }

        /// <summary>给一发投射物加上"命中时附带施加的状态"。</summary>
        public static void AddOnHitStatus(ProjectileState projectile, string statusId, int stacks)
        {
            if (projectile.OnHitStatuses == null)
            {
                projectile.OnHitStatuses = new List<StatusApplication>();
            }

            projectile.OnHitStatuses.Add(new StatusApplication(statusId, stacks));
        }
    }

    /// <summary>请求事件里用到的表现标识。游戏层按它们选用外观,缺失时用占位表现。</summary>
    public static class EffectVisuals
    {
        /// <summary>分裂模组的小斩击。</summary>
        public const string SmallSlash = "slash_small";

        /// <summary>分裂模组的小弹。</summary>
        public const string Shard = "bullet_shard";

        /// <summary>剑气。</summary>
        public const string SwordWave = "slash_wave";

        /// <summary>飞刃。</summary>
        public const string FlyingBlade = "flying_blade";

        /// <summary>冲击波。</summary>
        public const string Shockwave = "shockwave";

        /// <summary>火焰爆炸。</summary>
        public const string FireBurst = "burst_fire";

        /// <summary>冰霜扩散。</summary>
        public const string FrostBurst = "burst_frost";

        /// <summary>施法分裂的小法球。</summary>
        public const string ArcaneShard = "arcane_shard";
    }

    /// <summary>
    /// 分裂。近战:每次普攻挥砍额外发出几道较小的斩击;远程:普攻子弹命中后从命中处分裂出小弹。
    /// 数值:slashCount、slashDamageScale、slashFanAngle、slashSpeed、slashRange、slashRadius;
    /// shardCount、shardDamageScale、shardFanAngle、shardSpeed、shardRange、shardRadius。
    /// </summary>
    public sealed class SplitModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.split";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "slashCount", "shardCount");
            ItemValues.RequireFraction(def, issues, "slashDamageScale", "shardDamageScale");
            ItemValues.RequirePositive(def, issues, "slashFanAngle", "slashSpeed", "slashRange", "slashRadius", "shardFanAngle", "shardSpeed", "shardRange", "shardRadius");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int count = ItemValues.Count(context.Value("slashCount"));
            float damageScale = context.Value("slashDamageScale");
            float fanAngle = context.Value("slashFanAngle");
            float speed = context.Value("slashSpeed");
            float range = context.Value("slashRange");
            float radius = context.Value("slashRadius");

            // 普攻的每一段进入生效窗口时,额外发出小斩击。
            context.Effects.Subscribe<AttackPhaseChangedEvent>(evt =>
            {
                if (evt.Current != AttackPhase.Active || weapon.Combo == null || !ReferenceEquals(evt.Attack, weapon.Combo.Runner))
                {
                    return;
                }

                var slashes = new ProjectileState[count];
                for (int i = 0; i < count; i++)
                {
                    ProjectileState slash = weapon.CreateProjectile(context.Combat.NextAttackId(), evt.Attack.Def.DamageScale * damageScale, AttackAction.Normal);
                    slash.Kind = AttackKind.Melee;
                    slash.IsDerived = true;
                    slashes[i] = slash;
                }

                var spec = new ProjectileSpec { Visual = EffectVisuals.SmallSlash, Speed = speed, Range = range, Radius = radius };
                context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, slashes)
                {
                    Anchor = EffectAnchor.Owner,
                    FanAngle = fanAngle,
                });
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int count = ItemValues.Count(context.Value("shardCount"));
            float damageScale = context.Value("shardDamageScale");
            float fanAngle = context.Value("shardFanAngle");
            float speed = context.Value("shardSpeed");
            float range = context.Value("shardRange");
            float radius = context.Value("shardRadius");

            // 这把枪的普攻子弹命中敌人后,从命中处分裂出小弹。分裂出的小弹不再分裂。
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                ProjectileState source = hit.Projectile;
                if (!ReferenceEquals(hit.Weapon, weapon) || source == null || source.IsDerived || source.IsReflected
                    || hit.Action != AttackAction.Normal || evt.Result.Outcome != HitOutcome.Damaged)
                {
                    return;
                }

                var shards = new ProjectileState[count];
                for (int i = 0; i < count; i++)
                {
                    shards[i] = new ProjectileState(context.Player, context.Combat.NextAttackId())
                    {
                        BaseDamage = source.BaseDamage * damageScale,
                        Action = AttackAction.Normal,
                        AttackerStats = weapon.Stats,
                        Weapon = weapon,
                        IsAimed = source.IsAimed,
                        MagazineSpentFraction = source.MagazineSpentFraction,
                        IsDerived = true,
                    };
                }

                var spec = new ProjectileSpec
                {
                    Visual = EffectVisuals.Shard,
                    Speed = speed,
                    Range = range,
                    Radius = radius,
                    Pierce = ItemValues.Count(weapon.Stats.Get(BuildStatIds.ProjectilePierce)),
                };
                context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, shards)
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = hit.Target,
                    IgnoreUnit = hit.Target,
                    AlongProjectile = source,
                    FanAngle = fanAngle,
                });
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int count = ItemValues.Count(context.Value("shardCount"));
            float damageScale = context.Value("shardDamageScale");
            float fanAngle = context.Value("shardFanAngle");
            float speed = context.Value("shardSpeed");
            float range = context.Value("shardRange");
            float radius = context.Value("shardRadius");

            // 施法普攻发出一发法术后,额外向前方扇形发出一批小法球;派生出的法球不再分裂。
            context.Effects.Subscribe<SpawnProjectileRequest>(
                request =>
                {
                    if (!ReferenceEquals(request.Weapon, weapon) || request.Action != AttackAction.Normal || request.IsDerived)
                    {
                        return;
                    }

                    var shards = new ProjectileState[count];
                    for (int i = 0; i < count; i++)
                    {
                        ProjectileState shard = weapon.CreateProjectile(context.Combat.NextAttackId(), damageScale, AttackAction.Normal);
                        shard.Kind = AttackKind.Ranged;
                        shard.IsDerived = true;
                        shards[i] = shard;
                    }

                    var spec = new ProjectileSpec { Visual = EffectVisuals.ArcaneShard, Speed = speed, Range = range, Radius = radius };
                    context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, shards)
                    {
                        Anchor = EffectAnchor.Owner,
                        FanAngle = fanAngle,
                    });
                },
                BuildPriorities.ModifyRequest);
        }
    }

    /// <summary>
    /// 穿透。近战:判定范围增大;远程:这把枪发出的投射物多穿透几个敌人。
    /// 数值:meleeRangeBonus、pierceBonus。
    /// </summary>
    public sealed class PierceModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.pierce";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "meleeRangeBonus", "castingRangeBonus");
            ItemValues.RequireCount(def, issues, "pierceBonus");
        }

        protected override void InstallMelee(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.MeleeRange, ModifierKind.Multiply, 1f + context.Value("meleeRangeBonus"));
        }

        protected override void InstallRanged(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.ProjectilePierce, ModifierKind.Add, context.Value("pierceBonus"));
        }

        protected override void InstallCasting(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.SpellRange, ModifierKind.Multiply, 1f + context.Value("castingRangeBonus"));
        }
    }

    /// <summary>
    /// 灼芯。近战:连击终结段命中时施加燃烧;远程:每第 N 发普攻子弹命中时施加燃烧。
    /// 数值:everyNthShot。
    /// </summary>
    public sealed class EmberCoreModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.ember_core";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "everyNthShot");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.IsFinisher && hit.Kind == AttackKind.Melee)
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.Burn, 1);
                }
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int every = Math.Max(1, ItemValues.Count(context.Value("everyNthShot")));
            int shots = 0;

            // 在游戏层生成子弹之前数发数,给每第 N 发带上燃烧。
            context.Effects.Subscribe<SpawnProjectileRequest>(
                request =>
                {
                    if (!ReferenceEquals(request.Weapon, weapon) || request.Action != AttackAction.Normal || request.IsDerived)
                    {
                        return;
                    }

                    shots++;
                    if (shots % every != 0)
                    {
                        return;
                    }

                    for (int i = 0; i < request.Projectiles.Count; i++)
                    {
                        ItemValues.AddOnHitStatus(request.Projectiles[i], StatusIds.Burn, 1);
                    }
                },
                BuildPriorities.ModifyRequest);
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int every = Math.Max(1, ItemValues.Count(context.Value("everyNthShot")));
            int shots = 0;
            context.Effects.Subscribe<SpawnProjectileRequest>(
                request =>
                {
                    if (!ReferenceEquals(request.Weapon, weapon) || request.Action != AttackAction.Normal || request.IsDerived)
                    {
                        return;
                    }

                    shots++;
                    if (shots % every != 0)
                    {
                        return;
                    }

                    for (int i = 0; i < request.Projectiles.Count; i++)
                    {
                        ItemValues.AddOnHitStatus(request.Projectiles[i], StatusIds.Burn, 1);
                    }
                },
                BuildPriorities.ModifyRequest);
        }
    }

    /// <summary>
    /// 霜纹。近战:手持这把武器弹反成功时给攻击者附加冰冻;远程:瞄准状态下命中时附加冰冻。
    /// 数值:parryFreezeStacks、aimFreezeStacks。
    /// </summary>
    public sealed class FrostPatternModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.frost_pattern";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "parryFreezeStacks", "aimFreezeStacks", "castingFreezeStacks");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            CombatUnit player = context.Player;
            int stacks = ItemValues.Count(context.Value("parryFreezeStacks"));
            context.Effects.Subscribe<ParrySucceededEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Defender, player) || !weapon.IsHeld || evt.Attacker == null || evt.Attacker.IsDead)
                {
                    return;
                }

                evt.Attacker.Statuses.Apply(StatusIds.Freeze, stacks, player);
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("aimFreezeStacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.IsAimed && hit.Kind == AttackKind.Ranged)
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.Freeze, stacks);
                }
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("castingFreezeStacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal)
                {
                    ItemValues.AddOnHitStatus(hit, StatusIds.Freeze, stacks);
                }
            });
        }
    }

    /// <summary>
    /// 过载。近战按连击段增伤,远程按本匣已消耗的比例增伤。
    /// 数值:damagePerStage(每进一段提高的伤害比例)、damageAtEmpty(最后一发提高的伤害比例)。
    /// </summary>
    public sealed class OverloadModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.overload";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damagePerStage", "damageAtEmpty", "castingDamageBonus");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float perStage = context.Value("damagePerStage");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Weapon, weapon)
                    && hit.Kind == AttackKind.Melee && hit.Action == AttackAction.Normal && hit.Projectile == null)
                {
                    evt.Context.Amount *= 1f + perStage * hit.ComboStage;
                }
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float atEmpty = context.Value("damageAtEmpty");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged)
                {
                    evt.Context.Amount *= 1f + atEmpty * Math.Max(0f, Math.Min(1f, hit.MagazineSpentFraction));
                }
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + context.Value("castingDamageBonus"));
        }
    }

    /// <summary>
    /// 轻量。近战:这把武器所有攻击的收招缩短;远程:换弹加快。
    /// 数值:recoveryReduction、reloadRateBonus。
    /// </summary>
    public sealed class LightweightModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.lightweight";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "recoveryReduction");
            ItemValues.RequirePositive(def, issues, "reloadRateBonus");
        }

        protected override void InstallMelee(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.RecoveryTime, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }

        protected override void InstallRanged(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.ReloadRate, ModifierKind.Multiply, 1f + context.Value("reloadRateBonus"));
        }

        protected override void InstallCasting(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.RecoveryTime, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }
    }

    /// <summary>遗物行为类的基类。</summary>
    public abstract class RelicBehavior : IRelicBehavior
    {
        public virtual void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        public abstract void Activate(RelicContext context);
    }

    /// <summary>
    /// 余烬护符:击杀燃烧中的敌人时,在它所在的位置引发一次小爆炸。爆炸击杀的敌人如果也在燃烧,同样会引发爆炸。
    /// 数值:radius、damage。
    /// </summary>
    public sealed class EmberCharmRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.ember_charm";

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
                if (!ReferenceEquals(evt.Killer, player) || evt.Unit.Faction == player.Faction || !evt.Unit.Statuses.Has(StatusIds.Burn))
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = evt.Unit,
                    BaseDamage = damage,
                    Visual = EffectVisuals.FireBurst,
                });
            });
        }
    }

    /// <summary>
    /// 霜心:对带有冰冻层数(含冻结中)的敌人造成的直接伤害提高。
    /// 数值:damageBonus。
    /// </summary>
    public sealed class FrostHeartRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.frost_heart";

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
                    || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment)
                {
                    return;
                }

                if (hit.Target.Statuses.Has(StatusIds.Freeze))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>
    /// 顺风符:击杀敌人后短暂提高移动速度,再次击杀刷新持续时间。
    /// 数值:speedBonus、duration。
    /// </summary>
    public sealed class TailwindCharmRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.tailwind_charm";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "speedBonus", "duration");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            RelicDef def = context.Def;
            float duration = context.Value("duration");
            TimedModifier haste = context.Effects.AddTimedModifier(player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("speedBonus"));
            haste.Expired += () => context.Bus.Publish(new TimedBuffEndedEvent(player, def));
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, player) || evt.Unit.Faction == player.Faction)
                {
                    return;
                }

                haste.Start(duration);
                context.Bus.Publish(new TimedBuffStartedEvent(player, def, duration));
            });
        }
    }

    /// <summary>
    /// 针线包:清空房间时恢复少量生命。
    /// 数值:heal。
    /// </summary>
    public sealed class SewingKitRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.sewing_kit";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "heal");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            RelicDef def = context.Def;
            float heal = context.Value("heal");
            context.Effects.Subscribe<RoomClearedEvent>(evt =>
            {
                float healed = player.Heal(heal);
                if (healed > 0f)
                {
                    context.Bus.Publish(new UnitHealedEvent(player, healed, def));
                }
            });
        }
    }

    /// <summary>
    /// 反击徽记:弹反成功后"下一击加成"的幅度提高。
    /// 数值:parryBonusScale(加成幅度变为原来的多少倍)。
    /// </summary>
    public sealed class RiposteBadgeRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.riposte_badge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "parryBonusScale");
            if (def.HasValue("parryBonusScale") && def.GetValue("parryBonusScale") <= 1f)
            {
                issues.Invalid("values.parryBonusScale", "必须提高弹反后的加成(倍率大于 1)");
            }
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.ParryBonusScale, ModifierKind.Multiply, context.Value("parryBonusScale"));
        }
    }

    /// <summary>
    /// 凝霜披肩:受到伤害时,给附近的敌人各附加几层冰冻(持续伤害造成的掉血不触发)。
    /// 数值:radius、freezeStacks。
    /// </summary>
    public sealed class RimeCloakRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.rime_cloak";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius");
            ItemValues.RequireCount(def, issues, "freezeStacks");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float radius = context.Value("radius");
            int stacks = ItemValues.Count(context.Value("freezeStacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                HitResult result = evt.Result;
                if (!ReferenceEquals(result.Hit.Target, player) || result.Outcome != HitOutcome.Damaged
                    || !(result.HealthLost > 0f) || result.Hit.Kind == AttackKind.Status)
                {
                    return;
                }

                context.Bus.Publish(new AreaEffectRequest(player, radius)
                {
                    Anchor = EffectAnchor.Owner,
                    Visual = EffectVisuals.FrostBurst,
                    Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Freeze, stacks) },
                });
            });
        }
    }

    /// <summary>
    /// 背水:生命不高于生命上限的一定比例时,造成的直接伤害提高;高于这个比例时不生效。
    /// 数值:healthThreshold(生命占生命上限的比例)、damageBonus。
    /// </summary>
    public sealed class LastStandRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.last_stand";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "healthThreshold");
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        public override void Activate(RelicContext context)
        {
            CombatUnit player = context.Player;
            float threshold = context.Value("healthThreshold");
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(hit.Attacker, player)
                    || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment)
                {
                    return;
                }

                // 按命中那一刻的生命结算:阈值随生命上限变化,不随获得遗物的时刻变化。
                if (player.Health <= player.MaxHealth * threshold)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>
    /// 霜盾:角色受到的伤害按比例降低(对所有来源的伤害生效,包括状态的持续伤害)。
    /// 数值:damageReduction。
    /// </summary>
    public sealed class FrostShieldRelicBehavior : RelicBehavior
    {
        public const string BehaviorId = "relic.frost_shield";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        public override void Activate(RelicContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
        }
    }

    /// <summary>共鸣行为类的基类。</summary>
    public abstract class ResonanceBehavior : IResonanceBehavior
    {
        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            var tag = def as TagDef;
            if (tag == null || tag.Resonances == null)
            {
                return;
            }

            string[] keys = RequiredValues;
            for (int t = 0; t < tag.Resonances.Count; t++)
            {
                ResonanceTierDef tier = tag.Resonances[t];
                if (tier == null)
                {
                    continue;
                }

                for (int k = 0; k < keys.Length; k++)
                {
                    float value;
                    if (tier.Values == null || !tier.Values.TryGetValue(keys[k], out value))
                    {
                        issues.Invalid("resonances[" + t + "].values." + keys[k], "行为 " + def.Behavior + " 需要这个数值字段");
                    }
                    else
                    {
                        issues.RequirePositive("resonances[" + t + "].values." + keys[k], value);
                    }
                }
            }
        }

        /// <summary>每一档共鸣都必须有的数值字段。</summary>
        protected abstract string[] RequiredValues { get; }

        public abstract void Apply(ResonanceContext context);
    }

    /// <summary>
    /// 火焰共鸣:玩家施加的燃烧造成的伤害提高。
    /// 数值:burnDamageBonus。
    /// </summary>
    public sealed class FireResonanceBehavior : ResonanceBehavior
    {
        public const string BehaviorId = "resonance.fire";

        protected override string[] RequiredValues
        {
            get { return new[] { "burnDamageBonus" }; }
        }

        public override void Apply(ResonanceContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("burnDamageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage == DamageStage.Attacker && hit.Kind == AttackKind.Status && ReferenceEquals(hit.Attacker, player)
                    && string.Equals(hit.StatusId, StatusIds.Burn, StringComparison.Ordinal))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>
    /// 冰霜共鸣:玩家造成的冻结持续时间延长。
    /// 数值:freezeDurationBonus。
    /// </summary>
    public sealed class FrostResonanceBehavior : ResonanceBehavior
    {
        public const string BehaviorId = "resonance.frost";

        protected override string[] RequiredValues
        {
            get { return new[] { "freezeDurationBonus" }; }
        }

        public override void Apply(ResonanceContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.FreezeDurationDealt, ModifierKind.Multiply, 1f + context.Value("freezeDurationBonus"));
        }
    }

    /// <summary>
    /// 疾风共鸣:移动速度提高、闪避后摇缩短。
    /// 数值:moveSpeedBonus、dodgeRecoveryReduction。
    /// </summary>
    public sealed class WindResonanceBehavior : ResonanceBehavior
    {
        public const string BehaviorId = "resonance.wind";

        protected override string[] RequiredValues
        {
            get { return new[] { "moveSpeedBonus", "dodgeRecoveryReduction" }; }
        }

        public override void Apply(ResonanceContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("moveSpeedBonus"));
            context.Effects.AddModifier(context.Player.Stats, StatIds.DodgeRecovery, ModifierKind.Multiply, 1f - context.Value("dodgeRecoveryReduction"));
        }
    }

    /// <summary>物品带来的一个有时限的增益开始生效(或被刷新)。界面可以据此显示剩余时间。</summary>
    public sealed class TimedBuffStartedEvent
    {
        public TimedBuffStartedEvent(CombatUnit unit, ContentDef source, float duration)
        {
            Unit = unit;
            Source = source;
            Duration = duration;
        }

        public CombatUnit Unit { get; }

        /// <summary>带来这个增益的物品的定义。</summary>
        public ContentDef Source { get; }

        /// <summary>持续时间(秒)。</summary>
        public float Duration { get; }
    }

    /// <summary>物品带来的一个有时限的增益到时结束。</summary>
    public sealed class TimedBuffEndedEvent
    {
        public TimedBuffEndedEvent(CombatUnit unit, ContentDef source)
        {
            Unit = unit;
            Source = source;
        }

        public CombatUnit Unit { get; }

        public ContentDef Source { get; }
    }

    /// <summary>
    /// 传说品质固有效果:这把武器的基础伤害与武器技能冷却获得固有加成。
    /// 效果加在这一把武器的属性表上,随武器实例进入构筑生效、离开构筑撤销(不换色、不常驻)。
    /// 数值:damageBonus(基础伤害提高的比例)、skillCooldownReduction(武器技能冷却缩短的比例)。
    /// </summary>
    public sealed class LegendaryWeaponIntrinsicBehavior : IWeaponIntrinsicBehavior
    {
        public const string BehaviorId = "weapon.legendary";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        public void Install(WeaponIntrinsicContext context)
        {
            if (context.Intrinsic.HasValue("damageBonus"))
            {
                context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.WeaponDamage, ModifierKind.Multiply,
                    1f + context.Intrinsic.GetValue("damageBonus"));
            }

            if (context.Intrinsic.HasValue("skillCooldownReduction"))
            {
                context.Effects.AddModifier(context.Weapon.Stats, StatIds.WeaponSkillCooldown, ModifierKind.Multiply,
                    1f - context.Intrinsic.GetValue("skillCooldownReduction"));
            }
        }
    }

    /// <summary>武器与构筑的行为注册:模组、遗物、标签共鸣、加成、主动技能、武器固有品质效果。</summary>
    public static class BuildBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IWeaponIntrinsicBehavior>(LegendaryWeaponIntrinsicBehavior.BehaviorId, () => new LegendaryWeaponIntrinsicBehavior());
            registry.Register<IModBehavior>(SplitModBehavior.BehaviorId, () => new SplitModBehavior());
            registry.Register<IModBehavior>(PierceModBehavior.BehaviorId, () => new PierceModBehavior());
            registry.Register<IModBehavior>(EmberCoreModBehavior.BehaviorId, () => new EmberCoreModBehavior());
            registry.Register<IModBehavior>(FrostPatternModBehavior.BehaviorId, () => new FrostPatternModBehavior());
            registry.Register<IModBehavior>(OverloadModBehavior.BehaviorId, () => new OverloadModBehavior());
            registry.Register<IModBehavior>(LightweightModBehavior.BehaviorId, () => new LightweightModBehavior());

            registry.Register<IRelicBehavior>(EmberCharmRelicBehavior.BehaviorId, () => new EmberCharmRelicBehavior());
            registry.Register<IRelicBehavior>(FrostHeartRelicBehavior.BehaviorId, () => new FrostHeartRelicBehavior());
            registry.Register<IRelicBehavior>(TailwindCharmRelicBehavior.BehaviorId, () => new TailwindCharmRelicBehavior());
            registry.Register<IRelicBehavior>(SewingKitRelicBehavior.BehaviorId, () => new SewingKitRelicBehavior());
            registry.Register<IRelicBehavior>(RiposteBadgeRelicBehavior.BehaviorId, () => new RiposteBadgeRelicBehavior());
            registry.Register<IRelicBehavior>(RimeCloakRelicBehavior.BehaviorId, () => new RimeCloakRelicBehavior());
            registry.Register<IRelicBehavior>(LastStandRelicBehavior.BehaviorId, () => new LastStandRelicBehavior());
            registry.Register<IRelicBehavior>(FrostShieldRelicBehavior.BehaviorId, () => new FrostShieldRelicBehavior());

            registry.Register<IResonanceBehavior>(FireResonanceBehavior.BehaviorId, () => new FireResonanceBehavior());
            registry.Register<IResonanceBehavior>(FrostResonanceBehavior.BehaviorId, () => new FrostResonanceBehavior());
            registry.Register<IResonanceBehavior>(WindResonanceBehavior.BehaviorId, () => new WindResonanceBehavior());

            RelicExpansionBehaviors.Register(registry);
            CombinationBehaviors.Register(registry);
            BoonAndSkillBehaviors.Register(registry);
            ModExpansionBehaviors.Register(registry);
            BoonExpansionBehaviors.Register(registry);
            SkillExpansionBehaviors.Register(registry);
        }
    }
}
