using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Game.Views;
using Function = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Game.Rooms
{
    /// <summary>独立于目录顺序的 P1 跨层契约。保留两边的 ID，避免影响已有种子、截图点和内容引用。</summary>
    public sealed class PlanLayouts
    {
        public static Dictionary<string, string> Bindings() => new Dictionary<string, string>
        {
            ["room.pastoral.start"] = "pastoral.ots.start.meadow",
            ["room.pastoral.shoulder.a"] = "pastoral.ots.combat.terrace",
            ["room.pastoral.shoulder.b"] = "pastoral.ots.combat.orchard",
            ["room.pastoral.first.a"] = "pastoral.fp.combat.lanes",
            ["room.pastoral.first.b"] = "pastoral.fp.combat.courtyard",
            ["room.pastoral.top2d.a"] = "pastoral.td2d.combat.hedges",
            ["room.pastoral.top2d.b"] = "pastoral.td2d.combat.pillars",
            ["room.pastoral.rest"] = "pastoral.ots.rest.well",
            ["room.pastoral.boss"] = "pastoral.ots.boss.threshing-floor",
        };

        readonly Dictionary<string, IRoomTemplate> _templates = new Dictionary<string, IRoomTemplate>();
        readonly ContentDatabase _content;

        public PlanLayouts(ContentDatabase content, IRoomTemplateSource catalog, IReadOnlyDictionary<string, string> map = null)
        {
            _content = content;
            map ??= Bindings();
            var used = new HashSet<string>();
            var issues = new List<ContentIssue>();
            foreach (var def in content.RoomTemplates.Items)
            {
                map.TryGetValue(def.Id, out var target);
                void Error(string reason) => issues.Add(new ContentIssue(ContentIssueCode.InvalidValue,
                    ContentTables.RoomTemplates, def.Id, "layout", (target ?? "<missing>") + ": " + reason));
                if (string.IsNullOrEmpty(target) || !(catalog.Find(target) is LayoutRoomTemplate template))
                {
                    Error("未绑定有效布局");
                    continue;
                }
                if (!used.Add(target)) Error("重复绑定: " + string.Join(", ", map.Where(p => p.Value == target).Select(p => p.Key)));
                if (def.World != template.World || !content.Worlds.Get(def.World).Allows(def.ViewMode)) Error("世界不匹配");
                if (Mode(def.ViewMode) != template.ViewMode) Error("档位不匹配");
                foreach (var function in def.Functions)
                    if (Kind(function) != template.Function) Error("功能不匹配: " + function);
                var layout = template.Layout;
                int exits = template.Function == RoomFunction.Combat ? content.Run.Doors.MaxDoors : 1;
                if (layout.Doors.Count(d => d.Role == RoomDoorRole.Exit) < exits) Error("出口不足");
                if (layout.PlayerSpawn == null || (template.Function is RoomFunction.Combat or RoomFunction.Boss && layout.EnemySpawns.Count == 0)) Error("缺少出生点");
                _templates.Add(def.Id, template);
            }
            foreach (var key in map.Keys)
                if (!content.RoomTemplates.Contains(key)) issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, ContentTables.RoomTemplates, key, "layout", map[key]));
            foreach (var t in catalog.Templates)
                if (!used.Contains(t.Id)) issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, "rooms", t.Id, "plan", "布局没有对应的计划"));
            if (issues.Count != 0) throw new ContentValidationException(issues);
        }

        public static ViewModeId? Mode(ViewMode mode) => mode switch
        {
            ViewMode.OverShoulder => ViewModeId.OverTheShoulder,
            ViewMode.FirstPerson => ViewModeId.FirstPerson,
            ViewMode.TopDown2D => ViewModeId.TopDown2D,
            _ => null,
        };

        static RoomFunction? Kind(Function function) => function switch
        {
            Function.Start => RoomFunction.Start,
            Function.Rest => RoomFunction.Rest,
            Function.Boss => RoomFunction.Boss,
            Function.Combat or Function.Elite or Function.Hard => RoomFunction.Combat,
            _ => null,
        };

        public IRoomTemplate Resolve(string id, Function function)
        {
            if (!_templates.TryGetValue(id, out var template) || !_content.RoomTemplates.Get(id).Supports(function) || Kind(function) != template.Function)
                throw new InvalidOperationException($"{id} -> {template?.Id}: 不支持 {function}");
            return template;
        }

        public IRoomTemplate Resolve(RoomPlan plan)
        {
            var template = Resolve(plan.TemplateId, plan.Function);
            if (plan.WorldId != template.World || Mode(plan.ViewMode) != template.ViewMode)
                throw new InvalidOperationException($"{plan} -> {template.Id}: 类别不符");
            return template;
        }
    }
}
