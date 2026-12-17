using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;

namespace Shards.Core.Build
{
    /// <summary>指定组合的效果行为。组合激活时调用 <see cref="Apply"/>;组成物品少了一件时通过 <see cref="ItemContext.Effects"/> 添加的效果立刻撤销。</summary>
    public interface ICombinationBehavior : IBehaviorValidation
    {
        void Apply(CombinationContext context);
    }

    /// <summary>组合行为类拿到的环境。</summary>
    public sealed class CombinationContext : ItemContext
    {
        internal CombinationContext(PlayerBuild build, CombinationDef def, ItemEffects effects) : base(build, effects)
        {
            Def = def;
        }

        public CombinationDef Def { get; }

        public override float Value(string key)
        {
            return Def.GetValue(key);
        }
    }

    /// <summary>一个指定组合当前的达成情况。构筑面板据此显示已激活的组合与还差几件。</summary>
    public sealed class CombinationStatus
    {
        internal CombinationStatus(CombinationDef def)
        {
            Def = def;
            Missing = new List<string>();
        }

        public CombinationDef Def { get; }

        /// <summary>是否已满足全部组成物品并生效。</summary>
        public bool IsActive { get; internal set; }

        /// <summary>还差哪几件组成物品(按 requires 的顺序);已激活时为空。</summary>
        public IReadOnlyList<string> Missing { get; internal set; }

        /// <summary>已经持有的组成物品件数。</summary>
        public int OwnedCount { get; internal set; }

        internal ItemEffects Effects { get; set; }
    }

    /// <summary>候选物品可以凑成的已登记组合(三选一与替换界面据此标出"可组成组合")。</summary>
    public readonly struct CombinationPreview
    {
        internal CombinationPreview(CombinationDef def, ContentDef candidate)
        {
            Def = def;
            Candidate = candidate;
        }

        public CombinationDef Def { get; }

        /// <summary>会让这个组合达成的候选物品。</summary>
        public ContentDef Candidate { get; }
    }

    /// <summary>
    /// 指定组合:同时持有某条组合要求的全部两到三件模组或遗物时,组合效果生效;少一件立即失效。
    /// 组合只在玩家当前构筑里出现"未激活 → 激活"变化时触发一次;首次触发会登记(<see cref="CombinationRegisteredEvent"/>),
    /// 供图鉴(WP-03)持久化。候选物品只有在对应组合已经登记之后才会得到可组合的提示。
    /// </summary>
    public sealed class CombinationTracker
    {
        private readonly PlayerBuild _build;
        private readonly List<CombinationStatus> _statuses = new List<CombinationStatus>();
        private readonly HashSet<string> _registered = new HashSet<string>(StringComparer.Ordinal);

        internal CombinationTracker(PlayerBuild build)
        {
            _build = build;
            IReadOnlyList<CombinationDef> defs = build.Content.Combinations.Items;
            for (int i = 0; i < defs.Count; i++)
            {
                _statuses.Add(new CombinationStatus(defs[i]));
            }

            Refresh();
        }

        /// <summary>全部指定组合的当前状态,按表里的顺序。</summary>
        public IReadOnlyList<CombinationStatus> Statuses
        {
            get { return _statuses; }
        }

        /// <summary>某个组合的当前状态;不存在时返回 null。</summary>
        public CombinationStatus Get(string combinationId)
        {
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (string.Equals(_statuses[i].Def.Id, combinationId, StringComparison.Ordinal))
                {
                    return _statuses[i];
                }
            }

            return null;
        }

        /// <summary>某个组合当前是否已激活。</summary>
        public bool IsActive(string combinationId)
        {
            CombinationStatus status = Get(combinationId);
            return status != null && status.IsActive;
        }

        /// <summary>当前已激活的全部组合。</summary>
        public List<CombinationStatus> GetActive()
        {
            var active = new List<CombinationStatus>();
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (_statuses[i].IsActive)
                {
                    active.Add(_statuses[i]);
                }
            }

