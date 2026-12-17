using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using CoreViewMode = Shards.Core.Difficulty.ViewMode;
using RoomFunc = Shards.Core.Difficulty.RoomFunction;
using RoomFunction = Shards.Game.Rooms.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 赛博朋克世界面积 ×25 定向验收：四个战斗模板逐个走真实构建、导航校验、真实进入视角、
    /// 真实编组波次清房与拆房换下一间；布景数量按面积 / 周长增长且中场不空旷；地面世界空间噪声尺度不随放大拉粗；
    /// 机关布置与闸门面板宽度随比例换算而厚度保持角色尺度。
    /// </summary>
    public sealed class CyberpunkScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;

        // 独立期望锚点：写死在测试里的 ×1 基线，不读产品 RoomScaleDensity / CyberpunkStyles 常量，
        // 这样产品的面积/周长换算或地面噪声尺度被改坏时用例会失败，而不是跟着产品公式一起“全绿”。
        private const float ExpectedGroundWashMetres = 9f;
        private const int BaseRainDropsX1 = 90;
        private const int ExpectedRainDropsX5 = BaseRainDropsX1 * 5 * 5;
        private const float MinCentralDecorShare = 0.2f;
        private const float MaxNearestDecorMetres = 20f;

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        private IRoomTemplateSource CyberSource()
        {
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(Bootstrap.Tuning.Rooms, issues);
            Assert.That(issues, Is.Empty, () => string.Join("\n", issues.Select(i => i.ToString())));
            return source;
        }

        private static RoomLayout LoadRawLayout(string templateId)
        {
            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, CyberpunkContent.DataFolderName));
            var file = RoomLayoutFiles.FileOf(templateId);
            Assert.That(source.Exists(file), Is.True, "共享 Data 目录里应有 " + templateId + " 的原始布局。");
            var issues = new List<ContentIssue>();
            var layout = RoomLayoutReader.Read(templateId, source.ReadText(file), issues);
            Assert.That(issues, Is.Empty, () => templateId + ": " + RoomTestSupport.Describe(issues));
            return layout;
        }

        private static StyleSlot MapSlot(string slot)
        {
            switch (slot)
            {
                case RoomStyleSlots.Ground: return StyleSlot.Ground;
                case RoomStyleSlots.Wall: return StyleSlot.Wall;
                case RoomStyleSlots.Cover: return StyleSlot.Wood;
                case RoomStyleSlots.Platform: return StyleSlot.Platform;
                default: return StyleSlot.Prop;
            }
        }

        private static int CountDirect(Transform root, string name)
        {
            var count = 0;
            foreach (Transform child in root)
            {
                if (child.name == name) count++;
            }

            return count;
        }

        [UnityTest]
        public IEnumerator AllCyberTemplates_ScaledLayoutsValidateAndPassNavigation()
        {
            var source = CyberSource();
            var templates = source.Templates.OfType<LayoutRoomTemplate>().OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            var expectedIds = CyberpunkContent.ReadTemplateIds().OrderBy(id => id, StringComparer.Ordinal).ToList();
            Assert.That(templates.Count, Is.GreaterThan(0), "赛博世界至少应有模板。");
            Assert.That(templates.Select(t => t.Id), Is.EquivalentTo(expectedIds), "模板来源应与共享清单里的赛博条目一一对应。");

            // 本世界只登记了战斗房；没有首领/起始/休整模板，因此不会出现非战斗房被按面积补掩体簇的情况。
            var registered = Bootstrap.Combat.Content.RoomTemplates.Items.Where(i => i.World == CyberpunkContent.WorldId).ToList();
            Assert.That(registered, Is.Not.Empty, "room_templates.json 应登记 world.cyberpunk。");
            Assert.That(registered.All(i => i.Functions.Contains(RoomFunc.Combat)), Is.True, "赛博已登记房间都应含 combat 功能。");
            Assert.That(registered.Any(i => i.Functions.Contains(RoomFunc.Start) || i.Functions.Contains(RoomFunc.Rest) || i.Functions.Contains(RoomFunc.Boss)),
                Is.False, "本世界没有起始/休整/首领房模板。");

            foreach (var template in templates)
            {
                var layout = template.Layout;
                var factor = Bootstrap.Tuning.Rooms.Scale.FactorFor(template.Id);
                Assert.That(factor, Is.EqualTo(Factor), template.Id + " 应使用核心层统一比例 ×5。");
                Assert.That(layout.World, Is.EqualTo(CyberpunkContent.WorldId), template.Id);
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat), template.Id + " 赛博模板均为战斗房。");
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id + " 布局应按 ×5 放大。");

                var raw = LoadRawLayout(template.Id);
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.01f), template.Id + " 场地 x 应 ×5");
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.01f), template.Id + " 场地 z 应 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight).Within(0.01f), template.Id + " 墙高不放大");
                Assert.That(layout.PlayerSpawn.Position.x, Is.EqualTo(raw.PlayerSpawn.Position.x * Factor).Within(0.01f), template.Id + " 出生点 x 应 ×5");
                Assert.That(layout.PlayerSpawn.Position.z, Is.EqualTo(raw.PlayerSpawn.Position.z * Factor).Within(0.01f), template.Id + " 出生点 z 应 ×5");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), template.Id);
                Assert.That(layout.Walls.Count, Is.EqualTo(raw.Walls.Count), template.Id);
                Assert.That(layout.Platforms.Count, Is.EqualTo(raw.Platforms.Count), template.Id);
                Assert.That(layout.Ramps.Count, Is.EqualTo(raw.Ramps.Count), template.Id);
                // 战斗房按面积补中场掩体簇与最多 +8 个中场落点；非战斗房门控由核心层用例覆盖。
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), template.Id + " 战斗房应生成中场掩体簇。");
                Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), template.Id + " 战斗房应按面积补足掩体。");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), template.Id + " 战斗房应补中场出现点。");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), template.Id + " 最多补 8 个中场出现点。");

                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.1f), template.Id);
                Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.1f), template.Id);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, () => template.Id + " ×5 房间校验/导航未通过:\n" + RoomTestSupport.Describe(issues));
                Debug.Log($"[Shards][Cyber][Scale] template={template.Id} view={layout.ViewMode} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                          $"raw_cover={raw.Cover.Count} cover={layout.Cover.Count} raw_spawns={raw.EnemySpawns.Count} spawns={layout.EnemySpawns.Count} " +
                          $"clusters={layout.MidfieldClusters.Count} nav_issues=0 build_ms={room.Stats.TotalMilliseconds:0.0}");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator CyberScenery_FollowsAreaAndPerimeter_AndGroundGrainStaysWorldSpace()
        {
            var source = CyberSource();
            var templates = source.Templates.OfType<LayoutRoomTemplate>().OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            var style = Bootstrap.Rendering.Style;
            style.SetProfile(CyberpunkStyles.Profile);
            try
            {
                foreach (var template in templates)
                {
                    var layout = template.Layout;
                    var raw = LoadRawLayout(template.Id);
                    var scale = layout.ScaleFactor;
                    Assert.That(scale, Is.EqualTo(Factor), template.Id);
                    using var room = template.Build(new RoomBuildContext
                    {
                        Config = Bootstrap.Tuning.Rooms,
                        Style = slot => style.GetMaterial(MapSlot(slot)),
                    });

                    var groundMaterial = room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(groundMaterial.shader.name, Is.EqualTo("Shards/Watercolor"), template.Id + " 地面应走水彩世界空间着色器。");
                    Assert.That(groundMaterial.GetFloat("_WashScale"), Is.EqualTo(ExpectedGroundWashMetres).Within(0.001f),
                        template.Id + " 地面噪声应以米写死（测试独立锚点：每 9 米重复），不随 ×5 放大。");
                    Assert.That(groundMaterial.GetTexture("_PaperNoise"), Is.Not.Null, template.Id + " 地面纸纹贴图应在。");
                    var scaledTilesAcross = room.Bounds.size.x / ExpectedGroundWashMetres;
                    var rawTilesAcross = raw.Arena.Size.x / ExpectedGroundWashMetres;
                    Assert.That(scaledTilesAcross, Is.EqualTo(rawTilesAcross * Factor).Within(0.05f),
                        template.Id + " 放大后地面纹理每米重复次数不变（仍按 9 米一格）、横向平铺次数应精确是 ×1 的 5 倍，而不是被拉粗。");

                    using var world = new CyberpunkWorld(Bootstrap, room, layout, 7);
                    yield return null; // 让装饰体的临时碰撞体销毁落地

                    var scenery = room.PropRoot.Find("Cyberpunk Scenery");
                    Assert.That(scenery, Is.Not.Null, template.Id + " 应有赛博街景根。");
                    Assert.That(scenery.GetComponentsInChildren<Collider>(true), Is.Empty, template.Id + " 街景应全部无碰撞，不堵导航。");

                    // ×5 独立锚点：基础件数（×1 实测口径）× 面积 25 / 周长 5，不使用产品的 RoomScaleDensity 现算。
                    const int areaMultiple = 25; // 5 × 5
                    const int perimeterMultiple = 5;
                    var minAreaHolo = 2 * areaMultiple; // 50
                    var maxAreaHolo = 3 * areaMultiple; // 75
                    var minAreaPuddle = 5 * areaMultiple; // 125
                    var maxAreaPuddle = 8 * areaMultiple; // 200
                    var minPerimeterVendor = 3 * perimeterMultiple; // 15
                    var maxPerimeterVendor = 4 * perimeterMultiple; // 20
                    var expectedBlades = 4 * 2 * perimeterMultiple; // 40：四面墙各 2 块 ×5
                    var expectedStripsFloor = layout.Walls.Count * 2 * 1 * perimeterMultiple; // 每面墙两侧各至少 1 段 ×5

                    var holo = CountDirect(scenery, "Holo Ad");
                    var puddles = CountDirect(scenery, "Puddle");
                    var vendors = CountDirect(scenery, "Vending");
                    var blades = CountDirect(scenery, "Sign Blade");
                    var backings = CountDirect(scenery, "Sign Backing");
                    var strips = CountDirect(scenery, "Neon Strip");
                    var joints = CountDirect(scenery, "Joint");
                    var conduits = CountDirect(scenery, "Conduit N") + CountDirect(scenery, "Conduit S")
                                   + CountDirect(scenery, "Conduit E") + CountDirect(scenery, "Conduit W");
                    var rain = scenery.Find("Rain");

                    Assert.That(holo, Is.InRange(minAreaHolo, maxAreaHolo), template.Id + " 全息广告应按面积生成。");
                    Assert.That(puddles, Is.InRange(minAreaPuddle, maxAreaPuddle), template.Id + " 水洼应按面积生成。");
                    Assert.That(vendors, Is.InRange(minPerimeterVendor, maxPerimeterVendor), template.Id + " 售货亭应按周长生成。");
                    Assert.That(blades, Is.EqualTo(expectedBlades), template.Id + " 竖招牌应按周长铺满四面墙（避开门口）。");
                    Assert.That(backings, Is.EqualTo(blades), template.Id + " 每块竖招牌应有背板。");
                    Assert.That(strips, Is.GreaterThanOrEqualTo(expectedStripsFloor), template.Id + " 墙面灯条应随墙长分段增加。");
                    Assert.That(conduits, Is.EqualTo(4), template.Id + " 四面墙顶应有管线。");
                    Assert.That(joints, Is.GreaterThanOrEqualTo(4), template.Id);
                    Assert.That(rain, Is.Not.Null, template.Id + " 应有雨幕。");
                    Assert.That(rain.childCount, Is.EqualTo(ExpectedRainDropsX5),
                        template.Id + " 雨滴应按面积生成（测试独立锚点：×1 基线 90 滴，×5 = 90×25 = 2250）。");

                    // 放大后街面不空旷：场地中部（60% 范围）应有可观数量的地面/半空布景，出生点附近也应有装饰。
                    var halfX = room.Bounds.extents.x;
                    var halfZ = room.Bounds.extents.z;
                    var central = 0;
                    var nearest = float.MaxValue;
                    var playerX = room.PlayerSpawn.x - room.Origin.x;
                    var playerZ = room.PlayerSpawn.z - room.Origin.z;
                    foreach (Transform child in scenery)
                    {
                        var counts = child.name == "Holo Ad" || child.name == "Puddle" || child.name == "Vending" || child.name == "Sign Blade";
                        if (!counts) continue;
                        var p = child.localPosition;
                        if (Mathf.Abs(p.x) <= halfX * 0.6f && Mathf.Abs(p.z) <= halfZ * 0.6f) central++;
                        var dx = p.x - playerX;
                        var dz = p.z - playerZ;
                        nearest = Mathf.Min(nearest, Mathf.Sqrt(dx * dx + dz * dz));
                    }

                    var decorTotal = holo + puddles + vendors + blades;
                    Assert.That(central, Is.GreaterThanOrEqualTo(Mathf.CeilToInt(decorTotal * MinCentralDecorShare)),
                        template.Id + " 场地中部不应只靠墙摆布景（固定阈值：中场占比至少两成）。");
                    Assert.That(nearest, Is.LessThanOrEqualTo(MaxNearestDecorMetres),
                        template.Id + " 出生点 20 米内应有可见装饰（固定阈值），放大后不空旷。");

                    Debug.Log($"[Shards][Cyber][Scenery] template={template.Id} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                              $"holo={holo} puddles={puddles} vending={vendors} blades={blades} strips={strips} joints={joints} " +
                              $"rain={rain.childCount} central={central}/{decorTotal} nearest_decor_m={nearest:0.0} wash_m={groundMaterial.GetFloat("_WashScale"):0.0}");
                }
            }
            finally
            {
                style.SetProfile(WorldStyles.CreatePastoral());
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AllCyberTemplates_BuildEnterClearAndLeaveInSequence()
        {
            var source = CyberSource();
            var templates = source.Templates.OfType<LayoutRoomTemplate>().OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            Assert.That(templates.Count, Is.GreaterThan(0));
            SpawnPlayer(Views, Vector3.zero, 0f);
            CyberpunkContent.EnsureWasp(Bootstrap.Combat.Content);
            var content = Bootstrap.Combat.Content;

            foreach (var template in templates)
            {
                var layout = template.Layout;
                var factor = layout.ScaleFactor;
                Assert.That(factor, Is.EqualTo(Factor), template.Id);
                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var roomIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(roomIssues, Is.Empty, () => template.Id + " 房间/导航校验未通过:\n" + RoomTestSupport.Describe(roomIssues));

                // 机关布置按同一比例缩放：位置在放大场地内；闸门只拉宽通道跨度，厚度保持角色尺度。
                var rawSpecs = CyberpunkContent.LoadDeviceSpecs(template.Id);
                var specs = CyberpunkContent.ScaleDeviceSpecs(rawSpecs, factor);
                Assert.That(specs.Count, Is.GreaterThan(0), template.Id + " 应有机关布置。");
                for (var i = 0; i < rawSpecs.Count; i++)
                {
                    var raw = rawSpecs[i];
                    var scaled = specs[i];
                    Assert.That(scaled.Kind, Is.EqualTo(raw.Kind), template.Id);
                    Assert.That(scaled.Position.x, Is.EqualTo(raw.Position.x * factor).Within(0.01f), template.Id + " 机关位置 x 应 ×5");
                    Assert.That(scaled.Position.z, Is.EqualTo(raw.Position.z * factor).Within(0.01f), template.Id + " 机关位置 z 应 ×5");
                    Assert.That(scaled.Position.y, Is.EqualTo(raw.Position.y).Within(0.01f), template.Id + " 机关高度不变");
                    if (raw.Kind == "shutter")
                    {
                        Assert.That(Mathf.Max(scaled.Size.x, scaled.Size.y), Is.EqualTo(Mathf.Max(raw.Size.x, raw.Size.y) * factor).Within(0.01f),
                            template.Id + " 闸门面板跨度应 ×5");
                        Assert.That(Mathf.Min(scaled.Size.x, scaled.Size.y), Is.EqualTo(Mathf.Min(raw.Size.x, raw.Size.y)).Within(0.01f),
                            template.Id + " 闸门厚度保持角色尺度，不 ×5");
                    }
                }

                Bootstrap.Enemies.BindRoom(room);
                Player.Motor.Teleport(room.PlayerSpawn);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 12f);
                yield return null;

                var world = new CyberpunkWorld(Bootstrap, room, layout, 7);
                try
                {
                    Assert.That(CyberpunkWorld.Current, Is.SameAs(world), template.Id);
                    Assert.That(world.Breakers.Count, Is.EqualTo(specs.Count(s => s.Kind == "breaker")), template.Id);
                    Assert.That(world.Shutters.Count, Is.EqualTo(specs.Count(s => s.Kind == "shutter")), template.Id);
                    Assert.That(world.Turrets.Count, Is.EqualTo(specs.Count(s => s.Kind == "turret")), template.Id);
                    var halfX = layout.Arena.Size.x * 0.5f;
                    var halfZ = layout.Arena.Size.y * 0.5f;
                    foreach (var shutter in world.Shutters)
                    {
                        var panel = shutter.transform.Find("Panel");
                        Assert.That(panel, Is.Not.Null, template.Id);
                        Assert.That(Mathf.Abs(shutter.transform.position.x - room.Origin.x), Is.LessThanOrEqualTo(halfX + 0.1f), template.Id);
                        Assert.That(Mathf.Abs(shutter.transform.position.z - room.Origin.z), Is.LessThanOrEqualTo(halfZ + 0.1f), template.Id);
                        Assert.That(panel.localScale.x, Is.LessThanOrEqualTo(halfX * 2f), template.Id);
                        Assert.That(panel.localScale.z, Is.LessThanOrEqualTo(halfZ * 2f), template.Id);
                    }

                    var coreView = ToCore(layout.ViewMode);
                    var pool = EnemyPool.For(content, layout.World, coreView);
                    Assert.That(pool, Is.Not.Empty, template.Id + " 应有可编组敌人。");
                    var encounter = BuildEncounter(template, content);
                    Assert.That(encounter.EnemyCount, Is.InRange(24, 32), template.Id + " 放大后每房 24–32 只。");
                    var plan = ConstructPlan(template, encounter, (ulong)SeedOf(template.Id));
                    var started = Time.realtimeSinceStartup;
                    var waves = new EncounterWaves(Bootstrap, room, plan);
                    var spawned = 0;
                    var killed = 0;
                    try
                    {
                        for (var step = 0; step < 80 && !waves.Complete; step++)
                        {
                            var before = Bootstrap.Enemies.Enemies.Count(e => e && !e.IsDead);
                            waves.Tick(2f);
                            var aliveNow = Bootstrap.Enemies.Enemies.Count(e => e && !e.IsDead);
                            if (aliveNow > before) spawned += aliveNow - before;
                            killed += KillAllLiving();
                            yield return null;
                        }

                        Assert.That(waves.Complete, Is.True, template.Id + " 清完编组敌人后应结束（清房）。");
                        Assert.That(spawned, Is.EqualTo(encounter.EnemyCount), template.Id);
                        Assert.That(killed, Is.EqualTo(encounter.EnemyCount), template.Id);
                        Debug.Log($"[Shards][Cyber][Lifecycle] template={template.Id} view={layout.ViewMode} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                                  $"devices={world.Breakers.Count + world.Shutters.Count + world.Turrets.Count} enemies={encounter.EnemyCount} " +
                                  $"waves={encounter.Waves.Count} spawned={spawned} killed={killed} clear_ms={(Time.realtimeSinceStartup - started) * 1000f:0} complete={waves.Complete}");
                    }
                    finally
                    {
                        waves.Dispose();
                    }
                }
                finally
                {
                    world.Dispose();
                    Assert.That(CyberpunkWorld.Current, Is.Null, template.Id + " 离房应清掉世界规则。");
                    Assert.That(Bootstrap.Interactions.Items.Count(item => item is CyberDeviceBase), Is.Zero, template.Id + " 离房应注销全部机关交互。");
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                }

                yield return null;
                Assert.That(room.PropRoot.Find("Cyberpunk Scenery"), Is.Null, template.Id + " 离房不应残留赛博街景。");
                Assert.That(UnityEngine.Object.FindObjectsByType<CyberDeviceBase>(FindObjectsSortMode.None), Is.Empty, template.Id + " 离房不应残留机关组件。");
            }
        }

        [UnityTest]
        public IEnumerator DeviceSpecs_ScaleSpanOnly_AndStayInsideScaledArena()
        {
            var source = CyberSource();
            foreach (var template in source.Templates.OfType<LayoutRoomTemplate>())
            {
                var layout = template.Layout;
                var rawLayout = LoadRawLayout(template.Id);
                var rawSpecs = CyberpunkContent.LoadDeviceSpecs(template.Id);
                var specs = CyberpunkContent.ScaleDeviceSpecs(rawSpecs, layout.ScaleFactor);
                Assert.That(specs.Count, Is.EqualTo(rawSpecs.Count), template.Id);
                var halfX = layout.Arena.Size.x * 0.5f;
                var halfZ = layout.Arena.Size.y * 0.5f;
                var shutters = 0;
                for (var i = 0; i < rawSpecs.Count; i++)
                {
                    var raw = rawSpecs[i];
                    var spec = specs[i];
                    Assert.That(Mathf.Abs(spec.Position.x), Is.LessThanOrEqualTo(halfX - 0.2f), template.Id + " " + spec.Kind + " 越出放大场地 x");
                    Assert.That(Mathf.Abs(spec.Position.z), Is.LessThanOrEqualTo(halfZ - 0.2f), template.Id + " " + spec.Kind + " 越出放大场地 z");
                    Assert.That(spec.Position.y, Is.GreaterThanOrEqualTo(0f), template.Id);
                    if (spec.Kind != "shutter") continue;
                    shutters++;
                    Assert.That(Mathf.Max(spec.Size.x, spec.Size.y), Is.EqualTo(Mathf.Max(raw.Size.x, raw.Size.y) * layout.ScaleFactor).Within(0.01f),
                        template.Id + " 闸门跨度应随房间放大");
                    Assert.That(Mathf.Min(spec.Size.x, spec.Size.y), Is.EqualTo(Mathf.Min(raw.Size.x, raw.Size.y)).Within(0.01f),
                        template.Id + " 闸门厚度只保持角色尺度（不随 ×5 变厚）");
                }

                Assert.That(shutters, Is.GreaterThanOrEqualTo(1), template.Id + " 应有闸门。");
                // 原模板的场地尺寸与机关位置对比：放大后确实按比例铺开，而不是停在原位。
                Assert.That(layout.Arena.Size.x, Is.EqualTo(rawLayout.Arena.Size.x * layout.ScaleFactor).Within(0.01f), template.Id);
                Debug.Log($"[Shards][Cyber][Devices] template={template.Id} specs={specs.Count} shutters={shutters} arena={layout.Arena.Size.x:0}x{layout.Arena.Size.y:0}");
            }

            yield break;
        }

        private static CoreViewMode ToCore(ViewModeId mode) => mode switch
        {
            ViewModeId.OverTheShoulder => CoreViewMode.OverShoulder,
            ViewModeId.FirstPerson => CoreViewMode.FirstPerson,
            _ => CoreViewMode.TopDown2D,
        };

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in text ?? string.Empty) hash = (hash ^ c) * 16777619;
                return (int)hash;
            }
        }

        private static RoomPlan ConstructPlan(LayoutRoomTemplate template, EncounterPlan encounter, ulong seed)
        {
            var layout = template.Layout;
            var ctor = typeof(RoomPlan).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(candidate => candidate.GetParameters().Length == 13);
            return (RoomPlan)ctor.Invoke(new object[]
            {
                1, 1, 1, 0, RoomFunc.Combat, new RoomCategory(layout.World, ToCore(layout.ViewMode)), template.Id,
                RewardCategory.None, HardRewardBonus.None, 100f, 100f, encounter, seed,
            });
        }

        private static EncounterPlan BuildEncounter(LayoutRoomTemplate template, ContentDatabase content)
        {
            var layout = template.Layout;
            var coreView = ToCore(layout.ViewMode);
            var request = new EncounterRequest
            {
                PlayerPower = 100f,
                Position = RoomPosition.Combat(1, 1),
                Function = RoomFunc.Combat,
                WorldId = layout.World,
                ViewMode = coreView,
            };
            return EncounterPlanner.Plan(content, request, new Rng((ulong)SeedOf(template.Id)));
        }

        private int KillAllLiving()
        {
            var killed = 0;
            foreach (var enemy in Bootstrap.Enemies.Enemies.Where(e => e && !e.IsDead).ToList())
            {
                enemy.Unit.HurtProtectionDuration = 0f;
                var actor = CombatWorld.ActorOf(enemy.Unit);
                var point = actor != null ? actor.Center : Vector3.zero;
                var direction = actor != null ? -actor.Facing : Vector3.forward;
                Bootstrap.Combat.ResolveHit(new HitRequest
                {
                    Attacker = Bootstrap.Combat.Player.Unit,
                    Target = enemy.Unit,
                    BaseDamage = enemy.Unit.MaxHealth * 4f + 1000f,
                    Kind = AttackKind.Melee,
                    AttackId = Bootstrap.Combat.Context.NextAttackId(),
                }, point, direction);
                if (enemy.IsDead) killed++;
            }

            return killed;
        }
    }

    /// <summary>
    /// 赛博朋克世界四个房间模板的真实旅程实跑（种子自动筛到首战门通向赛博房间）：
    /// 从主菜单开局，经过真实 JourneyController 进入 ×5 房间、构建校验、进入视角、清房并通过出口换到下一间。
    /// </summary>
    public sealed class CyberpunkJourneyTests : SimulatedInputTestBase
    {
        private const string WorldId = CyberpunkContent.WorldId;

        private static readonly (string Plan, string Layout, Vector2 Base)[] Templates =
        {
            ("room.cyberpunk.ots.a", "cyberpunk.ots.combat.neon-market", new Vector2(38f, 30f)),
            ("room.cyberpunk.ots.b", "cyberpunk.ots.combat.data-vault", new Vector2(34f, 34f)),
            ("room.cyberpunk.fp.a", "cyberpunk.fp.combat.rain-alley", new Vector2(26f, 40f)),
            ("room.cyberpunk.fp.b", "cyberpunk.fp.combat.megastore", new Vector2(36f, 28f)),
        };

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_NeonMarket_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.cyberpunk.ots.a", "cyberpunk.ots.combat.neon-market", new Vector2(38f, 30f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_DataVault_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.cyberpunk.ots.b", "cyberpunk.ots.combat.data-vault", new Vector2(34f, 34f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_RainAlley_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.cyberpunk.fp.a", "cyberpunk.fp.combat.rain-alley", new Vector2(26f, 40f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Megastore_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.cyberpunk.fp.b", "cyberpunk.fp.combat.megastore", new Vector2(36f, 28f));

        private IEnumerator JourneysThrough(string planId, string layoutId, Vector2 baseSize)
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, WorldId, "overShoulder", "firstPerson");
            var seed = FindSeed(WorldId, planId);
            Assert.That(seed, Is.GreaterThan(0), "在 400 个种子里应能筛到首战门通向 " + planId + " 的局");
            Bootstrap.ConfigureReplay(new[]
            {
                "-shardsSeed", seed.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod",
            });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null);
            Assert.That(game, Is.Not.Null);

            for (var i = 0; i < 30000 && !pilot.Finished && (game.Run == null || !game.InControl || game.Run.RoomsReached < 1); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入首个赛博房间");
            Assert.That(game.Run, Is.Not.Null, pilot.Diagnostic ?? "旅程未开局");
            Assert.That(game.Run.CurrentRoom.WorldId, Is.EqualTo(WorldId), "首战应落在赛博朋克世界");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.EqualTo(layoutId), "首战房间应是 " + layoutId);
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(5f), "真实旅程进入的赛博房间应按 ×5 放大");
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(baseSize.x * 5f).Within(0.1f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(baseSize.y * 5f).Within(0.1f));
            Assert.That(game.Room.Function, Is.EqualTo(RoomFunction.Combat), "赛博房间应为战斗房");
            Assert.That(RoomValidator.Validate(game.Room, Bootstrap.Tuning.Rooms), Is.Empty, "真实进入的赛博房间应通过房间/导航校验");
            Assert.That(CyberpunkWorld.Current, Is.Not.Null, "真实进入赛博房间应挂上骇入世界规则");
            Assert.That(game.WorldRuleBanner(game.Run.CurrentRoom), Is.EqualTo(Bootstrap.Localizer.Get("world.cyberpunk.rule.name")), "进房横幅应是赛博规则名");
            var world = CyberpunkWorld.Current;
            Assert.That(world.Breakers.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(world.Shutters.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(world.Turrets.Count, Is.GreaterThanOrEqualTo(2));
            // 玩家进赛博房会拉闸开侧巷/内室闸门；自动化驾驶员只走位射击，这里由用例按世界规则合闸放行，
            // 让数据金库这类「闸门封住内室主路」的模板也能被驾驶员实际走通并清房。
            foreach (var breaker in world.Breakers) breaker.SetPowered(true);
            Assert.That(world.Shutters.All(s => s.IsOpen), Is.True, "合闸后赛博房间的闸门应全部升起放行。");
            route.Dispose();

            var enteredAt = Time.time;
            for (var i = 0; i < 150000 && !pilot.Finished && !(game.Run.RoomsReached == 1 && game.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "清房超时");
            Assert.That(game.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), pilot.Diagnostic ?? "清房状态未到达");
            var clearedAt = Time.time;
            for (var i = 0; i < 80000 && !pilot.Finished && !(game.Run.RoomsReached >= 2 && game.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "换房超时");
            Assert.That(game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(layoutId), "换房后应进入下一间不同的房间");
            if (game.Run.CurrentRoom.WorldId != WorldId)
            {
                Assert.That(CyberpunkWorld.Current, Is.Null, "换到非赛博房间后应回收赛博世界规则");
            }

            Debug.Log($"[Shards][Cyber][RealRun] seed={seed} plan={planId} room={layoutId} scale=5 bounds={baseSize.x * 5f}x{baseSize.y * 5f} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} transition_game_seconds={Time.time - clearedAt:0.00} next={game.Room.TemplateId}");
        }

        /// <summary>按 JourneyPilot 的默认选门策略，找一个首战门通向指定赛博房间计划的种子。</summary>
        private int FindSeed(string worldId, string planId)
        {
            var content = Bootstrap.Combat.Content;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("cyberpunk-scan", 100f));
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var run = RunState.Start(content, seed, Fresh());
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                var doors = run.Doors;
                if (doors == null || doors.Count == 0) continue;
                var pick = PickPilotDoor(doors);
                if (pick < 0 || pick >= doors.Count) continue;
                var door = doors[pick];
                if (door.Function == RoomFunc.Combat && door.WorldId == worldId && door.TemplateId == planId) return (int)seed;
            }

            return -1;
        }

        private static int PickPilotDoor(IReadOnlyList<RoomPlan> doors)
        {
            var normal = 0;
            for (var i = 0; i < doors.Count; i++)
            {
                if (doors[i].Function != RoomFunc.Combat) continue;
                normal = i;
                if (doors[i].Reward != RewardCategory.Heal) return i;
            }

            return normal;
        }
    }
}
