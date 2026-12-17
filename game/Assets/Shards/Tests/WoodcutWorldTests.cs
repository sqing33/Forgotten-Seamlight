using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using CoreRoomFunction = Shards.Core.Difficulty.RoomFunction;
using CoreViewMode = Shards.Core.Difficulty.ViewMode;

namespace Shards.Tests
{
    /// <summary>
    /// 木刻版画世界(world.woodcut)的定向验证:
    /// 登记与中文键齐备、三张战斗房模板在比例因子 ×5 下的几何与校验、按面积/周长生成的布景与朱红印、
    /// 风格档案与着色器、规则横幅与暂停/规则页文案、以及两张战斗房在真实旅程里的进入→清房→换房。
    /// </summary>
    public sealed class WoodcutWorldTests : SimulatedInputTestBase
    {
        private const float Factor = 5f;

        private void AssertLocalized(string key)
        {
            var loc = Bootstrap.Localizer;
            Assert.That(loc.HasKey(key), Is.True, "缺中文键: " + key);
            var text = loc.Get(key);
            Assert.That(text, Is.Not.EqualTo(key), key + " 应解析成真实文案");
            Assert.That(text, Does.Not.Contain("⟦"), key + " 不应缺键回退");
            Assert.That(string.IsNullOrWhiteSpace(text), Is.False, key + " 不应为空");
        }

        // ---- 登记、中文键与全模板缩放 ----

