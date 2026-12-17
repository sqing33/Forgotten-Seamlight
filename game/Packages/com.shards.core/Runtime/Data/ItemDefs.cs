using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Build;
using Shards.Core.Localization;

namespace Shards.Core.Data
{
    /// <summary>构筑里的物品种类。</summary>
    public enum ItemKind
    {
        Weapon = 0,
        Mod = 1,
        Relic = 2,
        Boon = 3,
        Skill = 4,
    }

    public static class ItemKinds
    {
        public static readonly ItemKind[] All =
        {
            ItemKind.Weapon, ItemKind.Mod, ItemKind.Relic, ItemKind.Boon, ItemKind.Skill,
        };

        /// <summary>物品种类名称的本地化键,例如 item.kind.mod。</summary>
        public static string NameKey(ItemKind kind)
        {
            switch (kind)
            {
                case ItemKind.Weapon: return "item.kind.weapon";
                case ItemKind.Mod: return "item.kind.mod";
                case ItemKind.Relic: return "item.kind.relic";
                case ItemKind.Boon: return "item.kind.boon";
                default: return "item.kind.skill";
            }
        }

        /// <summary>一条定义属于哪种物品;不是物品(标签、状态效果等)时返回 null。</summary>
        public static ItemKind? Of(ContentDef def)
        {
            if (def is WeaponDef)
            {
                return ItemKind.Weapon;
            }

            if (def is ModDef)
            {
                return ItemKind.Mod;
            }

            if (def is RelicDef)
            {
                return ItemKind.Relic;
            }

            if (def is BoonDef)
            {
                return ItemKind.Boon;
            }

            if (def is SkillDef)
            {
                return ItemKind.Skill;
            }

            return null;
        }
    }

    /// <summary>一档共鸣:持有某个标签的物品达到这个数量时激活。</summary>
    public sealed class ResonanceTierDef
    {
        /// <summary>激活这一档需要持有的物品件数。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Count { get; set; }

        /// <summary>这一档效果说明的本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string DescKey { get; set; }

        /// <summary>这一档的数值,标签的行为类按名字读取。</summary>
        public Dictionary<string, float> Values { get; set; } = new Dictionary<string, float>();

        public float GetValue(string key)
        {
            float value;
            if (Values == null || !Values.TryGetValue(key, out value))
            {
                throw new KeyNotFoundException("共鸣档缺少数值字段 " + key);
            }

            return value;
        }

        public LocArgs CreateLocArgs()
        {
            var args = new LocArgs();
            if (Values != null)
            {
                foreach (KeyValuePair<string, float> pair in Values)
                {
                    args[pair.Key] = pair.Value;
                }
            }

            args["count"] = Count;
            return args;
        }
    }

    /// <summary>
    /// 标签(火焰、冰霜、疾风等)。模组和遗物通过标签凑成共鸣:持有同一标签的物品达到某一档的件数时,
    /// 这一档的共鸣效果生效;低于这个件数时立刻失效。共鸣的效果由标签的行为类实现。
    /// </summary>
    public sealed class TagDef : ContentDef
    {
        /// <summary>各档共鸣,按件数从少到多。没有共鸣的标签留空。</summary>
        public List<ResonanceTierDef> Resonances { get; set; } = new List<ResonanceTierDef>();

        public override Type BehaviorContract
        {
            get { return typeof(IResonanceBehavior); }
        }

        public override bool BehaviorRequired
        {
            get { return Resonances != null && Resonances.Count > 0; }
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            if (Resonances == null)
            {
                return;
            }

            for (int i = 0; i < Resonances.Count; i++)
            {
                if (Resonances[i] != null)
                {
                    keys.Add(Resonances[i].DescKey, "resonances[" + i + "].descKey");
                }
            }
        }

        public override void CollectDescriptions(DescriptionCollector descriptions)
        {
            base.CollectDescriptions(descriptions);
            if (Resonances == null)
            {
                return;
            }

            for (int i = 0; i < Resonances.Count; i++)
            {
                if (Resonances[i] != null)
                {
                    descriptions.Add(Resonances[i].DescKey, "resonances[" + i + "].descKey", Resonances[i].CreateLocArgs());
                }
            }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (Resonances == null)
            {
                return;
            }

            int previous = 1;
            for (int i = 0; i < Resonances.Count; i++)
            {
                ResonanceTierDef tier = Resonances[i];
                if (tier == null)
                {
                    issues.Invalid("resonances[" + i + "]", "不能为空");
                    return;
                }

                if (tier.Count <= previous)
                {
                    issues.Invalid("resonances[" + i + "].count", "各档共鸣的件数必须从少到多,且至少为 2,当前为 " + tier.Count);
                }

                previous = tier.Count;
            }
        }
    }

