using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Stats;

namespace Shards.Core.Enemies
{
    /// <summary>
    /// 一个敌人实际生效的数值:定义里的基础值叠加精英版本和动态难度倍率之后的结果。
    /// 游戏层按它创建场景里的敌人;通过 <see cref="EnemyRules.Resolve"/> 得到。
    /// </summary>
    public sealed class EnemyStats
    {
        internal static readonly IReadOnlyList<string> NoAffixes = new List<string>().AsReadOnly();

        internal EnemyStats(string enemyId, bool isElite, IReadOnlyList<string> affixes, float maxHealth, float sizeScale, float damageMultiplier, PoiseDef poise)
        {
            EnemyId = enemyId;
            IsElite = isElite;
            Affixes = affixes;
            MaxHealth = maxHealth;
            SizeScale = sizeScale;
            DamageMultiplier = damageMultiplier;
            Poise = poise;
        }

        /// <summary>敌人种类。</summary>
        public string EnemyId { get; }

        public bool IsElite { get; }

        /// <summary>带的词缀 id;普通敌人为空。</summary>
        public IReadOnlyList<string> Affixes { get; }

        /// <summary>生命上限。</summary>
        public float MaxHealth { get; }

        /// <summary>体型倍率(相对这种敌人的普通版本)。</summary>
        public float SizeScale { get; }

        /// <summary>造成伤害的倍率(动态难度)。</summary>
        public float DamageMultiplier { get; }

        /// <summary>韧性与硬直参数(精英的韧性更高,并有硬直后的免疫时间)。</summary>
        public PoiseDef Poise { get; }
    }

    /// <summary>敌人数据里能够脱离场景计算的规则。</summary>
    public static class EnemyRules
    {
        /// <summary>
        /// 算出一个敌人实际生效的数值。
        /// 生命 = 基础生命 × 精英生命倍率 × 动态难度的生命倍率;韧性和体型只受精英版本影响。
        /// </summary>
        /// <param name="def">敌人定义。</param>
        /// <param name="isElite">是否是精英。</param>
        /// <param name="affixes">带的词缀 id;没有时可以传 null。</param>
        /// <param name="healthMultiplier">动态难度的生命倍率。</param>
        /// <param name="damageMultiplier">动态难度的伤害倍率。</param>
        public static EnemyStats Resolve(EnemyDef def, bool isElite, IReadOnlyList<string> affixes, float healthMultiplier, float damageMultiplier)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (isElite && def.Elite == null)
            {
                throw new ArgumentException("敌人 " + def.Id + " 没有精英版本。", nameof(isElite));
            }

            if (!(healthMultiplier > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(healthMultiplier), "生命倍率必须大于 0。");
            }

            if (!(damageMultiplier > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(damageMultiplier), "伤害倍率必须大于 0。");
            }

            float health = def.Health * healthMultiplier;
            float size = 1f;
            PoiseDef poise = def.Poise;
            if (isElite)
            {
                health *= def.Elite.HealthScale;
                size = def.Elite.SizeScale;
                poise = new PoiseDef
                {
                    Toughness = def.Poise.Toughness * def.Elite.ToughnessScale,
                    StaggerDuration = def.Poise.StaggerDuration,
                    StaggerImmunity = Math.Max(def.Poise.StaggerImmunity, def.Elite.StaggerImmunity),
                    RecoveryDelay = def.Poise.RecoveryDelay,
                    RecoveryPerSecond = def.Poise.RecoveryPerSecond,
                };
            }

            IReadOnlyList<string> ownAffixes = EnemyStats.NoAffixes;
            if (affixes != null && affixes.Count > 0)
            {
                ownAffixes = new List<string>(affixes).AsReadOnly();
            }

            return new EnemyStats(def.Id, isElite, ownAffixes, health, size, damageMultiplier, poise);
        }

        /// <summary>
        /// 按实际生效的数值创建这个敌人的战斗单位:生命、韧性、弱点倍率和伤害倍率都已设好。
        /// 伤害倍率设在"造成的伤害倍率"属性上,所以结算命中时基础伤害直接用攻击定义里的 damage,不要再乘一次。
        /// </summary>
        public static CombatUnit CreateUnit(CombatContext context, string unitId, EnemyDef def, EnemyStats stats)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (stats == null)
            {
                throw new ArgumentNullException(nameof(stats));
            }