            return active;
        }

        /// <summary>某个组合是否已经登记(首次触发过,或由图鉴恢复)。</summary>
        public bool IsRegistered(string combinationId)
        {
            return _registered.Contains(combinationId);
        }

        /// <summary>已经登记的全部组合 id,副本。</summary>
        public List<string> GetRegistered()
        {
            return new List<string>(_registered);
        }

        /// <summary>从图鉴(WP-03)恢复已经登记过的组合,只影响候选提示,不触发事件、不激活效果。</summary>
        public void RestoreRegistered(IEnumerable<string> combinationIds)
        {
            if (combinationIds == null)
            {
                return;
            }

            foreach (string id in combinationIds)
            {
                if (Get(id) != null)
                {
                    _registered.Add(id);
                }
            }
        }

        /// <summary>从图鉴(WP-03)恢复一条已经登记过的组合。</summary>
        public void RestoreRegistered(string combinationId)
        {
            if (Get(combinationId) != null)
            {
                _registered.Add(combinationId);
            }
        }

        /// <summary>
        /// 再获得这样一件物品会达成哪些已经登记的指定组合。
        /// 只有候选本身是组合缺少的一件、其余组成物品都已持有、并且组合已经登记时才会返回。
        /// </summary>
        public List<CombinationPreview> Preview(ContentDef candidate)
        {
            var previews = new List<CombinationPreview>();
            if (candidate == null || !(candidate is ModDef || candidate is RelicDef))
            {
                return previews;
            }

            var owned = new HashSet<string>(StringComparer.Ordinal);
            CollectOwnedIds(owned);
            if (owned.Contains(candidate.Id))
            {
                return previews;
            }

            for (int i = 0; i < _statuses.Count; i++)
            {
                CombinationStatus status = _statuses[i];
                if (status.IsActive || !_registered.Contains(status.Def.Id) || status.Def.Requires == null)
                {
                    continue;
                }

                bool usesCandidate = false;
                bool othersOwned = true;
                for (int r = 0; r < status.Def.Requires.Count; r++)
                {
                    string id = status.Def.Requires[r];
                    if (string.Equals(id, candidate.Id, StringComparison.Ordinal))
                    {
                        usesCandidate = true;
                    }
                    else if (!owned.Contains(id))
                    {
                        othersOwned = false;
                        break;
                    }
                }

                if (usesCandidate && othersOwned)
                {
                    previews.Add(new CombinationPreview(status.Def, candidate));
                }
            }

            return previews;
        }

        /// <summary>持有的模组或遗物变化后重新检查各组合,应用或撤销组合效果。</summary>
        internal void Refresh()
        {
            var owned = new HashSet<string>(StringComparer.Ordinal);
            CollectOwnedIds(owned);
            for (int i = 0; i < _statuses.Count; i++)
            {
                CombinationStatus status = _statuses[i];
                List<string> missing = MissingFor(status.Def, owned);
                status.OwnedCount = OwnedCountFor(status.Def, owned);
                status.Missing = missing;
                bool shouldBeActive = missing.Count == 0 && status.Def.Requires != null && status.Def.Requires.Count > 0;
                if (shouldBeActive == status.IsActive)
                {
                    continue;
                }

                if (status.IsActive)
                {
                    Deactivate(status);
                }
                else
                {
                    Activate(status);
                }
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

        private void Activate(CombinationStatus status)
        {
            status.IsActive = true;
            status.Effects = new ItemEffects(status, _build.Context.Bus);
            var behavior = _build.Context.Behaviors.Create<ICombinationBehavior>(status.Def.Behavior);
            behavior.Apply(new CombinationContext(_build, status.Def, status.Effects));
            bool first = _registered.Add(status.Def.Id);
            if (first)
            {
                _build.Context.Bus.Publish(new CombinationRegisteredEvent(status));
            }

            _build.Context.Bus.Publish(new CombinationActivatedEvent(status, first));
        }

        private void Deactivate(CombinationStatus status)
        {
            if (status.Effects != null)
            {
                status.Effects.Revoke();
                status.Effects = null;
            }

            status.IsActive = false;
            _build.Context.Bus.Publish(new CombinationDeactivatedEvent(status));
        }

        private void CollectOwnedIds(HashSet<string> owned)
        {
            List<ModInstance> mods = _build.Mods.GetAll();
            for (int i = 0; i < mods.Count; i++)
            {
                owned.Add(mods[i].Def.Id);
            }

            IReadOnlyList<RelicInstance> relics = _build.Relics.Items;
            for (int i = 0; i < relics.Count; i++)
            {
                owned.Add(relics[i].Def.Id);
            }
        }

        private static List<string> MissingFor(CombinationDef def, HashSet<string> owned)
        {
            var missing = new List<string>();
            if (def.Requires == null)
            {
                return missing;
            }

            for (int i = 0; i < def.Requires.Count; i++)
            {
                if (!owned.Contains(def.Requires[i]))
                {
                    missing.Add(def.Requires[i]);
                }
            }

            return missing;
        }

        private static int OwnedCountFor(CombinationDef def, HashSet<string> owned)
        {
            if (def.Requires == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < def.Requires.Count; i++)
            {
                if (owned.Contains(def.Requires[i]))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>某个指定组合刚刚达成(从未激活变为激活)。FirstTime 表示这是本构筑里首次触发。</summary>
    public sealed class CombinationActivatedEvent
    {
        public CombinationActivatedEvent(CombinationStatus status, bool firstTime)
        {
            Status = status;
            FirstTime = firstTime;
        }

        public CombinationStatus Status { get; }

        public bool FirstTime { get; }
    }

    /// <summary>某个指定组合刚刚失效(少了一件组成物品)。</summary>
    public sealed class CombinationDeactivatedEvent
    {
        public CombinationDeactivatedEvent(CombinationStatus status)
        {
            Status = status;
        }

        public CombinationStatus Status { get; }
    }

    /// <summary>
    /// 某个指定组合首次达成并登记。图鉴(WP-03)订阅它持久化已发现的组合;
    /// 下次开局用 <see cref="CombinationTracker.RestoreRegistered(IEnumerable{string})"/> 恢复,用于候选提示。
    /// </summary>
    public sealed class CombinationRegisteredEvent
    {
        public CombinationRegisteredEvent(CombinationStatus status)
        {
            Status = status;
        }

        public CombinationStatus Status { get; }
    }
}