    /// <summary>
    /// 四种构筑物品(模组、遗物、加成、主动技能)共有的规则:
    /// 必须有稀有度、完整的效果说明和一个行为类。
    /// </summary>
    public abstract class ItemDef : ContentDef
    {
        public override bool BehaviorRequired
        {
            get { return true; }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (!Rarity.HasValue)
            {
                issues.Invalid("rarity", "构筑物品必须有稀有度");
            }

            if (DescriptionRequired && string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "构筑物品必须有效果说明");
            }
        }

        /// <summary>是否必须填 descKey。模组的说明按武器类别分开写,不用 descKey。</summary>
        [JsonIgnore]
        protected virtual bool DescriptionRequired
        {
            get { return true; }
        }

        /// <summary>模组和遗物必须带一到两个标签。</summary>
        protected void RequireOneOrTwoTags(ContentIssueReporter issues)
        {
            int count = Tags == null ? 0 : Tags.Count;
            if (count < 1 || count > 2)
            {
                issues.Invalid("tags", "必须带一到两个标签,当前为 " + count + " 个");
            }
        }
    }

    /// <summary>
    /// 武器模组。同一个模组装在不同类别的武器上产生同一主题、不同形式的效果,
    /// 所以说明按类别分开写:近战、远程、施法三类都必填。
    /// </summary>
    public sealed class ModDef : ItemDef
    {
        /// <summary>装在近战武器上的效果说明。</summary>
        public string MeleeDescKey { get; set; }

        /// <summary>装在远程武器上的效果说明。</summary>
        public string RangedDescKey { get; set; }

        /// <summary>装在施法武器上的效果说明。</summary>
        public string CastingDescKey { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(IModBehavior); }
        }

        protected override bool DescriptionRequired
        {
            get { return false; }
        }

        /// <summary>某一类别武器上的效果说明的本地化键;这一类别没有说明时返回 null。</summary>
        public string GetDescKey(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.Melee: return MeleeDescKey;
                case WeaponCategory.Ranged: return RangedDescKey;
                default: return CastingDescKey;
            }
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            keys.Add(MeleeDescKey, "meleeDescKey");
            keys.Add(RangedDescKey, "rangedDescKey");
            keys.Add(CastingDescKey, "castingDescKey");
        }

        public override void CollectDescriptions(DescriptionCollector descriptions)
        {
            base.CollectDescriptions(descriptions);
            LocArgs args = CreateLocArgs();
            descriptions.Add(MeleeDescKey, "meleeDescKey", args);
            descriptions.Add(RangedDescKey, "rangedDescKey", args);
            descriptions.Add(CastingDescKey, "castingDescKey", args);
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (string.IsNullOrEmpty(MeleeDescKey))
            {
                issues.Invalid("meleeDescKey", "模组必须写明装在近战武器上的效果");
            }

            if (string.IsNullOrEmpty(RangedDescKey))
            {
                issues.Invalid("rangedDescKey", "模组必须写明装在远程武器上的效果");
            }

            if (string.IsNullOrEmpty(CastingDescKey))
            {
                issues.Invalid("castingDescKey", "模组必须写明装在施法武器上的效果");
            }

            RequireOneOrTwoTags(issues);
        }
    }

    /// <summary>被动遗物。</summary>
    public sealed class RelicDef : ItemDef
    {
        public override Type BehaviorContract
        {
            get { return typeof(IRelicBehavior); }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            RequireOneOrTwoTags(issues);
        }
    }

    /// <summary>加成强化的是哪一种操作。</summary>
    public enum BoonTarget
    {
        /// <summary>普攻。</summary>
        Normal = 0,

        /// <summary>专属动作。</summary>
        Special = 1,

        /// <summary>武器技能。</summary>
        WeaponSkill = 2,

        /// <summary>闪避。</summary>
        Dodge = 3,

        /// <summary>主动技能。</summary>
        ActiveSkill = 4,

        /// <summary>通用属性。</summary>
        General = 5,
    }

    public static class BoonTargets
    {
        public static readonly BoonTarget[] All =
        {
            BoonTarget.Normal, BoonTarget.Special, BoonTarget.WeaponSkill, BoonTarget.Dodge, BoonTarget.ActiveSkill, BoonTarget.General,
        };

        /// <summary>名称的本地化键,例如 boon.target.normal。</summary>
        public static string NameKey(BoonTarget target)
        {
            switch (target)
            {
                case BoonTarget.Normal: return "boon.target.normal";
                case BoonTarget.Special: return "boon.target.special";
                case BoonTarget.WeaponSkill: return "boon.target.weaponSkill";
                case BoonTarget.Dodge: return "boon.target.dodge";
                case BoonTarget.ActiveSkill: return "boon.target.activeSkill";
                default: return "boon.target.general";
            }
        }
    }

    /// <summary>
    /// 三选一加成。可以重复选择来升级:levels 的每一项是一个等级的数值,项数就是最高等级;
    /// 不随等级变化的数值写在 values 里。
    /// </summary>
    public sealed class BoonDef : ItemDef
    {
        /// <summary>强化的是哪一种操作。</summary>
        [JsonProperty(Required = Required.Always)]
        public BoonTarget Target { get; set; }

        /// <summary>各等级的数值,第一项是 1 级。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<Dictionary<string, float>> Levels { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(IBoonBehavior); }
        }

        /// <summary>最高等级。</summary>
        [JsonIgnore]
        public int MaxLevel
        {
            get { return Levels == null ? 0 : Levels.Count; }
        }

        /// <summary>某一等级下是否有这个数值(先看该等级的数值,再看不随等级变化的 values)。</summary>
        public bool HasLevelValue(int level, string key)
        {
            Dictionary<string, float> values = LevelValues(level);
            return (values != null && values.ContainsKey(key)) || HasValue(key);
        }

        /// <summary>读取某一等级下的数值;不存在时抛出带定义 id 的异常。</summary>
        public float GetLevelValue(int level, string key)
        {
            Dictionary<string, float> values = LevelValues(level);
            float value;
            if (values != null && values.TryGetValue(key, out value))
            {
                return value;
            }

            return GetValue(key);
        }

        /// <summary>某一等级的说明可以引用的参数:values、该等级的数值,以及 level、maxLevel。</summary>
        public LocArgs CreateLocArgs(int level)
        {
            LocArgs args = base.CreateLocArgs();
            Dictionary<string, float> values = LevelValues(level);
            if (values != null)
            {
                foreach (KeyValuePair<string, float> pair in values)
                {
                    args[pair.Key] = pair.Value;
                }
            }

            args["level"] = level;
            args["maxLevel"] = MaxLevel;
            return args;
        }

        public override LocArgs CreateLocArgs()
        {
            return CreateLocArgs(1);
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            keys.Add(BoonTargets.NameKey(Target), "target");
        }

        public override void CollectDescriptions(DescriptionCollector descriptions)
        {
            for (int level = 1; level <= MaxLevel; level++)
            {
                descriptions.Add(DescKey, "descKey", CreateLocArgs(level));
            }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (Levels == null || Levels.Count == 0)
            {
                issues.Invalid("levels", "加成至少要有 1 级");
                return;
            }

            for (int i = 0; i < Levels.Count; i++)
            {
                if (Levels[i] == null)
                {
                    issues.Invalid("levels[" + i + "]", "不能为空");
                    return;
                }
            }

            // 各等级的数值字段必须一致,否则说明文本在某一级会缺参数。
            for (int i = 1; i < Levels.Count; i++)
            {
                foreach (string key in Levels[0].Keys)
                {
                    if (!Levels[i].ContainsKey(key))
                    {
                        issues.Invalid("levels[" + i + "]." + key, "这一级缺少 1 级里有的数值字段");
                    }
                }

                foreach (string key in Levels[i].Keys)
                {
                    if (!Levels[0].ContainsKey(key))
                    {
                        issues.Invalid("levels[" + i + "]." + key, "1 级里没有这个数值字段");
                    }
                }
            }
        }

        private Dictionary<string, float> LevelValues(int level)
        {
            if (Levels == null || level < 1 || level > Levels.Count)
            {
                return null;
            }

            return Levels[level - 1];
        }
    }

    /// <summary>角色主动技能。以冷却限制使用,效果和冷却不依赖手持的武器。</summary>
    public sealed class SkillDef : ItemDef
    {
        /// <summary>冷却时长(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Cooldown { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(ISkillBehavior); }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            issues.RequirePositive("cooldown", Cooldown);
        }

        public override LocArgs CreateLocArgs()
        {
            LocArgs args = base.CreateLocArgs();
            args["cooldown"] = Cooldown;
            return args;
        }
    }
}
