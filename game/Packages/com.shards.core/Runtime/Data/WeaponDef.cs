using Newtonsoft.Json;
using Shards.Core.Combat;
using Shards.Core.Localization;

namespace Shards.Core.Data
{
    /// <summary>武器类型。同类型的武器共享专属动作(剑是格挡,枪是瞄准)。</summary>
    public enum WeaponType
    {
        Sword = 0,
        Gun = 1,

        /// <summary>法杖:施法类别;具体武器内容由武器扩容另加,这里先给出类别映射供模组按施法载体验证。</summary>
        Staff = 2,

        /// <summary>棍棒:近战类别;横扫击退强于剑,专属动作是蓄力砸地。</summary>
        Club = 3,
    }

    /// <summary>武器类别。模组按它选用近战、远程或施法的实现;第一阶段只有近战和远程。</summary>
    public enum WeaponCategory
    {
        Melee = 0,
        Ranged = 1,

        /// <summary>施法(法杖)。后续阶段才有这类武器,这里先留出位置。</summary>
        Casting = 2,
    }

    public static class WeaponTypes
    {
        /// <summary>武器类型所属的类别。</summary>
        public static WeaponCategory CategoryOf(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Gun: return WeaponCategory.Ranged;
                case WeaponType.Staff: return WeaponCategory.Casting;
                case WeaponType.Club: return WeaponCategory.Melee;
                default: return WeaponCategory.Melee;
            }
        }

