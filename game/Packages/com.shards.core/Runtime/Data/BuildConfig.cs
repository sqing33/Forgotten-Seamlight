using Newtonsoft.Json;
using Shards.Core.Build;

namespace Shards.Core.Data
{
    /// <summary>
    /// 武器与构筑的规则参数,来自数据目录下的 build.json。
    /// 规格里写明"起始默认值"的数字(携带上限、换武时长、储备上限等)都在这个文件里,代码里不写这些数字。
    /// 所有字段必填。
    /// </summary>
    public sealed class BuildConfig : IContentConfig
    {
        /// <summary>相对数据根目录的文件名。</summary>
        public const string FileName = "build.json";

        /// <summary>武器的携带、切换与品质。</summary>
        [JsonProperty(Required = Required.Always)]
        public WeaponRulesConfig Weapons { get; set; }

        /// <summary>模组储备。</summary>
        [JsonProperty(Required = Required.Always)]
        public ModRulesConfig Mods { get; set; }

        /// <summary>遗物。</summary>
        [JsonProperty(Required = Required.Always)]
        public RelicRulesConfig Relics { get; set; }

        /// <summary>主动技能槽。</summary>
        [JsonProperty(Required = Required.Always)]
        public SkillRulesConfig Skills { get; set; }

        /// <summary>物品稀有度的出现权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityWeightsConfig RarityWeights { get; set; }

        public void CollectReferences(ContentReferenceCollector references)
        {
        }

        public void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            // 界面展示武器与构筑时用到的固定文字:类型与类别名称、比较项名称、物品种类名称。
            keys.Add(WeaponTypes.NameKey(WeaponType.Sword), "weapon.type");
            keys.Add(WeaponTypes.NameKey(WeaponType.Gun), "weapon.type");
            keys.Add(WeaponTypes.NameKey(WeaponType.Staff), "weapon.type");
            keys.Add(WeaponTypes.CategoryNameKey(WeaponCategory.Melee), "weapon.category");
            keys.Add(WeaponTypes.CategoryNameKey(WeaponCategory.Ranged), "weapon.category");
            keys.Add(WeaponTypes.CategoryNameKey(WeaponCategory.Casting), "weapon.category");
            for (int i = 0; i < WeaponStatKeys.All.Length; i++)
            {
                keys.Add(WeaponStatKeys.NameKey(WeaponStatKeys.All[i]), "weapon.stat");
            }

            for (int i = 0; i < AttackActionKeys.All.Length; i++)
            {
                keys.Add(AttackActionKeys.All[i], "weapon.action");
            }

            for (int i = 0; i < ItemKinds.All.Length; i++)
            {
                keys.Add(ItemKinds.NameKey(ItemKinds.All[i]), "item.kind");
            }

            for (int i = 0; i < BoonTargets.All.Length; i++)
            {
                keys.Add(BoonTargets.NameKey(BoonTargets.All[i]), "boon.target");
            }
        }

