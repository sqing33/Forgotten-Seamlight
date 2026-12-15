using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Shards.Core.Data;
using Shards.Core.Enemies;

namespace Shards.Core.Difficulty
{
    /// <summary>编组里的一个敌人。</summary>
    public sealed class EncounterEnemy
    {
        [Newtonsoft.Json.JsonConstructor]
        internal EncounterEnemy(string enemyId, bool isElite, IReadOnlyList<string> affixes, float healthMultiplier, float damageMultiplier, int packId)
        {
            EnemyId = enemyId;
            IsElite = isElite;
            Affixes = affixes;
            HealthMultiplier = healthMultiplier;
            DamageMultiplier = damageMultiplier;
            PackId = packId;
        }

        /// <summary>敌人种类,enemies 表里的 id。</summary>
        public string EnemyId { get; }

        /// <summary>是否是精英。精英总是带至少一个词缀。</summary>
        public bool IsElite { get; }

        /// <summary>带的词缀,affixes 表里的 id;普通敌人为空。</summary>
        public IReadOnlyList<string> Affixes { get; }

        /// <summary>动态难度的生命倍率(不含精英自身的生命加成)。</summary>
        public float HealthMultiplier { get; }

        /// <summary>动态难度的伤害倍率。</summary>
        public float DamageMultiplier { get; }

        /// <summary>
        /// 成群出现的敌人所属的群编号(这份编组里从 0 起);同一群的个体编号相同,总在同一波,应当一起出现。
        /// 不成群的敌人为 -1。
        /// </summary>
        public int PackId { get; }

        /// <summary>这个敌人实际生效的数值(生命、韧性、体型、伤害倍率)。</summary>
        public EnemyStats Resolve(ContentDatabase content)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            return EnemyRules.Resolve(content.Enemies.Get(EnemyId), IsElite, Affixes, HealthMultiplier, DamageMultiplier);
        }
    }

    /// <summary>一波敌人。</summary>
    public sealed class EncounterWave
    {
        [Newtonsoft.Json.JsonConstructor]
        internal EncounterWave(IReadOnlyList<EncounterEnemy> enemies)
        {
            Enemies = enemies;
        }

        public IReadOnlyList<EncounterEnemy> Enemies { get; }
    }

    /// <summary>
    /// 一个房间的敌人编组(D13、D14):在生成通向它的门时定稿,之后不可变。
    /// 门上显示的信息和进房后出现的敌人都读这同一份数据。
    /// </summary>
    public sealed class EncounterPlan
    {
        [Newtonsoft.Json.JsonConstructor]
        internal EncounterPlan(RoomFunction function, float baseBudget, float budget, float compositionCost, float healthMultiplier, float damageMultiplier, IReadOnlyList<EncounterWave> waves)
        {
            Function = function;
            BaseBudget = baseBudget;
            Budget = budget;
            CompositionCost = compositionCost;
            HealthMultiplier = healthMultiplier;
            DamageMultiplier = damageMultiplier;
            Waves = waves;

            int enemies = 0;
            int elites = 0;
            int affixes = 0;
            var kinds = new HashSet<string>(StringComparer.Ordinal);
            for (int w = 0; w < waves.Count; w++)
            {
                IReadOnlyList<EncounterEnemy> list = waves[w].Enemies;
                for (int i = 0; i < list.Count; i++)
                {
                    enemies++;
                    kinds.Add(list[i].EnemyId);
                    affixes += list[i].Affixes.Count;
                    if (list[i].IsElite)
                    {
                        elites++;
                    }
                }
            }

            EnemyCount = enemies;
            EliteCount = elites;
            AffixCount = affixes;
            KindCount = kinds.Count;
        }

        /// <summary>房间功能类型(战斗、精英、高难、Boss)。</summary>
        public RoomFunction Function { get; }

        /// <summary>这个位置的基准预算。Boss 房间为 0。</summary>
        public float BaseBudget { get; }

        /// <summary>这个房间的预算(基准预算 × 难度倍率)。Boss 房间为 0。</summary>
        public float Budget { get; }

        /// <summary>花在数量、种类、精英和词缀上的预算。Boss 房间为 0。</summary>
        public float CompositionCost { get; }

        /// <summary>
        /// 没有花在编组上的零头(预算 − 编组成本),已经折算进生命与伤害倍率。
        /// 只有预算连该类房间的必备内容都买不起时才为负,此时倍率低于 1。
        /// </summary>
        public float Remainder
        {
            get { return Budget - CompositionCost; }
        }

        /// <summary>这个房间里敌人的生命倍率。房间里之后出现的敌人(召唤、分裂)同样适用。</summary>
        public float HealthMultiplier { get; }

        /// <summary>这个房间里敌人的伤害倍率。</summary>
        public float DamageMultiplier { get; }

        /// <summary>各波敌人,按出现的先后排列。</summary>
        public IReadOnlyList<EncounterWave> Waves { get; }

        /// <summary>敌人总数。</summary>
        public int EnemyCount { get; }

        /// <summary>精英数量。</summary>
        public int EliteCount { get; }

        /// <summary>全部精英带的词缀总数。</summary>
        public int AffixCount { get; }

        /// <summary>敌人种类数。</summary>
        public int KindCount { get; }

        /// <summary>
        /// 这份编组的完整文字描述。内容相同的两份编组得到相同的字符串,可以用来比较或记录。
        /// </summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Function)
                .Append(" budget=").Append(Format(Budget))
                .Append(" cost=").Append(Format(CompositionCost))
                .Append(" hp×").Append(Format(HealthMultiplier))
                .Append(" dmg×").Append(Format(DamageMultiplier));
            for (int w = 0; w < Waves.Count; w++)
            {
                sb.Append(" | ");
                IReadOnlyList<EncounterEnemy> list = Waves[w].Enemies;
                for (int i = 0; i < list.Count; i++)
                {
                    EncounterEnemy enemy = list[i];
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }

                    sb.Append(enemy.EnemyId);
                    if (enemy.PackId >= 0)
                    {
                        sb.Append('#').Append(enemy.PackId.ToString(CultureInfo.InvariantCulture));
                    }

                    if (enemy.IsElite)
                    {
                        sb.Append("[elite");
                        for (int a = 0; a < enemy.Affixes.Count; a++)
                        {
                            sb.Append(' ').Append(enemy.Affixes[a]);
                        }

                        sb.Append(']');
                    }
                }
            }

            return sb.ToString();
        }

        private static string Format(float value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