        /// <summary>武器类型名称的本地化键,例如 weapon.type.sword。</summary>
        public static string NameKey(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Gun: return "weapon.type.gun";
                case WeaponType.Staff: return "weapon.type.staff";
                case WeaponType.Club: return "weapon.type.club";
                default: return "weapon.type.sword";
            }
        }

        /// <summary>武器类别名称的本地化键,例如 weapon.category.melee。</summary>
        public static string CategoryNameKey(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.Ranged: return "weapon.category.ranged";
                case WeaponCategory.Casting: return "weapon.category.casting";
                default: return "weapon.category.melee";
            }
        }
    }

    /// <summary>
    /// 投射物的飞行与表现参数。规则核心只保存并转交这些数字;飞行和碰撞检测在游戏层。
    /// </summary>
    public sealed class ProjectileDef
    {
        /// <summary>表现标识,游戏层按它选用外观;缺失时用占位表现。</summary>
        public string Visual { get; set; }

        /// <summary>飞行速度(米/秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Speed { get; set; }

        /// <summary>最远飞行距离(米)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Range { get; set; }

        /// <summary>判定半径(米)。</summary>
        public float Radius { get; set; }

        /// <summary>命中第一个目标之后还能再穿过几个目标。0 表示命中即消失。</summary>
        public int Pierce { get; set; }

        /// <summary>轻追踪的转向速度(度/秒)。0 表示不追踪,直线飞行。</summary>
        public float HomingTurnRate { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".speed", Speed);
            issues.RequirePositive(prefix + ".range", Range);
            issues.RequireNonNegative(prefix + ".radius", Radius);
            issues.RequireNonNegative(prefix + ".homingTurnRate", HomingTurnRate);
            if (Pierce < 0)
            {
                issues.Invalid(prefix + ".pierce", "穿透数不能为负,当前为 " + Pierce);
            }
        }
    }

    /// <summary>枪的瞄准参数:按住专属动作键时精度和弱点伤害提高、移动速度降低。</summary>
    public sealed class AimDef
    {
        /// <summary>瞄准时命中弱点的伤害倍率(乘在平时的弱点伤害上)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float WeakPointDamageMultiplier { get; set; }

        /// <summary>瞄准时移动速度的倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MoveSpeedScale { get; set; }

        /// <summary>瞄准时散布角的倍率,小于 1 表示更准。</summary>
        [JsonProperty(Required = Required.Always)]
        public float SpreadScale { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (!(WeakPointDamageMultiplier > 1f))
            {
                issues.Invalid(prefix + ".weakPointDamageMultiplier", "瞄准必须提高弱点伤害(倍率大于 1)");
            }

            if (!(MoveSpeedScale > 0f && MoveSpeedScale < 1f))
            {
                issues.Invalid(prefix + ".moveSpeedScale", "瞄准必须降低移动速度(倍率在 0 到 1 之间,不含两端)");
            }

            if (!(SpreadScale >= 0f && SpreadScale < 1f))
            {
                issues.Invalid(prefix + ".spreadScale", "瞄准必须提高精度(散布倍率不小于 0 且小于 1)");
            }
        }
    }

    /// <summary>
    /// 蓄力型专属动作的参数(棍棒的长蓄砸地、法杖的蓄力落点法术)。按住专属动作键蓄力,松开时释放;
    /// 蓄力过程中按 moveSpeedScale 减速(棍棒为 1,可自由移动和转向),伤害与范围随蓄力比例从最小值升到最大值。
    /// </summary>
    public sealed class ChargedSpecialDef
    {
        /// <summary>蓄满所需的时间(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxCharge { get; set; }

        /// <summary>蓄力期间移动速度的倍率。1 表示不减速(棍棒可以自由移动和旋转)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MoveSpeedScale { get; set; }

        /// <summary>未蓄力时的范围半径(米)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MinRadius { get; set; }

        /// <summary>蓄满时的范围半径(米)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxRadius { get; set; }

        /// <summary>未蓄力时的伤害系数。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MinDamageScale { get; set; }

        /// <summary>蓄满时的伤害系数。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxDamageScale { get; set; }

        /// <summary>硬直值。</summary>
        public float Stagger { get; set; }

        /// <summary>击退值(米)。</summary>
        public float Knockback { get; set; }

        /// <summary>表现标识,游戏层按它选用外观。</summary>
        public string Visual { get; set; }

        /// <summary>true 表示落在瞄准处(法杖);false 表示落在自身周围(棍棒砸地)。</summary>
        public bool PlaceAtAim { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".maxCharge", MaxCharge);
            if (!(MoveSpeedScale > 0f && MoveSpeedScale <= 1f))
            {
                issues.Invalid(prefix + ".moveSpeedScale", "蓄力时的移动速度倍率必须大于 0 且不超过 1,当前为 " + MoveSpeedScale);
            }

            issues.RequirePositive(prefix + ".minRadius", MinRadius);
            issues.RequirePositive(prefix + ".maxRadius", MaxRadius);
            if (MaxRadius < MinRadius)
            {
                issues.Invalid(prefix + ".maxRadius", "蓄满时的范围不能小于未蓄力时的范围");
            }

            issues.RequirePositive(prefix + ".minDamageScale", MinDamageScale);
            issues.RequirePositive(prefix + ".maxDamageScale", MaxDamageScale);
            if (MaxDamageScale < MinDamageScale)
            {
                issues.Invalid(prefix + ".maxDamageScale", "蓄满时的伤害系数不能小于未蓄力时的系数");
            }

            issues.RequireNonNegative(prefix + ".stagger", Stagger);
            issues.RequireNonNegative(prefix + ".knockback", Knockback);
        }
    }

    /// <summary>
    /// 持续范围法阵(法杖武器技能)的参数:在施放位置持续一段时间,每隔 tickInterval 秒对半径内的目标结算一次伤害,
    /// 范围外不受影响。法阵不占额外资源条,冷却由武器技能冷却管理。
    /// </summary>
    public sealed class AreaFieldDef
    {
        /// <summary>持续时间(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Duration { get; set; }

        /// <summary>每次结算的间隔(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float TickInterval { get; set; }

        /// <summary>法阵半径(米)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Radius { get; set; }

        /// <summary>每次结算的伤害系数(乘在武器基础伤害上)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float DamageScale { get; set; }

        /// <summary>每次结算的硬直值。</summary>
        public float Stagger { get; set; }

        /// <summary>每次结算的击退值(米)。</summary>
        public float Knockback { get; set; }

        /// <summary>表现标识,游戏层按它选用外观。</summary>
        public string Visual { get; set; }

        /// <summary>法阵是否落在施放时的瞄准处(false 表示以施放者脚下为圆心)。</summary>
        public bool PlaceAtAim { get; set; } = true;

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".duration", Duration);
            issues.RequirePositive(prefix + ".tickInterval", TickInterval);
            issues.RequirePositive(prefix + ".radius", Radius);
            issues.RequirePositive(prefix + ".damageScale", DamageScale);
            issues.RequireNonNegative(prefix + ".stagger", Stagger);
            issues.RequireNonNegative(prefix + ".knockback", Knockback);
        }
    }

    /// <summary>武器技能:有冷却的强力招式。剑是带位移的突进斩,枪是可穿透的蓄能弹,法杖是持续范围法阵。</summary>
    public sealed class WeaponSkillDef
    {
        /// <summary>冷却时长(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Cooldown { get; set; }

        /// <summary>这一招的时间轴。突进距离写在时间轴的 lunge 里。</summary>
        [JsonProperty(Required = Required.Always)]
        public AttackTimelineDef Timeline { get; set; }

        /// <summary>这一招发出的投射物(枪的蓄能弹);近战招式不填。</summary>
        public ProjectileDef Projectile { get; set; }

        /// <summary>持续范围法阵(法杖武器技能);其他武器不填。</summary>
        public AreaFieldDef Rune { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".cooldown", Cooldown);
            if (Timeline != null)
            {
                Timeline.Validate(issues, prefix + ".timeline");
            }

            if (Projectile != null)
            {
                Projectile.Validate(issues, prefix + ".projectile");
            }

            if (Rune != null)
            {
                Rune.Validate(issues, prefix + ".rune");
            }
        }
    }

    /// <summary>
    /// 一把具体武器的定义(weapons.json)。品质不写在这里:同一把武器可以以不同品质出现,
    /// 品质带来的基础数值倍率和模组槽数在 build.json 里。
    /// </summary>
    public sealed class WeaponDef : ContentDef
    {
        [JsonProperty(Required = Required.Always)]
        public WeaponType Type { get; set; }

        /// <summary>普通品质下的基础伤害。各段攻击的伤害 = 基础伤害 × 品质倍率 × 该段的伤害系数。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BaseDamage { get; set; }

        /// <summary>普攻说明的本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string NormalDescKey { get; set; }

        /// <summary>专属动作说明的本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string SpecialDescKey { get; set; }

        /// <summary>武器技能说明的本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string SkillDescKey { get; set; }

        /// <summary>剑的普攻连击。</summary>
        public ComboDef Combo { get; set; }

        /// <summary>枪的一发普攻的时间轴,射速由它的总时长决定。</summary>
        public AttackTimelineDef Shot { get; set; }

        /// <summary>枪的弹匣参数。</summary>
        public MagazineDef Magazine { get; set; }

        /// <summary>枪的普攻子弹。</summary>
        public ProjectileDef Projectile { get; set; }

        /// <summary>枪不瞄准时的散布角(度)。</summary>
        public float Spread { get; set; }

        /// <summary>枪的瞄准参数。</summary>
        public AimDef Aim { get; set; }

        /// <summary>蓄力型专属动作的参数(棍棒砸地、法杖落点法术)。</summary>
        public ChargedSpecialDef Special { get; set; }

        /// <summary>武器技能。</summary>
        [JsonProperty(Required = Required.Always)]
        public WeaponSkillDef Skill { get; set; }

        /// <summary>这把武器的类别(由类型决定)。</summary>
        [JsonIgnore]
        public WeaponCategory Category
        {
            get { return WeaponTypes.CategoryOf(Type); }
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            keys.Add(NormalDescKey, "normalDescKey");
            keys.Add(SpecialDescKey, "specialDescKey");
            keys.Add(SkillDescKey, "skillDescKey");
            keys.Add(WeaponTypes.NameKey(Type), "type");
            keys.Add(WeaponTypes.CategoryNameKey(Category), "type");
        }

        public override void CollectDescriptions(DescriptionCollector descriptions)
        {
            base.CollectDescriptions(descriptions);
            LocArgs args = CreateLocArgs();
            descriptions.Add(NormalDescKey, "normalDescKey", args);
            descriptions.Add(SpecialDescKey, "specialDescKey", args);
            descriptions.Add(SkillDescKey, "skillDescKey", args);
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            issues.RequirePositive("baseDamage", BaseDamage);
            issues.RequireNonNegative("spread", Spread);
            if (string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "武器必须有说明");
            }

            if (Rarity.HasValue)
            {
                issues.Invalid("rarity", "武器的品质属于每一把具体的武器实例,不写在定义里");
            }

            if (Skill != null)
            {
                Skill.Validate(issues, "skill");
            }

            if (Special != null)
            {
                Special.Validate(issues, "special");
            }

            if (Type == WeaponType.Sword || Type == WeaponType.Club)
            {
                if (Combo == null)
                {
                    issues.Invalid("combo", Type == WeaponType.Sword ? "剑必须有普攻连击" : "棍棒必须有普攻连击");
                }
                else
                {
                    Combo.Validate(issues, "combo");
                }

                if (Type == WeaponType.Sword && Skill != null && Skill.Timeline != null && !(Skill.Timeline.Lunge > 0f))
                {
                    issues.Invalid("skill.timeline.lunge", "剑的武器技能是带位移的突进斩,突进距离必须大于 0");
                }

                if (Type == WeaponType.Club && Special == null)
                {
                    issues.Invalid("special", "棍棒必须有蓄力砸地的专属动作参数");
                }
            }
            else
            {
                if (Shot == null)
                {
                    issues.Invalid("shot", "枪与法杖必须有普攻的时间轴");
                }
                else
                {
                    Shot.Validate(issues, "shot");
                }

                if (Magazine == null)
                {
                    issues.Invalid("magazine", "枪与法杖必须有弹匣参数");
                }
                else
                {
                    Magazine.Validate(issues, "magazine");
                }

                if (Projectile == null)
                {
                    issues.Invalid("projectile", "枪与法杖必须有普攻弹的参数");
                }
                else
                {
                    Projectile.Validate(issues, "projectile");
                }

                if (Aim == null)
                {
                    issues.Invalid("aim", "枪与法杖必须填瞄准参数");
                }
                else
                {
                    Aim.Validate(issues, "aim");
                }

                if (Type == WeaponType.Gun)
                {
                    if (Skill != null && Skill.Projectile == null)
                    {
                        issues.Invalid("skill.projectile", "枪的武器技能是蓄能弹,必须有投射物参数");
                    }
                    else if (Skill != null && Skill.Projectile.Pierce < 1)
                    {
                        issues.Invalid("skill.projectile.pierce", "蓄能弹必须能穿透(穿透数至少为 1)");
                    }
                }
                else if (Type == WeaponType.Staff && Skill != null && Skill.Projectile != null && Skill.Projectile.Pierce < 0)
                {
                    issues.Invalid("skill.projectile.pierce", "穿透数不能为负");
                }
            }
        }

        /// <summary>
        /// 说明文本可以引用的参数:values 里的全部数值,加上从通用字段算出来的这些:
        /// baseDamage、skillCooldown、skillDamageScale、skillLunge;
        /// 剑另有 comboStages、finisherDamageScale;
        /// 枪另有 shotsPerSecond、magazineCapacity、reloadDuration、skillPierce、aimWeakPointMultiplier、aimMoveSpeedScale。
        /// </summary>
        public override LocArgs CreateLocArgs()
        {
            LocArgs args = base.CreateLocArgs();
            args["baseDamage"] = BaseDamage;
            if (Skill != null)
            {
                args["skillCooldown"] = Skill.Cooldown;
                if (Skill.Timeline != null)
                {
                    args["skillDamageScale"] = Skill.Timeline.DamageScale;
                    args["skillLunge"] = Skill.Timeline.Lunge;
                }

                if (Skill.Projectile != null)
                {
                    args["skillPierce"] = Skill.Projectile.Pierce;
                }
            }

            if (Combo != null && Combo.Stages != null && Combo.Stages.Count > 0)
            {
                args["comboStages"] = Combo.Stages.Count;
                AttackTimelineDef finisher = Combo.Stages[Combo.Stages.Count - 1];
                if (finisher != null)
                {
                    args["finisherDamageScale"] = finisher.DamageScale;
                }
            }

            if (Shot != null && Shot.TotalDuration > 0f)
            {
                args["shotsPerSecond"] = 1f / Shot.TotalDuration;
            }

            if (Magazine != null)
            {
                args["magazineCapacity"] = Magazine.Capacity;
                args["reloadDuration"] = Magazine.ReloadDuration;
            }

            if (Aim != null)
            {
                args["aimWeakPointMultiplier"] = Aim.WeakPointDamageMultiplier;
                args["aimMoveSpeedScale"] = Aim.MoveSpeedScale;
            }

            if (Projectile != null)
            {
                args["homingTurnRate"] = Projectile.HomingTurnRate;
            }

            if (Special != null)
            {
                args["specialMaxCharge"] = Special.MaxCharge;
                args["specialMoveSpeedScale"] = Special.MoveSpeedScale;
                args["specialMinRadius"] = Special.MinRadius;
                args["specialMaxRadius"] = Special.MaxRadius;
                args["specialMinDamageScale"] = Special.MinDamageScale;
                args["specialMaxDamageScale"] = Special.MaxDamageScale;
            }

            if (Skill != null && Skill.Rune != null)
            {
                args["runeDuration"] = Skill.Rune.Duration;
                args["runeTickInterval"] = Skill.Rune.TickInterval;
                args["runeRadius"] = Skill.Rune.Radius;
                args["runeDamageScale"] = Skill.Rune.DamageScale;
            }

            return args;
        }
    }
}