        [UnityTest]
        public IEnumerator World_RegisteredInWorlds_WithCompleteChineseKeys_AndEveryTemplateScaled()
        {
            var world = Bootstrap.Combat.Content.Worlds.Get(WoodcutContent.WorldId);
            Assert.That(world, Is.Not.Null, "world.woodcut 应已登记进 worlds.json");
            Assert.That(world.Id, Is.EqualTo(WoodcutContent.WorldId));
            Assert.That(world.NameKey, Is.EqualTo("world.woodcut.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.woodcut.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.woodcut.rule.desc"));
            Assert.That(world.Allows(CoreViewMode.OverShoulder), Is.True, "world.woodcut 应允许越肩档位");
            Assert.That(world.ViewModes.Count, Is.EqualTo(1), "木刻版画只声明越肩档位");

            foreach (var key in new[]
            {
                "world.woodcut.name", "world.woodcut.rule.name", "world.woodcut.rule.desc", "woodcut.room.rule",
                "room.woodcut.combat.a.name", "room.woodcut.combat.b.name", "room.woodcut.combat.c.name",
            })
            {
                AssertLocalized(key);
            }

            Assert.That(Bootstrap.Localizer.Get("world.woodcut.name"), Is.EqualTo("木刻版画"));
            Assert.That(Bootstrap.Localizer.Get("world.woodcut.rule.name"), Is.EqualTo("刀痕"));

            foreach (var id in WoodcutContent.CombatTemplateIds)
            {
                Assert.That(Bootstrap.RoomTemplates.Find(id), Is.Not.Null, "木刻版画专属布局应仍在布局池: " + id);
            }

            // 核心层已取消白名单:所有房间模板统一按 Factor 放大,木刻三张战斗房不再需要单独列入。
            var scale = Bootstrap.Tuning.Rooms.Scale;
            Assert.That(scale.Factor, Is.EqualTo(Factor));
            var templateCount = 0;
            foreach (var item in Bootstrap.RoomTemplates.Templates)
            {
                Assert.That(scale.FactorFor(item.Id), Is.EqualTo(Factor), item.Id + " 应按全模板口径取 ×5,不依赖白名单");
                templateCount++;
            }
            Assert.That(templateCount, Is.EqualTo(RoomTemplateCatalogTests.ExpectedIds.Length), "共享池模板数应与房间清单一致(含木刻版画 3 张)");
            foreach (var id in WoodcutContent.CombatTemplateIds)
            {
                Assert.That(scale.FactorFor(id), Is.EqualTo(Factor), id + " 应按 ×5 放大");
            }
            Assert.That(new RoomScaleConfig { Factor = 1f }.FactorFor(WoodcutContent.ClearingId), Is.EqualTo(1f),
                "比例设为 1 时应退化为 1:1(-shardsRoomScale 1 / 基准对照)");

            // 模板池:三张木刻战斗房 + 计划登记 + 绑定。
            var combatIds = WoodcutLayouts.CombatTemplateIds();
            Assert.That(combatIds, Is.EquivalentTo(WoodcutContent.CombatTemplateIds), "共享池里应恰好有三张木刻战斗房");
            foreach (var id in WoodcutContent.CombatTemplateIds)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, "共享模板池里要有 " + id);
                Assert.That(template.World, Is.EqualTo(WoodcutContent.WorldId), id);
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), id);
                Assert.That(template.Function, Is.EqualTo(RoomFunction.Combat), id);
            }

            foreach (var pair in new[]
            {
                ("room.woodcut.combat.a", WoodcutContent.ClearingId),
                ("room.woodcut.combat.b", WoodcutContent.CreekId),
                ("room.woodcut.combat.c", WoodcutContent.BarnId),
            })
            {
                Assert.That(Bootstrap.Combat.Content.RoomTemplates.Contains(pair.Item1), Is.True,
                    pair.Item1 + " 应已登记进 room_templates.json");
                var plan = Bootstrap.Combat.Content.RoomTemplates.Get(pair.Item1);
                Assert.That(plan.World, Is.EqualTo(WoodcutContent.WorldId), pair.Item1);
                AssertLocalized(plan.NameKey);
                var resolved = Bootstrap.Layouts.Resolve(pair.Item1, CoreRoomFunction.Combat);
                Assert.That(resolved.Id, Is.EqualTo(pair.Item2), pair.Item1 + " 应绑定到 " + pair.Item2);
            }

            yield return null;
        }

        // ---- 三张模板的几何、规模与数据校验 ----

        [UnityTest]
        public IEnumerator Templates_ThreeCombatRooms_ScaledByFactorFive_PassLayoutValidation_AndDifferClearly()
        {
            var expectedSizes = new Dictionary<string, Vector2>
            {
                [WoodcutContent.ClearingId] = new Vector2(220f, 180f),
                [WoodcutContent.CreekId] = new Vector2(240f, 160f),
                [WoodcutContent.BarnId] = new Vector2(180f, 180f),
            };

            var layouts = new List<RoomLayout>();
            foreach (var id in WoodcutContent.CombatTemplateIds)
            {
                var template = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id);
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(id);

                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 应按 ×5 放大");
                Assert.That(layout.Arena.Size, Is.EqualTo(expectedSizes[id]), id + " 放大后的场地尺寸");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 放大后尺寸应为基础尺寸 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 只放长宽,墙高不变");
                // 核心层口径:战斗房出现点不减少、最多按中场落点簇补 8 个;按面积补掩体并生成中场簇。
                Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                    id + " 战斗房出现点不减少,最多补 8 个中场落点");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8),
                    id + " 出现点要够每房 24–32 只分 4–5 波使用");
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count),
                    id + " 战斗房应按面积补掩体,数量不减少");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3),
                    id + " 放大后中场应按面积生成若干掩体簇");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3), id + " 战斗房要有 3 个出口");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Entry), Is.EqualTo(1), id + " 恰好 1 个入口");

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
                layouts.Add(layout);
            }

            // 三张模板的布局明显不同(面积与墙/掩体结构各不相同)。
            Assert.That(layouts.Select(l => l.Arena.Size.x + "x" + l.Arena.Size.y).Distinct().Count(), Is.EqualTo(3),
                "三张战斗房的场地尺寸应各不相同");
            Assert.That(layouts.Select(l => l.Walls.Count + "/" + l.Cover.Count).Distinct().Count(), Is.GreaterThanOrEqualTo(2),
                "三张战斗房的墙与掩体布局不应雷同");

            // 溪谷:溪流把场地分成两半,西岸墙块之间应正好剩下两处涉水浅滩。
            var creek = layouts[1];
            var bankSegments = creek.Walls.Where(w => w.Center.x < 0f).OrderBy(w => w.Center.y).ToList();
            Assert.That(creek.Walls.Count, Is.EqualTo(6), "溪谷应有东西两岸各三段堤墙");
            var gaps = new List<float>();
            var halfZ = creek.Arena.Size.y * 0.5f;
            var cursor = -halfZ;
            foreach (var wall in bankSegments)
            {
                var start = wall.Center.y - wall.Size.y * 0.5f;
                var end = wall.Center.y + wall.Size.y * 0.5f;
                if (start - cursor > 3f) gaps.Add(start - cursor);
                cursor = Mathf.Max(cursor, end);
            }
            if (halfZ - cursor > 3f) gaps.Add(halfZ - cursor);
            Assert.That(gaps.Count, Is.EqualTo(2), "溪流应恰好留下两处涉水浅滩");
            Assert.That(gaps, Has.All.GreaterThanOrEqualTo(15f), "浅滩口要有足够宽度,放大前为 6 米");

            yield return null;
        }

        // ---- 构建、进入越肩视角与导航校验 ----

        [UnityTest, Timeout(240000)]
        public IEnumerator Templates_BuildEnterOverShoulderView_PassNavigationValidation_AndUseWoodcutMaterials()
        {
            var style = Bootstrap.Rendering.Style;
            style.SetProfile(WoodcutStyles.Create());
            style.ApplyEnvironment(Bootstrap.MainCamera);
            try
            {
                foreach (var id in WoodcutContent.CombatTemplateIds)
                {
                    var template = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id);
                    Assert.That(template, Is.Not.Null, id);
                    var room = template.Build(new RoomBuildContext
                    {
                        Config = Bootstrap.Tuning.Rooms,
                        Parent = Bootstrap.transform,
                        Style = ResolveWoodcutStyle,
                    });
                    PlayerCharacter player = null;
                    try
                    {
                        var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                        Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
                        Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);

                        var ground = room.Root.Find(RoomBuilder.GroundName);
                        var renderer = ground != null ? ground.GetComponentInChildren<MeshRenderer>() : null;
                        Assert.That(renderer, Is.Not.Null, id + ": 应有地面渲染器");
                        Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo(ShardsShaders.WoodcutName),
                            id + ": 地面应使用木刻着色器");
                        var wallNode = room.Root.Find(RoomBuilder.PerimeterName);
                        var wallRenderer = wallNode != null ? wallNode.GetComponentInChildren<MeshRenderer>() : null;
                        Assert.That(wallRenderer, Is.Not.Null, id + ": 应有围墙渲染器");
                        Assert.That(wallRenderer.sharedMaterial.shader.name, Is.EqualTo(ShardsShaders.WoodcutName),
                            id + ": 围墙应使用木刻着色器");

                        using var world = new WoodcutWorld(Bootstrap, room, template.Layout);
                        Assert.That(world.Scenery.RoomTheme, Is.EqualTo(WoodcutScenery.ThemeOf(id)), id);
                        Assert.That(world.Scenery.GeneratedCount, Is.GreaterThan(80), id + ": 布景应实际生成");
                        Assert.That(world.Scenery.SealCount, Is.EqualTo(room.EnemySpawns.Count + 1),
                            id + ": 每个敌人落点(含核心层补的中场落点)与奖励点都应有朱红印");
                        Assert.That(world.Scenery.MidfieldClusterCount, Is.EqualTo(template.Layout.MidfieldClusters.Count),
                            id + ": 布景应复用核心层生成的中场掩体簇中心");
                        Assert.That(world.Scenery.MidfieldClusterCount, Is.GreaterThanOrEqualTo(3), id);
                        Assert.That(world.Scenery.MidfieldDressingCount, Is.GreaterThan(0), id + ": 中场簇旁应摆放本世界散件");

                        // 进入越肩视角:放大房间的裁剪面按同一比例 ×5。
                        GameInput.SetMode(InputMode.Gameplay);
                        player = PlayerFactory.Create(new PlayerDependencies
                        {
                            Config = Bootstrap.Tuning.Player,
                            Input = GameInput,
                            Displacement = Bootstrap.Displacement,
                            Combat = Bootstrap.Combat,
                            Interactions = Bootstrap.Interactions,
                            View = Bootstrap.Views,
                        }, room.PlayerSpawn, room.PlayerSpawnYaw);
                        var context = room.CreateViewContext(player);
                        Assert.That(context.RoomScale, Is.EqualTo(Factor), id + ": 视角上下文应带上同一比例");
                        Bootstrap.Views.Enter(room.ViewMode, context);
                        yield return WaitFrames(5);
                        Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(1500f).Within(0.5f),
                            id + ": 越肩镜头在放大房间里的远景裁剪面按 ×5 放大");
                        Bootstrap.Views.Exit();
                        yield return null;
                        Debug.Log($"[Shards][Woodcut] built={id} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                                  $"theme={world.Scenery.RoomTheme} decor={world.Scenery.GeneratedCount} seals={world.Scenery.SealCount}");
                    }
                    finally
                    {
                        Bootstrap.Views.Exit();
                        if (player != null) UnityEngine.Object.Destroy(player.gameObject);
                        room.Dispose();
                    }

                    yield return null;
                }
            }
            finally
            {
                style.SetProfile(WorldStyles.CreatePastoral());
            }
        }

        private Material ResolveWoodcutStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        // ---- 风格档案与着色器 ----

        [UnityTest]
        public IEnumerator Style_ProfileCoversEverySlot_UsesPaperInkAndVermilion_AndShaderIsAvailable()
        {
            var profile = WoodcutStyles.Create();
            Assert.That(profile.Id, Is.EqualTo(WoodcutStyles.Id));
            foreach (StyleSlot slot in Enum.GetValues(typeof(StyleSlot)))
            {
                Assert.That(profile.TryGetRecipe(slot, out var recipe), Is.True, "木刻风格档案缺材质槽 " + slot);
                Assert.That(recipe, Is.Not.Null, slot.ToString());
            }

            Assert.That(profile.TryGetRecipe(StyleSlot.Ground, out var groundRecipe), Is.True);
            Assert.That(groundRecipe, Is.InstanceOf<WoodcutRecipe>(), "地面应走木刻着色器做法");
            var ground = (WoodcutRecipe)groundRecipe;
            Assert.That(ground.PaperColor.r, Is.GreaterThan(0.8f), "留白纸色应偏亮");
            Assert.That(ground.InkColor.r, Is.LessThan(0.2f), "墨色应偏暗");
            Assert.That(ground.AccentAmount, Is.EqualTo(0f), "地面不用朱红点缀(朱红只留作点缀)");

            Assert.That(profile.TryGetRecipe(StyleSlot.EnemyAccent, out var accent), Is.True);
            Assert.That(accent, Is.InstanceOf<CelRecipe>());
            var accentColor = ((CelRecipe)accent).BaseColor;
            Assert.That(accentColor.r, Is.GreaterThan(0.6f), "敌人点缀应为朱红(偏红)");
            Assert.That(accentColor.g, Is.LessThan(0.3f), "敌人点缀应为朱红(低绿)");
            Assert.That(accentColor.b, Is.LessThan(0.3f), "敌人点缀应为朱红(低蓝)");

            Assert.That(ShardsShaders.Woodcut, Is.Not.Null, "Shards/Woodcut 着色器应能从 Resources 取到");
            Assert.That(ShardsShaders.Woodcut.isSupported, Is.True, "Shards/Woodcut 应在当前图形设备上可用");
            yield return null;
        }

        // ---- 布景按面积/周长生成,放大后密度不变 ----

        [UnityTest]
        public IEnumerator Scenery_GeneratedByAreaAndPerimeter_KeepsDensityUnderScaleFive()
        {
            var scaledConfig = Bootstrap.Tuning.Rooms;
            var baseConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var counts = new Dictionary<string, (int generated, int seals, int strokes, int tufts, int perimeter, int interior)>();

            foreach (var id in WoodcutContent.CombatTemplateIds)
            {
                var scaledTemplate = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id);
                var baseTemplate = (LayoutRoomTemplate)WoodcutLayouts.Resolve(id, baseConfig);
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(baseTemplate.Layout.ScaleFactor, Is.EqualTo(1f), id + ": 基准配置应为 1:1");
                Assert.That(scaledTemplate.Layout.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(scaledTemplate.Layout.Arena.Size, Is.EqualTo(baseTemplate.Layout.Arena.Size * Factor), id);
                Assert.That(scaledTemplate.Layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                    id + ": 战斗房出现点不减少,最多补 8 个中场落点");
                Assert.That(scaledTemplate.Layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count),
                    id + ": 战斗房应按面积补掩体");
                Assert.That(baseTemplate.Layout.MidfieldClusters.Count, Is.Zero, id + ": ×1 基准不应生成中场簇");

                var baseArea = baseTemplate.Layout.Arena.Size.x * baseTemplate.Layout.Arena.Size.y;
                var scaledArea = scaledTemplate.Layout.Arena.Size.x * scaledTemplate.Layout.Arena.Size.y;
                Assert.That(scaledArea, Is.EqualTo(baseArea * Factor * Factor).Within(0.01f), id + ": 面积应 ×25");

                // 两张房间必须错开原点:导航网格是场景全局的,同点重叠会让寻路判断失真。
                var baseRoom = baseTemplate.Build(new RoomBuildContext { Config = baseConfig, Origin = Vector3.right * 800f });
                var scaledRoom = scaledTemplate.Build(new RoomBuildContext { Config = scaledConfig });
                try
                {
                    var baseIssues = RoomValidator.Validate(baseRoom, baseConfig);
                    Assert.That(baseIssues, Is.Empty, id + " 未放大: " + RoomTestSupport.Describe(baseIssues));
                    var scaledIssues = RoomValidator.Validate(scaledRoom, scaledConfig);
                    Assert.That(scaledIssues, Is.Empty, id + " 放大后: " + RoomTestSupport.Describe(scaledIssues));

                    // 玩家周围 30–40 米内要有实际掩体(放大后的坐标里量最近掩体中心距离)。
                    var scaledSpawn = scaledRoom.PlayerSpawn;
                    var nearestCover = scaledTemplate.Layout.Cover
                        .Select(c => Vector2.Distance(new Vector2(scaledSpawn.x, scaledSpawn.z), c.Center))
                        .DefaultIfEmpty(float.MaxValue).Min();
                    Assert.That(nearestCover, Is.LessThanOrEqualTo(40f),
                        id + ": ×5 放大后玩家出生点 40 米内应有掩体,实际最近掩体中心距 " + nearestCover.ToString("0.0") + " 米");
                    var baseNearest = baseTemplate.Layout.Cover
                        .Select(c => Vector2.Distance(new Vector2(baseTemplate.Layout.PlayerSpawn.Position.x, baseTemplate.Layout.PlayerSpawn.Position.z), c.Center))
                        .DefaultIfEmpty(float.MaxValue).Min();
                    Assert.That(baseNearest, Is.LessThanOrEqualTo(8f), id + ": 基础布局也应把掩体放在出生点近处");

                    using var baseWorld = new WoodcutWorld(Bootstrap, baseRoom, baseTemplate.Layout);
                    using var scaledWorld = new WoodcutWorld(Bootstrap, scaledRoom, scaledTemplate.Layout);
                    var b = baseWorld.Scenery;
                    var s = scaledWorld.Scenery;

                    Assert.That(s.RoomTheme, Is.EqualTo(b.RoomTheme), id);
                    Assert.That(b.SealCount, Is.EqualTo(baseRoom.EnemySpawns.Count + 1),
                        id + ": ×1 基准的朱红印 = 每个出现点一枚 + 奖励点一枚");
                    Assert.That(s.SealCount, Is.EqualTo(scaledRoom.EnemySpawns.Count + 1),
                        id + ": 朱红印 = 每个敌人落点(含核心层补的中场落点)一枚 + 奖励点一枚");
                    Assert.That(s.SealCount, Is.GreaterThanOrEqualTo(b.SealCount), id + ": 印花数量只跟落点数走");
                    Assert.That(s.MidfieldClusterCount, Is.EqualTo(scaledTemplate.Layout.MidfieldClusters.Count),
                        id + ": 布景应复用核心层中场掩体簇中心");
                    Assert.That(s.MidfieldClusterCount, Is.GreaterThanOrEqualTo(3), id + ": 放大后应复用若干中场簇");
                    Assert.That(b.MidfieldClusterCount, Is.Zero, id + ": ×1 基准没有中场簇可复用");
                    Assert.That(s.MidfieldDressingCount, Is.GreaterThan(0), id + ": 中场簇旁应摆放本世界散件");

                    // 没有截断上限:按面积/周长推导的数量在 ×5 时应跟着放大(面积 ×25、周长 ×5)。
                    Assert.That(s.KnifeStrokeCount, Is.GreaterThanOrEqualTo(b.KnifeStrokeCount * 20),
                        id + ": ×5 地面刀痕数量应按面积放大,不能被上限截断");
                    Assert.That(s.TuftCount, Is.GreaterThanOrEqualTo(b.TuftCount * 20),
                        id + ": ×5 草丛(含芦苇)数量应按面积放大,不能被上限截断");
                    Assert.That(s.InteriorPropCount, Is.GreaterThanOrEqualTo(Math.Max(20, b.InteriorPropCount * 10)),
                        id + ": ×5 院中散件应按面积铺满场地中段");
                    Assert.That(s.PerimeterPropCount, Is.GreaterThanOrEqualTo((int)(b.PerimeterPropCount * 2.4f)),
                        id + ": ×5 外围轮廓件应随周长增加");
                    Assert.That(s.GeneratedCount, Is.GreaterThan(b.GeneratedCount * 15), id + ": ×5 装饰总数应随面积/周长增加");

                    // 密度不降:每平方米的刀痕与草丛数量在 ×1 与 ×5 之间保持一致。
                    var baseStrokeDensity = b.KnifeStrokeCount / baseArea;
                    var scaledStrokeDensity = s.KnifeStrokeCount / scaledArea;
                    Assert.That(scaledStrokeDensity, Is.EqualTo(baseStrokeDensity).Within(baseStrokeDensity * 0.08f),
                        id + ": 刀痕面密度不应在 ×5 后变稀");
                    var baseTuftDensity = b.TuftCount / baseArea;
                    var scaledTuftDensity = s.TuftCount / scaledArea;
                    Assert.That(scaledTuftDensity, Is.EqualTo(baseTuftDensity).Within(baseTuftDensity * 0.18f),
                        id + ": 草丛面密度不应在 ×5 后变稀");

                    if (id == WoodcutContent.CreekId)
                    {
                        // 浅滩踏石按放大后的河宽足额铺满,不设上限截断。
                        var walls = scaledTemplate.Layout.Walls;
                        var left = walls.Where(w => w.Center.x < 0f).Max(w => w.Center.x + w.Size.x * 0.5f);
                        var right = walls.Where(w => w.Center.x >= 0f).Min(w => w.Center.x - w.Size.x * 0.5f);
                        var perFord = Mathf.Max(3, Mathf.RoundToInt((right - left) / 2.4f));
                        Assert.That(s.SteppingStoneCount, Is.EqualTo(perFord * 2),
                            id + ": ×5 浅滩踏石应按放大后的河宽足额生成,不设上限截断");
                        Assert.That(s.SteppingStoneCount, Is.GreaterThanOrEqualTo(b.SteppingStoneCount * 3),
                            id + ": ×5 踏石数量应随河宽增加");
                    }

                    Assert.That(s.PerimeterPropCount, Is.GreaterThan(0), id + ": 应有按周长生成的轮廓件");
                    Assert.That(scaledRoom.PropRoot.Find("Woodcut Scenery"), Is.Not.Null, id + ": 木刻布景应挂在房间下");
                    counts[id] = (s.GeneratedCount, s.SealCount, s.KnifeStrokeCount, s.TuftCount, s.PerimeterPropCount, s.InteriorPropCount);
                }
                finally
                {
                    baseRoom.Dispose();
                    scaledRoom.Dispose();
                }
            }

            // 按面积推导的件数随场地大小变化:林间空地(44×36)比谷仓(36×36)大,刀痕与草丛应更多。
            Assert.That(counts[WoodcutContent.ClearingId].strokes, Is.GreaterThan(counts[WoodcutContent.BarnId].strokes),
                "面积更大的林间空地应有更多地面刀痕");
            Assert.That(counts[WoodcutContent.ClearingId].tufts, Is.GreaterThan(counts[WoodcutContent.BarnId].tufts),
                "面积更大的林间空地应有更多草丛");
            Assert.That(counts.Values.Select(c => c.generated).Distinct().Count(), Is.GreaterThanOrEqualTo(2),
                "三张模板的主题装饰应各有不同(不是同一套固定装饰)");
            yield return null;
        }

        // ---- 规则横幅与暂停/规则页 ----

        [UnityTest]
        public IEnumerator RuleBanner_AndPauseRulesPage_ShowWoodcutText_WithoutChangingExistingTiers()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");

            // 既有三档文案一字不变:直接与硬编码原文案比对,而不是与同一个 localizer 自比。
            const string PastoralBanner = "田园  ·  顺风加速，逆风减速。留意风向变化。";
            const string InkBanner = "水墨\u3000·\u3000命中叠墨，双方伤害一同提高。停手可退墨。";
            const string PapercutBanner = "剪纸 · 分层:异层挥砍落空,远程穿层可中;找折线上的纸门近身。";
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1)), Is.EqualTo(PastoralBanner),
                "田园横幅原文案应一字不变");
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.ink", 1)), Is.EqualTo(InkBanner),
                "水墨横幅原文案应一字不变");
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.papercut", 1)), Is.EqualTo(PapercutBanner),
                "剪纸横幅原文案应一字不变");

            // 木刻版画:按 WorldId + ".rule.name" 取值,不是键名也不是田园回退。
            var woodcutBanner = journey.WorldRuleBanner(PlanForWorld("world.woodcut", 1));
            Assert.That(woodcutBanner, Is.EqualTo(loc.Get("world.woodcut.rule.name")));
            Assert.That(woodcutBanner, Is.EqualTo("刀痕"));
            Assert.That(woodcutBanner, Does.Not.Contain("⟦"));
            Assert.That(woodcutBanner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "木刻不应回退田园横幅");

            // 真实开局 → 把当前房间换成木刻版画计划,走暂停页与规则页生产入口。
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            Assert.That(journey.InControl, Is.True, "开局后应取得控制");
            var run = journey.Run;

            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var originalRoom = run.CurrentRoom;
            currentRoomField.SetValue(run, PlanForWorld("world.woodcut", originalRoom));
            try
            {
                Assert.That(journey.Run.CurrentRoom.WorldId, Is.EqualTo(WoodcutContent.WorldId));
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "木刻世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.woodcut.name")), "暂停页应显示木刻版画");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.woodcut.rule.name")), "暂停页应显示规则名 刀痕");
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.woodcut.rule.desc")));
                Assert.That(pauseRule, Does.Not.Contain("⟦"));

                var rulesButton = modal.Root.Q<Button>("pause-rules");
                Assert.That(rulesButton, Is.Not.Null, "暂停页应有 pause-rules 按钮");
                var center = rulesButton.worldBound.center * (Screen.height / Bootstrap.Ui.PanelSize.y);
                Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
                yield return null;
                UiInputPump.Pump();
                Press(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                Release(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                for (var i = 0; i < 3; i++) yield return null;

                var rules = Bootstrap.Ui.TopModal;
                Assert.That(rules, Is.Not.Null, "木刻世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.woodcut.name")), "规则页应显示木刻版画");
                Assert.That(text, Does.Contain(loc.Get("world.woodcut.rule.name")), "规则页应显示规则名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.woodcut.rule.desc")), "规则页应显示规则说明");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format(WoodcutContent.RuleHintKey)),
                    "规则页应按世界分支追加 woodcut.room.rule 提示行");
                Assert.That(text, Does.Not.Contain(Bootstrap.Ui.Text.Format("journey.rules.tip")),
                    "journey.rules.tip 只在田园追加");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }

            yield return null;
        }

        // ---- 真实旅程:两张战斗房进入 → 清房 → 换到下一间房 ----

        [UnityTest, Timeout(420000)]
        public IEnumerator Journey_ClearingRoom_EntersClearsAndSwitchesToNextRoom()
        {
            yield return RunWoodcutJourney("room.woodcut.combat.a", WoodcutContent.ClearingId, 220f, 180f);
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator Journey_BarnRoom_EntersClearsAndSwitchesToNextRoom()
        {
            yield return RunWoodcutJourney("room.woodcut.combat.c", WoodcutContent.BarnId, 180f, 180f);
        }

        private IEnumerator RunWoodcutJourney(string planId, string templateId, float sizeX, float sizeZ)
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, WoodcutContent.WorldId, "overShoulder");
            var seed = FindSeedWhoseFirstDoorMatches(plan => plan.WorldId == WoodcutContent.WorldId && plan.TemplateId == planId);
            Assert.That(seed, Is.Not.Null, "种子 1..512 里找不到首门通向 " + planId + " 的旅程");
            Bootstrap.ConfigureReplay(new[]
            {
                "-shardsSeed", seed.Value.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused",
                "-shardsFixedStep", "-shardsGod",
            });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null, "带 -shardsPilot 应装上回放驱动");

            for (var i = 0; i < 20000 && !pilot.Finished && (game.Run == null || !game.InControl || game.Run.RoomsReached < 1); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入木刻版画战斗房");
            Assert.That(game.Room, Is.Not.Null, "应已搭好首个战斗房");
            Assert.That(game.Room.TemplateId, Is.EqualTo(templateId), "首个战斗房应是木刻版画模板");
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(sizeX).Within(0.01f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(sizeZ).Within(0.01f));
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(1500f).Within(0.5f),
                "越肩镜头裁剪面应随房间放大");
            Assert.That(game.WorldRuleBanner(game.Run.CurrentRoom), Is.EqualTo("刀痕"),
                "进房横幅应取 world.woodcut.rule.name");
            Assert.That(game.Room.PropRoot.Find("Woodcut Scenery"), Is.Not.Null, "木刻布景应随房间创建");
            Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.EqualTo(WoodcutStyles.Id),
                "进木刻房时应切到木刻风格档案");
            route.Dispose();

            var enteredAt = Time.time;
            for (var i = 0; i < 90000 && !pilot.Finished && !(game.Run.RoomsReached == 1 && game.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "木刻版画清房超时");
            Assert.That(game.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), pilot.Diagnostic ?? "清房状态未到达");
            var clearedAt = Time.time;
            for (var i = 0; i < 60000 && !pilot.Finished && !(game.Run.RoomsReached >= 2 && game.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "木刻版画换房超时");
            Assert.That(game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(templateId), "换房后应已离开木刻版画首房");
            Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.EqualTo(WorldStyles.PastoralId),
                "离房后应还原田园风格档案");
            Debug.Log($"[Shards][Woodcut] journey template={templateId} seed={seed} scale={Factor} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} next={game.Room.TemplateId} " +
                      $"next_scale={game.Room.ScaleFactor}");
            yield return null;
        }

        /// <summary>
        /// 按回放驱动起步房的默认选门口径(首个非治疗战斗门),找首个战斗房通向指定计划的种子。
        /// 门在开局时已由 RunState.Start 定稿,与真实旅程完全一致。
        /// </summary>
        private ulong? FindSeedWhoseFirstDoorMatches(Func<RoomPlan, bool> match)
        {
            var context = Bootstrap.Combat.Context;
            for (ulong seed = 1; seed <= 512; seed++)
            {
                var build = new PlayerBuild(context, context.CreatePlayer("woodcut-seed", 100f));
                var run = RunState.Start(Bootstrap.Combat.Content, seed, build);
                var doors = run.Doors;
                if (doors == null || doors.Count == 0) continue;
                var index = 0;
                for (var i = 0; i < doors.Count; i++)
                {
                    if (doors[i].Function != CoreRoomFunction.Combat) continue;
                    index = i;
                    if (doors[i].Reward != RewardCategory.Heal) break;
                }

                if (match(doors[index])) return seed;
            }

            return null;
        }

        // ---- RoomPlan 构造(与敦煌测试同法:核心程序集构造器 internal,按公开属性用反射组一份真实计划) ----

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, CoreRoomFunction.Combat, worldId, CoreViewMode.OverShoulder,
            WoodcutContent.ClearingId, RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        private static RoomPlan ConstructPlan(int layer, int step, int roomIndex, int doorIndex,
            CoreRoomFunction function, string worldId, CoreViewMode viewMode,
            string templateId, RewardCategory reward, HardRewardBonus bonus, float playerPower, float expectedPower,
            Shards.Core.Difficulty.EncounterPlan encounter, ulong seed)
        {
            var ctor = typeof(RoomPlan).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(candidate => candidate.GetParameters().Length == 13);
            return (RoomPlan)ctor.Invoke(new object[]
            {
                layer, step, roomIndex, doorIndex, function, new RoomCategory(worldId, viewMode), templateId, reward,
                bonus, playerPower, expectedPower, encounter, seed,
            });
        }
    }
}
