using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Game.Save;

namespace Shards.Game.Camp
{
    /// <summary>在出发准备里点了一件武器之后的结果。</summary>
    public enum LoadoutToggle
    {
        /// <summary>已选中。</summary>
        Selected,

        /// <summary>已取消选中。</summary>
        Deselected,

        /// <summary>未开放为初始武器:保持原样,界面给出条件。</summary>
        Locked,

        /// <summary>已经带满:不能再加。</summary>
        Full,
    }

    /// <summary>
    /// 出发准备里的初始武器选择(J01):数量必须等于携带上限才能开局;
    /// 未列入初始武器清单的武器不可选,点它只会得到条件说明。纯规则,不碰界面和存档。
    /// </summary>
    public sealed class CampLoadout
    {
        public sealed class Option
        {
            public string Id { get; internal set; }
            public string NameKey { get; internal set; }
            public bool Authorized { get; internal set; }
            public bool Selected { get; internal set; }
        }

        private readonly List<Option> _options;

        private CampLoadout(List<Option> options, int capacity)
        {
            _options = options;
            Capacity = capacity;
        }

        /// <summary>按内容数据建立:run.json 的 startingWeapons 是已授权的初始武器,其余武器锁定。</summary>
        public static CampLoadout Create(ContentDatabase content)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (content.Run == null || content.Build == null) throw new ArgumentException("内容数据缺少局编排或构筑配置。", nameof(content));
            var authorized = new HashSet<string>(content.Run.StartingWeapons.Select(w => w.Weapon), StringComparer.Ordinal);
            var options = content.Weapons.Items
                .Select(w => new Option { Id = w.Id, NameKey = w.NameKey, Authorized = authorized.Contains(w.Id), Selected = authorized.Contains(w.Id) })
                .ToList();
            return new CampLoadout(options, content.Build.Weapons.CarryLimit);
        }

        public IReadOnlyList<Option> Options => _options;

        /// <summary>武器携带上限。</summary>
        public int Capacity { get; }

        public int SelectedCount => _options.Count(o => o.Selected);

        public int AuthorizedCount => _options.Count(o => o.Authorized);

        public IReadOnlyList<string> SelectedIds => _options.Where(o => o.Selected).Select(o => o.Id).ToList();

        /// <summary>携带数量等于上限,且带齐了全部已授权的初始武器,才能出发。</summary>
        public bool IsComplete => SelectedCount == Capacity && AuthorizedCount == Capacity
            && _options.All(o => !o.Authorized || o.Selected);

        /// <summary>当前准备状态对应的说明键。</summary>
        public string StatusKey => IsComplete ? "camp.loadout.ready"
            : AuthorizedCount != Capacity ? "camp.loadout.mismatch"
            : SelectedCount < Capacity ? "camp.loadout.missing" : "camp.loadout.over";

        public Option Find(string id) => _options.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.Ordinal));

        /// <summary>选中或取消一件武器;锁定项与带满时的多加都不会改变选择。</summary>
        public LoadoutToggle Toggle(string id)
        {
            var option = Find(id);
            if (option == null) throw new ArgumentException("没有这件武器: " + id, nameof(id));
            if (!option.Authorized) return LoadoutToggle.Locked;
            if (option.Selected)
            {
                option.Selected = false;
                return LoadoutToggle.Deselected;
            }

            if (SelectedCount >= Capacity) return LoadoutToggle.Full;
            option.Selected = true;
            return LoadoutToggle.Selected;
        }
    }

    /// <summary>上一局的结算摘要:只读档案,不改动任何进度。</summary>
    public sealed class CampLastRun
    {
        private CampLastRun(int settledRuns, string outcome, int layer)
        {
            SettledRuns = settledRuns;
            Outcome = outcome;
            Layer = layer;
        }

        /// <summary>已经入账的局数(同一局只算一次)。</summary>
        public int SettledRuns { get; }

        /// <summary>最近一局的结局名(RunOutcome);没有已结算的局时为空。</summary>
        public string Outcome { get; }

        /// <summary>最近一局止步的层数;档案里没有这一项时为 0。</summary>
        public int Layer { get; }

        public bool HasResult => SettledRuns > 0 && !string.IsNullOrEmpty(Outcome);

        /// <summary>最近一局是不是失败或放弃(可以再挑战)。</summary>
        public bool Failed => Outcome == "Death" || Outcome == "Abandoned";

        public static CampLastRun From(ProgressProfile profile, string storyState)
        {
            int runs = profile?.SettledRuns?.Count ?? 0;
            string outcome = profile?.LastOutcome;
            int layer = 0;
            if (!string.IsNullOrEmpty(storyState))
            {
                try { layer = (int?)JObject.Parse(storyState)["lastReachedLayer"] ?? 0; }
                catch (Exception) { layer = 0; }
            }

            return new CampLastRun(runs, outcome, layer);
        }
    }
}
