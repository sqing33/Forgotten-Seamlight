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
            ["room.papercut.shoulder.a"] = "papercut.ots.combat.foldgate",
            ["room.papercut.shoulder.b"] = "papercut.ots.combat.kitemarsh",
            ["room.papercut.top2d.a"] = "papercut.td2d.combat.scissors",
            ["room.papercut.top2d.b"] = "papercut.td2d.combat.kitefield",
            ["room.pixel.top2d.a"] = "pixel.td2d.combat.bitworks",
            ["room.pixel.top2d.b"] = "pixel.td2d.combat.spires",
            ["room.pixel.rest"] = "pixel.td2d.rest.recharge",
            ["room.cyberpunk.ots.a"] = "cyberpunk.ots.combat.neon-market",
            ["room.cyberpunk.ots.b"] = "cyberpunk.ots.combat.data-vault",
            ["room.cyberpunk.fp.a"] = "cyberpunk.fp.combat.rain-alley",
            ["room.cyberpunk.fp.b"] = "cyberpunk.fp.combat.megastore",
            ["room.ukiyo.shoulder.a"] = "ukiyo.ots.combat.reefshore",
            ["room.ukiyo.shoulder.b"] = "ukiyo.ots.combat.tideterminate",
            ["room.ukiyo.shoulder.c"] = "ukiyo.ots.combat.harbor",
            ["room.ukiyo.rest"] = "ukiyo.ots.rest.teahouse",
            ["room.comic.ots.a"] = "comic.ots.combat.newsstand",
            ["room.comic.ots.b"] = "comic.ots.combat.rooftop",
            ["room.comic.fp.a"] = "comic.fp.combat.grandstreet",
            ["room.comic.fp.b"] = "comic.fp.combat.printworks",
            ["room.comic.td2d.a"] = "comic.td2d.combat.panels",
            ["room.comic.td2d.b"] = "comic.td2d.combat.halftone",
            ["room.comic.rest"] = "comic.ots.rest.darkroom",
            ["room.clay.ots.a"] = "clay.ots.combat.kiln",
            ["room.clay.ots.b"] = "clay.ots.combat.press",
            ["room.clay.fp.a"] = "clay.fp.combat.workshop",
            ["room.clay.fp.b"] = "clay.fp.combat.shelf",
            ["room.clay.rest"] = "clay.ots.rest.soften",
            ["room.dunhuang.start"] = "dunhuang.ots.start.gate-hall",
            ["room.dunhuang.rest"] = "dunhuang.ots.rest.niche-hermitage",
            ["room.dunhuang.combat.a"] = "dunhuang.ots.combat.niche-court",
            ["room.dunhuang.combat.b"] = "dunhuang.ots.combat.ribbon-corridor",
            ["room.dunhuang.combat.c"] = "dunhuang.ots.combat.cloud-terrace",
            ["room.woodcut.combat.a"] = "woodcut.ots.combat.clearing",
            ["room.woodcut.combat.b"] = "woodcut.ots.combat.creek",
            ["room.woodcut.combat.c"] = "woodcut.ots.combat.barn",
            ["room.watercolor.combat.a"] = "watercolor.ots.combat.rainpark",
            ["room.watercolor.combat.b"] = "watercolor.ots.combat.lotuswalk",
            ["room.watercolor.combat.c"] = "watercolor.ots.combat.teahill",
            ["room.sketch.combat.a"] = "sketch.ots.combat.classroom",
            ["room.sketch.combat.b"] = "sketch.ots.combat.rooftop",
            ["room.sketch.combat.c"] = "sketch.ots.combat.bleachers",
            ["room.impasto.combat.a"] = "impasto.ots.combat.wheat-slope",
            ["room.impasto.combat.b"] = "impasto.ots.combat.harbor-quay",
            ["room.impasto.combat.c"] = "impasto.ots.combat.garden-court",
            ["room.embroidery.combat.a"] = "embroidery.ots.combat.embroidery-court",
            ["room.embroidery.combat.b"] = "embroidery.ots.combat.loom-workshop",
            ["room.embroidery.combat.c"] = "embroidery.ots.combat.drying-yard",
            ["room.shadowplay.combat.a"] = "shadowplay.ots.combat.stage-backstage",
            ["room.shadowplay.combat.b"] = "shadowplay.ots.combat.lantern-corridor",
            ["room.shadowplay.combat.c"] = "shadowplay.ots.combat.prop-vault",
            ["room.porcelain.ots.a"] = "porcelain.ots.combat.kiln-court",
            ["room.porcelain.ots.b"] = "porcelain.ots.combat.drying-yard",
            ["room.porcelain.ots.c"] = "porcelain.ots.combat.gallery-corridor",
            ["room.chalkboard.combat.a"] = "chalkboard.ots.combat.classroom",
            ["room.chalkboard.combat.b"] = "chalkboard.ots.combat.corridor",
            ["room.chalkboard.combat.c"] = "chalkboard.ots.combat.playground",
            ["room.origami.combat.a"] = "origami.ots.combat.crane-forest",
            ["room.origami.combat.b"] = "origami.ots.combat.folded-valley",
            ["room.origami.combat.c"] = "origami.ots.combat.bridge-court",
            ["room.blueprint.combat.a"] = "blueprint.ots.combat.machine-shop",
            ["room.blueprint.combat.b"] = "blueprint.ots.combat.assembly-line",
            ["room.blueprint.combat.c"] = "blueprint.ots.combat.rack-aisle",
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
            ViewMode.TopDown3D => ViewModeId.TopDown3D,
            ViewMode.SideScroll25D => ViewModeId.SideScroll25D,
            ViewMode.SideScroll2D => ViewModeId.SideScroll2D,
            ViewMode.TopDown2D => ViewModeId.TopDown2D,
            _ => null,
        };

        static RoomFunction? Kind(Function function) => function switch
        {
            Function.Start => RoomFunction.Start,
            Function.Rest => RoomFunction.Rest,
            Function.Boss => RoomFunction.Boss,
            Function.Combat or Function.Elite or Function.Hard => RoomFunction.Combat,
            Function.Shop => RoomFunction.Shop,
            Function.Event => RoomFunction.Event,
            _ => null,
        };

        public IRoomTemplate Resolve(string id, Function function)
        {
            if (!_templates.TryGetValue(id, out var template) || !_content.RoomTemplates.Get(id).Supports(function) || Kind(function) != template.Function)
                throw new InvalidOperationException($"{id} -> {template?.Id}: 不支持 {function}");
            return template;
        }

        public void BindCrossing(ContentDatabase content, IRoomTemplateSource source)
        {
            RunState.ValidateCrossing(content);
            var checkedRooms = new Dictionary<string, IRoomTemplate>();
            void Check(string id, string world, ViewMode view, RoomFunction kind, IRoomTemplateSource catalog = null)
            {
                int minExits = kind == RoomFunction.Combat ? 2 : kind == RoomFunction.Event ? 3 : kind == RoomFunction.Shop ? 2 : 1;
                bool noEnemies = kind is RoomFunction.Shop or RoomFunction.Event;
                var from = catalog ?? source;
                if (!(from.Find(id) is LayoutRoomTemplate room) || room.World != world ||
                    room.ViewMode != Mode(view) || room.Function != kind || !content.Worlds.Get(world).Allows(view) ||
                    room.Layout.Doors.Count(d => d.Role == RoomDoorRole.Exit) < minExits ||
                    (kind is RoomFunction.Combat or RoomFunction.Boss && room.Layout.EnemySpawns.Count == 0) ||
                    (noEnemies && room.Layout.EnemySpawns.Count != 0))
                    throw new InvalidOperationException($"{id}: 缺少样局布局或世界、视角、功能、出口、出生点不匹配");
                checkedRooms.Add(id, room);
            }
            Check("pastoral.td2d.start.yard", "world.pastoral", ViewMode.TopDown2D, RoomFunction.Start);
            Check("pastoral.td2d.rest.well", "world.pastoral", ViewMode.TopDown2D, RoomFunction.Rest);
            Check("pastoral.td2d.shop.market", "world.pastoral", ViewMode.TopDown2D, RoomFunction.Shop);
            Check("ink.ots.combat.bay", "world.ink", ViewMode.OverShoulder, RoomFunction.Combat);
            Check("ink.ots.combat.bridge", "world.ink", ViewMode.OverShoulder, RoomFunction.Combat);
            Check("ink.ots.event.inkstall", "world.ink", ViewMode.OverShoulder, RoomFunction.Event);
            Check("ink.fp.combat.gallery", "world.ink", ViewMode.FirstPerson, RoomFunction.Combat);
            Check("ink.fp.combat.ferry", "world.ink", ViewMode.FirstPerson, RoomFunction.Combat);
            Check("ink.fp.boss.pool", "world.ink", ViewMode.FirstPerson, RoomFunction.Boss);
            // 与 CrossingRoute 同口径:玻璃条目存在才校验,缺条目时基线样局照常打开。
            // 玻璃六图只放包内专属根(StreamingAssets/StainedGlass/rooms),共享 Crossing/rooms 不携带副本。
            if (content.Worlds.Contains("world.stainedglass"))
            {
                var glass = StainedGlassLayouts.Source;
                Check("glass.ots.combat.rose-nave", "world.stainedglass", ViewMode.OverShoulder, RoomFunction.Combat, glass);
                Check("glass.ots.combat.triforium", "world.stainedglass", ViewMode.OverShoulder, RoomFunction.Combat, glass);
                Check("glass.fp.combat.choir", "world.stainedglass", ViewMode.FirstPerson, RoomFunction.Combat, glass);
                Check("glass.fp.combat.lantern", "world.stainedglass", ViewMode.FirstPerson, RoomFunction.Combat, glass);
                Check("glass.td2d.combat.lattice", "world.stainedglass", ViewMode.TopDown2D, RoomFunction.Combat, glass);
                Check("glass.td2d.combat.fountain", "world.stainedglass", ViewMode.TopDown2D, RoomFunction.Combat, glass);
            }
            _crossing = checkedRooms;
        }

        Dictionary<string, IRoomTemplate> _crossing = new Dictionary<string, IRoomTemplate>();

        /// <summary>已登记的样局房间表,供合并前组成一致性断言。</summary>
        public IReadOnlyDictionary<string, IRoomTemplate> CrossingRooms => _crossing;

        public IRoomTemplate Resolve(RoomPlan plan)
        {
            if (!_crossing.TryGetValue(plan.TemplateId, out var template)) template = Resolve(plan.TemplateId, plan.Function);
            if (Kind(plan.Function) != template.Function) throw new InvalidOperationException($"{plan}: 功能不符");
            if (plan.WorldId != template.World || Mode(plan.ViewMode) != template.ViewMode)
                throw new InvalidOperationException($"{plan} -> {template.Id}: 类别不符");
            return template;
        }
    }
}
