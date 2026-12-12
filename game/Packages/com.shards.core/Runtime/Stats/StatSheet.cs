using System;
using System.Collections.Generic;

namespace Shards.Core.Stats
{
    /// <summary>
    /// 属性标识。属性用字符串标识,这样数据表里可以直接写属性名。
    /// 这里列出规则核心自己读取的属性;物品可以使用这里没有列出的属性名,只要读它的行为类认识。
    /// </summary>
    public static class StatIds
    {
        /// <summary>生命上限。</summary>
        public const string MaxHealth = "maxHealth";

        /// <summary>移动速度。</summary>
        public const string MoveSpeed = "moveSpeed";

        /// <summary>造成的直接伤害倍率,基础值 1。</summary>
        public const string DamageDealt = "damageDealt";

        /// <summary>受到的伤害倍率,基础值 1。失衡通过它提高受到的伤害。</summary>
        public const string DamageTaken = "damageTaken";

        /// <summary>暴击率,0 到 1。</summary>
        public const string CritChance = "critChance";

        /// <summary>暴击伤害倍率。</summary>
        public const string CritMultiplier = "critMultiplier";

        /// <summary>命中弱点时造成的伤害倍率,基础值 1。持枪瞄准等效果提高它。</summary>
        public const string WeakPointDamageDealt = "weakPointDamageDealt";

        /// <summary>弱点被命中时受到的伤害倍率。</summary>
        public const string WeakPointDamageTaken = "weakPointDamageTaken";

        /// <summary>造成的状态伤害(燃烧等)倍率,基础值 1。</summary>
        public const string StatusDamageDealt = "statusDamageDealt";

        /// <summary>施加的冻结持续时间倍率,基础值 1。</summary>
        public const string FreezeDurationDealt = "freezeDurationDealt";

        /// <summary>韧性:累计硬直值超过它时进入硬直。</summary>
        public const string Toughness = "toughness";

        /// <summary>造成的硬直值倍率,基础值 1。</summary>
        public const string StaggerDealt = "staggerDealt";

        /// <summary>受到的击退倍率,基础值 1。</summary>
        public const string KnockbackTaken = "knockbackTaken";

        /// <summary>格挡时正面伤害的减免比例,0 到 1。</summary>
        public const string BlockDamageReduction = "blockDamageReduction";

        /// <summary>弹反后下一击加成的倍率,基础值 1(乘在数据表给出的加成幅度上)。</summary>
        public const string ParryBonusScale = "parryBonusScale";

        /// <summary>武器技能冷却时长倍率,基础值 1。</summary>
        public const string WeaponSkillCooldown = "weaponSkillCooldown";

        /// <summary>闪避后摇时长倍率,基础值 1。闪避没有冷却,缩短的是动作的后摇。</summary>
        public const string DodgeRecovery = "dodgeRecovery";

        /// <summary>主动技能冷却时长倍率,基础值 1。</summary>
        public const string ActiveSkillCooldown = "activeSkillCooldown";

        private static readonly HashSet<string> MultiplierStats = new HashSet<string>(StringComparer.Ordinal)
        {
            DamageDealt,
            DamageTaken,
            CritMultiplier,
            WeakPointDamageDealt,
            WeakPointDamageTaken,
            StatusDamageDealt,
            FreezeDurationDealt,
            StaggerDealt,
            KnockbackTaken,
            ParryBonusScale,
            WeaponSkillCooldown,
            DodgeRecovery,
            ActiveSkillCooldown,
        };

        /// <summary>没有设置基础值时使用的缺省基础值:倍率类属性为 1,其余为 0。</summary>
        public static float DefaultBase(string stat)
        {
            return MultiplierStats.Contains(stat) ? 1f : 0f;
        }
    }

    /// <summary>修正器的叠加方式。</summary>
    public enum ModifierKind
    {
        /// <summary>加算:加到基础值上。</summary>
        Add,

        /// <summary>乘算:作为系数乘上去,1.2 表示提高 20%。</summary>
        Multiply,
    }

    /// <summary>一条带来源的修正器。</summary>
    public sealed class StatModifier
    {
        internal StatModifier(StatSheet owner, string stat, ModifierKind kind, float value, object source)
        {
            Owner = owner;
            Stat = stat;
            Kind = kind;
            Value = value;
            Source = source;
        }

        /// <summary>挂在哪张属性表上;被移除后为 null。</summary>
        public StatSheet Owner { get; internal set; }

