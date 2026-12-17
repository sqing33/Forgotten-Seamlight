using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Shards.Tests
{
    /// <summary>
    /// 像素世界(world.pixel)在核心层面积 ×25（长宽 ×5）下的定向验证：
    /// 全部模板的数据/导航校验与构建、战斗房补掩体与中场落点而休整房不加掩体簇、
    /// 按面积/周长生成的布景与保持世界规则格距的地面、以及试玩入口逐模板构建/进入/清房/换房实跑。
    /// </summary>
    public sealed class PixelWorldScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private List<LayoutRoomTemplate> PixelTemplates() =>
            Bootstrap.RoomTemplates.Templates
                .OfType<LayoutRoomTemplate>()
                .Where(t => t.World == PixelLayouts.WorldId)
                .OrderBy(t => t.Id, StringComparer.Ordinal)
                .ToList();

        private static int CountSceneObjects(string prefix)
        {
            var count = 0;
            foreach (var transform in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (transform.name.StartsWith(prefix, StringComparison.Ordinal)) count++;
            }

            return count;
        }

        [UnityTest]
        public IEnumerator AllTemplates_ScaledFiveTimes_BuildValidateAndRespectNonCombatGating()
        {
            var templates = PixelTemplates();
            var source = PixelLayouts.LoadSource();
            Assert.That(templates.Count, Is.EqualTo(source.Templates.Count(t => t.World == PixelLayouts.WorldId)),
                "共享布局池应登记像素目录里的全部模板。");
            Assert.That(templates.Count, Is.GreaterThanOrEqualTo(3), "像素至少有两张战斗图与一张休整房。");
            var combatChecked = 0;
            var nonCombatChecked = 0;
            foreach (var template in templates)
            {
                var id = template.Id;
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 应按核心层比例 ×5 放大。");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 场地长宽应 ×5。");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不随水平比例变化。");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)),
                    id + " 玩家出生点水平坐标 ×5。");
                Assert.That(layout.Doors.Select(d => d.Position).ToList(),
                    Is.EqualTo(raw.Doors.Select(d => d.Position * Factor).ToList()), id + " 门位水平坐标 ×5。");

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, id + " 放大后数据校验应通过: " + RoomTestSupport.Describe(issues));

                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f), id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f), id);
                    var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(nav, Is.Empty, id + " 放大后导航校验不应拒绝: " + RoomTestSupport.Describe(nav));
                    Assert.That(room.Stats.TotalMilliseconds, Is.LessThan(3000.0 * 0.1), id + " 搭建加烘焙应远低于 3 秒换房时限。");

                    if (layout.Function == RoomFunction.Combat)
                    {
                        combatChecked++;
                        Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 战斗房应按面积补中场掩体簇。");
                        Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应有中场掩体簇。");
                        Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                            id + " 战斗房出现点应 >= 原值且最多 +8。");
                        foreach (var cluster in layout.MidfieldClusters)
                        {
                            Assert.That(layout.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True,
                                id + $" 中场簇 {cluster} 周围应有掩体。");
                        }

                        var player = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
                        Assert.That(layout.EnemySpawns.Count(s =>
                                Vector2.Distance(new Vector2(s.Position.x, s.Position.z), player) <=
                                Bootstrap.Tuning.Rooms.Rules.EnemySpawnMaxDistanceFromPlayer),
                            Is.GreaterThanOrEqualTo(3), id + " 玩家半场内应有足够的近场落点。");
                    }
                    else
                    {
                        nonCombatChecked++;
                        Assert.That(layout.Function, Is.EqualTo(RoomFunction.Rest), id + " 像素非战斗模板应为休整房。");
                        Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count),
                            id + " 休整房不应被加掩体簇：保持原模板掩体（只随房间缩放）。");
                        Assert.That(layout.MidfieldClusters.Count, Is.Zero, id + " 休整房不应生成中场掩体簇。");
                        Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id + " 休整房保持原出现点数量。");
                        Assert.That(layout.EnemySpawns.Count, Is.Zero, id + " 休整房没有敌人出现点。");
                    }

                    Debug.Log($"[Shards][Pixel][Scale] template={id} function={layout.Function} " +
                              $"arena={raw.Arena.Size.x:0}x{raw.Arena.Size.y:0}->{layout.Arena.Size.x:0}x{layout.Arena.Size.y:0} " +
                              $"cover={raw.Cover.Count}->{layout.Cover.Count} clusters={layout.MidfieldClusters.Count} " +
                              $"spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} build_ms={room.Stats.TotalMilliseconds:0.0} nav_issues=0");
                }
                finally
                {
                    room.Dispose();
                }

                yield return null;
            }

            Assert.That(templates.Any(t => t.Function == RoomFunction.Boss), Is.False, "像素当前没有首领房模板。");
            Assert.That(templates.Any(t => t.Function == RoomFunction.Start), Is.False, "像素当前没有起始房模板。");
            Assert.That(combatChecked, Is.GreaterThanOrEqualTo(2), "应覆盖至少两张战斗模板。");
            Assert.That(nonCombatChecked, Is.GreaterThanOrEqualTo(1), "应覆盖休整房模板。");
        }

        [UnityTest]
        public IEnumerator Scenery_AreaAndPerimeter_FloorStaysWorldUnit_AndRoomNotEmpty()
        {
            var templates = PixelTemplates();
            foreach (var template in templates)
            {
                var id = template.Id;
                var raw = RoomTestSupport.LoadLayout(id);
                var rawRoom = RoomBuilder.Build(raw, new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 300f });
                var scaledRoom = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 1800f });
                PixelScenery plain = null;
                PixelScenery scaled = null;
                try
                {
                    plain = new PixelScenery(rawRoom, PixelWorld.GridSize, raw);
                    scaled = new PixelScenery(scaledRoom, PixelWorld.GridSize, template.Layout);

                    // 地面格距保持世界规则格距：不随房间比例拉粗；棋盘地格随面积自动增多。
                    Assert.That(plain.FloorCellSize, Is.EqualTo(PixelWorld.GridSize), id + " ×1 地格应为世界规则格距。");
                    Assert.That(scaled.FloorCellSize, Is.EqualTo(PixelWorld.GridSize), id + " ×5 地格格距不变，地面不拉粗。");
                    Assert.That(scaled.FloorTileCount, Is.GreaterThan(plain.FloorTileCount * 20), id + " 棋盘地格应随面积增长约 ×25。");

                    // 布景按面积/周长生成，不受固定上限截断。
                    Assert.That(scaled.FloorBitCount, Is.EqualTo(RoomScaleDensity.AreaCount(PixelScenery.FloorBitBaseCount, template.Layout.ScaleFactor)),
                        id + " 地砖碎块按面积密度生成。");
                    Assert.That(scaled.FloorBitCount, Is.GreaterThan(plain.FloorBitCount * 20), id + " 地砖碎块应随面积增长。");
                    Assert.That(scaled.BlockClusterCount, Is.GreaterThanOrEqualTo(plain.BlockClusterCount), id + " 像素块簇不应减少。");
                    Assert.That(scaled.BlockClusterCount, Is.GreaterThan(plain.BlockClusterCount * 5), id + " 像素块簇按面积增长。");
                    Assert.That(scaled.PerimeterBlockCount, Is.GreaterThan(plain.PerimeterBlockCount * 3), id + " 沿墙像素块按周长增长。");
                    Assert.That(scaled.BeaconCount, Is.GreaterThanOrEqualTo(plain.BeaconCount), id + " 信标不应减少。");
                    Assert.That(scaled.DecorationCount, Is.GreaterThan(240), id + " ×5 布景数量不应被截断。");
                    Assert.That(scaled.DecorationCount, Is.GreaterThanOrEqualTo(plain.DecorationCount * 12), id + " ×5 布景应明显多于 ×1。");
                    Assert.That(scaled.BatchCount, Is.LessThanOrEqualTo(24), id + " 同类布景应合并成批。");

                    // 玩家出生点周围不空旷（俯视 32×18 米窗口与 40 米范围）。
                    var spawn = scaledRoom.PlayerSpawn;
                    var spawn2 = new Vector2(spawn.x, spawn.z);
                    var nearest = scaled.Decorations.Min(d => Vector2.Distance(new Vector2(d.x, d.z), spawn2));
                    var within18 = scaled.Decorations.Count(d => Vector2.Distance(new Vector2(d.x, d.z), spawn2) <= 18f);
                    var within40 = scaled.Decorations.Count(d => Vector2.Distance(new Vector2(d.x, d.z), spawn2) <= 40f);
                    Assert.That(nearest, Is.LessThanOrEqualTo(30f), id + " 最近布景不应离出生点过远。");
                    Assert.That(within18, Is.GreaterThanOrEqualTo(5), id + " 俯视窗口附近应有可见布景。");
                    Assert.That(within40, Is.GreaterThanOrEqualTo(15), id + " 40 米内应有足够布景。");

                    var bounds = scaledRoom.Bounds;
                    foreach (var point in scaled.Decorations)
                    {
                        Assert.That(point.x, Is.InRange(bounds.min.x - 0.5f, bounds.max.x + 0.5f), id + " 布景应落在房间范围内。");
                        Assert.That(point.z, Is.InRange(bounds.min.z - 0.5f, bounds.max.z + 0.5f), id + " 布景应落在房间范围内。");
                    }

                    if (template.Layout.Function == RoomFunction.Combat)
                    {
                        Assert.That(template.Layout.MidfieldClusters.Count, Is.GreaterThan(0));
                        Assert.That(scaled.ClusterDecorationCount, Is.GreaterThanOrEqualTo(template.Layout.MidfieldClusters.Count),
                            id + " 每个中场掩体簇旁都应有像素数据块。");
                        foreach (var cluster in template.Layout.MidfieldClusters)
                        {
                            var world = new Vector2(scaledRoom.Bounds.center.x + cluster.x, scaledRoom.Bounds.center.z + cluster.y);
                            Assert.That(scaled.Decorations.Any(d => Vector2.Distance(new Vector2(d.x, d.z), world) <= 4.5f), Is.True,
                                id + $" 中场簇 {cluster} 4.5 米内应有像素布景。");
                        }
                    }
                    else
                    {
                        Assert.That(template.Layout.MidfieldClusters.Count, Is.Zero);
                        Assert.That(scaled.ClusterDecorationCount, Is.Zero, id + " 休整房没有中场簇，不应有簇旁数据块。");
                    }

                    Debug.Log($"[Shards][Pixel][Decor] template={id} plainDecor={plain.DecorationCount} scaledDecor={scaled.DecorationCount} " +
                              $"plainTiles={plain.FloorTileCount} scaledTiles={scaled.FloorTileCount} floorCell={scaled.FloorCellSize:0.###} " +
                              $"plainBits={plain.FloorBitCount} scaledBits={scaled.FloorBitCount} blocks={scaled.BlockClusterCount} " +
                              $"perimeter={scaled.PerimeterBlockCount} beacons={scaled.BeaconCount} clusterDecor={scaled.ClusterDecorationCount} " +
                              $"nearest={nearest:0.0} within18={within18} within40={within40} batches={scaled.BatchCount}");
                }
                finally
                {
                    scaled?.Dispose();
                    plain?.Dispose();
                    scaledRoom.Dispose();
                    rawRoom.Dispose();
                }

                yield return null;
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Playtest_AllTemplates_BuildEnterClearAndSwitchRoom()
        {
            var probe = Bootstrap.gameObject.AddComponent<PixelPlaytest>();
            probe.RoomLoop = true;
            try
            {
                probe.Begin(Bootstrap, PixelPlaytest.RoomOrder[0]);
                var deadline = Time.realtimeSinceStartupAsDouble + 20.0;
                while (!probe.ControlGranted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(probe.ControlGranted, Is.True, "试玩入口应能进入首张像素房。");

                for (var round = 0; round < PixelPlaytest.RoomOrder.Length; round++)
                {
                    var id = PixelPlaytest.RoomOrder[round];
                    Assert.That(probe.LayoutId, Is.EqualTo(id), $"第 {round + 1} 间应是 {id}。");
                    Assert.That(probe.ControlGranted, Is.True, id + " 应已交还控制。");
                    var room = probe.Room;
                    Assert.That(room, Is.Not.Null, id + " 应已搭建房间。");
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id + " 应按核心层比例 ×5 放大。");
                    var raw = RoomTestSupport.LoadLayout(id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.1f), id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.1f), id);
                    var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(nav, Is.Empty, id + " 房间校验应通过: " + RoomTestSupport.Describe(nav));
                    Assert.That(probe.Scenery, Is.Not.Null, id + " 应挂上像素布景。");
                    Assert.That(probe.Scenery.FloorCellSize, Is.EqualTo(PixelWorld.GridSize), id + " 地格格距保持世界规则格距。");
                    Assert.That(probe.DecorationCount, Is.GreaterThan(240), id + " ×5 布景应按面积/周长生成。");
                    Assert.That(CountSceneObjects("Pixel Scenery"), Is.EqualTo(1), id + " 像素布景只应有一份。");
                    Debug.Log($"[Shards][Pixel][Playtest] round={round + 1} template={id} scale={room.ScaleFactor} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} spawns={room.EnemySpawns.Count} decorations={probe.DecorationCount}");

                    if (room.EnemySpawns.Count > 0)
                    {
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.GreaterThan(0), id + " 入房应放出敌人。");
                        // 清房：逐帧把存活敌人血量清零（与既有试玩验收同口径），验证三波与 CLEARED 链路。
                        var clearDeadline = Time.realtimeSinceStartupAsDouble + 60.0;
                        while (!probe.Cleared && Time.realtimeSinceStartupAsDouble < clearDeadline)
                        {
                            foreach (var actor in Bootstrap.Enemies.Enemies.ToArray())
                            {
                                if (actor != null && !actor.IsDead && actor.Unit != null && actor.Unit.Health > 0f)
                                {
                                    actor.Unit.SetHealth(0f);
                                }
                            }

                            yield return null;
                        }

                        Assert.That(probe.Cleared, Is.True, id + " 三波清完应满足换房条件。");
                    }
                    else
                    {
                        yield return WaitGameSeconds(1.2f);
                        Assert.That(probe.Wave, Is.EqualTo(0), id + " 休整房不应进入波次。");
                        Assert.That(probe.Cleared, Is.False, id + " 休整房不应宣告通关。");
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, id + " 休整房没有敌人。");
                    }

                    var exit = room.Exits[0].StandPosition;
                    probe.Player.Teleport(exit);
                    var nextId = PixelPlaytest.RoomOrder[(round + 1) % PixelPlaytest.RoomOrder.Length];
                    var switchDeadline = Time.realtimeSinceStartupAsDouble + 25.0;
                    while ((probe.LayoutId != nextId || !probe.ControlGranted) && Time.realtimeSinceStartupAsDouble < switchDeadline)
                    {
                        yield return null;
                    }

                    Assert.That(probe.LayoutId, Is.EqualTo(nextId), id + " 清房后走到出口应换到下一间 " + nextId);
                    Assert.That(probe.ControlGranted, Is.True, nextId + " 换房后应重新交还控制。");
                    Assert.That(CountSceneObjects("Pixel Scenery"), Is.EqualTo(1), nextId + " 换房后像素布景应只有一份。");
                    yield return null;
                }
            }
            finally
            {
                probe.TearDown();
                Object.Destroy(probe);
            }

            yield return null;
            yield return null;
            Assert.That(CountSceneObjects("Pixel Scenery"), Is.Zero, "收尾应销毁像素布景。");
            Assert.That(CountSceneObjects("Pixel Bit"), Is.Zero, "收尾应销毁四角像素块。");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, "收尾应清空敌人。");
        }
    }
}
