namespace Shards.Core.Data
{
    /// <summary>标签(火焰、冰霜、疾风等)。模组和遗物通过标签凑成共鸣。</summary>
    public sealed class TagDef : ContentDef
    {
    }

    /// <summary>
    /// 四种构筑物品(模组、遗物、加成、主动技能)共有的规则:
    /// 必须有稀有度、完整的效果说明和一个行为类。
    /// </summary>
    public abstract class ItemDef : ContentDef
    {
        public override bool BehaviorRequired
        {
            get { return true; }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (!Rarity.HasValue)
            {
                issues.Invalid("rarity", "构筑物品必须有稀有度");
            }

            if (string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "构筑物品必须有效果说明");
            }
        }

        /// <summary>模组和遗物必须带一到两个标签。</summary>
        protected void RequireOneOrTwoTags(ContentIssueReporter issues)
        {
            int count = Tags == null ? 0 : Tags.Count;
            if (count < 1 || count > 2)
            {
                issues.Invalid("tags", "必须带一到两个标签,当前为 " + count + " 个");
            }
        }
    }

    /// <summary>武器模组。</summary>
    public sealed class ModDef : ItemDef
    {
        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            RequireOneOrTwoTags(issues);
        }
    }

    /// <summary>被动遗物。</summary>
    public sealed class RelicDef : ItemDef
    {
        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            RequireOneOrTwoTags(issues);
        }
    }

    /// <summary>三选一加成。</summary>
    public sealed class BoonDef : ItemDef
    {
    }

    /// <summary>角色主动技能。</summary>
    public sealed class SkillDef : ItemDef
    {
    }
}