        public string Stat { get; }

        public ModifierKind Kind { get; }

        public float Value { get; }

        /// <summary>来源(模组、遗物、状态效果、世界规则等)。来源被撤销时修正器一并移除。</summary>
        public object Source { get; }
    }

    /// <summary>
    /// 一个战斗单位(或一把武器)的属性表(D10)。
    /// 属性值 = (基础值 + 全部加算修正器之和) × 全部乘算修正器之积,与修正器添加的先后无关。
    /// 可以有上级属性表:武器的属性表挂在角色的属性表下,取值时两层的修正器一起生效,
    /// 这样"只影响所在武器"的修正器加在武器那一层,"对所有武器生效"的加在角色那一层。
    /// </summary>
    public sealed class StatSheet
    {
        private readonly Dictionary<string, float> _bases = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly List<StatModifier> _modifiers = new List<StatModifier>();

        public StatSheet() : this(null)
        {
        }

        public StatSheet(StatSheet parent)
        {
            Parent = parent;
        }

        /// <summary>上级属性表;没有时为 null。</summary>
        public StatSheet Parent { get; }

        /// <summary>这一层上的全部修正器(不含上级的)。</summary>
        public IReadOnlyList<StatModifier> Modifiers
        {
            get { return _modifiers; }
        }

        /// <summary>这一层的某个属性发生变化(基础值或修正器)时触发,参数是属性标识。</summary>
        public event Action<string> Changed;

        public void SetBase(string stat, float value)
        {
            RequireStat(stat);
            _bases[stat] = value;
            RaiseChanged(stat);
        }

        /// <summary>基础值:本层设置过就用本层的,否则沿上级找,都没有则用缺省基础值。</summary>
        public float GetBase(string stat)
        {
            RequireStat(stat);
            for (StatSheet sheet = this; sheet != null; sheet = sheet.Parent)
            {
                float value;
                if (sheet._bases.TryGetValue(stat, out value))
                {
                    return value;
                }
            }

            return StatIds.DefaultBase(stat);
        }

        /// <summary>属性的最终值。</summary>
        public float Get(string stat)
        {
            float sum = GetBase(stat);
            float product = 1f;
            for (StatSheet sheet = this; sheet != null; sheet = sheet.Parent)
            {
                List<StatModifier> modifiers = sheet._modifiers;
                for (int i = 0; i < modifiers.Count; i++)
                {
                    StatModifier modifier = modifiers[i];
                    if (!string.Equals(modifier.Stat, stat, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (modifier.Kind == ModifierKind.Add)
                    {
                        sum += modifier.Value;
                    }
                    else
                    {
                        product *= modifier.Value;
                    }
                }
            }

            return sum * product;
        }

        /// <summary>添加一条带来源的修正器。</summary>
        public StatModifier Add(string stat, ModifierKind kind, float value, object source)
        {
            RequireStat(stat);
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source), "修正器必须带来源,否则无法按来源撤销。");
            }

            var modifier = new StatModifier(this, stat, kind, value, source);
            _modifiers.Add(modifier);
            RaiseChanged(stat);
            return modifier;
        }

        /// <summary>移除一条修正器。它不在这张表上时返回 false。</summary>
        public bool Remove(StatModifier modifier)
        {
            if (modifier == null || !_modifiers.Remove(modifier))
            {
                return false;
            }

            modifier.Owner = null;
            RaiseChanged(modifier.Stat);
            return true;
        }

        /// <summary>移除这一层上来自某个来源的全部修正器,返回移除的条数。</summary>
        public int RemoveSource(object source)
        {
            if (source == null)
            {
                return 0;
            }

            int removed = 0;
            for (int i = _modifiers.Count - 1; i >= 0; i--)
            {
                StatModifier modifier = _modifiers[i];
                if (Equals(modifier.Source, source))
                {
                    _modifiers.RemoveAt(i);
                    modifier.Owner = null;
                    removed++;
                    RaiseChanged(modifier.Stat);
                }
            }

            return removed;
        }

        private static void RequireStat(string stat)
        {
            if (string.IsNullOrEmpty(stat))
            {
                throw new ArgumentException("属性标识不能为空。", nameof(stat));
            }
        }

        private void RaiseChanged(string stat)
        {
            Action<string> handler = Changed;
            if (handler != null)
            {
                handler(stat);
            }
        }
    }
}
