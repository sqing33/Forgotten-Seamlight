using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 剪纸世界「分层」规则与场景的行为验收(PlayMode):
    /// 断言真实命中结果、真实 transform 与真实场景状态,不只断言数据字段。
    /// 坐标一律从模板/层计划按当前房间比例推导，不再写死 ×1 的绝对坐标。
    /// 不搭 TestArena:房间自带几何,避免夹具墙体混进站立点校验。
    /// </summary>
    public sealed class PaperCutWorldTests : GameplayTestBase
    {
        private const string Foldgate = "papercut.ots.combat.foldgate";

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        private Room BuildRawRoom(string templateId, float originX)
        {
            var layout = RoomTestSupport.LoadLayout(templateId);
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = new Vector3(originX, 0f, 300f),
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"房间 {templateId} 搭好后没有通过校验:\n{RoomTestSupport.Describe(issues)}");
            return room;
        }

        private Room BuildScaledRoom(LayoutRoomTemplate template, float originX)
        {
            var room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = new Vector3(originX, 0f, 300f),
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            Assert.That(room.ScaleFactor, Is.EqualTo(template.Layout.ScaleFactor), template.Id + " 搭出的房间应保留放大比例。");
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"房间 {template.Id} 放大后没有通过校验:\n{RoomTestSupport.Describe(issues)}");
            return room;
        }

        private static Vector2 RegionCenter(PaperCutLayerPlan plan, int layer)
        {
            var sum = Vector2.zero;
            var count = 0;
            foreach (var region in plan.Regions)
            {
                if (region.Layer != layer)
                {
                    continue;
                }

                sum += (region.Min + region.Max) * 0.5f;
                count++;
            }

            Assert.That(count, Is.GreaterThan(0), $"层 {layer} 应有纸面区域。");
            return sum / count;
        }

        private static float LayerBoundaryZ(PaperCutLayerPlan plan, int upperLayer)
        {
            var found = false;
            var min = float.MaxValue;
            foreach (var region in plan.Regions)
            {
                if (region.Layer != upperLayer)
                {
                    continue;
                }

                min = Mathf.Min(min, region.Min.y);
                found = true;
            }

            Assert.That(found, Is.True, $"层 {upperLayer} 应有纸面区域。");
            return min;
        }

        private static int ExpectedSheetCount(PaperCutLayerPlan plan)
        {
            var count = 0;
            foreach (var region in plan.Regions)
            {
                var size = region.Max - region.Min;
                if (region.Layer < PaperCutLayouts.LayerColors.Length && size.x > 0f && size.y > 0f)
                {
                    count++;
                }
            }

            return count;
        }

        private static float GroundWashScale(Room room)
        {
            var ground = room.Root.Find(RoomBuilder.GroundName);
            Assert.That(ground, Is.Not.Null, "房间应有地面节点。");
            var renderer = ground.GetComponentInChildren<MeshRenderer>();
            Assert.That(renderer, Is.Not.Null, "地面应有网格渲染器。");
            Assert.That(renderer.sharedMaterial, Is.Not.Null, "地面应换上剪纸纸面材质。");
            Assert.That(renderer.sharedMaterial.HasProperty("_WashScale"), Is.True, "剪纸地面应使用世界空间水彩着色器。");
            return renderer.sharedMaterial.GetFloat("_WashScale");
        }

        private static Transform FindScenery(Transform propRoot)
        {
            var scenery = propRoot.Find("Paper Cut Scenery");
            Assert.That(scenery, Is.Not.Null, "剪纸布景节点应已搭起。");
            return scenery;
        }

        [UnityTest]
        public IEnumerator LayerRegions_ScenerySkyAndTags_FollowTheRoomDesign()
        {
            var oldSky = RenderSettings.skybox;
            using var fold = BuildRawRoom(Foldgate, 0f);
            var world = new PaperCutWorld(Bootstrap, fold);
            try
            {
                var scale = fold.ScaleFactor > 0f ? fold.ScaleFactor : 1f;
                var plan = PaperCutLayouts.For(Foldgate, scale);
                // 三条横纸:南黄(0)、中绿(1)、北紫(2)；折线位置从层区域推导，不写死绝对坐标。
                for (var layer = 0; layer < PaperCutLayouts.LayerColors.Length; layer++)
                {
                    var center = RegionCenter(plan, layer);
                    Assert.That(world.LayerOf(fold.Origin + new Vector3(center.x, 0f, center.y)), Is.EqualTo(layer), $"层 {layer} 中心应判为该层。");
                }

                var margin = 0.1f * scale;
                for (var upper = 1; upper < PaperCutLayouts.LayerColors.Length; upper++)
                {
                    var boundary = LayerBoundaryZ(plan, upper);
                    Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, boundary - margin)), Is.EqualTo(upper - 1), $"折线 z={boundary} 以南一寸仍是下一层。");
                    Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, boundary + margin)), Is.EqualTo(upper));
                }

                // 布景真的立起来了:纸面、剪纸布景节点、纸门架与天空都被换上。
                Assert.That(fold.PropRoot.Find("Paper Cut Scenery"), Is.Not.Null);
                Assert.That(world.SheetCount, Is.EqualTo(ExpectedSheetCount(plan)));
                Assert.That(world.GateCount, Is.EqualTo(plan.Passages.Count), "每处纸门通道都应立起门架。");
                Assert.That(world.DressedClusterCount, Is.Zero, "未放大房间没有核心层中场簇，不应自造簇。");
                Assert.That(RenderSettings.skybox, Is.Not.SameAs(oldSky), "剪纸世界要换上自己的纸天空");
            }
            finally
            {
                world.Dispose();
            }

            yield return null;
            Assert.That(fold.PropRoot.Find("Paper Layer Tags"), Is.Null, "离房后层标节点不应残留");
            Assert.That(RenderSettings.skybox, Is.SameAs(oldSky), "离房后天空应还原");
        }

        [UnityTest]
        public IEnumerator ScaledFoldgate_PlanSceneryAndScatterFollowRoomScale()
        {
            var template = Bootstrap.RoomTemplates.Find(Foldgate) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null);
            var layout = template.Layout;
            var factor = layout.ScaleFactor;
            Assert.That(factor, Is.EqualTo(Bootstrap.Tuning.Rooms.Scale.FactorFor(Foldgate)));
            Assert.That(factor, Is.GreaterThan(1f), "核心层默认应放大房间。");

            var basePlan = PaperCutLayouts.For(Foldgate);
            var plan = PaperCutLayouts.For(Foldgate, factor);
            Assert.That(plan.Regions.Count, Is.EqualTo(basePlan.Regions.Count));
            for (var i = 0; i < basePlan.Regions.Count; i++)
            {
                Assert.That(plan.Regions[i].Min, Is.EqualTo(basePlan.Regions[i].Min * factor));
                Assert.That(plan.Regions[i].Max, Is.EqualTo(basePlan.Regions[i].Max * factor));
            }

            Assert.That(plan.Passages.Count, Is.EqualTo(basePlan.Passages.Count));
            for (var i = 0; i < basePlan.Passages.Count; i++)
            {
                Assert.That(plan.Passages[i].Position, Is.EqualTo(basePlan.Passages[i].Position * factor));
                Assert.That(plan.Passages[i].Width, Is.EqualTo(basePlan.Passages[i].Width * factor).Within(0.001f));
            }

            using var raw = BuildRawRoom(Foldgate, 0f);
            using var scaled = BuildScaledRoom(template, 400f);
            Assert.That(raw.ScaleFactor, Is.EqualTo(1f));
            Assert.That(scaled.ScaleFactor, Is.EqualTo(factor));
            Assert.That(scaled.Bounds.size.x, Is.EqualTo(raw.Bounds.size.x * factor).Within(0.05f));
            Assert.That(scaled.Bounds.size.z, Is.EqualTo(raw.Bounds.size.z * factor).Within(0.05f));

            var rawWorld = new PaperCutWorld(Bootstrap, raw);
            var scaledWorld = new PaperCutWorld(Bootstrap, scaled);
            try
            {
                // 缩放后的折线两侧与三张纸中心仍判在正确层上。
                var margin = 0.1f * factor;
                for (var upper = 1; upper < PaperCutLayouts.LayerColors.Length; upper++)
                {
                    var boundary = LayerBoundaryZ(plan, upper);
                    Assert.That(scaledWorld.LayerOf(scaled.Origin + new Vector3(0f, 0f, boundary - margin)), Is.EqualTo(upper - 1), "缩放后的折线以南仍是下一层。");
                    Assert.That(scaledWorld.LayerOf(scaled.Origin + new Vector3(0f, 0f, boundary + margin)), Is.EqualTo(upper));
                }

                for (var layer = 0; layer < PaperCutLayouts.LayerColors.Length; layer++)
                {
                    var center = RegionCenter(plan, layer);
                    Assert.That(scaledWorld.LayerOf(scaled.Origin + new Vector3(center.x, 0f, center.y)), Is.EqualTo(layer));
                }

                Assert.That(scaledWorld.SheetCount, Is.EqualTo(ExpectedSheetCount(plan)));
                Assert.That(scaledWorld.GateCount, Is.EqualTo(plan.Passages.Count));

                // 地面碎屑按面积密度铺：放大后总数等于按缩放后场地面积换算的密度，不再停留在 6 片。
                var rawScatter = RoomScaleDensity.FromArea(PaperCutWorld.ScatterDensityPerSquareMetre, new Vector2(raw.Bounds.size.x, raw.Bounds.size.z));
                var scaledScatter = RoomScaleDensity.FromArea(PaperCutWorld.ScatterDensityPerSquareMetre, new Vector2(scaled.Bounds.size.x, scaled.Bounds.size.z));
                Assert.That(rawWorld.ScatterCount, Is.EqualTo(rawScatter), "×1 场地应按面积密度铺纸屑。");
                Assert.That(scaledWorld.ScatterCount, Is.EqualTo(scaledScatter), "×5 场地应按缩放后面积铺纸屑。");
                Assert.That(scaledWorld.ScatterCount, Is.GreaterThan(rawWorld.ScatterCount * 10), "放大后纸屑应显著增多，房间不空旷。");

                // 围墙外剪纸天际线按周长换算：×5 的块数 = 基准 ×比例。
                Assert.That(rawWorld.SkylineCount, Is.GreaterThan(0));
                Assert.That(scaledWorld.SkylineCount, Is.EqualTo(RoomScaleDensity.PerimeterCount(rawWorld.SkylineCount, factor)), "放大后天际线按周长等密度加密。");

                // 中场簇只在放大后的战斗房出现，并逐簇摆上本世界纸饰。
                Assert.That(layout.MidfieldClusters, Is.Not.Empty, "核心层应在 ×5 战斗房按面积生成中场簇。");
                Assert.That(rawWorld.DressedClusterCount, Is.Zero);
                Assert.That(scaledWorld.DressedClusterCount, Is.EqualTo(layout.MidfieldClusters.Count), "每个中场簇都应摆上团花与纸灯柱。");

                // 地面贴图走世界空间水彩纸纹：×1 与 ×5 的 _WashScale 相同，不随房间变大而变粗。
                var rawWash = GroundWashScale(raw);
                var scaledWash = GroundWashScale(scaled);
                Assert.That(scaledWash, Is.EqualTo(rawWash).Within(0.001f), "×5 放大不应改变地面纸纹的米制周期。");
                Assert.That(scaledWash, Is.EqualTo(PaperCutWorld.GroundPatternWashScale).Within(0.001f));
                Assert.That(scaledWash, Is.LessThan(10f), "地面纸纹周期按米计，不随房间放大变粗。");

                // 纸门架只横向跨满缩放后的缺口，高度保持角色尺度（折线墙高不随 ×5 放大）。
                var rawScenery = FindScenery(raw.PropRoot);
                var scaledScenery = FindScenery(scaled.PropRoot);
                var rawLintel = rawScenery.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Lintel");
                Assert.That(rawLintel, Is.Not.Null);
                var gates = scaledScenery.GetComponentsInChildren<Transform>().Where(t => t.name == "Paper Gate").ToList();
                Assert.That(gates.Count, Is.EqualTo(plan.Passages.Count));
                for (var i = 0; i < gates.Count; i++)
                {
                    var lintel = gates[i].Find("Lintel");
                    Assert.That(lintel, Is.Not.Null);
                    Assert.That(lintel.localPosition.y, Is.EqualTo(rawLintel.localPosition.y).Within(0.01f), "纸门架高度保持基础尺度，不随 ×5 变成巨门。");
                    var post = gates[i].Find("Post L");
                    Assert.That(post.localScale.y, Is.EqualTo(2.6f).Within(0.01f));
                    Assert.That(lintel.localScale.x, Is.EqualTo(plan.Passages[i].Width + 0.9f).Within(0.01f), "纸门架横梁应跨满缩放后的缺口宽度。");
                }
            }
            finally
            {
                scaledWorld.Dispose();
                rawWorld.Dispose();
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator CrossLayerMelee_Misses_RangedPierces_SameLayerMelee_Hits()
        {
            var template = Bootstrap.RoomTemplates.Find(Foldgate) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null);
            using var room = BuildScaledRoom(template, 200f);
            var plan = PaperCutLayouts.For(Foldgate, room.ScaleFactor);
            var playerLocal = new Vector2(room.PlayerSpawn.x - room.Origin.x, room.PlayerSpawn.z - room.Origin.z);
            var playerLayer = plan.LayerAtLocal(playerLocal);
            var farLayer = -1;
            foreach (var region in plan.Regions)
            {
                if (region.Layer != playerLayer && region.Layer > farLayer)
                {
                    farLayer = region.Layer;
                }
            }

            Assert.That(farLayer, Is.GreaterThanOrEqualTo(0), "模板应有与玩家不同层的纸面。");
            if (farLayer == playerLayer)
            {
                farLayer = plan.Regions[0].Layer == playerLayer ? 1 : plan.Regions[0].Layer;
            }

            var farLocal = RegionCenter(plan, farLayer);
            var nearLocal = RegionCenter(plan, playerLayer);
            var player = SpawnPlayer(view: null, position: room.PlayerSpawn, yawDegrees: room.PlayerSpawnYaw);
            Bootstrap.Enemies.BindRoom(room);
            var far = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(farLocal.x, 0f, farLocal.y));
            var near = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(nearLocal.x, 0f, nearLocal.y));
            far.Unit.HurtProtectionDuration = 0f;
            near.Unit.HurtProtectionDuration = 0f;
            // 玩家单位带暴击率,Strike 走完整命中结算含随机暴击;零化暴击让伤害断言确定。
            player.Unit.Stats.SetBase(StatIds.CritChance, 0f);
            var oldSky = RenderSettings.skybox;
            using var world = new PaperCutWorld(Bootstrap, room);

            // 前提:三方真的站在不同纸层上,纸梭真的生成在场。
            Assert.That(far, Is.Not.Null);
            Assert.That(world.LayerOf(player.Unit), Is.EqualTo(playerLayer));
            Assert.That(world.LayerOf(far.Unit), Is.EqualTo(farLayer));
            Assert.That(world.LayerOf(near.Unit), Is.EqualTo(playerLayer));
            Assert.That(farLayer, Is.Not.EqualTo(playerLayer));

            // 异层挥砍落空:没有伤害、没有硬直击退,结果是 NoEffect,并迸出纸屑。
            var cross = Strike(player.Unit, far.Unit, 20f, AttackKind.Melee);
            Assert.That(cross.HealthLost, Is.EqualTo(0f));
            Assert.That(cross.Outcome, Is.EqualTo(HitOutcome.NoEffect));
            Assert.That(world.CrossLayerCancels, Is.EqualTo(1));
            Assert.That(world.ScrapCount, Is.GreaterThan(0), "异层挥砍落空应有纸屑反馈");

            // 远程穿层可中。
            var pierce = Strike(player.Unit, far.Unit, 20f, AttackKind.Ranged);
            Assert.That(pierce.HealthLost, Is.EqualTo(20f).Within(0.001f));
            Assert.That(world.CrossLayerRangedHits, Is.EqualTo(1));

            // 同层挥砍命中。
            var same = Strike(player.Unit, near.Unit, 20f, AttackKind.Melee);
            Assert.That(same.HealthLost, Is.EqualTo(20f).Within(0.001f));

            // 规则对双方对等生效:纸梭的异层挥砍也落空,它的飞镖穿层可中。
            var enemyCross = Strike(far.Unit, player.Unit, 10f, AttackKind.Melee);
            Assert.That(enemyCross.HealthLost, Is.EqualTo(0f));
            Assert.That(enemyCross.Outcome, Is.EqualTo(HitOutcome.NoEffect));
            var enemyPierce = Strike(far.Unit, player.Unit, 10f, AttackKind.Ranged);
            Assert.That(enemyPierce.HealthLost, Is.EqualTo(10f).Within(0.001f));

            // 层标真的挂在每个单位头顶(读实际 transform)。
            world.Tick(0.1f);
            var tags = room.PropRoot.Find("Paper Layer Tags");
            Assert.That(tags, Is.Not.Null);
            var tagCount = 0;
            foreach (Transform child in tags)
            {
                if (child.name != "Layer Tag") continue; // 纸屑也挂在同一节点下,按名字过滤。
                tagCount++;
                Assert.That(child.localPosition.y, Is.GreaterThan(2f), "层标应悬在单位头顶");
            }
            Assert.That(tagCount, Is.EqualTo(3), "玩家与两只纸梭各挂一枚层标");

            // 离房清理:纸屑、层标、天空全部还原,不残留场景状态。
            world.Dispose();
            yield return null;
            Assert.That(world.ScrapCount, Is.Zero);
            Assert.That(world.TagCount, Is.Zero);
            Assert.That(room.PropRoot.Find("Paper Layer Tags"), Is.Null);
            Assert.That(RenderSettings.skybox, Is.SameAs(oldSky));
        }

        [UnityTest]
        public IEnumerator PlaytestEntry_CommandLineParsingAndAutoInstall()
        {
            // 参数解析:带值取模板、无 flag 不挂、有 flag 无值取缺省。
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { "-shardsPapercut", "papercut.td2d.combat.scissors" }, out var explicitId), Is.True);
            Assert.That(explicitId, Is.EqualTo("papercut.td2d.combat.scissors"));
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { "-batchMode" }, out _), Is.False);
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { PaperCutPlaytest.Argument }, out var defaultId), Is.True);
            Assert.That(defaultId, Is.EqualTo(PaperCutPlaytest.DefaultTemplate));

            // 入口挂载:AutoInstall 按注入参数找到场景里的 Bootstrap 并挂上试玩夹具。
            Assert.That(PaperCutPlaytest.AutoInstall(new[] { PaperCutPlaytest.Argument, "papercut.ots.combat.foldgate" }), Is.True);
            var fixture = UnityEngine.Object.FindFirstObjectByType<PaperCutPlaytest>();
            Assert.That(fixture, Is.Not.Null);
            Assert.That(fixture.Cleared, Is.False);
            yield return null;
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator AllPapercutTemplates_ScaledX5_BuildEnterClearAndChangeRoom()
        {
            SpawnPlayer(Views, Vector3.zero, 0f);
            Player.Unit.Invincibility.Add("papercut-lifecycle");
            var factor = Bootstrap.Tuning.Rooms.Scale.Factor;
            var oldSky = RenderSettings.skybox;
            var originX = 0f;
            var checkedTemplates = 0;
            foreach (var id in PaperCutContentTests.PapercutTemplates)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(factor), id + " 应按核心层统一比例放大。");
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat), id + " 剪纸模板目前均为战斗房。");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * factor).Within(0.01f), id);
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * factor).Within(0.01f), id);
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不随放大变化。");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(layout.Doors[i].Position, Is.EqualTo(raw.Doors[i].Position * factor), $" doors[{i}]");
                }

                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体，数量不减少。");
                Assert.That(layout.MidfieldClusters, Is.Not.Empty, id + " 战斗房应生成中场掩体簇。");
                Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8), id + " 战斗房出现点最多 +8。");

                // 同一时间只保留当前房间：上一间 Dispose 后再搭下一间，验证换房与清理。
                var room = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = new Vector3(originX, 0f, 300f),
                    Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                });
                originX += room.Bounds.size.x + 200f;
                var world = new PaperCutWorld(Bootstrap, room);
                var spawned = 0;
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(factor), id);
                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, id + " ×5 房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * factor).Within(0.05f), id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * factor).Within(0.05f), id);
                    Assert.That(world.SheetCount, Is.GreaterThanOrEqualTo(2), id + " 应铺出分层纸面。");
                    Assert.That(world.GateCount, Is.EqualTo(PaperCutLayouts.For(id, factor).Passages.Count), id + " 纸门架数应与层计划通道数一致。");
                    Assert.That(world.DressedClusterCount, Is.EqualTo(layout.MidfieldClusters.Count), id + " 中场簇旁应摆上团花与纸灯柱。");

                    Player.Motor.Teleport(room.PlayerSpawn);
                    Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                    if (room.ViewMode != ViewModeId.TopDown2D)
                    {
                        Views.SetLook(room.PlayerSpawnYaw, 12f);
                    }

                    Bootstrap.Enemies.BindRoom(room);
                    yield return null;
                    foreach (var spawn in room.EnemySpawns)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True, $"{id} 走不到出现点 {spawn.Position}");
                        var enemy = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", spawn.Position);
                        Assert.That(enemy, Is.Not.Null, $"{id} 应在出现点生成纸梭");
                        spawned++;
                    }

                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(spawned), id + " 全部纸梭应生成在场。");
                    yield return null;

                    // 清房：分层规则下远程穿层可中，逐只击破全部纸梭。
                    foreach (var enemy in Bootstrap.Enemies.Enemies.ToList())
                    {
                        enemy.Unit.HurtProtectionDuration = 0f;
                        Strike(Player.Unit, enemy.Unit, 9999f, AttackKind.Ranged);
                    }

                    Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, id + " 清房后不应有存活纸梭。");
                    Debug.Log($"[Shards][PaperCut][Scale] template={id} view={room.ViewMode} scale={factor} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                              $"spawns={room.EnemySpawns.Count} cleared={spawned} clusters={layout.MidfieldClusters.Count} " +
                              $"sheets={world.SheetCount} gates={world.GateCount} scatter={world.ScatterCount} skyline={world.SkylineCount} dressed={world.DressedClusterCount}");
                }
                finally
                {
                    world.Dispose();
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                }

                yield return null;
                Assert.That(room.PropRoot.Find("Paper Cut Scenery"), Is.Null, id + " 离开后剪纸布景应清理。");
                Assert.That(room.PropRoot.Find("Paper Layer Tags"), Is.Null, id + " 离开后层标不应残留。");
                Assert.That(RenderSettings.skybox, Is.SameAs(oldSky), id + " 离房后天空应还原。");
                room.Dispose();
                yield return null;
                checkedTemplates++;
            }

            Assert.That(checkedTemplates, Is.EqualTo(PaperCutContentTests.PapercutTemplates.Length), "应整轮覆盖剪纸全部房间模板。");
        }

        [Test]
        public void NonCombatPapercutLayout_AtX5_KeepsCoverSpawnsAndNoMidfieldClusters()
        {
            var factor = new RoomBuildConfig().Scale.Factor;
            var config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = factor } };
            foreach (var function in new[] { RoomFunction.Start, RoomFunction.Rest, RoomFunction.Boss })
            {
                // 用同一份剪纸战斗布局几何模拟非战斗房：核心层只对战斗房补掩体/中场簇/落点，非战斗房应保持原样。
                var layout = RoomTestSupport.LoadLayout(Foldgate);
                layout.Function = function;
                var covers = layout.Cover.Count;
                var spawns = layout.EnemySpawns.Count;
                var applied = RoomLayoutScale.Apply(layout, config);
                Assert.That(applied, Is.EqualTo(factor));
                Assert.That(layout.Cover.Count, Is.EqualTo(covers), function + " 非战斗房不应按面积补掩体。");
                Assert.That(layout.MidfieldClusters, Is.Empty, function + " 非战斗房不应生成中场掩体簇。");
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(spawns), function + " 非战斗房不应补中场落点。");
            }

            var combat = RoomTestSupport.LoadLayout(Foldgate);
            var combatCovers = combat.Cover.Count;
            Assert.That(RoomLayoutScale.Apply(combat, config), Is.EqualTo(factor));
            Assert.That(combat.Cover.Count, Is.GreaterThanOrEqualTo(combatCovers), "对照：同为剪纸战斗房几何时应走按面积补掩体分支。");
            Assert.That(combat.MidfieldClusters, Is.Not.Empty, "对照：战斗房应生成中场簇。");
        }

        [UnityTest]
        public IEnumerator PaperShuttle_IsAThinSheet_WithGoldCutoutCore()
        {
            var template = Bootstrap.RoomTemplates.Find("papercut.td2d.combat.scissors") as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null);
            using var room = BuildScaledRoom(template, 400f);
            Bootstrap.Enemies.BindRoom(room);
            var shuttle = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(0f, 0f, 0f));
            yield return null;

            // 前提:生成的确实是纸梭且活着。
            Assert.That(shuttle, Is.Not.Null);
            Assert.That(shuttle.Def.Id, Is.EqualTo("enemy.paper_shuttle"));
            Assert.That(shuttle.IsDead, Is.False);

            var body = shuttle.transform.Find("Body");
            Assert.That(body, Is.Not.Null, "纸梭应有薄片身体");
            var bounds = body.GetComponent<Renderer>().bounds;
            Assert.That(bounds.size.z, Is.LessThanOrEqualTo(0.25f), "纸梭身体必须是薄片(侧面难以下手)");
            Assert.That(bounds.size.y, Is.GreaterThanOrEqualTo(1.2f), "薄片要立得够高,读得出敌人轮廓");

            var core = shuttle.transform.Find("Core");
            Assert.That(core, Is.Not.Null);
            Assert.That(core.GetComponent<Renderer>().sharedMaterial,
                Is.SameAs(Bootstrap.Rendering.Style.GetMaterial(StyleSlot.EnemyAccent)), "镂空纸芯应使用敌方亮色槽");
        }

        [UnityTest]
        public IEnumerator PapercutPlaytestEntry_BootsRoomPlayerEnemiesAndView()
        {
            var fixture = Bootstrap.gameObject.AddComponent<PaperCutPlaytest>();
            fixture.Setup(Bootstrap, "papercut.td2d.combat.scissors");
            try
            {
                var raw = RoomTestSupport.LoadLayout("papercut.td2d.combat.scissors");
                var factor = Bootstrap.Tuning.Rooms.Scale.FactorFor("papercut.td2d.combat.scissors");
                Assert.That(fixture.Room, Is.Not.Null);
                Assert.That(fixture.World, Is.Not.Null);
                Assert.That(fixture.Player, Is.Not.Null);
                Assert.That(fixture.Room.TemplateId, Is.EqualTo("papercut.td2d.combat.scissors"));
                Assert.That(fixture.Room.ScaleFactor, Is.EqualTo(factor));
                Assert.That(Bootstrap.Views.IsActive, Is.True);
                Assert.That(Bootstrap.Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
                Assert.That(fixture.Room.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8), "剪刀裁模板放大后的出现点应在原值..原值+8");
                Assert.That(fixture.SpawnedEnemies, Is.EqualTo(System.Math.Min(12, fixture.Room.EnemySpawns.Count)), "试玩入口在每个出现点生成纸梭，最多 12 只");
                Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(fixture.SpawnedEnemies));
                Assert.That(fixture.Player.Controller.enabled, Is.True, "试玩入口要交出操作权");
                Assert.That(fixture.Player.Interactor.enabled, Is.True);

                fixture.Player.Unit.Invincibility.Add("papercut-test");
                foreach (var enemy in new List<EnemyActor>(Bootstrap.Enemies.Enemies))
                {
                    enemy.Unit.HurtProtectionDuration = 0f;
                    Strike(fixture.Player.Unit, enemy.Unit, 9999f, AttackKind.Ranged);
                }

                Assert.That(fixture.Cleared, Is.True, "全部纸梭被击败后试玩入口应报告清房");
            }
            finally
            {
                Bootstrap.Enemies.Clear();
                Bootstrap.Views.Exit();
                UnityEngine.Object.Destroy(fixture);
            }

            yield return null;
        }
    }
}
