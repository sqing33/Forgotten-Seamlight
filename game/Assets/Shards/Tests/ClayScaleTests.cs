using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 黏土世界在核心层 ×5(面积 ×25)口径下的定向验收:
    /// 全部 7 张模板的布局/导航校验与非战斗房掩体门控、按面积/周长生成且无上限的泥陶布景、
    /// 地面贴图世界尺度不变粗,以及全部模板的构建/进入/清房/换房循环。
    /// </summary>
    public sealed class ClayScaleTests : GameplayTestBase
    {
        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        [UnityTest]
        public IEnumerator Scenery_GeneratedByAreaAndPerimeter_GroundStaysWorldSpaceTiled()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            var config = Bootstrap.Tuning.Rooms;
            var cursorX = 300f;
            var checkedTemplates = 0;
            foreach (var template in ClayLayouts.Source.Templates)
            {
                var id = template.Id;
                var raw = ClayLayouts.RawLayout(id);
                var scaledLayout = ClayLayouts.Layout(id);
                var rawOrigin = Vector3.right * cursorX;
                cursorX += raw.Arena.Size.x + 60f;
                var scaledOrigin = Vector3.right * cursorX;
                cursorX += scaledLayout.Arena.Size.x + 80f;

                int plainCount, scaledCount, plainMounds, scaledMounds, plainBatches, scaledBatches;
                int scaledClusters, scaledUsed, scaledClusterProps, shortClusters;
                float plainTilesX, scaledTilesX, plainTileSize, scaledTileSize;
                float nearestDecoration, within40Count;
                Material GroundMaterial(Room room)
                {
                    var node = room.Root.Find(RoomBuilder.GroundName);
                    Assert.That(node, Is.Not.Null, room.TemplateId + " 缺地面节点");
                    var renderer = node.GetComponent<MeshRenderer>();
                    Assert.That(renderer, Is.Not.Null, room.TemplateId + " 地面节点缺渲染器");
                    return renderer.sharedMaterial;
                }

                using (var rawRoom = RoomBuilder.Build(raw, new RoomBuildContext
                {
                    Config = config,
                    Origin = rawOrigin,
                    Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                }))
                {
                    Assert.That(rawRoom.ScaleFactor, Is.EqualTo(1f), id + ": 放大前基准应为 1:1");
                    using (var rawWorld = new ClayWorld(Bootstrap, rawRoom, raw, 11UL))
                    {
                        plainCount = rawWorld.DecorationCount;
                        plainMounds = rawWorld.MoundCount;
                        plainBatches = rawWorld.BatchCount;
                        var material = GroundMaterial(rawRoom);
                        plainTilesX = material.mainTextureScale.x;
                        plainTileSize = rawRoom.Bounds.size.x / Mathf.Max(0.001f, plainTilesX);
                        Assert.That(plainCount, Is.GreaterThan(0), id + ": 1:1 时也应有按面积/周长生成的泥陶布景");
                        Assert.That(rawWorld.MidfieldClustersUsed, Is.Zero, id + ": 1:1 基准不应有核心层中场簇");
                    }
                }

                using (var scaledRoom = template.Build(new RoomBuildContext
                {
                    Config = config,
                    Origin = scaledOrigin,
                    Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                }))
                {
                    Assert.That(scaledRoom.ScaleFactor, Is.EqualTo(5f), id + ": 应按核心层比例 ×5 放大");
                    var nav = RoomValidator.Validate(scaledRoom, config);
                    Assert.That(nav, Is.Empty, id + " ×5 房间校验失败: " + RoomTestSupport.Describe(nav));
                    using (var scaledWorld = new ClayWorld(Bootstrap, scaledRoom, scaledLayout, 11UL))
                    {
                        scaledCount = scaledWorld.DecorationCount;
                        scaledMounds = scaledWorld.MoundCount;
                        scaledBatches = scaledWorld.BatchCount;
                        scaledClusters = scaledLayout.MidfieldClusters.Count;
                        scaledUsed = scaledWorld.MidfieldClustersUsed;
                        scaledClusterProps = scaledWorld.MidfieldPropCount;
                        var material = GroundMaterial(scaledRoom);
                        scaledTilesX = material.mainTextureScale.x;
                        scaledTileSize = scaledRoom.Bounds.size.x / Mathf.Max(0.001f, scaledTilesX);

                        shortClusters = 0;
                        foreach (var cluster in scaledLayout.MidfieldClusters)
                        {
                            var center = scaledRoom.Origin + new Vector3(cluster.x, 0f, cluster.y);
                            var near = false;
                            foreach (var point in scaledWorld.Decorations)
                            {
                                if (PlanarDistance(point, center) <= 4.5f)
                                {
                                    near = true;
                                    break;
                                }
                            }

                            if (!near) shortClusters++;
                        }

                        nearestDecoration = float.PositiveInfinity;
                        within40Count = 0;
                        foreach (var point in scaledWorld.Decorations)
                        {
                            var distance = PlanarDistance(point, scaledRoom.PlayerSpawn);
                            if (distance < nearestDecoration) nearestDecoration = distance;
                            if (distance <= 40f) within40Count++;
                        }

                        var plainArea = raw.Arena.Size.x * raw.Arena.Size.y;
                        var scaledArea = scaledLayout.Arena.Size.x * scaledLayout.Arena.Size.y;
                        var plainDensity = plainCount / Mathf.Max(1f, plainArea);
                        var scaledDensity = scaledCount / Mathf.Max(1f, scaledArea);
                        Debug.Log($"[Shards][Clay] scenery compare template={id} function={scaledLayout.Function} " +
                            $"1x props={plainCount} mounds={plainMounds} batches={plainBatches} tiles={plainTilesX:0.##} tileSize={plainTileSize:0.000} | " +
                            $"x5 props={scaledCount} mounds={scaledMounds} batches={scaledBatches} tiles={scaledTilesX:0.##} tileSize={scaledTileSize:0.000} " +
                            $"densityRatio={scaledDensity / Mathf.Max(1e-6f, plainDensity):0.000} clusters={scaledClusters}/{scaledUsed} " +
                            $"clusterProps={scaledClusterProps} shortClusters={shortClusters} nearest={nearestDecoration:0.0}m within40={within40Count:0}");

                        Assert.That(scaledCount, Is.GreaterThanOrEqualTo(plainCount * 12),
                            id + " ×5 布景件数应随面积/周长增长: 1x=" + plainCount + " 5x=" + scaledCount);
                        Assert.That(scaledCount, Is.GreaterThan(180), id + " ×5 布景件数应明显填满房间");
                        Assert.That(scaledDensity / Mathf.Max(1e-6f, plainDensity), Is.GreaterThanOrEqualTo(0.6f),
                            id + " ×5 单位面积布景密度不应被上限截断");
                        Assert.That(scaledBatches, Is.GreaterThan(0), id + " 布景应合并成至少一个渲染批次");
                        Assert.That(scaledBatches, Is.LessThanOrEqualTo(4), id + " 布景应按材质合并成个位数批次");

                        Assert.That(scaledTilesX, Is.EqualTo(RoomScaleDensity.TextureTiles(plainTilesX, 5f)).Within(0.01f),
                            id + " 地面贴图平铺次数应随房间比例 ×5: 1x=" + plainTilesX + " 5x=" + scaledTilesX);
                        Assert.That(scaledTileSize, Is.EqualTo(plainTileSize).Within(plainTileSize * 0.02f),
                            id + " 地面贴图世界尺度应保持: 1x=" + plainTileSize + " x5=" + scaledTileSize);

                        if (scaledLayout.Function == RoomFunction.Combat)
                        {
                            Assert.That(scaledClusters, Is.GreaterThan(0), id + " 战斗房应有核心层中场簇");
                            Assert.That(scaledUsed, Is.EqualTo(scaledClusters), id + " 每个中场掩体簇旁都应有黏土簇装饰");
                            Assert.That(shortClusters, Is.Zero, id + " 每个中场簇 4.5 m 内至少一件布景");
                        }
                        else
                        {
                            Assert.That(scaledClusters, Is.Zero, id + " 非战斗房不应被加掩体簇");
                            Assert.That(scaledUsed, Is.Zero, id + " 非战斗房不应有簇装饰");
                        }

                        Assert.That(nearestDecoration, Is.LessThanOrEqualTo(30f), id + " 玩家出生点 30 m 内应有布景");
                        Assert.That(within40Count, Is.GreaterThanOrEqualTo(10), id + " 玩家出生点 40 m 内应有足够布景");
                        Assert.That(scaledMounds, Is.GreaterThanOrEqualTo(plainMounds * 15),
                            id + " 泥团场数量应按面积增长: 1x=" + plainMounds + " 5x=" + scaledMounds);
                    }
                }

                checkedTemplates++;
                yield return null;
            }

            Assert.That(checkedTemplates, Is.EqualTo(7), "应检查全部 7 张黏土模板");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Playtest_BuildsEntersClearsAndSwitchesAllClayTemplates()
        {
            var ids = ClayPlaytest.TemplateIds;
            var harness = ClayPlaytest.Install(Bootstrap);
            try
            {
                var frames = 0;
                while (!harness.Entered && frames++ < 900) yield return null;
                Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入黏土房间");
                Assert.That(harness.TemplateId, Is.EqualTo(ids[0]));
                Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

                for (var round = 0; round < ids.Length; round++)
                {
                    var id = ids[round];
                    Assert.That(harness.TemplateId, Is.EqualTo(id), "第 " + (round + 1) + " 间应是 " + id);
                    var room = harness.Room;
                    Assert.That(room, Is.Not.Null);
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f), id + " 应按核心层比例 ×5 放大");
                    var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(nav, Is.Empty, id + " 房间校验应通过: " + RoomTestSupport.Describe(nav));
                    var raw = ClayLayouts.RawLayout(id);
                    var layout = ClayLayouts.Layout(id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * 5f).Within(0.01f), id + " 长 ×5");
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * 5f).Within(0.01f), id + " 宽 ×5");
                    Assert.That(harness.World, Is.Not.Null, id + " 应挂上黏土世界");
                    Assert.That(harness.World.DecorationCount, Is.GreaterThan(180), id + " 放大后应有按面积/周长生成的泥陶布景");
                    Assert.That(harness.World.MoundCount, Is.GreaterThanOrEqualTo(60), id + " 放大后泥团场数量应随面积增长");
                    Assert.That(harness.World.BatchCount, Is.LessThanOrEqualTo(4), id + " 布景应合并成个位数批次");

                    if (room.Function == RoomFunction.Combat)
                    {
                        Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应有中场掩体簇");
                        Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房掩体只增不减");
                        Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                            id + " 战斗房出现点最多追加 8 个中场落点");
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.GreaterThan(0), id + " 入房后应放出泥团敌人");
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.SpawnedEnemies), id + " 每个出现点都应生成敌人");
                        Assert.That(harness.World.MidfieldClustersUsed, Is.EqualTo(layout.MidfieldClusters.Count),
                            id + " 每个中场簇旁应有黏土簇装饰");
                        for (var i = 0; i < 10; i++) yield return null;

                        foreach (var actor in Bootstrap.Enemies.Enemies)
                        {
                            if (actor.Unit != null && actor.Unit.Health > 0f)
                            {
                                actor.Unit.SetHealth(0f);
                            }

                            yield return null;
                        }

                        for (var i = 0; i < 30; i++) yield return null;
                        Time.timeScale = 1f;
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), id + " 清房应生效");
                    }
                    else
                    {
                        Assert.That(layout.MidfieldClusters.Count, Is.Zero, id + " 非战斗房不应被加掩体簇");
                        Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), id + " 非战斗房掩体保持原模板数量");
                        Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id + " 非战斗房出现点保持原模板数量");
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), id + " 非战斗房不生成敌人");
                        Assert.That(harness.World.MidfieldClustersUsed, Is.Zero, id + " 非战斗房不应有簇装饰");
                    }

                    frames = 0;
                    while (!harness.Cleared && frames++ < 300) yield return null;
                    Assert.That(harness.Cleared, Is.True, id + " 清房/冷却后应满足换房条件");

                    var exit = room.Exits[0].StandPosition;
                    harness.Player.Teleport(exit);
                    var next = ids[(round + 1) % ids.Length];
                    frames = 0;
                    while (harness.TemplateId == id && frames++ < 300) yield return null;
                    Assert.That(harness.TemplateId, Is.EqualTo(next), id + " 走到出口应换到下一张模板 " + next);
                    Assert.That(harness.World, Is.Not.Null, next + " 换房后应重建黏土世界");
                    yield return null;
                }
            }
            finally
            {
                harness.Shutdown();
            }

            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
            Assert.That(Object.FindObjectsByType<ClayMound>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
                Is.Zero, "收尾后不得残留泥团");
        }
    }
}
