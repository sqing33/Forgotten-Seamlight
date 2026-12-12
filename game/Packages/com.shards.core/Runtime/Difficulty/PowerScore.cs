using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Weapons;

namespace Shards.Core.Difficulty
{
    /// <summary>每档稀有度(武器是品质)一个分值。第一阶段只用普通、稀有、史诗,传说可以不填。</summary>
    public sealed class RarityScoreSet
    {
        [JsonProperty(Required = Required.Always)]
        public float Common { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Rare { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Epic { get; set; }

        /// <summary>传说的分值;不填(0)表示这一档没有配置。</summary>
        public float Legendary { get; set; }

        /// <summary>这一档有没有配置分值。</summary>
        public bool Has(Rarity rarity)
        {
            return Raw(rarity) > 0f;
        }

        /// <summary>某一档的分值;没有配置时抛出异常(启动校验保证用到的每一档都有分值)。</summary>
        public float Get(Rarity rarity)
        {
            float value = Raw(rarity);
            if (!(value > 0f))
            {
                throw new InvalidOperationException("战力评分表里没有配置 " + rarity + " 这一档的分值。");
            }

            return value;
        }

        /// <summary>分值为正,并且稀有度越高分值越高。</summary>
        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".common", Common);
            issues.RequirePositive(prefix + ".rare", Rare);
            issues.RequirePositive(prefix + ".epic", Epic);
            issues.RequireNonNegative(prefix + ".legendary", Legendary);
            if (!(Rare > Common))
            {
                issues.Invalid(prefix + ".rare", "稀有度越高分值必须越高(rare 要高于 common)");
            }

            if (!(Epic > Rare))
            {
                issues.Invalid(prefix + ".epic", "稀有度越高分值必须越高(epic 要高于 rare)");
            }

            if (Legendary > 0f && !(Legendary > Epic))
            {
                issues.Invalid(prefix + ".legendary", "稀有度越高分值必须越高(legendary 要高于 epic)");
            }
        }

