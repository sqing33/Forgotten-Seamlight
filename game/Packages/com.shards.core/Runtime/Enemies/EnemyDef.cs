using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;

namespace Shards.Core.Enemies
{
    /// <summary>一次敌方攻击以什么方式生效。游戏层据此决定怎么做判定和表现。</summary>
    public enum EnemyAttackDelivery
    {
        /// <summary>近战:生效窗口内用时间轴的判定形状做重叠查询。</summary>
        Melee = 0,

        /// <summary>远程:进入生效窗口时按 <see cref="EnemyAttackDef.Projectile"/> 发射投射物。</summary>
        Projectile = 1,

        /// <summary>突进:生效窗口内沿出手方向直线位移(距离是时间轴的 lunge),途中用判定形状结算。</summary>
        Charge = 2,

        /// <summary>范围:预警显示的范围在生效窗口内整体生效(砸地、爆炸、阵风)。</summary>
        Area = 3,
    }

    /// <summary>一次敌方攻击朝哪里放。方向在起手开始时确定,预警按它显示。</summary>
    public enum EnemyAttackAim
    {
        /// <summary>朝向玩家。</summary>
        Target = 0,

        /// <summary>以自身为中心。</summary>
        Self = 1,

        /// <summary>沿当前风向(只在有风场规则的世界里有意义)。</summary>
        Wind = 2,

        /// <summary>落在起手时玩家所在的地面点(抛射范围攻击,例如投弹手)。</summary>
        Ground = 3,
    }

    /// <summary>弱点的判定方式。</summary>
    public enum WeakPointKind
    {
        /// <summary>背后:按命中来自的方向相对敌人朝向判定,在不能区分部位的视角档位下同样成立。</summary>
        Back = 0,
    }

    /// <summary>一段距离范围(米)。</summary>
    public sealed class EnemyRangeDef
    {
        [JsonProperty(Required = Required.Always)]
        public float Min { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Max { get; set; }

        public bool Contains(float distance)
        {
            return distance >= Min && distance <= Max;
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireNonNegative(prefix + ".min", Min);
            if (!(Max >= Min))
            {
                issues.Invalid(prefix + ".max", "上限不能小于下限");
            }
        }
    }

    /// <summary>敌人的移动参数。</summary>
    public sealed class EnemyMovementDef
    {
        /// <summary>移动速度(米/秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Speed { get; set; }

        /// <summary>
        /// 想要保持的与玩家的距离范围(米)。不填表示一直接近到能出手的距离;
        /// 填了表示太近时后退、太远时接近(例如射手)。
        /// </summary>
        public EnemyRangeDef PreferredRange { get; set; }

        /// <summary>受风场影响的系数:1 表示与其他单位一样,越大受风影响越大(絮团)。</summary>
        public float WindFactor { get; set; } = 1f;

        /// <summary>飞行:可以越过地面障碍,不受导航网格地面连通性限制(飞行者)。</summary>
        public bool Flying { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".speed", Speed);
            issues.RequireNonNegative(prefix + ".windFactor", WindFactor);
            if (PreferredRange != null)
            {
                PreferredRange.Validate(issues, prefix + ".preferredRange");
            }
        }
    }

    /// <summary>盾卫的正面格挡:来自正面一定夹角内的命中被盾挡下,绕到背后才伤得到。</summary>
    public sealed class EnemyGuardDef
    {
        /// <summary>格挡覆盖的正面夹角(度),以敌人正面为中心。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Arc { get; set; }

        public bool Covers(float angleFromFacing)
        {
            float angle = Math.Abs(angleFromFacing) % 360f;
            if (angle > 180f)
            {
                angle = 360f - angle;
            }

            return angle <= Arc * 0.5f;
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (!(Arc > 0f && Arc <= 360f))
            {
                issues.Invalid(prefix + ".arc", "正面格挡的夹角必须大于 0 且不超过 360 度");
            }
        }
    }

    /// <summary>支援者的支援:每隔一段时间治疗范围内的其他敌人。</summary>
    public sealed class EnemySupportDef
    {
        /// <summary>两次支援之间的间隔(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Interval { get; set; }

        /// <summary>支援覆盖的半径(米)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Radius { get; set; }

