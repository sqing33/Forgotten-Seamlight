using System;
using System.Collections.Generic;
using Shards.Core.Data;

namespace Shards.Core.Build
{
    /// <summary>
    /// 一个标签的共鸣行为。某一档共鸣激活时调用 <see cref="Apply"/>;持有数低于这一档的门槛时,
    /// 通过 <see cref="ItemContext.Effects"/> 添加的效果立刻被撤销。
    /// </summary>
    public interface IResonanceBehavior : IBehaviorValidation
    {
        /// <summary>这个标签的第 <see cref="ResonanceContext.Tier"/> 档共鸣开始生效。</summary>
        void Apply(ResonanceContext context);
    }

    /// <summary>共鸣行为类拿到的环境。</summary>
    public sealed class ResonanceContext : ItemContext
    {
        internal ResonanceContext(PlayerBuild build, TagDef tag, int tier, ItemEffects effects) : base(build, effects)
        {
            Tag = tag;
            Tier = tier;
        }

        public TagDef Tag { get; }

        /// <summary>激活的是第几档,从 1 起。</summary>
        public int Tier { get; }

        /// <summary>这一档的定义。</summary>
        public ResonanceTierDef TierDef
        {
            get { return Tag.Resonances[Tier - 1]; }
        }

        /// <summary>这一档的数值。</summary>
        public override float Value(string key)
        {
            return TierDef.GetValue(key);
        }
    }

    /// <summary>一个标签当前的共鸣情况。构筑面板据此显示已激活的共鸣和距离下一档的差距。</summary>
    public sealed class ResonanceStatus
    {
        internal ResonanceStatus(TagDef tag)
        {
            Tag = tag;
        }

        public TagDef Tag { get; }

        /// <summary>玩家持有的带这个标签的物品件数(全部模组,不论是否装在武器上,加上全部遗物)。</summary>
        public int Count { get; internal set; }

        /// <summary>已激活到第几档;0 表示没有激活。</summary>
        public int Tier { get; internal set; }

        public bool IsActive
        {
            get { return Tier > 0; }
        }

        /// <summary>已激活的那一档的定义;没有激活时为 null。</summary>
        public ResonanceTierDef ActiveTier
        {
            get { return Tier > 0 ? Tag.Resonances[Tier - 1] : null; }
        }

        /// <summary>下一档的定义;已经是最高一档(或这个标签没有共鸣)时为 null。</summary>
        public ResonanceTierDef NextTier
        {
            get { return Tag.Resonances != null && Tier < Tag.Resonances.Count ? Tag.Resonances[Tier] : null; }
        }

        /// <summary>激活下一档需要的件数;没有下一档时为 null。</summary>
        public int? NextThreshold
        {
            get
            {
                ResonanceTierDef next = NextTier;
                return next == null ? (int?)null : next.Count;
            }
        }

        /// <summary>距离下一档还差几件;没有下一档时为 null。</summary>
        public int? MissingForNext
        {
            get
            {
                ResonanceTierDef next = NextTier;
                return next == null ? (int?)null : Math.Max(0, next.Count - Count);
            }
        }

        internal ItemEffects Effects { get; set; }
    }

    /// <summary>获得某件物品会带来的一次共鸣激活(三选一界面据此标出"会激活共鸣")。</summary>
    public readonly struct ResonancePreview
    {
        public ResonancePreview(TagDef tag, int tier)
        {
            Tag = tag;
            Tier = tier;
        }

        public TagDef Tag { get; }

        /// <summary>会激活到第几档。</summary>
        public int Tier { get; }

        public ResonanceTierDef TierDef
        {
            get { return Tag.Resonances[Tier - 1]; }
        }
    }

    /// <summary>
    /// 标签与共鸣。每次持有的模组或遗物发生变化时重新清点各标签的件数:
    /// 达到某一档的门槛时这一档的效果立即生效,低于门槛时立即失效。
    /// </summary>
    public sealed class ResonanceTracker
    {
        private readonly PlayerBuild _build;
        private readonly List<ResonanceStatus> _statuses = new List<ResonanceStatus>();

        internal ResonanceTracker(PlayerBuild build)
        {
            _build = build;
            IReadOnlyList<TagDef> tags = build.Content.Tags.Items;
            for (int i = 0; i < tags.Count; i++)
            {
                _statuses.Add(new ResonanceStatus(tags[i]));
            }
        }

        /// <summary>全部标签的共鸣情况,按标签表里的顺序。</summary>
        public IReadOnlyList<ResonanceStatus> Statuses
        {
            get { return _statuses; }
        }

        /// <summary>某个标签的共鸣情况;标签不存在时返回 null。</summary>
        public ResonanceStatus Get(string tagId)
        {
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (string.Equals(_statuses[i].Tag.Id, tagId, StringComparison.Ordinal))
                {
                    return _statuses[i];
                }
            }