        private float Raw(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Common: return Common;
                case Rarity.Rare: return Rare;
                case Rarity.Epic: return Epic;
                default: return Legendary;
            }
        }
    }

    /// <summary>
    /// 战力评分表(difficulty.json 的 powerScore 一节,D14):每种携带物品按稀有度给一个分值。
    /// 战力评分就是这些分值之和。
    /// </summary>
    public sealed class PowerScoreConfig
    {
        /// <summary>一把携带的武器,按品质。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityScoreSet Weapon { get; set; }

        /// <summary>一个模组,按稀有度。装在武器上和放在储备里的分值相同。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityScoreSet Mod { get; set; }

        /// <summary>一件遗物,按稀有度。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityScoreSet Relic { get; set; }

        /// <summary>加成的每一级,按稀有度。一个 3 级加成的分值是这个数的 3 倍。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityScoreSet BoonLevel { get; set; }

        /// <summary>一个装在技能槽里的主动技能,按稀有度。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityScoreSet Skill { get; set; }

        /// <summary>一个已激活的共鸣每一档的分值:一级共鸣是这个数,二级共鸣是它的 2 倍。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ResonanceTier { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            Weapon.Validate(issues, prefix + ".weapon");
            Mod.Validate(issues, prefix + ".mod");
            Relic.Validate(issues, prefix + ".relic");
            BoonLevel.Validate(issues, prefix + ".boonLevel");
            Skill.Validate(issues, prefix + ".skill");
            issues.RequirePositive(prefix + ".resonanceTier", ResonanceTier);
        }
    }

    /// <summary>一次战力评分的明细:各类携带物品各占多少分。</summary>
    public sealed class PowerBreakdown
    {
        internal PowerBreakdown(float weapons, float mods, float relics, float boons, float skills, float resonances)
        {
            Weapons = weapons;
            Mods = mods;
            Relics = relics;
            Boons = boons;
            Skills = skills;
            Resonances = resonances;
            Total = weapons + mods + relics + boons + skills + resonances;
        }

        /// <summary>携带的武器(按品质)。</summary>
        public float Weapons { get; }

        /// <summary>全部模组,不论装在武器上还是放在储备里。</summary>
        public float Mods { get; }

        /// <summary>遗物。</summary>
        public float Relics { get; }

        /// <summary>加成(按等级)。</summary>
        public float Boons { get; }

        /// <summary>装着的主动技能。</summary>
        public float Skills { get; }

        /// <summary>已激活的共鸣。</summary>
        public float Resonances { get; }

        /// <summary>战力评分:以上各项之和。</summary>
        public float Total { get; }
    }

    /// <summary>
    /// 战力评分(D14,dynamic-difficulty"战力评分"):玩家携带物品的分值之和。
    /// 它是携带物品的纯函数——只读武器库存、模组、遗物、加成、主动技能和共鸣,
    /// 不读角色的生命、属性、冷却、操作表现,也不读任何局外的东西。
    /// </summary>
    public static class PowerScore
    {
        /// <summary>玩家当前的战力评分。</summary>
        public static float Evaluate(PlayerBuild build)
        {
            return Breakdown(build).Total;
        }

        /// <summary>玩家当前的战力评分及其明细。</summary>
        public static PowerBreakdown Breakdown(PlayerBuild build)
        {
            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            PowerScoreConfig config = ConfigOf(build.Content);

            float weapons = 0f;
            List<WeaponInstance> carried = build.Weapons.GetCarried();
            for (int i = 0; i < carried.Count; i++)
            {
                weapons += config.Weapon.Get(carried[i].Quality);
            }

            float mods = 0f;
            List<ModInstance> allMods = build.Mods.GetAll();
            for (int i = 0; i < allMods.Count; i++)
            {
                mods += config.Mod.Get(RarityOf(allMods[i].Def));
            }

            float relics = 0f;
            IReadOnlyList<RelicInstance> relicItems = build.Relics.Items;
            for (int i = 0; i < relicItems.Count; i++)
            {
                relics += config.Relic.Get(RarityOf(relicItems[i].Def));
            }

            float boons = 0f;
            IReadOnlyList<BoonInstance> boonItems = build.Boons.Items;
            for (int i = 0; i < boonItems.Count; i++)
            {
                boons += config.BoonLevel.Get(RarityOf(boonItems[i].Def)) * boonItems[i].Level;
            }

            float skills = 0f;
            List<SkillInstance> equipped = build.Skills.GetEquipped();
            for (int i = 0; i < equipped.Count; i++)
            {
                skills += config.Skill.Get(RarityOf(equipped[i].Def));
            }

            float resonances = 0f;
            List<ResonanceStatus> active = build.Resonances.GetActive();
            for (int i = 0; i < active.Count; i++)
            {
                resonances += config.ResonanceTier * active[i].Tier;
            }

            return new PowerBreakdown(weapons, mods, relics, boons, skills, resonances);
        }

        /// <summary>一把给定品质的武器值多少分。</summary>
        public static float ScoreOfWeapon(ContentDatabase content, Rarity quality)
        {
            return ConfigOf(content).Weapon.Get(quality);
        }

        /// <summary>
        /// 一件构筑物品(模组、遗物、加成的一级、主动技能)值多少分。
        /// 不含它可能带来的共鸣;武器按品质计分,用 <see cref="ScoreOfWeapon"/>。
        /// </summary>
        public static float ScoreOfItem(ContentDatabase content, ContentDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            PowerScoreConfig config = ConfigOf(content);
            RarityScoreSet scores = SetFor(config, def);
            if (scores == null)
            {
                throw new ArgumentException("这条定义不是模组、遗物、加成或主动技能:" + def.Id, nameof(def));
            }

            return scores.Get(RarityOf(def));
        }

        /// <summary>
        /// 战力评分表的跨表校验:物品表里用到的每一档稀有度、build.json 里配置的每一档武器品质,
        /// 在评分表里都要有分值。启动校验调用。
        /// </summary>
        public static void ValidateData(ContentDatabase database, List<ContentIssue> issues)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (issues == null)
            {
                throw new ArgumentNullException(nameof(issues));
            }

            DifficultyConfig difficulty = database.Difficulty;
            if (difficulty == null || difficulty.PowerScore == null)
            {
                // 文件缺失或解析失败,加载阶段已经报过。
                return;
            }

            PowerScoreConfig config = difficulty.PowerScore;
            CheckTable(database.Mods, config.Mod, "powerScore.mod", issues);
            CheckTable(database.Relics, config.Relic, "powerScore.relic", issues);
            CheckTable(database.Boons, config.BoonLevel, "powerScore.boonLevel", issues);
            CheckTable(database.Skills, config.Skill, "powerScore.skill", issues);

            if (database.Build == null || database.Build.Weapons == null || database.Build.Weapons.Qualities == null || config.Weapon == null)
            {
                return;
            }

            var qualities = new[] { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };
            for (int i = 0; i < qualities.Length; i++)
            {
                if (database.Build.Weapons.Qualities.Get(qualities[i]) != null && !config.Weapon.Has(qualities[i]))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, DifficultyConfig.FileName, null, "powerScore.weapon." + Name(qualities[i]),
                        "build.json 配置了武器品质 " + Name(qualities[i]) + ",战力评分表里必须有它的分值"));
                }
            }
        }

        private static void CheckTable<T>(ContentTable<T> table, RarityScoreSet scores, string field, List<ContentIssue> issues) where T : ContentDef
        {
            if (scores == null)
            {
                return;
            }

            var reported = new HashSet<Rarity>();
            for (int i = 0; i < table.Items.Count; i++)
            {
                Rarity rarity = RarityOf(table.Items[i]);
                if (!scores.Has(rarity) && reported.Add(rarity))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, DifficultyConfig.FileName, null, field + "." + Name(rarity),
                        "表 " + table.Name + " 里有稀有度为 " + Name(rarity) + " 的物品(例如 " + table.Items[i].Id + "),战力评分表里必须有它的分值"));
                }
            }
        }

        private static PowerScoreConfig ConfigOf(ContentDatabase content)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (content.Difficulty == null || content.Difficulty.PowerScore == null)
            {
                throw new ArgumentException("内容数据里没有战力评分表(difficulty.json 没有加载成功)。", nameof(content));
            }

            return content.Difficulty.PowerScore;
        }

        private static RarityScoreSet SetFor(PowerScoreConfig config, ContentDef def)
        {
            if (def is ModDef)
            {
                return config.Mod;
            }

            if (def is RelicDef)
            {
                return config.Relic;
            }

            if (def is BoonDef)
            {
                return config.BoonLevel;
            }

            if (def is SkillDef)
            {
                return config.Skill;
            }

            return null;
        }

        private static Rarity RarityOf(ContentDef def)
        {
            return def.Rarity.HasValue ? def.Rarity.Value : Rarity.Common;
        }

        private static string Name(Rarity rarity)
        {
            return rarity.ToString().ToLowerInvariant();
        }
    }
}
