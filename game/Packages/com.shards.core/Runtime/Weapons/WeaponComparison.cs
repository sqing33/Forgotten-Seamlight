using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Core.Weapons
{
    /// <summary>一项数值与另一把武器相比的高低。</summary>
    public enum StatVerdict
    {
        /// <summary>两者相同。</summary>
        Equal = 0,

        /// <summary>这把武器的数值更高。</summary>
        Higher = 1,

        /// <summary>这把武器的数值更低。</summary>
        Lower = 2,

        /// <summary>另一把武器没有这一项(例如拿剑的连击段数去比枪),或者没有可比的武器。</summary>
        NotComparable = 3,
    }

    /// <summary>武器的一项基础数值。</summary>
    public sealed class WeaponStat
    {
        internal WeaponStat(string stat, float value, bool lowerIsBetter)
        {
            Stat = stat;
            Value = value;
            LowerIsBetter = lowerIsBetter;
        }

        /// <summary>数值的标识,见 <see cref="WeaponStatKeys"/>。</summary>
        public string Stat { get; }

        /// <summary>名称的本地化键。</summary>
        public string NameKey
        {
            get { return WeaponStatKeys.NameKey(Stat); }
        }

        public float Value { get; }

        /// <summary>这一项是否越低越好(例如技能冷却)。</summary>
        public bool LowerIsBetter { get; }
    }

    /// <summary>
    /// 一把武器在界面上要展示的全部信息:类型、品质、基础数值、三种操作的说明和模组槽数。
    /// 基础数值按定义和品质计算,不含模组、加成等带来的变化。
    /// </summary>
    public sealed class WeaponInfo
    {
        private readonly List<WeaponStat> _stats = new List<WeaponStat>();

        internal WeaponInfo(WeaponInstance weapon)
        {
            Weapon = weapon;
            DescriptionArgs = weapon.Def.CreateLocArgs();
        }

        public WeaponInstance Weapon { get; }

        public WeaponDef Def
        {
            get { return Weapon.Def; }
        }

        public string NameKey
        {
            get { return Def.NameKey; }
        }

        public WeaponType Type
        {
            get { return Def.Type; }
        }

        /// <summary>武器类型名称的本地化键。</summary>
        public string TypeNameKey
        {
            get { return WeaponTypes.NameKey(Def.Type); }
        }

        /// <summary>武器类别(近战、远程)名称的本地化键。</summary>
        public string CategoryNameKey
        {
            get { return WeaponTypes.CategoryNameKey(Def.Category); }
        }

        /// <summary>品质。界面用统一的稀有度颜色标明。</summary>
        public Rarity Quality
        {
            get { return Weapon.Quality; }
        }

        /// <summary>品质名称的本地化键。</summary>
        public string QualityNameKey
        {
            get { return Rarities.NameKey(Weapon.Quality); }
        }

        /// <summary>模组槽数。</summary>
        public int ModSlots
        {
            get { return Weapon.ModSlotCount; }
        }

        /// <summary>武器说明的本地化键。</summary>
        public string DescKey
        {
            get { return Def.DescKey; }
        }

        /// <summary>普攻说明的本地化键。</summary>
        public string NormalDescKey
        {
            get { return Def.NormalDescKey; }
        }

        /// <summary>专属动作说明的本地化键。</summary>
        public string SpecialDescKey
        {
            get { return Def.SpecialDescKey; }
        }

        /// <summary>武器技能说明的本地化键。</summary>
        public string SkillDescKey
        {
            get { return Def.SkillDescKey; }
        }

        /// <summary>上面几段说明共用的参数。</summary>
        public LocArgs DescriptionArgs { get; }

        /// <summary>基础数值,按固定顺序。</summary>
        public IReadOnlyList<WeaponStat> Stats
        {
            get { return _stats; }
        }

        /// <summary>按标识取一项基础数值;这把武器没有这一项时返回 null。</summary>
        public WeaponStat GetStat(string stat)
        {
            for (int i = 0; i < _stats.Count; i++)
            {
                if (string.Equals(_stats[i].Stat, stat, StringComparison.Ordinal))
                {
                    return _stats[i];
                }
            }

            return null;
        }

        internal void Add(string stat, float value, bool lowerIsBetter)
        {
            _stats.Add(new WeaponStat(stat, value, lowerIsBetter));
        }
    }

    /// <summary>武器比较里的一行:这把武器的一项数值,以及它与当前手持武器相比的高低。</summary>
    public sealed class WeaponComparisonRow
    {
        internal WeaponComparisonRow(WeaponStat stat, WeaponStat other)
        {
            Stat = stat.Stat;
            NameKey = stat.NameKey;
            Value = stat.Value;
            LowerIsBetter = stat.LowerIsBetter;
            if (other == null)
            {
                Verdict = StatVerdict.NotComparable;
                return;
            }

            OtherValue = other.Value;
            float tolerance = 1e-4f * Math.Max(1f, Math.Max(Math.Abs(stat.Value), Math.Abs(other.Value)));
            if (Math.Abs(stat.Value - other.Value) <= tolerance)
            {
                Verdict = StatVerdict.Equal;
            }
            else
            {
                Verdict = stat.Value > other.Value ? StatVerdict.Higher : StatVerdict.Lower;
            }
        }

        public string Stat { get; }

        public string NameKey { get; }

        /// <summary>这把武器的数值。</summary>
        public float Value { get; }

        /// <summary>当前手持武器的数值;不可比时为 null。</summary>
        public float? OtherValue { get; }

        /// <summary>这把武器的数值相对当前手持武器是更高、更低还是相同。</summary>
        public StatVerdict Verdict { get; }

        /// <summary>这一项是否越低越好。</summary>
        public bool LowerIsBetter { get; }

        /// <summary>这一项上这把武器是否更好;相同或不可比时为 null。界面据此决定用"变好"还是"变差"的颜色。</summary>
        public bool? IsBetter
        {
            get
            {
                if (Verdict == StatVerdict.Higher)
                {
                    return !LowerIsBetter;
                }

                if (Verdict == StatVerdict.Lower)
                {
                    return LowerIsBetter;
                }

                return null;
            }
        }
    }

    /// <summary>一把武器与当前手持武器的对比。玩家靠近可拾取的武器,或在三选一界面查看武器时显示。</summary>
    public sealed class WeaponComparison
    {
        private readonly List<WeaponComparisonRow> _rows = new List<WeaponComparisonRow>();

        internal WeaponComparison(WeaponInfo candidate, WeaponInfo current)
        {
            Candidate = candidate;
            Current = current;
            for (int i = 0; i < candidate.Stats.Count; i++)
            {
                WeaponStat stat = candidate.Stats[i];
                _rows.Add(new WeaponComparisonRow(stat, current == null ? null : current.GetStat(stat.Stat)));
            }
        }

        /// <summary>被查看的那把武器。</summary>
        public WeaponInfo Candidate { get; }

        /// <summary>当前手持的武器;手里没有武器时为 null。</summary>
        public WeaponInfo Current { get; }

        /// <summary>逐项对比,顺序与 <see cref="WeaponInfo.Stats"/> 相同。</summary>
        public IReadOnlyList<WeaponComparisonRow> Rows
        {
            get { return _rows; }
        }

        /// <summary>按标识取一行;被查看的武器没有这一项时返回 null。</summary>
        public WeaponComparisonRow GetRow(string stat)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (string.Equals(_rows[i].Stat, stat, StringComparison.Ordinal))
                {
                    return _rows[i];
                }
            }

            return null;
        }
    }

    /// <summary>生成武器的展示信息与对比。</summary>
    public static class WeaponComparer
    {
        /// <summary>一把武器要展示的全部信息。</summary>
        public static WeaponInfo Describe(WeaponInstance weapon)
        {
            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            WeaponDef def = weapon.Def;
            var info = new WeaponInfo(weapon);
            float damage = def.BaseDamage * weapon.QualityDef.DamageScale;
            info.Add(WeaponStatKeys.Damage, damage, false);

            if (def.Combo != null)
            {
                float time = 0f;
                float scale = 0f;
                for (int i = 0; i < def.Combo.Stages.Count; i++)
                {
                    AttackTimelineDef stage = def.Combo.Stages[i];

                    // 连打时每一段在"可以接下一段"的时间点就被下一段取消。
                    time += stage.Windup + stage.Active + (stage.ChainFrom.HasValue ? stage.ChainFrom.Value : stage.Recovery);
                    scale += stage.DamageScale;
                }

                if (time > 0f)
                {
                    info.Add(WeaponStatKeys.AttackRate, def.Combo.Stages.Count / time, false);
                    info.Add(WeaponStatKeys.DamagePerSecond, damage * scale / time, false);
                }

                info.Add(WeaponStatKeys.ComboStages, def.Combo.Stages.Count, false);
            }

            if (def.Shot != null && def.Shot.TotalDuration > 0f)
            {
                float interval = def.Shot.TotalDuration;
                info.Add(WeaponStatKeys.AttackRate, 1f / interval, false);
                info.Add(WeaponStatKeys.DamagePerSecond, damage * def.Shot.DamageScale / interval, false);
            }

            if (def.Magazine != null)
            {
                info.Add(WeaponStatKeys.MagazineCapacity, def.Magazine.Capacity, false);
            }

            float skillScale = def.Skill.Rune != null ? def.Skill.Rune.DamageScale : def.Skill.Timeline.DamageScale;
            info.Add(WeaponStatKeys.SkillDamage, damage * skillScale, false);
            info.Add(WeaponStatKeys.SkillCooldown, def.Skill.Cooldown, true);
            info.Add(WeaponStatKeys.ModSlots, weapon.ModSlotCount, false);
            return info;
        }

        /// <summary>一把武器与另一把(通常是当前手持的)的逐项对比。current 为 null 时每一项都不可比。</summary>
        public static WeaponComparison Compare(WeaponInstance candidate, WeaponInstance current)
        {
            return new WeaponComparison(Describe(candidate), current == null ? null : Describe(current));
        }
    }
}
