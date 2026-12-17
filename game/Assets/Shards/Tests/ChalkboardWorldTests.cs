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
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>黑板粉笔世界的实跑验证:×5 构建与布景、粉灰打滑规则、按面积/周长生成、横幅与暂停页文案、真实旅程进房清房换房。</summary>
    public sealed class ChalkboardWorldTests : GameplayTestBase
    {
        private const string Classroom = "chalkboard.ots.combat.classroom";
        private const string Corridor = "chalkboard.ots.combat.corridor";
        private const string Playground = "chalkboard.ots.combat.playground";

        private static readonly string[] Templates = { Classroom, Corridor, Playground };

        private UiRoot Ui => Bootstrap.Ui;
        private VisualElement Hud => Ui.GetLayer(UiLayer.Hud);
        private JourneyController Game => Bootstrap.Journey;

        private Room BuildScaledRoom(string templateId, float originX)
        {
            var template = Bootstrap.RoomTemplates.Find(templateId);
            Assert.That(template, Is.Not.Null, "模板目录缺少 " + templateId);
            var room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"{templateId}: " + RoomTestSupport.Describe(issues));
            return room;
        }

        [UnityTest]
        public IEnumerator EveryScaledTemplate_BuildsValidatesDressesAndEntersOverTheShoulder()
        {
            SpawnPlayer();
            var originX = 400f;
            foreach (var id in Templates)
            {
                var layoutTemplate = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(layoutTemplate, Is.Not.Null, id);
                var layout = layoutTemplate.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应按核心层默认比例 ×5 放大");
                var room = BuildScaledRoom(id, originX);
                Assert.That(room.ScaleFactor, Is.EqualTo(5f));
                Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.01f));
                Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.01f));
                var originalGround = room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;

                Player.Teleport(room.PlayerSpawn);
                yield return WaitUntilGrounded();

                var world = new ChalkboardWorld(Bootstrap, room, Player);
                try
                {
                    var scenery = world.Scenery;
                    Assert.That(scenery, Is.Not.Null);
                    Assert.That(room.PropRoot.Find("Chalkboard Dressing"), Is.Not.Null, id + " 布景未挂载");
                    Assert.That(scenery.ArenaWidth, Is.EqualTo(layout.Arena.Size.x).Within(0.01f));
                    Assert.That(scenery.ArenaDepth, Is.EqualTo(layout.Arena.Size.y).Within(0.01f));
                    var arenaSize = new Vector2(layout.Arena.Size.x, layout.Arena.Size.y);
                    var perimeter = 2f * (layout.Arena.Size.x + layout.Arena.Size.y);
                    // 布景数量改用核心层无上限的 RoomScaleDensity 口径,不再 Mathf.Clamp 到固定上限。
                    var expectedDoodles = Mathf.Max(3, RoomScaleDensity.FromArea(1f / 800f, arenaSize));
                    var expectedWall = Mathf.Max(4, RoomScaleDensity.FromArea(1f / 16f, new Vector2(perimeter, 1f)));
                    var expectedErasers = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 1600f, arenaSize));
                    Assert.That(scenery.GroundDoodles, Is.EqualTo(expectedDoodles), id + " 地面涂鸦数应按 RoomScaleDensity 面积密度计算(无硬上限)");
                    Assert.That(scenery.WallMarks, Is.EqualTo(expectedWall), id + " 墙面线数应按周长密度计算(无硬上限)");
                    Assert.That(scenery.EraserMarks, Is.EqualTo(expectedErasers), id + " 擦痕数应按 RoomScaleDensity 面积密度计算(无硬上限)");
                    Assert.That(scenery.MidfieldClusters, Is.EqualTo(layout.MidfieldClusters.Count), id + " 布景应复用核心层中场簇");
                    Assert.That(scenery.MidfieldClusters, Is.GreaterThanOrEqualTo(3), id + " ×5 应有按面积生成的中场簇");
                    Assert.That(scenery.MidfieldMarks, Is.GreaterThan(0), id + " 中场簇旁应有粉笔布景");
                    Assert.That(scenery.TotalMarks, Is.EqualTo(scenery.GroundDoodles + scenery.WallMarks + scenery.EraserMarks + scenery.MidfieldMarks));
                    Debug.Log($"[Chalkboard][Scenery] template={id} scale={room.ScaleFactor} area={layout.Arena.Size.x:0}x{layout.Arena.Size.y:0} doodles={scenery.GroundDoodles} wall={scenery.WallMarks} erasers={scenery.EraserMarks} midfield={scenery.MidfieldClusters}/{scenery.MidfieldMarks} total={scenery.TotalMarks} tiles={scenery.GroundTilesX}x{scenery.GroundTilesZ}");

                    var dressing = room.PropRoot.Find("Chalkboard Dressing");
                    var eraserNode = dressing != null ? dressing.Find("Eraser Marks") : null;
                    Assert.That(eraserNode, Is.Not.Null, id + " 擦痕贴片节点应存在");
                    var eraserRenderer = eraserNode.GetComponent<MeshRenderer>();
                    Assert.That(eraserRenderer.sharedMaterial.shader.name, Is.EqualTo("Shards/ChalkboardOverlay"),
                        id + " 擦痕必须使用随包透明叠加着色器,不能退化成不透明面片");
                    Assert.That(eraserRenderer.sharedMaterial.renderQueue,
                        Is.LessThan((int)UnityEngine.Rendering.RenderQueue.Transparent), id + " 擦痕应先于粉笔线绘制");
                    Assert.That(scenery.GroundTilesX,
                        Is.EqualTo(Mathf.Max(1, Mathf.RoundToInt(layout.Arena.Size.x / ChalkboardScenery.GroundTileMeters))));
                    Assert.That(scenery.GroundTilesZ,
                        Is.EqualTo(Mathf.Max(1, Mathf.RoundToInt(layout.Arena.Size.y / ChalkboardScenery.GroundTileMeters))));

                    var groundRenderer = room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>();
                    Assert.That(groundRenderer.sharedMaterial, Is.Not.EqualTo(originalGround), id + " 地面材质应换为板面");
                    Assert.That(groundRenderer.sharedMaterial.mainTexture, Is.Not.Null, id + " 地面板面贴图应存在");
                    var tileScale = groundRenderer.sharedMaterial.HasProperty("_BaseMap")
                        ? groundRenderer.sharedMaterial.GetTextureScale("_BaseMap")
                        : groundRenderer.sharedMaterial.mainTextureScale;
                    Assert.That(tileScale, Is.EqualTo(scenery.GroundTileScale), id + " 地面贴图平铺倍数应写入材质");

                    Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                    yield return WaitFrames(5);
                    Assert.That(Views.Current, Is.Not.Null);
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder));
                }
                finally
                {
                    world.Dispose();
                }

                yield return null;
                Assert.That(room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial,
                    Is.EqualTo(originalGround), id + " 离房应还原地面材质");
                Assert.That(room.PropRoot.Find("Chalkboard Dressing"), Is.Null, id + " 离房应清除布景");
                room.Dispose();
                originX += 100f;
                yield return null;
            }
        }

        private float SlideDistance(Room room, float speed)
        {
            Player.Teleport(room.PlayerSpawn);
            Player.Motor.Simulate(Vector3.zero, 1f / 60f);
            Physics.SyncTransforms();
            var start = Player.Position;
            Player.Motor.SetPlanarVelocity(Vector3.forward * speed);
            for (var i = 0; i < 240; i++)
            {
                Player.Motor.Simulate(Vector3.zero, 1f / 60f);
                Physics.SyncTransforms();
                if (Player.Motor.PlanarVelocity.magnitude < 0.01f) break;
            }
            return Vector3.Distance(start, Player.Position);
        }

        [UnityTest]
        public IEnumerator ChalkDustRule_SlowsAccelerationAndBraking_SlidesFarther_AndRestoresOnDispose()
        {
            SpawnPlayer();
            using var room = BuildScaledRoom(Classroom, 600f);
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();
            var baseAcceleration = Player.Motor.Settings.Acceleration;
            var baseDeceleration = Player.Motor.Settings.Deceleration;
            var baseSlide = SlideDistance(room, 8f);

            var world = new ChalkboardWorld(Bootstrap, room, Player);
            try
            {
                Assert.That(Player.Motor.Settings.Acceleration,
                    Is.EqualTo(baseAcceleration * ChalkboardWorld.AccelerationScale).Within(0.001f));
                Assert.That(Player.Motor.Settings.Deceleration,
                    Is.EqualTo(baseDeceleration * ChalkboardWorld.DecelerationScale).Within(0.001f));
                Assert.That(Player.Motor.Settings.Acceleration, Is.LessThan(baseAcceleration), "起步应更慢");
                Assert.That(Player.Motor.Settings.Deceleration, Is.LessThan(baseDeceleration), "刹停应更滑");
                var chalkSlide = SlideDistance(room, 8f);
                Assert.That(chalkSlide, Is.GreaterThan(baseSlide * 1.6f),
                    $"粉灰应明显滑得更远:常态 {baseSlide:0.##} m,粉灰 {chalkSlide:0.##} m");
            }
            finally
            {
                world.Dispose();
            }

            Assert.That(Player.Motor.Settings.Acceleration, Is.EqualTo(baseAcceleration).Within(0.001f), "离房还原加速度");
            Assert.That(Player.Motor.Settings.Deceleration, Is.EqualTo(baseDeceleration).Within(0.001f), "离房还原减速度");
            var afterSlide = SlideDistance(room, 8f);
            Assert.That(afterSlide, Is.EqualTo(baseSlide).Within(0.03f), "离房后滑行距离回到常态");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Scenery_GrowsWithAreaAndPerimeter_WithoutCoarseningGroundTiles()
        {
            var baseConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var dataDirectory = Bootstrap.DataDirectoryOverride ?? Bootstrap.Options.DataDirectory ?? GameContent.DefaultDataDirectory;
            var raw = File.ReadAllText(Path.Combine(dataDirectory, RoomLayoutFiles.Folder, Classroom + ".json"));
            var issues = new List<ContentIssue>();
            var baseLayout = RoomLayoutReader.Read(Classroom, raw, issues);
            Assert.That(baseLayout, Is.Not.Null);
            RoomLayoutScale.Apply(baseLayout, baseConfig);
            RoomLayoutValidator.Validate(baseLayout, baseConfig, issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var baseRoom = RoomBuilder.Build(baseLayout, new RoomBuildContext { Config = baseConfig, Origin = Vector3.right * 800f });
            var scaledRoom = BuildScaledRoom(Classroom, 1200f);
            try
            {
                int baseDoodles, baseWall, baseErasers, baseTiles;
                float baseTileWidth, baseTileDepth;
                var baseScenery = new ChalkboardScenery(Bootstrap, baseRoom);
                try
                {
                    baseDoodles = baseScenery.GroundDoodles;
                    baseWall = baseScenery.WallMarks;
                    baseErasers = baseScenery.EraserMarks;
                    baseTiles = baseScenery.GroundTiles;
                    baseTileWidth = baseScenery.ArenaWidth / baseScenery.GroundTilesX;
                    baseTileDepth = baseScenery.ArenaDepth / baseScenery.GroundTilesZ;
                }
                finally
                {
                    baseScenery.Dispose();
                }

                var scaledScenery = new ChalkboardScenery(Bootstrap, scaledRoom);
                try
                {
                    Debug.Log($"[Chalkboard][SceneryCompare] base doodles={baseDoodles} wall={baseWall} erasers={baseErasers} tiles={baseTiles} tileWidth={baseTileWidth:0.00} tileDepth={baseTileDepth:0.00} | scaled doodles={scaledScenery.GroundDoodles} wall={scaledScenery.WallMarks} erasers={scaledScenery.EraserMarks} midfield={scaledScenery.MidfieldClusters}/{scaledScenery.MidfieldMarks} tiles={scaledScenery.GroundTiles} tileWidth={scaledScenery.ArenaWidth / scaledScenery.GroundTilesX:0.00} tileDepth={scaledScenery.ArenaDepth / scaledScenery.GroundTilesZ:0.00}");
                    Assert.That(scaledScenery.GroundDoodles, Is.GreaterThan(baseDoodles * 10),
                        $"地面涂鸦应按面积增长:基础 {baseDoodles} → 放大 {scaledScenery.GroundDoodles}");
                    Assert.That(scaledScenery.WallMarks, Is.GreaterThanOrEqualTo(baseWall * 4),
                        $"墙面线应按周长增长:基础 {baseWall} → 放大 {scaledScenery.WallMarks}");
                    Assert.That(scaledScenery.EraserMarks, Is.GreaterThan(baseErasers * 5),
                        $"板擦擦痕应按面积增长:基础 {baseErasers} → 放大 {scaledScenery.EraserMarks}");
                    Assert.That(scaledScenery.MidfieldClusters, Is.GreaterThanOrEqualTo(3), "放大后中场簇应按面积生成");
                    Assert.That(scaledScenery.MidfieldMarks, Is.GreaterThan(0), "中场簇旁应有粉笔布景");
                    Assert.That(scaledScenery.TotalMarks, Is.GreaterThan(baseSceneryTotal(baseDoodles, baseWall, baseErasers) * 5));
                    var scaledTileWidth = scaledScenery.ArenaWidth / scaledScenery.GroundTilesX;
                    var scaledTileDepth = scaledScenery.ArenaDepth / scaledScenery.GroundTilesZ;
                    Assert.That(scaledTileWidth, Is.EqualTo(baseTileWidth).Within(1.5f), "放大后每张地面贴图覆盖的宽度应基本一致");
                    Assert.That(scaledTileDepth, Is.EqualTo(baseTileDepth).Within(1.5f), "放大后每张地面贴图覆盖的深度应基本一致");
                    Assert.That(scaledScenery.GroundTiles, Is.GreaterThan(baseTiles * 15), "地面贴图平铺数应随面积增长");
                }
                finally
                {
                    scaledScenery.Dispose();
                }
            }
            finally
            {
                baseRoom.Dispose();
                scaledRoom.Dispose();
            }
            yield return null;
        }

        private static int baseSceneryTotal(int doodles, int wall, int erasers) => doodles + wall + erasers;

        [UnityTest]
        public IEnumerator RuleBanner_AndPauseAndRulesPages_UseChalkboardCopyWithoutMissingKeys()
        {
            var loc = Bootstrap.Localizer;
            var journey = Game;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var banner = journey.WorldRuleBanner(PlanForWorld("world.chalkboard", 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.chalkboard.rule.name")));
            Assert.That(banner, Is.EqualTo("粉灰"));
            Assert.That(banner, Does.Not.Contain("⟦"));

            // 既有三档文案一字不变:田园 / 水墨(Step 3 追加提示句) / 剪纸。
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1)),
                Is.EqualTo("田园  ·  顺风加速，逆风减速。留意风向变化。"));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.ink", 1)),
                Is.EqualTo("水墨　·　命中叠墨，双方伤害一同提高。停手可退墨。"));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.ink", 3)),
                Is.EqualTo("水墨　·　命中叠墨，双方伤害一同提高。停手可退墨。\n墨影锁定直线后，向两侧移出双线。"));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.papercut", 1)),
                Is.EqualTo("剪纸 · 分层:异层挥砍落空,远程穿层可中;找折线上的纸门近身。"));

            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null);
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null);
            Assert.That(journey.InControl, Is.True);
            var run = journey.Run;
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var original = run.CurrentRoom;
            currentRoomField.SetValue(run, PlanForWorld("world.chalkboard", original));
            try
            {
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "黑板世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain("黑板粉笔"), "暂停页世界名应是黑板粉笔");
                Assert.That(pauseWorld, Does.Contain("粉灰"), "暂停页世界名行应带规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.chalkboard.rule.desc")));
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
                Assert.That(rules, Is.Not.Null, "黑板世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain("黑板粉笔"), "规则页应显示黑板粉笔世界");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.chalkboard.rule.desc")), "规则页应显示粉灰规则说明");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
            }
            finally
            {
                currentRoomField.SetValue(run, original);
            }
            yield return null;
        }

        private static ulong FindChalkboardDoorSeed(ContentDatabase content)
        {
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var run = RunState.Start(content, seed, new PlayerBuild(context, context.CreatePlayer("chalk-probe", 100f)));
                foreach (var door in run.Doors)
                {
                    if (door.WorldId == "world.chalkboard") return seed;
                }
            }
            return 0UL;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_EntersChalkboardRoom_ClearsRewardAndSwitchesRoom()
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, "world.chalkboard", "overShoulder");
            var content = Bootstrap.Combat.Content;
            var seed = FindChalkboardDoorSeed(content);
            Assert.That(seed, Is.Not.Zero, "种子 1..400 内应存在首门通往黑板粉笔世界的样局");
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", seed.ToString() });

            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null);
            start.Invoke(Game, new object[] { false });
            for (var i = 0; i < 1800 && !(Game.Run != null && Game.InControl); i++) yield return null;
            Assert.That(Game.Run, Is.Not.Null, "开局后应有 RunState");
            Assert.That(Game.InControl, Is.True, "开局后应取得控制");
            var run = Game.Run;
            Assert.That(run.Doors.Count, Is.EqualTo(1));
            var plan = run.Doors.Single();
            Assert.That(plan.WorldId, Is.EqualTo("world.chalkboard"), "首门计划应通往黑板粉笔世界;seed=" + seed);
            Assert.That(plan.TemplateId, Is.EqualTo("room.chalkboard.combat.a")
                .Or.EqualTo("room.chalkboard.combat.b").Or.EqualTo("room.chalkboard.combat.c"),
                "首门计划应指向黑板粉笔战斗模板");
            route.Dispose();
            var player = Game.Player;
            var baseAcceleration = player.Motor.Settings.Acceleration;
            var baseDeceleration = player.Motor.Settings.Deceleration;
            var oldRoom = Game.Room;

            var firstSite = Bootstrap.Interactions.Items.OfType<RiftSites.Site>()
                .FirstOrDefault(s => s.PromptKey == "interact.rift.enter" && ReferenceEquals(s.Plan, plan));
            Assert.That(firstSite, Is.Not.Null, "起始房应有通往首门的裂隙");
            var startStand = Game.Room.NearestValidPosition(Game.Room.Exits[0].StandPosition);
            player.Teleport(startStand);
            var startToward = firstSite.InteractionPoint - startStand;
            startToward.y = 0f;
            if (startToward.sqrMagnitude > 1e-4f) player.SnapFacing(startToward.normalized);
            for (var i = 0; i < 240 && !ReferenceEquals(player.Interactor.Current, firstSite); i++) yield return null;
            Assert.That(ReferenceEquals(player.Interactor.Current, firstSite), Is.True, "应走到首门裂隙旁");
            yield return Tap(Keyboard.fKey);
            Assert.That(run.CurrentRoom, Is.SameAs(plan));
            for (var i = 0; i < 3600 && !(Game.Room != null && Game.Room != oldRoom && Game.InControl); i++) yield return null;
            Assert.That(Game.InControl, Is.True, "进入黑板房后应重新取得控制");
            Assert.That(oldRoom.IsDisposed, Is.True, "旧起始房应销毁");
            var room = Game.Room;
            Assert.That(room.World, Is.EqualTo("world.chalkboard"));
            Assert.That(room.TemplateId, Is.EqualTo(Bootstrap.Layouts.Resolve(plan).Id));
            Assert.That(room.ScaleFactor, Is.EqualTo(5f), "黑板房应生效 ×5 面积放大");
            Assert.That(Bootstrap.Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder));
            Assert.That(room.PropRoot.Find("Chalkboard Dressing"), Is.Not.Null, "黑板布景应随真实进房挂载");
            Assert.That(player.Motor.Settings.Acceleration,
                Is.EqualTo(baseAcceleration * ChalkboardWorld.AccelerationScale).Within(0.001f));
            Assert.That(player.Motor.Settings.Deceleration,
                Is.EqualTo(baseDeceleration * ChalkboardWorld.DecelerationScale).Within(0.001f));
            Assert.That(Game.WorldRuleBanner(plan), Is.EqualTo("粉灰"));
            var hudBanner = Hud.Q<Label>("journey-banner");
            if (hudBanner != null)
            {
                Assert.That(hudBanner.text, Is.EqualTo("粉灰"), "HUD 横幅应显示粉灰");
                Assert.That(hudBanner.text, Does.Not.Contain("⟦"));
            }

            // 清房:逐帧击倒已出现的敌人,等波次推进到奖励出现。
            player.Unit.Invincibility.Add("chalk-clear-test");
            try
            {
                for (var frames = 0; frames < 60000 && run.Reward == null; frames++)
                {
                    var enemies = Bootstrap.Enemies.Enemies;
                    for (var i = 0; i < enemies.Count; i++)
                    {
                        var actor = enemies[i];
                        if (actor == null || actor.IsDead || actor.Unit == null) continue;
                        Strike(player.Unit, actor.Unit, actor.Unit.MaxHealth * 3f);
                    }
                    if (frames % 2 == 0) yield return null;
                }
            }
            finally
            {
                player.Unit.Invincibility.Remove("chalk-clear-test");
            }
            Assert.That(run.Reward, Is.Not.Null, "黑板房应能清房并出现奖励");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, "清房后应无存活敌人");
            Assert.That(run.CurrentRoom, Is.SameAs(plan));
            yield return WaitFrames(3);

            // 换房:不领奖励直接出门,点 leave-yes 确认后进入下一间房。
            var exitSite = Bootstrap.Interactions.Items.OfType<RiftSites.Site>()
                .FirstOrDefault(s => s.PromptKey == "interact.rift.enter" && s.Plan != null);
            Assert.That(exitSite, Is.Not.Null, "清房后应出现出口裂隙");
            var stand = room.NearestValidPosition(room.Exits[0].StandPosition);
            player.Teleport(stand);
            var toward = exitSite.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            for (var i = 0; i < 240 && !ReferenceEquals(player.Interactor.Current, exitSite); i++) yield return null;
            Assert.That(ReferenceEquals(player.Interactor.Current, exitSite), Is.True, "未选中出口裂隙");
            var nextIndex = plan.RoomIndex + 1;
            yield return Tap(Keyboard.fKey);
            Button leaveYes = null;
            for (var i = 0; i < 180; i++)
            {
                leaveYes = Bootstrap.Ui.TopModal?.Root?.Q<Button>("leave-yes");
                if (leaveYes != null) break;
                yield return null;
            }
            if (leaveYes != null)
            {
                var center = leaveYes.worldBound.center * (Screen.height / Bootstrap.Ui.PanelSize.y);
                Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
                yield return null;
                UiInputPump.Pump();
                Press(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                Release(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                yield return null;
            }
            for (var i = 0; i < 3600 && !(run.CurrentRoom != null && run.CurrentRoom.RoomIndex == nextIndex && Game.InControl); i++) yield return null;
            Assert.That(run.CurrentRoom.RoomIndex, Is.EqualTo(nextIndex), "应能换到下一间房");
            Assert.That(room.IsDisposed, Is.True, "离开后黑板房应销毁");
            Assert.That(Game.Room, Is.Not.Null);
            Assert.That(Game.Room.IsDisposed, Is.False);
            Assert.That(player.Motor.Settings.Acceleration, Is.EqualTo(baseAcceleration).Within(0.001f), "离房后应还原加速度");
            Assert.That(player.Motor.Settings.Deceleration, Is.EqualTo(baseDeceleration).Within(0.001f), "离房后应还原减速度");
            yield return null;
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "chalkboard.ots.combat.classroom", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        private static RoomPlan ConstructPlan(int layer, int step, int roomIndex, int doorIndex,
            Shards.Core.Difficulty.RoomFunction function, string worldId, Shards.Core.Difficulty.ViewMode viewMode,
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
