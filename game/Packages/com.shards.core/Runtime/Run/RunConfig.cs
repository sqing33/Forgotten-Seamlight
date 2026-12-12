using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Difficulty;

namespace Shards.Core.Run
{
    /// <summary>
    /// 局编排的全部参数,来自数据目录下的 run.json(单个对象)。
    /// 开局携带、层的编排、门的规则、奖励的发放方式、休整房间的恢复量都在这个文件里,代码里不写这些数字。
    /// 所有字段必填。
    /// </summary>
    public sealed class RunConfig : IContentConfig
    {
        /// <summary>相对数据根目录的文件名。</summary>
        public const string FileName = "run.json";

        /// <summary>
        /// 开局携带的武器,按栏位顺序。第一阶段固定为一把剑和一把枪,不显示选择界面;
        /// 数量不能超过武器携带上限。
        /// </summary>
        [JsonProperty(Required = Required.Always)]
        public List<StartingWeaponDef> StartingWeapons { get; set; }

        /// <summary>各层的编排,按层数从 1 起依次排列。第一阶段只有一层。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<LayerPlanDef> Layers { get; set; }

        /// <summary>清房后提供的门的规则。</summary>
        [JsonProperty(Required = Required.Always)]
        public DoorRulesConfig Doors { get; set; }

        /// <summary>清房奖励的发放方式。</summary>
        [JsonProperty(Required = Required.Always)]
        public RewardsConfig Rewards { get; set; }

        /// <summary>休整房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public RestConfig Rest { get; set; }

        /// <summary>某一层的编排;没有这一层时返回 null。</summary>
        public LayerPlanDef FindLayer(int layer)
        {
            if (Layers == null)
            {
                return null;
            }

            for (int i = 0; i < Layers.Count; i++)
            {
                if (Layers[i] != null && Layers[i].Layer == layer)
                {
                    return Layers[i];
                }
            }

            return null;
        }

        public void CollectReferences(ContentReferenceCollector references)
        {
            if (StartingWeapons != null)
            {
                for (int i = 0; i < StartingWeapons.Count; i++)
                {
                    if (StartingWeapons[i] != null)
                    {
                        references.Add(ContentTables.Weapons, StartingWeapons[i].Weapon, "startingWeapons[" + i + "].weapon");
                    }
                }
            }

            if (Layers == null)
            {
                return;
            }

            for (int i = 0; i < Layers.Count; i++)
            {
                if (Layers[i] != null)
                {
                    Layers[i].CollectReferences(references, "layers[" + i + "]");
                }
            }
        }

        public void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            // 门和奖励界面用到的固定文字:奖励类别名称、高难房间额外回报的名称与说明、治疗奖励的说明、
            // 房间功能类型、难度档和视角档位的名称。
            for (int i = 0; i < RewardCategories.All.Length; i++)
            {
                keys.Add(RewardCategories.NameKey(RewardCategories.All[i]), "reward.category");
            }

            keys.Add(HardRewardBonuses.NameKey(HardRewardBonus.RarityUp), "reward.bonus");
            keys.Add(HardRewardBonuses.DescKey(HardRewardBonus.RarityUp), "reward.bonus");
            keys.Add(HardRewardBonuses.NameKey(HardRewardBonus.ExtraPick), "reward.bonus");
            keys.Add(HardRewardBonuses.DescKey(HardRewardBonus.ExtraPick), "reward.bonus");
            keys.Add(RewardCategories.HealDescKey, "reward.heal");

            for (int i = 0; i < RoomFunctions.All.Length; i++)
            {
                keys.Add(RoomFunctions.NameKey(RoomFunctions.All[i]), "room.function");
            }

            keys.Add(DifficultyTiers.NameKey(DifficultyTier.Normal), "difficulty.tier");
            keys.Add(DifficultyTiers.NameKey(DifficultyTier.Hard), "difficulty.tier");
            for (int i = 0; i < ViewModes.All.Length; i++)
            {
                keys.Add(ViewModes.NameKey(ViewModes.All[i]), "viewmode");
            }
        }

        public void Validate(ContentIssueReporter issues)
        {
            if (StartingWeapons != null)
            {
                for (int i = 0; i < StartingWeapons.Count; i++)
                {
                    if (StartingWeapons[i] == null)
                    {
                        issues.Invalid("startingWeapons[" + i + "]", "不能为空");
                    }
                }
            }

            ValidateLayers(issues);
            Doors.Validate(issues, "doors");
            Rewards.Validate(issues, "rewards");
            Rest.Validate(issues, "rest");
        }

