using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>物品说明里的一段文字:可选的小标题、正文的本地化键,以及正文用到的参数。</summary>
    public sealed class ItemText
    {
        internal ItemText(string labelKey, string textKey, LocArgs args)
        {
            LabelKey = labelKey;
            TextKey = textKey;
            Args = args;
        }

        /// <summary>小标题的本地化键(例如模组说明里的"近战""远程");没有小标题时为 null。</summary>
        public string LabelKey { get; }

        /// <summary>正文的本地化键。</summary>
        public string TextKey { get; }

        /// <summary>正文的参数,交给本地化查表;说明里的数字都来自数据。</summary>
        public LocArgs Args { get; }
    }

    /// <summary>
    /// 一件物品在界面上要展示的内容,以及它与玩家现有构筑的关系。
    /// 三选一界面、替换确认界面和构筑面板都用它:名称、稀有度、标签、完整效果说明,
    /// 是否"可升级"、是否"会激活共鸣"。
    /// </summary>
    public sealed class ItemCard
    {
        private static readonly ResonancePreview[] NoPreviews = new ResonancePreview[0];
        private static readonly CombinationPreview[] NoCombinationPreviews = new CombinationPreview[0];

        internal ItemCard(ContentDef def, ItemKind kind)
        {
            Def = def;
            Kind = kind;
            Tags = new List<TagDef>();
            Texts = new List<ItemText>();
            ActivatesResonances = NoPreviews;
            ActivatesCombinations = NoCombinationPreviews;
        }

        public ContentDef Def { get; }

        public ItemKind Kind { get; }

        /// <summary>物品种类名称的本地化键。</summary>
        public string KindNameKey
        {
            get { return ItemKinds.NameKey(Kind); }
        }

        /// <summary>名称的本地化键。</summary>
        public string NameKey
        {
            get { return Def.NameKey; }
        }

        /// <summary>稀有度(武器是品质)。界面用统一的颜色标识。</summary>
        public Rarity Rarity { get; internal set; }

        /// <summary>稀有度名称的本地化键。</summary>
        public string RarityNameKey
        {
            get { return Rarities.NameKey(Rarity); }
        }

        /// <summary>标签。</summary>
        public List<TagDef> Tags { get; }

        /// <summary>完整的效果说明,按显示顺序。模组的近战、远程效果各占一段。</summary>
        public List<ItemText> Texts { get; }

        /// <summary>玩家现在能否获得它(已满级的加成、已携带的遗物、已装着的技能不能)。</summary>
        public bool CanAcquire { get; internal set; }

        /// <summary>选它是否是给已拥有的加成升级("可升级"的标示)。</summary>
        public bool IsUpgrade { get; internal set; }

        /// <summary>加成:玩家现在的等级(没有时为 0)。其他物品为 0。</summary>
        public int CurrentLevel { get; internal set; }

        /// <summary>加成:这张卡片展示的是哪一级的效果。其他物品为 0。</summary>
        public int ShownLevel { get; internal set; }

        /// <summary>加成:最高等级。其他物品为 0。</summary>
        public int MaxLevel { get; internal set; }

        /// <summary>获得它会激活(或升档)的共鸣("会激活共鸣"的标示);没有时为空。</summary>
        public IReadOnlyList<ResonancePreview> ActivatesResonances { get; internal set; }

        /// <summary>获得它可以达成的已登记指定组合("可组成组合"的标示);没有时为空。</summary>
        public IReadOnlyList<CombinationPreview> ActivatesCombinations { get; internal set; }

        /// <summary>武器:要展示的类型、品质、基础数值等;其他物品为 null。</summary>
        public WeaponInfo Weapon { get; internal set; }

        /// <summary>武器:与当前手持武器的逐项对比;其他物品为 null。</summary>
        public WeaponComparison Comparison { get; internal set; }
    }

    /// <summary>生成物品卡片。</summary>
    public static class ItemCards
    {
        /// <summary>
        /// 一件候选物品(模组、遗物、加成或主动技能)的卡片,并标出它与玩家现有构筑的关系。
        /// 加成展示的是选了之后会达到的那一级的效果。build 为 null 时只展示物品本身。
        /// </summary>
        public static ItemCard ForOffer(ContentDef def, PlayerBuild build)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            ItemKind? kind = ItemKinds.Of(def);
            if (!kind.HasValue || kind.Value == ItemKind.Weapon)
            {
                throw new ArgumentException("这条定义不是模组、遗物、加成或主动技能:" + def.Id, nameof(def));
            }

            var boon = def as BoonDef;
            int current = boon != null && build != null ? build.Boons.LevelOf(boon.Id) : 0;
            int shown = boon != null ? Math.Min(boon.MaxLevel, current + 1) : 0;
            ItemCard card = Create(def, kind.Value, shown, build);
            if (boon != null)
            {
                card.CurrentLevel = current;
                card.IsUpgrade = current > 0 && current < boon.MaxLevel;
            }

            card.CanAcquire = build == null || build.CanAcquire(def);
            if (build != null)
            {
                card.ActivatesResonances = build.Resonances.Preview(def);
                card.ActivatesCombinations = build.Combinations.Preview(def);
            }

            return card;
        }

        /// <summary>玩家已经拥有的一个加成的卡片,展示它当前等级的效果。</summary>
        public static ItemCard ForOwned(BoonInstance boon, PlayerBuild build)
        {
            if (boon == null)
            {
                throw new ArgumentNullException(nameof(boon));
            }

            ItemCard card = Create(boon.Def, ItemKind.Boon, boon.Level, build);
            card.CurrentLevel = boon.Level;
            return card;
        }

        /// <summary>玩家已经拥有的模组、遗物或主动技能的卡片(用于构筑面板和替换确认)。</summary>
        public static ItemCard ForOwned(ContentDef def, PlayerBuild build)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            ItemKind? kind = ItemKinds.Of(def);
            if (!kind.HasValue || kind.Value == ItemKind.Weapon)
            {
                throw new ArgumentException("这条定义不是模组、遗物、加成或主动技能:" + def.Id, nameof(def));
            }

            var boon = def as BoonDef;
            int level = boon != null && build != null ? Math.Max(1, build.Boons.LevelOf(boon.Id)) : (boon != null ? 1 : 0);
            ItemCard card = Create(def, kind.Value, level, build);
            card.CurrentLevel = level;
            return card;
        }

        /// <summary>
        /// 一把武器的卡片:类型、品质、基础数值、三种操作的说明、模组槽数,以及与当前手持武器的对比。
        /// </summary>
        public static ItemCard ForWeapon(WeaponInstance weapon)
        {
            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            var card = new ItemCard(weapon.Def, ItemKind.Weapon);
            card.Rarity = weapon.Quality;
            card.CanAcquire = !weapon.IsCarried;
            WeaponInstance held = weapon.Build.Weapons.Held;
            card.Comparison = WeaponComparer.Compare(weapon, ReferenceEquals(held, weapon) ? null : held);
            card.Weapon = card.Comparison.Candidate;
            LocArgs args = card.Weapon.DescriptionArgs;
            card.Texts.Add(new ItemText(null, weapon.Def.DescKey, args));
            WeaponIntrinsicDef intrinsic = weapon.QualityDef != null ? weapon.QualityDef.Intrinsic : null;
            if (intrinsic != null)
            {
                card.Texts.Add(new ItemText(WeaponIntrinsicKeys.Label, intrinsic.DescKey, intrinsic.CreateLocArgs()));
            }

            card.Texts.Add(new ItemText(AttackActionKeys.Normal, weapon.Def.NormalDescKey, args));
            card.Texts.Add(new ItemText(AttackActionKeys.Special, weapon.Def.SpecialDescKey, args));
            card.Texts.Add(new ItemText(AttackActionKeys.WeaponSkill, weapon.Def.SkillDescKey, args));
            return card;
        }

        private static ItemCard Create(ContentDef def, ItemKind kind, int boonLevel, PlayerBuild build)
        {
            var card = new ItemCard(def, kind);
            card.Rarity = def.Rarity.HasValue ? def.Rarity.Value : Rarity.Common;
            card.CanAcquire = true;
            if (build != null && def.Tags != null)
            {
                for (int i = 0; i < def.Tags.Count; i++)
                {
                    TagDef tag;
                    if (build.Content.Tags.TryGet(def.Tags[i], out tag))
                    {
                        card.Tags.Add(tag);
                    }
                }
            }

            var mod = def as ModDef;
            var boon = def as BoonDef;
            if (mod != null)
            {
                // 模组的说明同时写出它在各类别武器上的效果。
                LocArgs args = mod.CreateLocArgs();
                AddText(card, WeaponTypes.CategoryNameKey(WeaponCategory.Melee), mod.MeleeDescKey, args);
                AddText(card, WeaponTypes.CategoryNameKey(WeaponCategory.Ranged), mod.RangedDescKey, args);
                AddText(card, WeaponTypes.CategoryNameKey(WeaponCategory.Casting), mod.CastingDescKey, args);
            }
            else if (boon != null)
            {
                card.ShownLevel = boonLevel;
                card.MaxLevel = boon.MaxLevel;
                AddText(card, BoonTargets.NameKey(boon.Target), boon.DescKey, boon.CreateLocArgs(boonLevel));
            }
            else
            {
                AddText(card, null, def.DescKey, def.CreateLocArgs());
            }

            return card;
        }

        private static void AddText(ItemCard card, string labelKey, string textKey, LocArgs args)
        {
            if (!string.IsNullOrEmpty(textKey))
            {
                card.Texts.Add(new ItemText(labelKey, textKey, args));
            }
        }
    }

    /// <summary>武器固有效果(传说品质)在构筑卡里的小标题。</summary>
    public static class WeaponIntrinsicKeys
    {
        public const string Label = "weapon.intrinsic.label";
    }

    /// <summary>武器三种操作名称的本地化键。</summary>
    public static class AttackActionKeys
    {
        /// <summary>普攻。</summary>
        public const string Normal = "weapon.action.normal";

        /// <summary>专属动作。</summary>
        public const string Special = "weapon.action.special";

        /// <summary>武器技能。</summary>
        public const string WeaponSkill = "weapon.action.skill";

        public static readonly string[] All = { Normal, Special, WeaponSkill };
    }
}
