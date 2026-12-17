using System;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 花不掉的预算零头怎么折算成生命与伤害倍率,以及倍率的上下限(dynamic-difficulty"数值调节的上限")。
    /// 折算比例 s = 预算 / 编组成本;生命倍率 = 1 + healthShare × (s − 1),伤害倍率 = 1 + damageShare × (s − 1),
    /// 再分别限制在上下限之内。Boss 没有编组,s 直接取难度倍率。
    /// </summary>
    public sealed class StatScalingConfig
    {
        /// <summary>折算比例里有多少体现在生命上。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealthShare { get; set; }

        /// <summary>折算比例里有多少体现在伤害上。</summary>
        [JsonProperty(Required = Required.Always)]
        public float DamageShare { get; set; }

        /// <summary>生命倍率的上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxHealthMultiplier { get; set; }

        /// <summary>伤害倍率的上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxDamageMultiplier { get; set; }

        /// <summary>下调时生命与伤害倍率的下限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MinMultiplier { get; set; }

        /// <summary>折算比例对应的生命倍率,已限制在上下限之内。</summary>
        public float HealthMultiplier(float scale)
        {
            return Clamp(1f + HealthShare * (scale - 1f), MinMultiplier, MaxHealthMultiplier);
        }

        /// <summary>折算比例对应的伤害倍率,已限制在上下限之内。</summary>
        public float DamageMultiplier(float scale)
        {
            return Clamp(1f + DamageShare * (scale - 1f), MinMultiplier, MaxDamageMultiplier);
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireRange(prefix + ".healthShare", HealthShare, 0f, 1f);
            issues.RequireRange(prefix + ".damageShare", DamageShare, 0f, 1f);
            if (!(HealthShare > 0f || DamageShare > 0f))
            {
                issues.Invalid(prefix + ".healthShare", "生命与伤害至少要有一项参与折算");
            }

            if (!(MaxHealthMultiplier >= 1f))
            {
                issues.Invalid(prefix + ".maxHealthMultiplier", "生命倍率的上限不能小于 1");
            }

            if (!(MaxDamageMultiplier >= 1f))
            {
                issues.Invalid(prefix + ".maxDamageMultiplier", "伤害倍率的上限不能小于 1");
            }

            if (!(MinMultiplier > 0f && MinMultiplier <= 1f))
            {
                issues.Invalid(prefix + ".minMultiplier", "倍率的下限必须大于 0 且不超过 1");
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    /// <summary>某一种房间功能类型的编组参数。</summary>
    public sealed class RoomEncounterConfig
    {
        /// <summary>至少有几个精英(每个精英至少带一个词缀)。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MinElites { get; set; }

        /// <summary>最多有几个精英。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxElites { get; set; }

        /// <summary>每花一笔预算时"加一个精英"相对"加一个普通敌人"(权重 1)的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float EliteWeight { get; set; }

        /// <summary>每花一笔预算时"给已有精英再加一个词缀"相对"加一个普通敌人"(权重 1)的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ExtraAffixWeight { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (MinElites < 0)
            {
                issues.Invalid(prefix + ".minElites", "不能为负");
            }

            if (MaxElites < MinElites)
            {
                issues.Invalid(prefix + ".maxElites", "精英数量的上限不能小于下限");
            }

            issues.RequireNonNegative(prefix + ".eliteWeight", EliteWeight);
            issues.RequireNonNegative(prefix + ".extraAffixWeight", ExtraAffixWeight);
        }
    }

    /// <summary>预算式编组器的参数(D14)。</summary>
    public sealed class EncounterConfig
    {
        /// <summary>一个房间至少有几个敌人。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MinEnemies { get; set; }

        /// <summary>一个房间最多分几波。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxWaves { get; set; }

        /// <summary>一波最多几个敌人。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxEnemiesPerWave { get; set; }

        /// <summary>一波大约几个敌人;敌人总数超过它时分成多波。</summary>
        [JsonProperty(Required = Required.Always)]
        public int TargetEnemiesPerWave { get; set; }

        /// <summary>一个精英最多带几个词缀。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxAffixesPerElite { get; set; }

        /// <summary>房间里还没有的敌人种类被选中的权重倍数;大于 1 时编组倾向于种类更多。</summary>
        [JsonProperty(Required = Required.Always)]
        public float VarietyBonus { get; set; }

        /// <summary>战斗房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public RoomEncounterConfig Combat { get; set; }

        /// <summary>精英房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public RoomEncounterConfig Elite { get; set; }

        /// <summary>高难房间。</summary>
        [JsonProperty(Required = Required.Always)]
        public RoomEncounterConfig Hard { get; set; }

        /// <summary>某种房间功能类型的编组参数;不需要编组的类型(起始、休整、Boss)返回 null。</summary>
        public RoomEncounterConfig For(RoomFunction function)
        {
            switch (function)
            {
                case RoomFunction.Combat: return Combat;
                case RoomFunction.Elite: return Elite;
                case RoomFunction.Hard: return Hard;
                default: return null;
            }
        }

        /// <summary>一个房间最多能容纳多少个敌人。</summary>
        [JsonIgnore]
        public int MaxEnemies
        {
            get { return MaxWaves * MaxEnemiesPerWave; }
        }

        /// <summary>
        /// 房间敌人总数的额外上限；0 表示只受波次容量限制。游戏层按房间面积口径（每房 24–32 只）注入，核心测试数据默认 0 行为不变。
        /// </summary>
        [JsonIgnore]
        public int MaxTotalEnemies { get; set; }

        /// <summary>实际生效的敌人总数上限：单独上限与波次容量取较小值。</summary>
        [JsonIgnore]
        public int EffectiveMaxEnemies
        {
            get { return MaxTotalEnemies > 0 ? Math.Min(MaxTotalEnemies, MaxEnemies) : MaxEnemies; }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (MinEnemies < 1)
            {
                issues.Invalid(prefix + ".minEnemies", "一个房间至少要有 1 个敌人");
            }

            if (MaxWaves < 1)
            {
                issues.Invalid(prefix + ".maxWaves", "至少要有 1 波");
            }

            if (MaxEnemiesPerWave < 1)
            {
                issues.Invalid(prefix + ".maxEnemiesPerWave", "一波至少要能容纳 1 个敌人");
            }

            if (TargetEnemiesPerWave < 1 || TargetEnemiesPerWave > MaxEnemiesPerWave)
            {
                issues.Invalid(prefix + ".targetEnemiesPerWave", "必须在 1 到 maxEnemiesPerWave 之间");
            }

            if (MinEnemies > EffectiveMaxEnemies)
            {
                issues.Invalid(prefix + ".minEnemies", "最少敌人数不能超过房间能容纳的数量(maxWaves × maxEnemiesPerWave)");
            }

            if (MaxAffixesPerElite < 1)
            {
                issues.Invalid(prefix + ".maxAffixesPerElite", "精英至少带一个词缀,上限不能小于 1");
            }

            if (!(VarietyBonus >= 1f))
            {
                issues.Invalid(prefix + ".varietyBonus", "不能小于 1");
            }

            Combat.Validate(issues, prefix + ".combat");
            Elite.Validate(issues, prefix + ".elite");
            Hard.Validate(issues, prefix + ".hard");

            if (Elite.MinElites < 1)
            {
                issues.Invalid(prefix + ".elite.minElites", "精英房间至少要有一个精英");
            }

            if (Hard.MinElites < 1)
            {
                issues.Invalid(prefix + ".hard.minElites", "高难房间至少要有一个带词缀的精英");
            }

            if (Math.Max(Combat.MaxElites, Math.Max(Elite.MaxElites, Hard.MaxElites)) > EffectiveMaxEnemies)
            {
                issues.Invalid(prefix + ".maxWaves", "房间能容纳的敌人数量少于精英数量的上限");
            }
        }
    }

    /// <summary>敌人数据必须满足的公平性约束。</summary>
    public sealed class EnemyRulesConfig
    {
        /// <summary>敌方攻击预警时长的下限(秒)。数据里任何一次敌方攻击的起手都不能短于它。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MinWarning { get; set; }

        /// <summary>
        /// 同一时刻最多有几个敌人处于起手或攻击状态(房间出手令牌的总数,design.md D11)。
        /// 其余敌人保持包围、走位或等待。
        /// </summary>
        public int SimultaneousAttacks { get; set; } = 2;

        /// <summary>
        /// 越肩与第一人称档位下,位于玩家视野外的近战敌人另有一个更小的令牌池,这是它的上限。
        /// 2D 俯视没有"视野外"的概念,不使用它。
        /// </summary>
        public int OffscreenMeleeAttacks { get; set; } = 1;

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".minWarning", MinWarning);
            if (SimultaneousAttacks < 1)
            {
                issues.Invalid(prefix + ".simultaneousAttacks", "同时出手的敌人上限至少要有一个,当前为 " + SimultaneousAttacks);
            }

            if (OffscreenMeleeAttacks < 1)
            {
                issues.Invalid(prefix + ".offscreenMeleeAttacks", "视野外近战敌人的令牌池至少要有一个,当前为 " + OffscreenMeleeAttacks);
            }

            if (OffscreenMeleeAttacks > SimultaneousAttacks)
            {
                issues.Invalid(prefix + ".offscreenMeleeAttacks", "视野外的令牌池不能大于同时出手的总数");
            }
        }
    }
}