            return null;
        }

        /// <summary>某个标签的持有件数。</summary>
        public int CountOf(string tagId)
        {
            ResonanceStatus status = Get(tagId);
            return status == null ? 0 : status.Count;
        }

        /// <summary>某个标签的共鸣是否已激活。</summary>
        public bool IsActive(string tagId)
        {
            ResonanceStatus status = Get(tagId);
            return status != null && status.IsActive;
        }

        /// <summary>已激活的共鸣。</summary>
        public List<ResonanceStatus> GetActive()
        {
            var active = new List<ResonanceStatus>();
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (_statuses[i].IsActive)
                {
                    active.Add(_statuses[i]);
                }
            }

            return active;
        }

        /// <summary>再获得这样一件物品,会让哪些标签的共鸣升到新的一档。只有模组和遗物计入标签。</summary>
        public List<ResonancePreview> Preview(ContentDef candidate)
        {
            var previews = new List<ResonancePreview>();
            if (candidate == null || candidate.Tags == null || !CountsTowardsTags(candidate))
            {
                return previews;
            }

            for (int i = 0; i < candidate.Tags.Count; i++)
            {
                ResonanceStatus status = Get(candidate.Tags[i]);
                if (status == null)
                {
                    continue;
                }

                int tier = TierFor(status.Tag, status.Count + 1);
                if (tier > status.Tier)
                {
                    previews.Add(new ResonancePreview(status.Tag, tier));
                }
            }

            return previews;
        }

        /// <summary>重新清点各标签的件数,并让共鸣的生效情况与之一致。持有的模组或遗物变化后调用。</summary>
        internal void Refresh()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            List<ModInstance> mods = _build.Mods.GetAll();
            for (int i = 0; i < mods.Count; i++)
            {
                CountTags(counts, mods[i].Def);
            }

            IReadOnlyList<RelicInstance> relics = _build.Relics.Items;
            for (int i = 0; i < relics.Count; i++)
            {
                CountTags(counts, relics[i].Def);
            }

            for (int i = 0; i < _statuses.Count; i++)
            {
                ResonanceStatus status = _statuses[i];
                int count;
                counts.TryGetValue(status.Tag.Id, out count);
                status.Count = count;

                int tier = TierFor(status.Tag, count);
                if (tier == status.Tier)
                {
                    continue;
                }

                int previous = status.Tier;
                if (status.Effects != null)
                {
                    status.Effects.Revoke();
                    status.Effects = null;
                }

                status.Tier = tier;
                if (tier > 0)
                {
                    status.Effects = new ItemEffects(status, _build.Context.Bus);
                    var behavior = _build.Context.Behaviors.Create<IResonanceBehavior>(status.Tag.Behavior);
                    behavior.Apply(new ResonanceContext(_build, status.Tag, tier, status.Effects));
                }

                _build.Context.Bus.Publish(new ResonanceChangedEvent(status, previous));
            }
        }

        internal void Tick(float dt)
        {
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (_statuses[i].Effects != null)
                {
                    _statuses[i].Effects.Tick(dt);
                }
            }
        }

        private static bool CountsTowardsTags(ContentDef def)
        {
            return def is ModDef || def is RelicDef;
        }

        private static void CountTags(Dictionary<string, int> counts, ContentDef def)
        {
            if (def.Tags == null)
            {
                return;
            }

            for (int i = 0; i < def.Tags.Count; i++)
            {
                int count;
                counts.TryGetValue(def.Tags[i], out count);
                counts[def.Tags[i]] = count + 1;
            }
        }

        /// <summary>持有 count 件时,这个标签激活到第几档。</summary>
        private static int TierFor(TagDef tag, int count)
        {
            int tier = 0;
            if (tag.Resonances != null)
            {
                for (int i = 0; i < tag.Resonances.Count; i++)
                {
                    if (count >= tag.Resonances[i].Count)
                    {
                        tier = i + 1;
                    }
                }
            }

            return tier;
        }
    }

    /// <summary>某个标签的共鸣档位变了(激活、升档或失效)。</summary>
    public sealed class ResonanceChangedEvent
    {
        public ResonanceChangedEvent(ResonanceStatus status, int previousTier)
        {
            Status = status;
            PreviousTier = previousTier;
        }

        public ResonanceStatus Status { get; }

        /// <summary>变化前的档位;0 表示之前没有激活。</summary>
        public int PreviousTier { get; }

        /// <summary>是否是新激活或升档(否则是失效或降档)。</summary>
        public bool Activated
        {
            get { return Status.Tier > PreviousTier; }
        }
    }
}