        public void Validate(ContentIssueReporter issues)
        {
            Weapons.Validate(issues);
            Mods.Validate(issues);
            Relics.Validate(issues);
            Skills.Validate(issues);
            RarityWeights.Validate(issues);
        }
    }

    /// <summary>武器的携带、切换与品质(build.json 的 weapons 一节)。</summary>
    public sealed class WeaponRulesConfig
    {
        /// <summary>武器携带上限的起始值。</summary>
        [JsonProperty(Required = Required.Always)]
        public int CarryLimit { get; set; }

        /// <summary>武器携带上限经过扩容后最多到多少。</summary>
        [JsonProperty(Required = Required.Always)]
        public int CarryLimitMax { get; set; }

        /// <summary>换武动作的时长(秒),期间不能攻击但可以移动和闪避。</summary>
        [JsonProperty(Required = Required.Always)]
        public float SwapDuration { get; set; }

        /// <summary>各品质的模组槽数与基础数值倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public WeaponQualityTable Qualities { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            if (CarryLimit < 1)
            {
                issues.Invalid("weapons.carryLimit", "武器携带上限至少为 1,当前为 " + CarryLimit);
            }

            if (CarryLimitMax < CarryLimit)
            {
                issues.Invalid("weapons.carryLimitMax", "扩容后的上限不能小于起始上限");
            }

            issues.RequireNonNegative("weapons.swapDuration", SwapDuration);
            Qualities.Validate(issues, "weapons.qualities");
        }
    }

    /// <summary>一档武器品质的参数。</summary>
    public sealed class WeaponQualityDef
    {
        /// <summary>模组槽数。</summary>
        [JsonProperty(Required = Required.Always)]
        public int ModSlots { get; set; }

        /// <summary>基础数值倍率,乘在武器的基础伤害上。</summary>
        [JsonProperty(Required = Required.Always)]
        public float DamageScale { get; set; }
    }

    /// <summary>各品质的参数。第一阶段只有普通、稀有、史诗;传说留给后续阶段,可以不填。</summary>
    public sealed class WeaponQualityTable
    {
        [JsonProperty(Required = Required.Always)]
        public WeaponQualityDef Common { get; set; }

        [JsonProperty(Required = Required.Always)]
        public WeaponQualityDef Rare { get; set; }

        [JsonProperty(Required = Required.Always)]
        public WeaponQualityDef Epic { get; set; }

        public WeaponQualityDef Legendary { get; set; }

        /// <summary>某一档品质的参数;这一档没有配置时返回 null。</summary>
        public WeaponQualityDef Get(Rarity quality)
        {
            switch (quality)
            {
                case Rarity.Common: return Common;
                case Rarity.Rare: return Rare;
                case Rarity.Epic: return Epic;
                default: return Legendary;
            }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            WeaponQualityDef previous = null;
            string previousName = null;
            var order = new[] { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };
            for (int i = 0; i < order.Length; i++)
            {
                WeaponQualityDef current = Get(order[i]);
                if (current == null)
                {
                    continue;
                }

                string name = prefix + "." + order[i].ToString().ToLowerInvariant();
                if (current.ModSlots < 1)
                {
                    issues.Invalid(name + ".modSlots", "模组槽数至少为 1,当前为 " + current.ModSlots);
                }

                issues.RequirePositive(name + ".damageScale", current.DamageScale);

                // 品质越高,基础数值越高、模组槽不减少。
                if (previous != null)
                {
                    if (current.ModSlots < previous.ModSlots)
                    {
                        issues.Invalid(name + ".modSlots", "模组槽数不能少于低一档的品质 " + previousName);
                    }

                    if (!(current.DamageScale > previous.DamageScale))
                    {
                        issues.Invalid(name + ".damageScale", "基础数值倍率必须高于低一档的品质 " + previousName);
                    }
                }

                previous = current;
                previousName = name;
            }
        }
    }

    /// <summary>模组储备(build.json 的 mods 一节)。</summary>
    public sealed class ModRulesConfig
    {
        /// <summary>模组储备的容量上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public int ReserveLimit { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            if (ReserveLimit < 1)
            {
                issues.Invalid("mods.reserveLimit", "模组储备上限至少为 1,当前为 " + ReserveLimit);
            }
        }
    }

    /// <summary>遗物(build.json 的 relics 一节)。</summary>
    public sealed class RelicRulesConfig
    {
        /// <summary>遗物的携带上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public int CarryLimit { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            if (CarryLimit < 1)
            {
                issues.Invalid("relics.carryLimit", "遗物携带上限至少为 1,当前为 " + CarryLimit);
            }
        }
    }

    /// <summary>主动技能槽(build.json 的 skills 一节)。</summary>
    public sealed class SkillRulesConfig
    {
        /// <summary>主动技能槽的起始数量。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Slots { get; set; }

        /// <summary>主动技能槽最多到多少。</summary>
        [JsonProperty(Required = Required.Always)]
        public int SlotsMax { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            if (Slots < 1)
            {
                issues.Invalid("skills.slots", "主动技能槽至少为 1 个,当前为 " + Slots);
            }

            if (SlotsMax < Slots)
            {
                issues.Invalid("skills.slotsMax", "主动技能槽的最大数量不能小于起始数量");
            }
        }
    }

    /// <summary>武器比较里逐项对比的数值,以及它们名称的本地化键。</summary>
    public static class WeaponStatKeys
    {
        /// <summary>基础伤害(已含品质倍率)。</summary>
        public const string Damage = "damage";

        /// <summary>普攻每秒出手次数。</summary>
        public const string AttackRate = "attackRate";

        /// <summary>普攻每秒伤害(不计换弹时间)。</summary>
        public const string DamagePerSecond = "dps";

        /// <summary>连击段数(剑)。</summary>
        public const string ComboStages = "comboStages";

        /// <summary>弹匣容量(枪)。</summary>
        public const string MagazineCapacity = "magazineCapacity";

        /// <summary>武器技能的伤害。</summary>
        public const string SkillDamage = "skillDamage";

        /// <summary>武器技能的冷却(秒)。越低越好。</summary>
        public const string SkillCooldown = "skillCooldown";

        /// <summary>模组槽数。</summary>
        public const string ModSlots = "modSlots";

        public static readonly string[] All =
        {
            Damage, AttackRate, DamagePerSecond, ComboStages, MagazineCapacity, SkillDamage, SkillCooldown, ModSlots,
        };

        /// <summary>比较项名称的本地化键,例如 weapon.stat.damage。</summary>
        public static string NameKey(string stat)
        {
            return "weapon.stat." + stat;
        }
    }
}