            CombatUnit unit = context.CreateUnit(unitId, Faction.Enemy, stats.MaxHealth, stats.Poise);
            unit.Stats.SetBase(StatIds.DamageDealt, stats.DamageMultiplier);
            unit.Stats.SetBase(StatIds.MoveSpeed, def.Movement.Speed);
            if (def.WeakPoint != null && def.WeakPoint.DamageMultiplier.HasValue)
            {
                unit.Stats.SetBase(StatIds.WeakPointDamageTaken, def.WeakPoint.DamageMultiplier.Value);
            }

            return unit;
        }
    }

    /// <summary>
    /// 敌人数据跨表的启动校验:每一次敌方攻击(含 Boss 各阶段缩短后的起手、词缀自带的攻击)的预警时长
    /// 不低于预警下限;Boss 召来的不能是 Boss;各层最低的房间预算买得起该类房间的必备内容。
    /// </summary>
    public static class EnemyDataRules
    {
        public static void Validate(ContentDatabase database, List<ContentIssue> issues)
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
            if (difficulty == null || difficulty.EnemyRules == null)
            {
                // 文件缺失或解析失败,加载阶段已经报过。
                return;
            }

            float minWarning = difficulty.EnemyRules.MinWarning;
            foreach (EnemyDef enemy in database.Enemies.Items)
            {
                CheckEnemyWarnings(database, enemy, minWarning, issues);
            }

            foreach (AffixDef affix in database.Affixes.Items)
            {
                if (affix.Attack != null && affix.Attack.Timeline != null)
                {
                    CheckWarning(ContentTables.Affixes, affix.Id, "attack.timeline.windup", affix.Attack.Timeline.Windup, minWarning, issues);
                }
            }

            CheckBudgets(database, difficulty, issues);
        }

        private static void CheckEnemyWarnings(ContentDatabase database, EnemyDef enemy, float minWarning, List<ContentIssue> issues)
        {
            if (enemy.Attacks != null)
            {
                for (int i = 0; i < enemy.Attacks.Count; i++)
                {
                    EnemyAttackDef attack = enemy.Attacks[i];
                    if (attack != null && attack.Timeline != null)
                    {
                        CheckWarning(ContentTables.Enemies, enemy.Id, "attacks[" + i + "].timeline.windup", attack.Timeline.Windup, minWarning, issues);
                    }
                }
            }

            if (enemy.Boss == null || enemy.Boss.Phases == null)
            {
                return;
            }

            for (int p = 0; p < enemy.Boss.Phases.Count; p++)
            {
                BossPhaseDef phase = enemy.Boss.Phases[p];
                if (phase == null)
                {
                    continue;
                }

                if (phase.Summon != null)
                {
                    EnemyDef summoned;
                    if (database.Enemies.TryGet(phase.Summon.Enemy, out summoned) && summoned.IsBoss)
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, ContentTables.Enemies, enemy.Id, "boss.phases[" + p + "].summon.enemy", "Boss 召来的不能是另一个 Boss:" + summoned.Id));
                    }
                }

                if (phase.Attacks == null || phase.WindupScale == 1f)
                {
                    continue;
                }

                for (int a = 0; a < phase.Attacks.Count; a++)
                {
                    EnemyAttackDef attack = enemy.FindAttack(phase.Attacks[a]);
                    if (attack != null && attack.Timeline != null)
                    {
                        float scaled = attack.Timeline.Windup * phase.WindupScale;
                        CheckWarning(ContentTables.Enemies, enemy.Id, "boss.phases[" + p + "].windupScale", scaled, minWarning, issues);
                    }
                }
            }
        }

        private static void CheckWarning(string table, string id, string field, float warning, float minWarning, List<ContentIssue> issues)
        {
            if (warning < minWarning)
            {
                issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, table, id, field, "预警时长 " + Format(warning) + " 秒低于下限 " + Format(minWarning) + " 秒(difficulty.json 的 enemyRules.minWarning)"));
            }
        }

        /// <summary>
        /// 对每个有通用敌人可用的视角档位,检查各层第一个房间在倍率下限时的预算
        /// 买得起战斗、精英房间的必备内容,高难预算买得起高难房间的必备内容。
        /// </summary>
        private static void CheckBudgets(ContentDatabase database, DifficultyConfig difficulty, List<ContentIssue> issues)
        {
            if (difficulty.Encounter == null || difficulty.Layers == null)
            {
                return;
            }

            float cheapestAffix = float.MaxValue;
            foreach (AffixDef affix in database.Affixes.Items)
            {
                if (affix.Weight > 0f && affix.Cost > 0f)
                {
                    cheapestAffix = Math.Min(cheapestAffix, affix.Cost);
                }
            }

            foreach (ViewMode mode in (ViewMode[])Enum.GetValues(typeof(ViewMode)))
            {
                float cheapestAdd = float.MaxValue;
                float cheapestElite = float.MaxValue;
                foreach (EnemyDef enemy in database.Enemies.Items)
                {
                    bool usable = !enemy.IsBoss && !enemy.IsNative && enemy.SpawnWeight > 0f && enemy.Cost > 0f
                        && enemy.ViewModes != null && enemy.ViewModes.Contains(mode);
                    if (!usable)
                    {
                        continue;
                    }

                    cheapestAdd = Math.Min(cheapestAdd, enemy.Cost * Math.Max(1, enemy.GroupMin));
                    if (enemy.Elite != null)
                    {
                        cheapestElite = Math.Min(cheapestElite, enemy.Cost + enemy.Elite.Cost);
                    }
                }

                if (cheapestAdd == float.MaxValue)
                {
                    continue;
                }

                bool elitesPossible = cheapestElite != float.MaxValue && cheapestAffix != float.MaxValue;
                for (int l = 0; l < difficulty.Layers.Count; l++)
                {
                    LayerDifficultyDef layer = difficulty.Layers[l];
                    if (layer == null || layer.Rooms == null || layer.Rooms.Count == 0 || layer.Rooms[0] == null)
                    {
                        continue;
                    }

                    float baseBudget = layer.Rooms[0].BaseBudget;
                    string field = "layers[" + l + "].rooms[0].baseBudget";
                    CheckBudget(difficulty, RoomFunction.Combat, baseBudget * difficulty.MinMultiplier, cheapestAdd, cheapestElite, cheapestAffix, elitesPossible, mode, field, issues);
                    CheckBudget(difficulty, RoomFunction.Elite, baseBudget * difficulty.MinMultiplier, cheapestAdd, cheapestElite, cheapestAffix, elitesPossible, mode, field, issues);
                    CheckBudget(difficulty, RoomFunction.Hard, baseBudget * difficulty.HardMultiplier, cheapestAdd, cheapestElite, cheapestAffix, elitesPossible, mode, field, issues);
                }
            }
        }

        private static void CheckBudget(DifficultyConfig difficulty, RoomFunction function, float budget, float cheapestAdd, float cheapestElite, float cheapestAffix, bool elitesPossible, ViewMode mode, string field, List<ContentIssue> issues)
        {
            RoomEncounterConfig room = difficulty.Encounter.For(function);
            if (room == null)
            {
                return;
            }

            if (room.MinElites > 0 && !elitesPossible)
            {
                // 没有可用的精英或词缀:编组器会在编组时报错,这里无从比较成本。
                return;
            }

            float required = 0f;
            if (room.MinElites > 0)
            {
                required += room.MinElites * (cheapestElite + cheapestAffix);
            }

            required += Math.Max(0, difficulty.Encounter.MinEnemies - room.MinElites) * cheapestAdd;
            if (budget + 1e-3f < required)
            {
                issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, DifficultyConfig.FileName, null, field,
                    "这一层最低的" + Describe(function) + "预算 " + Format(budget) + " 买不起必备内容(在 " + mode + " 档位至少需要 " + Format(required) + ")"));
            }
        }

        private static string Describe(RoomFunction function)
        {
            switch (function)
            {
                case RoomFunction.Elite: return "精英房间";
                case RoomFunction.Hard: return "高难房间";
                default: return "战斗房间";
            }
        }

        private static string Format(float value)
        {
            return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
