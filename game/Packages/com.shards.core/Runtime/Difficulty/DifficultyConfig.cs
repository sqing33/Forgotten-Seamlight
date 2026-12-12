using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 动态难度的全部参数(D14),来自数据目录下的 difficulty.json。
    /// 规格里写明"起始默认值"的数字(跟随系数、倍率范围、高难倍率等)都在这个文件里,代码里不写这些数字。
    /// 所有字段必填:数值只有数据文件这一个出处。
    /// </summary>
    public sealed class DifficultyConfig : IContentConfig
    {
        /// <summary>相对数据根目录的文件名。</summary>
        public const string FileName = "difficulty.json";

        /// <summary>普通房间的跟随系数:难度只跟随"战力相对预期战力的偏差"的这一部分。</summary>
        [JsonProperty(Required = Required.Always)]
        public float FollowCoefficient { get; set; }

        /// <summary>难度倍率的下限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MinMultiplier { get; set; }

        /// <summary>难度倍率的上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxMultiplier { get; set; }

        /// <summary>Boss 房间的跟随系数,低于普通房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BossFollowCoefficient { get; set; }

        /// <summary>高难房间的固定难度倍率(相对同位置的基准难度),不随战力变化。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HardMultiplier { get; set; }

        /// <summary>各层的预期战力曲线与基准难度预算,按层数从 1 起依次排列。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<LayerDifficultyDef> Layers { get; set; }

        /// <summary>数值倍率的折算方式与上下限。</summary>
        [JsonProperty(Required = Required.Always)]
        public StatScalingConfig StatScaling { get; set; }

        /// <summary>预算式编组器的参数。</summary>
        [JsonProperty(Required = Required.Always)]
        public EncounterConfig Encounter { get; set; }

        /// <summary>敌人数据必须满足的公平性约束。</summary>
        [JsonProperty(Required = Required.Always)]
        public EnemyRulesConfig EnemyRules { get; set; }

        /// <summary>高难门出现的概率。</summary>
        [JsonProperty(Required = Required.Always)]
        public HardDoorConfig HardDoor { get; set; }

        /// <summary>战力评分表:每种携带物品按稀有度的分值。</summary>
        [JsonProperty(Required = Required.Always)]
        public PowerScoreConfig PowerScore { get; set; }

        /// <summary>某一层的难度表;没有这一层时返回 null。</summary>
        public LayerDifficultyDef FindLayer(int layer)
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
        }

        public void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
        }

        public void Validate(ContentIssueReporter issues)
        {
            if (!(FollowCoefficient > 0f && FollowCoefficient < 1f))
            {
                issues.Invalid("followCoefficient", "跟随系数必须大于 0 且小于 1(难度只跟随战力偏差的一部分)");
            }

            if (!(BossFollowCoefficient > 0f && BossFollowCoefficient < FollowCoefficient))
            {
                issues.Invalid("bossFollowCoefficient", "Boss 的跟随系数必须大于 0 且低于普通房间的跟随系数 followCoefficient");
            }

            if (!(MinMultiplier > 0f && MinMultiplier <= 1f))
            {
                issues.Invalid("minMultiplier", "难度倍率的下限必须大于 0 且不超过 1");
            }

            if (!(MaxMultiplier >= 1f))
            {
                issues.Invalid("maxMultiplier", "难度倍率的上限不能小于 1");
            }

            if (!(HardMultiplier > MaxMultiplier))
            {
                issues.Invalid("hardMultiplier", "高难倍率必须高于普通房间的倍率上限 maxMultiplier,保证高难房间总是比同位置的普通房间难");
            }

            ValidateLayers(issues);
            StatScaling.Validate(issues, "statScaling");
            Encounter.Validate(issues, "encounter");
            EnemyRules.Validate(issues, "enemyRules");
            HardDoor.Validate(issues, "hardDoor");
            PowerScore.Validate(issues, "powerScore");
        }

        private void ValidateLayers(ContentIssueReporter issues)
        {
            if (Layers == null || Layers.Count == 0)
            {
                issues.Invalid("layers", "至少要有一层的难度表");
                return;
            }

            LayerDifficultyDef previous = null;
            for (int i = 0; i < Layers.Count; i++)
            {
                LayerDifficultyDef layer = Layers[i];
                string prefix = "layers[" + i + "]";
                if (layer == null)
                {
                    issues.Invalid(prefix, "不能为空");
                    previous = null;
                    continue;
                }

                if (layer.Layer != i + 1)
                {
                    issues.Invalid(prefix + ".layer", "层数必须从 1 起依次排列,这里应当是 " + (i + 1) + ",当前为 " + layer.Layer);
                }

                layer.Validate(issues, prefix, previous);
                previous = layer;
            }
        }
    }

    /// <summary>
    /// 高难门出现的概率(difficulty.json 的 hardDoor 一节)。玩家战力高于下一个房间位置的预期战力时,
    /// 概率 = min(maxChance, baseChance + chancePerLead × 领先幅度),领先幅度 = 战力 / 预期战力 − 1;
    /// 战力不高于预期战力时概率为 0。
    /// </summary>
    public sealed class HardDoorConfig
    {
        /// <summary>战力刚刚超过预期战力时的概率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BaseChance { get; set; }

        /// <summary>领先幅度每增加 1(即战力每多出预期战力的 100%)概率增加多少。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ChancePerLead { get; set; }

        /// <summary>概率的上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxChance { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireRange(prefix + ".baseChance", BaseChance, 0f, 1f);
            issues.RequireRange(prefix + ".maxChance", MaxChance, 0f, 1f);
            if (!(MaxChance > 0f))
            {
                issues.Invalid(prefix + ".maxChance", "概率上限必须大于 0:战力领先时要有机会出现高难门");
            }

            if (!(BaseChance <= MaxChance))
            {
                issues.Invalid(prefix + ".baseChance", "起始概率不能高于概率上限 maxChance");
            }

            if (!(ChancePerLead > 0f))
            {
                issues.Invalid(prefix + ".chancePerLead", "必须大于 0:战力领先越多,高难门出现的概率越高");
            }
        }
    }

    /// <summary>一层的预期战力曲线与基准难度预算。</summary>
    public sealed class LayerDifficultyDef
    {
        /// <summary>层数,从 1 起。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Layer { get; set; }

        /// <summary>这一层的战斗类房间(战斗、精英、高难),按玩家经过的先后排列。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<RoomDifficultyDef> Rooms { get; set; }

        /// <summary>这一层的 Boss 房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public BossDifficultyDef Boss { get; set; }

        /// <summary>
        /// 检查这一层:数值为正;预期战力和基准预算都随房间序号增长;
        /// 与上一层相比,同一序号的房间和 Boss 的数值都更高。
        /// </summary>
        public void Validate(ContentIssueReporter issues, string prefix, LayerDifficultyDef previousLayer)
        {
            if (Rooms == null || Rooms.Count == 0)
            {
                issues.Invalid(prefix + ".rooms", "至少要有一个房间位置");
                return;
            }

            for (int r = 0; r < Rooms.Count; r++)
            {
                RoomDifficultyDef room = Rooms[r];
                string roomPrefix = prefix + ".rooms[" + r + "]";
                if (room == null)
                {
                    issues.Invalid(roomPrefix, "不能为空");
                    return;
                }

                issues.RequirePositive(roomPrefix + ".expectedPower", room.ExpectedPower);
                issues.RequirePositive(roomPrefix + ".baseBudget", room.BaseBudget);

                if (r > 0)
                {
                    RoomDifficultyDef before = Rooms[r - 1];
                    if (!(room.ExpectedPower > before.ExpectedPower))
                    {
                        issues.Invalid(roomPrefix + ".expectedPower", "预期战力必须随房间序号增长(要高于前一个房间)");
                    }

                    if (!(room.BaseBudget > before.BaseBudget))
                    {
                        issues.Invalid(roomPrefix + ".baseBudget", "基准预算必须随房间序号增长(要高于前一个房间)");
                    }
                }

                bool comparable = previousLayer != null && previousLayer.Rooms != null && r < previousLayer.Rooms.Count && previousLayer.Rooms[r] != null;
                if (comparable)
                {
                    RoomDifficultyDef below = previousLayer.Rooms[r];
                    if (!(room.ExpectedPower > below.ExpectedPower))
                    {
                        issues.Invalid(roomPrefix + ".expectedPower", "预期战力必须随层数增长(要高于上一层同一序号的房间)");
                    }

                    if (!(room.BaseBudget > below.BaseBudget))
                    {
                        issues.Invalid(roomPrefix + ".baseBudget", "基准预算必须随层数增长(要高于上一层同一序号的房间)");
                    }
                }
            }

            if (Boss == null)
            {
                return;
            }

            issues.RequirePositive(prefix + ".boss.expectedPower", Boss.ExpectedPower);
            RoomDifficultyDef last = Rooms[Rooms.Count - 1];
            if (!(Boss.ExpectedPower > last.ExpectedPower))
            {
                issues.Invalid(prefix + ".boss.expectedPower", "Boss 房间的预期战力必须高于这一层最后一个房间");
            }

            if (previousLayer != null && previousLayer.Boss != null && !(Boss.ExpectedPower > previousLayer.Boss.ExpectedPower))
            {
                issues.Invalid(prefix + ".boss.expectedPower", "Boss 房间的预期战力必须随层数增长(要高于上一层的 Boss)");
            }
        }
    }

    /// <summary>一个战斗类房间位置的预期战力与基准难度。</summary>
    public sealed class RoomDifficultyDef
    {
        /// <summary>预期战力:正常推进到这个位置的玩家通常具有的战力评分。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ExpectedPower { get; set; }

        /// <summary>基准难度预算:编组器在这个位置、难度倍率为 1 时可以花在敌人上的预算。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BaseBudget { get; set; }
    }

    /// <summary>
    /// Boss 房间位置的预期战力。Boss 房间没有预算:它的基准难度就是 Boss 本身,
    /// 动态难度只把倍率折算成生命与伤害。
    /// </summary>
    public sealed class BossDifficultyDef
    {
        [JsonProperty(Required = Required.Always)]
        public float ExpectedPower { get; set; }
    }
}