        private void ValidateLayers(ContentIssueReporter issues)
        {
            if (Layers == null || Layers.Count == 0)
            {
                issues.Invalid("layers", "至少要有一层的编排");
                return;
            }

            if (Layers.Count > 1)
            {
                issues.Invalid("layers", "第一阶段只有一层:击败这一层的 Boss 即通关,多层推进属于后续阶段");
            }

            for (int i = 0; i < Layers.Count; i++)
            {
                string prefix = "layers[" + i + "]";
                if (Layers[i] == null)
                {
                    issues.Invalid(prefix, "不能为空");
                    continue;
                }

                if (Layers[i].Layer != i + 1)
                {
                    issues.Invalid(prefix + ".layer", "层数必须从 1 起依次排列,这里应当是 " + (i + 1) + ",当前为 " + Layers[i].Layer);
                }

                Layers[i].Validate(issues, prefix);
            }
        }
    }

    /// <summary>开局携带的一把武器(run.json 的 startingWeapons 一节)。</summary>
    public sealed class StartingWeaponDef
    {
        /// <summary>武器,引用 weapons 表。</summary>
        [JsonProperty(Required = Required.Always)]
        public string Weapon { get; set; }

        /// <summary>品质。build.json 里要配置了这一档。</summary>
        [JsonProperty(Required = Required.Always)]
        public Rarity Quality { get; set; }
    }

    /// <summary>休整房间(run.json 的 rest 一节)。</summary>
    public sealed class RestConfig
    {
        /// <summary>使用恢复点恢复的生命占生命上限的比例。同一个恢复点只能用一次。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealFraction { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (!(HealFraction > 0f && HealFraction <= 1f))
            {
                issues.Invalid(prefix + ".healFraction", "恢复比例必须大于 0 且不超过 1");
            }
        }
    }

    /// <summary>
    /// 一层的编排(run.json 的 layers 一节,D13):起始房间 → combatRooms 个战斗类房间 → 休整 → Boss。
    /// </summary>
    public sealed class LayerPlanDef
    {
        /// <summary>层数,从 1 起。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Layer { get; set; }

        /// <summary>这一层有几个战斗类房间(战斗、精英、高难)。难度表里这一层要有同样多的房间位置。</summary>
        [JsonProperty(Required = Required.Always)]
        public int CombatRooms { get; set; }

        /// <summary>这一层的房间类别池:房间只会是这里列出的"世界 × 视角档位"组合。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<RoomCategoryDef> RoomCategories { get; set; }

        public void CollectReferences(ContentReferenceCollector references, string prefix)
        {
            if (RoomCategories == null)
            {
                return;
            }

            for (int i = 0; i < RoomCategories.Count; i++)
            {
                if (RoomCategories[i] != null)
                {
                    references.Add(ContentTables.Worlds, RoomCategories[i].World, prefix + ".roomCategories[" + i + "].world");
                }
            }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (CombatRooms < 2)
            {
                issues.Invalid(prefix + ".combatRooms", "战斗类房间至少要有 2 个(至少要有一次选门),当前为 " + CombatRooms);
            }

            if (RoomCategories == null || RoomCategories.Count == 0)
            {
                issues.Invalid(prefix + ".roomCategories", "至少要有一个房间类别");
                return;
            }

            var seen = new HashSet<RoomCategory>();
            for (int i = 0; i < RoomCategories.Count; i++)
            {
                string field = prefix + ".roomCategories[" + i + "]";
                if (RoomCategories[i] == null)
                {
                    issues.Invalid(field, "不能为空");
                }
                else if (!seen.Add(RoomCategories[i].ToCategory()))
                {
                    issues.Invalid(field, "房间类别重复:" + RoomCategories[i].ToCategory());
                }
            }
        }
    }

    /// <summary>数据文件里的一个房间类别:世界 id 加视角档位。</summary>
    public sealed class RoomCategoryDef
    {
        /// <summary>碎片世界,引用 worlds 表。</summary>
        [JsonProperty(Required = Required.Always)]
        public string World { get; set; }

        [JsonProperty(Required = Required.Always)]
        public ViewMode ViewMode { get; set; }

        public RoomCategory ToCategory()
        {
            return new RoomCategory(World, ViewMode);
        }
    }

    /// <summary>清房后提供的门的规则(run.json 的 doors 一节)。</summary>
    public sealed class DoorRulesConfig
    {
        /// <summary>选择点最少提供几扇门。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MinDoors { get; set; }

        /// <summary>选择点最多提供几扇门。高难门出现时占用最少门数之外的名额。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxDoors { get; set; }

        /// <summary>最少门数之外的每个名额出现一扇普通门的概率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ExtraDoorChance { get; set; }

        /// <summary>同一个视角档位最多连续出现几个房间。存在其他可用档位时不会超过这个数。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxViewModeStreak { get; set; }

        /// <summary>选择点上一扇非高难的门是精英门的概率。到这一层最后一个选择点还没出现过精英门时必定出现一扇。</summary>
        [JsonProperty(Required = Required.Always)]
        public float EliteDoorChance { get; set; }

        /// <summary>同一次提供的门里最多有几扇精英门。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxEliteDoors { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (MinDoors < 2)
            {
                issues.Invalid(prefix + ".minDoors", "选择点至少要有 2 扇门,当前为 " + MinDoors);
            }

            if (MaxDoors < MinDoors)
            {
                issues.Invalid(prefix + ".maxDoors", "最多门数不能小于最少门数");
            }

            issues.RequireRange(prefix + ".extraDoorChance", ExtraDoorChance, 0f, 1f);
            issues.RequireRange(prefix + ".eliteDoorChance", EliteDoorChance, 0f, 1f);
            if (MaxViewModeStreak < 1)
            {
                issues.Invalid(prefix + ".maxViewModeStreak", "同一档位连续出现的上限至少为 1,当前为 " + MaxViewModeStreak);
            }

            if (MaxEliteDoors < 1)
            {
                issues.Invalid(prefix + ".maxEliteDoors", "每次最多的精英门数至少为 1(每层至少要提供一次精英门),当前为 " + MaxEliteDoors);
            }
        }
    }

    /// <summary>清房奖励的发放方式(run.json 的 rewards 一节)。</summary>
    public sealed class RewardsConfig
    {
        /// <summary>"三选一"展示几个候选。可获得的物品不足这个数时,有几个展示几个。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Choices { get; set; }

        /// <summary>生成门时各奖励类别的权重。权重为 0 的类别不会出现在门上。</summary>
        [JsonProperty(Required = Required.Always)]
        public RewardCategoryWeights CategoryWeights { get; set; }

        /// <summary>治疗奖励恢复的生命占生命上限的比例。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealFraction { get; set; }

        /// <summary>高难房间的额外回报。</summary>
        [JsonProperty(Required = Required.Always)]
        public HardBonusConfig HardBonus { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (Choices < 1)
            {
                issues.Invalid(prefix + ".choices", "候选数量至少为 1,当前为 " + Choices);
            }

            if (!(HealFraction > 0f && HealFraction <= 1f))
            {
                issues.Invalid(prefix + ".healFraction", "治疗比例必须大于 0 且不超过 1");
            }

            CategoryWeights.Validate(issues, prefix + ".categoryWeights");
            HardBonus.Validate(issues, prefix + ".hardBonus");
        }
    }

    /// <summary>各奖励类别在门上出现的权重(run.json 的 rewards.categoryWeights 一节)。</summary>
    public sealed class RewardCategoryWeights
    {
        [JsonProperty(Required = Required.Always)]
        public float Weapon { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Mod { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Relic { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Boon { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Skill { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Heal { get; set; }

        public float Get(RewardCategory category)
        {
            switch (category)
            {
                case RewardCategory.Weapon: return Weapon;
                case RewardCategory.Mod: return Mod;
                case RewardCategory.Relic: return Relic;
                case RewardCategory.Boon: return Boon;
                case RewardCategory.Skill: return Skill;
                case RewardCategory.Heal: return Heal;
                default: return 0f;
            }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            int positive = 0;
            int positiveChoices = 0;
            for (int i = 0; i < RewardCategories.All.Length; i++)
            {
                RewardCategory category = RewardCategories.All[i];
                float weight = Get(category);
                issues.RequireNonNegative(prefix + "." + category.ToString().ToLowerInvariant(), weight);
                if (weight > 0f)
                {
                    positive++;
                    positiveChoices += RewardCategories.IsChoice(category) ? 1 : 0;
                }
            }

            // 同一次提供的门奖励类别互不相同,所以至少要有两种类别可以出现;精英门和高难门只发三选一的类别。
            if (positive < 2)
            {
                issues.Invalid(prefix, "至少要有两种奖励类别的权重大于 0(同一次提供的门奖励类别互不相同)");
            }

            if (positiveChoices < 1)
            {
                issues.Invalid(prefix, "至少要有一种三选一类别的权重大于 0(精英门和高难门只发三选一的奖励)");
            }
        }
    }

    /// <summary>高难房间的额外回报(run.json 的 rewards.hardBonus 一节)。回报的形式在生成门时按权重定下来。</summary>
    public sealed class HardBonusConfig
    {
        /// <summary>"稀有度提升"这种形式的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float RarityUpWeight { get; set; }

        /// <summary>"多选一件"这种形式的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ExtraPickWeight { get; set; }

        /// <summary>"多选一件"可以多选几件。</summary>
        [JsonProperty(Required = Required.Always)]
        public int ExtraPicks { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireNonNegative(prefix + ".rarityUpWeight", RarityUpWeight);
            issues.RequireNonNegative(prefix + ".extraPickWeight", ExtraPickWeight);
            if (!(RarityUpWeight + ExtraPickWeight > 0f))
            {
                issues.Invalid(prefix, "两种回报形式的权重不能都是 0:高难房间必须有额外回报");
            }

            if (ExtraPicks < 1)
            {
                issues.Invalid(prefix + ".extraPicks", "多选的件数至少为 1,当前为 " + ExtraPicks);
            }
        }
    }
}