        /// <summary>每次治疗量占目标生命上限的比例。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealFraction { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".interval", Interval);
            issues.RequirePositive(prefix + ".radius", Radius);
            if (!(HealFraction > 0f && HealFraction <= 1f))
            {
                issues.Invalid(prefix + ".healFraction", "治疗比例必须大于 0 且不超过 1");
            }
        }
    }

    /// <summary>远程攻击发射的投射物。</summary>
    public sealed class EnemyProjectileDef
    {
        /// <summary>飞行速度(米/秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Speed { get; set; }

        /// <summary>存在多久后消失(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Lifetime { get; set; }

        /// <summary>一次发射几发。</summary>
        public int Count { get; set; } = 1;

        /// <summary>多发时散开的总夹角(度)。</summary>
        public float Spread { get; set; }

        /// <summary>投射物的半径(米)。</summary>
        public float Radius { get; set; }

        /// <summary>受风场影响的系数:1 表示与其他投射物一样,越大受风影响越大。</summary>
        public float WindFactor { get; set; } = 1f;

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".speed", Speed);
            issues.RequirePositive(prefix + ".lifetime", Lifetime);
            issues.RequireNonNegative(prefix + ".spread", Spread);
            issues.RequireNonNegative(prefix + ".radius", Radius);
            issues.RequireNonNegative(prefix + ".windFactor", WindFactor);
            if (Count < 1)
            {
                issues.Invalid(prefix + ".count", "一次至少发射 1 发,当前为 " + Count);
            }
        }
    }

    /// <summary>
    /// 敌人的一种攻击:基础伤害、出手距离、出招后的间隙,以及一条攻击时间轴(D8)。
    /// 时间轴的起手时长就是预警时长,判定形状就是预警显示的范围,parryable 决定能否弹反。
    /// </summary>
    public sealed class EnemyAttackDef
    {
        /// <summary>这种攻击在所属敌人内的标识,Boss 的阶段表按它引用。</summary>
        [JsonProperty(Required = Required.Always)]
        public string Id { get; set; }

        [JsonProperty(Required = Required.Always)]
        public EnemyAttackDelivery Delivery { get; set; }

        public EnemyAttackAim Aim { get; set; } = EnemyAttackAim.Target;

        /// <summary>基础伤害;实际伤害 = 基础伤害 × 时间轴的伤害系数 × 动态难度的伤害倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Damage { get; set; }

        /// <summary>与玩家的距离在这个范围内时才会选用这种攻击(米)。不填表示不限。</summary>
        public EnemyRangeDef Range { get; set; }

        /// <summary>出招后的间隙(秒):这段时间内不会再次出手,玩家可以反击。</summary>
        public float Gap { get; set; }

        /// <summary>有多种攻击可用时被选中的权重。</summary>
        public float Weight { get; set; } = 1f;

        [JsonProperty(Required = Required.Always)]
        public AttackTimelineDef Timeline { get; set; }

        /// <summary>投射物参数;只有远程攻击需要。</summary>
        public EnemyProjectileDef Projectile { get; set; }

        /// <summary>预警时长(秒),即时间轴的起手时长。</summary>
        [JsonIgnore]
        public float Warning
        {
            get { return Timeline.Windup; }
        }

        /// <summary>能否被弹反。不可弹反的攻击在预警上带专门的标识。</summary>
        [JsonIgnore]
        public bool Parryable
        {
            get { return Timeline.Parryable; }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (string.IsNullOrEmpty(Id))
            {
                issues.Invalid(prefix + ".id", "攻击的 id 不能为空");
            }

            issues.RequireNonNegative(prefix + ".damage", Damage);
            issues.RequireNonNegative(prefix + ".gap", Gap);
            issues.RequireNonNegative(prefix + ".weight", Weight);
            if (Range != null)
            {
                Range.Validate(issues, prefix + ".range");
            }

            Timeline.Validate(issues, prefix + ".timeline");
            if (!(Timeline.Windup > 0f))
            {
                issues.Invalid(prefix + ".timeline.windup", "敌方攻击必须有预警,起手时长要大于 0");
            }

            if (Delivery == EnemyAttackDelivery.Projectile)
            {
                if (Projectile == null)
                {
                    issues.Invalid(prefix + ".projectile", "远程攻击必须填写投射物参数");
                }
            }
            else if (Projectile != null)
            {
                issues.Invalid(prefix + ".projectile", "只有 delivery 为 projectile 的攻击才能填写投射物参数");
            }

            if (Projectile != null)
            {
                Projectile.Validate(issues, prefix + ".projectile");
            }

            if (Delivery == EnemyAttackDelivery.Charge && !(Timeline.Lunge > 0f))
            {
                issues.Invalid(prefix + ".timeline.lunge", "突进攻击必须有突进距离");
            }
        }
    }

    /// <summary>弱点定义。</summary>
    public sealed class WeakPointDef
    {
        [JsonProperty(Required = Required.Always)]
        public WeakPointKind Kind { get; set; }

        /// <summary>弱点覆盖的夹角(度),以敌人的正后方为中心。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Arc { get; set; }

        /// <summary>命中弱点时受到的伤害倍率。不填时用 combat.json 里的通用弱点倍率。</summary>
        public float? DamageMultiplier { get; set; }

        /// <summary>
        /// 一次命中是否打在弱点上。
        /// </summary>
        /// <param name="angleFromFacing">
        /// 攻击来自的方向与敌人正面朝向的夹角(度):0 表示攻击者在正前方,180 表示在正后方。由游戏层算出。
        /// </param>
        public bool IsHit(float angleFromFacing)
        {
            float angle = Math.Abs(angleFromFacing) % 360f;
            if (angle > 180f)
            {
                angle = 360f - angle;
            }

            return angle >= 180f - Arc * 0.5f;
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (!(Arc > 0f && Arc <= 360f))
            {
                issues.Invalid(prefix + ".arc", "弱点夹角必须大于 0 且不超过 360 度");
            }

            if (DamageMultiplier.HasValue && !(DamageMultiplier.Value > 1f))
            {
                issues.Invalid(prefix + ".damageMultiplier", "弱点伤害倍率必须大于 1");
            }
        }
    }

    /// <summary>这种敌人的精英版本:体型更大、生命和韧性更高,硬直后有免疫时间。精英总是带至少一个词缀。</summary>
    public sealed class EliteDef
    {
        /// <summary>精英化的编组成本(在敌人本身的成本之上另加,不含词缀)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Cost { get; set; }

        /// <summary>生命倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealthScale { get; set; }

        /// <summary>韧性倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ToughnessScale { get; set; }

        /// <summary>体型倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public float SizeScale { get; set; }

        /// <summary>硬直结束后不可再次硬直的时间(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float StaggerImmunity { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".cost", Cost);
            if (!(HealthScale > 1f))
            {
                issues.Invalid(prefix + ".healthScale", "精英的生命必须高于普通版本(倍率大于 1)");
            }

            if (!(ToughnessScale > 1f))
            {
                issues.Invalid(prefix + ".toughnessScale", "精英的韧性必须高于普通版本(倍率大于 1)");
            }

            if (!(SizeScale > 1f))
            {
                issues.Invalid(prefix + ".sizeScale", "精英的体型必须大于普通版本(倍率大于 1)");
            }

            issues.RequirePositive(prefix + ".staggerImmunity", StaggerImmunity);
        }
    }

    /// <summary>成群出现的提示:这种敌人总是以一群为单位编入同一波(絮团)。</summary>
    public sealed class EnemyGroupDef
    {
        /// <summary>一群最少几个。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Min { get; set; }

        /// <summary>一群最多几个。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Max { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (Min < 1)
            {
                issues.Invalid(prefix + ".min", "一群至少 1 个,当前为 " + Min);
            }

            if (Max < Min)
            {
                issues.Invalid(prefix + ".max", "上限不能小于下限");
            }
        }
    }

    /// <summary>Boss 在某个阶段召来的敌人。</summary>
    public sealed class BossSummonDef
    {
        /// <summary>召来的敌人 id,引用 enemies 表。</summary>
        [JsonProperty(Required = Required.Always)]
        public string Enemy { get; set; }

        /// <summary>每次召来几个。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Count { get; set; }

        /// <summary>两次召唤的间隔(秒)。进入该阶段时先召一次。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Interval { get; set; }

        /// <summary>场上由召唤而来的敌人达到这个数量时不再召唤。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxAlive { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (Count < 1)
            {
                issues.Invalid(prefix + ".count", "每次至少召来 1 个,当前为 " + Count);
            }

            issues.RequirePositive(prefix + ".interval", Interval);
            if (MaxAlive < Count)
            {
                issues.Invalid(prefix + ".maxAlive", "同时存在的上限不能小于每次召来的数量");
            }
        }
    }

    /// <summary>Boss 的一个阶段。</summary>
    public sealed class BossPhaseDef
    {
        /// <summary>生命比例降到这个值时进入本阶段;第一个阶段为 1。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealthThreshold { get; set; }

        /// <summary>本阶段使用的攻击,引用所属敌人 attacks 里的 id。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<string> Attacks { get; set; }

        /// <summary>出招间隙的倍率:小于 1 表示出招更快。</summary>
        public float GapScale { get; set; } = 1f;

        /// <summary>起手(预警)时长的倍率。缩短后的预警仍然不能低于预警下限,由启动校验保证。</summary>
        public float WindupScale { get; set; } = 1f;

        /// <summary>本阶段召来的敌人;不召唤时不填。</summary>
        public BossSummonDef Summon { get; set; }
    }

    /// <summary>Boss 的阶段表(D11)。动态难度不会改动这里的任何内容。</summary>
    public sealed class BossDef
    {
        /// <summary>各阶段,按出现的先后排列。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<BossPhaseDef> Phases { get; set; }

        /// <summary>转阶段演出的时长(秒),期间玩家和 Boss 都带无敌标记。</summary>
        [JsonProperty(Required = Required.Always)]
        public float TransitionDuration { get; set; }

        /// <summary>阶段数量。</summary>
        [JsonIgnore]
        public int PhaseCount
        {
            get { return Phases == null ? 0 : Phases.Count; }
        }

        /// <summary>给定生命比例(0 到 1)时应当处于第几个阶段,从 0 起。</summary>
        public int PhaseIndexAt(float healthFraction)
        {
            int index = 0;
            for (int i = 1; i < Phases.Count; i++)
            {
                if (healthFraction <= Phases[i].HealthThreshold)
                {
                    index = i;
                }
            }

            return index;
        }
    }

    /// <summary>
    /// 敌人定义(enemies.json):生命、韧性、移动、攻击时间轴、弱点、编组成本、可出现的世界与视角档位、
    /// 成群提示、精英版本;Boss 另有阶段表。运行时的行为(状态机、导航)在游戏层,按 id 绑定。
    /// </summary>
    public sealed class EnemyDef : ContentDef
    {
        /// <summary>生命上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Health { get; set; }

        /// <summary>韧性与硬直参数。</summary>
        [JsonProperty(Required = Required.Always)]
        public PoiseDef Poise { get; set; }

        [JsonProperty(Required = Required.Always)]
        public EnemyMovementDef Movement { get; set; }

        /// <summary>这种敌人会用的全部攻击。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<EnemyAttackDef> Attacks { get; set; }

        /// <summary>弱点;没有弱点时不填。</summary>
        public WeakPointDef WeakPoint { get; set; }

        /// <summary>正面格挡(盾卫);没有时不填。</summary>
        public EnemyGuardDef Guard { get; set; }

        /// <summary>支援同伴(支援者);没有时不填。</summary>
        public EnemySupportDef Support { get; set; }

        /// <summary>编组成本:编组器把一个这种敌人编进房间要花的预算。Boss 不参与编组,不填。</summary>
        public float Cost { get; set; }

        /// <summary>编组器随机选敌人时的权重;0 表示不会被编组器选中(只由召唤等方式出现)。</summary>
        public float SpawnWeight { get; set; } = 1f;

        /// <summary>成群出现的提示;单个出现的敌人不填。</summary>
        public EnemyGroupDef Group { get; set; }

        /// <summary>一个房间里最多编入几个;0 表示不限。</summary>
        public int MaxPerRoom { get; set; }

        /// <summary>精英版本;不能成为精英的敌人不填。</summary>
        public EliteDef Elite { get; set; }

        /// <summary>
        /// 可以出现的碎片世界 id。为空表示通用敌人,在所有世界出现;
        /// 填了表示原生敌人,只在列出的世界出现。
        /// </summary>
        public List<string> Worlds { get; set; } = new List<string>();

        /// <summary>可以出现的视角档位。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<ViewMode> ViewModes { get; set; }

        /// <summary>Boss 的阶段表;普通敌人不填。</summary>
        public BossDef Boss { get; set; }

        [JsonIgnore]
        public bool IsBoss
        {
            get { return Boss != null; }
        }

        [JsonIgnore]
        public bool CanBeElite
        {
            get { return Elite != null; }
        }

        /// <summary>是否是只在特定世界出现的原生敌人。</summary>
        [JsonIgnore]
        public bool IsNative
        {
            get { return Worlds != null && Worlds.Count > 0; }
        }

        /// <summary>一群最少几个;不成群的敌人为 1。</summary>
        [JsonIgnore]
        public int GroupMin
        {
            get { return Group == null ? 1 : Group.Min; }
        }

        /// <summary>一群最多几个;不成群的敌人为 1。</summary>
        [JsonIgnore]
        public int GroupMax
        {
            get { return Group == null ? 1 : Group.Max; }
        }

        /// <summary>这种敌人能否出现在给定碎片世界、给定视角档位的房间里。</summary>
        public bool AppearsIn(string worldId, ViewMode viewMode)
        {
            if (ViewModes == null || !ViewModes.Contains(viewMode))
            {
                return false;
            }

            return !IsNative || Worlds.Contains(worldId);
        }

        /// <summary>按 id 取一种攻击;不存在时返回 null。</summary>
        public EnemyAttackDef FindAttack(string attackId)
        {
            if (Attacks == null)
            {
                return null;
            }

            for (int i = 0; i < Attacks.Count; i++)
            {
                if (Attacks[i] != null && string.Equals(Attacks[i].Id, attackId, StringComparison.Ordinal))
                {
                    return Attacks[i];
                }
            }

            return null;
        }

        public override void CollectReferences(ContentReferenceCollector references)
        {
            base.CollectReferences(references);
            if (Boss == null || Boss.Phases == null)
            {
                return;
            }

            for (int i = 0; i < Boss.Phases.Count; i++)
            {
                BossPhaseDef phase = Boss.Phases[i];
                if (phase != null && phase.Summon != null)
                {
                    references.Add(ContentTables.Enemies, phase.Summon.Enemy, "boss.phases[" + i + "].summon.enemy");
                }
            }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            issues.RequirePositive("health", Health);
            Poise.Validate(issues, "poise");
            Movement.Validate(issues, "movement");
            ValidateAttacks(issues);
            ValidateAvailability(issues);

            if (WeakPoint != null)
            {
                WeakPoint.Validate(issues, "weakPoint");
            }

            if (Guard != null)
            {
                Guard.Validate(issues, "guard");
            }

            if (Support != null)
            {
                Support.Validate(issues, "support");
            }

            if (IsBoss)
            {
                ValidateBoss(issues);
            }
            else
            {
                ValidateRegular(issues);
            }
        }

        private void ValidateAttacks(ContentIssueReporter issues)
        {
            if (Attacks == null || Attacks.Count == 0)
            {
                issues.Invalid("attacks", "每种敌人至少要有一种带预警的攻击");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Attacks.Count; i++)
            {
                EnemyAttackDef attack = Attacks[i];
                string prefix = "attacks[" + i + "]";
                if (attack == null)
                {
                    issues.Invalid(prefix, "不能为空");
                    continue;
                }

                attack.Validate(issues, prefix);
                if (!string.IsNullOrEmpty(attack.Id) && !seen.Add(attack.Id))
                {
                    issues.Invalid(prefix + ".id", "同一个敌人的攻击 id 不能重复:" + attack.Id);
                }

                if (!(attack.Gap > 0f))
                {
                    issues.Invalid(prefix + ".gap", "出招之后必须留有可被攻击的间隙(大于 0)");
                }
            }
        }

        private void ValidateAvailability(ContentIssueReporter issues)
        {
            if (ViewModes == null || ViewModes.Count == 0)
            {
                issues.Invalid("viewModes", "至少要能出现在一个视角档位");
            }
            else
            {
                var modes = new HashSet<ViewMode>();
                for (int i = 0; i < ViewModes.Count; i++)
                {
                    if (!modes.Add(ViewModes[i]))
                    {
                        issues.Invalid("viewModes[" + i + "]", "视角档位重复:" + ViewModes[i]);
                    }
                }
            }

            if (Worlds != null)
            {
                var worlds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < Worlds.Count; i++)
                {
                    if (string.IsNullOrEmpty(Worlds[i]))
                    {
                        issues.Invalid("worlds[" + i + "]", "世界 id 不能为空");
                    }
                    else if (!worlds.Add(Worlds[i]))
                    {
                        issues.Invalid("worlds[" + i + "]", "世界 id 重复:" + Worlds[i]);
                    }
                }
            }
        }

        private void ValidateRegular(ContentIssueReporter issues)
        {
            issues.RequirePositive("cost", Cost);
            issues.RequireNonNegative("spawnWeight", SpawnWeight);
            if (Group != null)
            {
                Group.Validate(issues, "group");
            }

            if (MaxPerRoom < 0)
            {
                issues.Invalid("maxPerRoom", "不能为负;0 表示不限");
            }
            else if (MaxPerRoom > 0 && MaxPerRoom < GroupMin)
            {
                issues.Invalid("maxPerRoom", "房间上限不能小于一群的最少数量");
            }

            if (Elite != null)
            {
                Elite.Validate(issues, "elite");
            }
        }

        private void ValidateBoss(ContentIssueReporter issues)
        {
            if (Elite != null)
            {
                issues.Invalid("elite", "Boss 没有精英版本");
            }

            if (Group != null)
            {
                issues.Invalid("group", "Boss 不成群出现");
            }

            if (!(Poise.StaggerImmunity > 0f))
            {
                issues.Invalid("poise.staggerImmunity", "Boss 硬直结束后必须有一段不可再次硬直的时间");
            }

            issues.RequirePositive("boss.transitionDuration", Boss.TransitionDuration);

            if (Boss.Phases == null || Boss.Phases.Count < 2)
            {
                issues.Invalid("boss.phases", "Boss 至少要有两个阶段");
                return;
            }

            bool hasUnparryable = false;
            if (Attacks != null)
            {
                for (int i = 0; i < Attacks.Count; i++)
                {
                    if (Attacks[i] != null && Attacks[i].Timeline != null && !Attacks[i].Timeline.Parryable)
                    {
                        hasUnparryable = true;
                    }
                }

                if (Attacks.Count < 2)
                {
                    issues.Invalid("attacks", "Boss 必须有多种攻击");
                }
            }

            if (!hasUnparryable)
            {
                issues.Invalid("attacks", "Boss 的攻击里必须包含不可弹反的攻击");
            }

            HashSet<string> previousSet = null;
            for (int p = 0; p < Boss.Phases.Count; p++)
            {
                BossPhaseDef phase = Boss.Phases[p];
                string prefix = "boss.phases[" + p + "]";
                if (phase == null)
                {
                    issues.Invalid(prefix, "不能为空");
                    previousSet = null;
                    continue;
                }

                if (p == 0)
                {
                    if (phase.HealthThreshold != 1f)
                    {
                        issues.Invalid(prefix + ".healthThreshold", "第一个阶段从满生命开始,阈值必须是 1");
                    }
                }
                else if (!(phase.HealthThreshold > 0f && phase.HealthThreshold < Boss.Phases[p - 1].HealthThreshold))
                {
                    issues.Invalid(prefix + ".healthThreshold", "阶段分界必须大于 0 且低于上一个阶段的分界");
                }

                issues.RequirePositive(prefix + ".gapScale", phase.GapScale);
                issues.RequirePositive(prefix + ".windupScale", phase.WindupScale);
                if (phase.Summon != null)
                {
                    phase.Summon.Validate(issues, prefix + ".summon");
                }

                var set = new HashSet<string>(StringComparer.Ordinal);
                if (phase.Attacks == null || phase.Attacks.Count == 0)
                {
                    issues.Invalid(prefix + ".attacks", "每个阶段至少要有一种攻击");
                }
                else
                {
                    for (int a = 0; a < phase.Attacks.Count; a++)
                    {
                        string attackId = phase.Attacks[a];
                        if (FindAttack(attackId) == null)
                        {
                            issues.Invalid(prefix + ".attacks[" + a + "]", "引用的攻击 " + attackId + " 不在这个 Boss 的 attacks 里");
                        }
                        else if (!set.Add(attackId))
                        {
                            issues.Invalid(prefix + ".attacks[" + a + "]", "同一阶段里攻击重复:" + attackId);
                        }
                    }
                }

                if (previousSet != null && set.SetEquals(previousSet))
                {
                    issues.Invalid(prefix + ".attacks", "进入新阶段必须改变攻击方式:攻击的集合不能与上一个阶段完全相同");
                }

                previousSet = set;
            }
        }
    }
}
