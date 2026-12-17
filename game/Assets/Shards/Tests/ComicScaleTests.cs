using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Comic;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using RoomFunction = Shards.Game.Rooms.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 美漫世界在房间比例因子 ×5（面积 ×25）下的定向验收:
    /// 全部模板逐张构建、导航校验、进入各档位视角并检查布景密度与地面网点按米平铺;
    /// 非战斗房（休整）不加中场掩体簇;放大前后地面贴图/网点格距按世界米固定,不随房间放大变粗;
    /// 写死坐标/像素窗口已改为相对房间尺寸与画面短边的比例换算。
    /// </summary>
    public sealed class ComicScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;

        // 独立期望口径：只用核心层 RoomScaleDensity 与本测试自带基准常量推导，不调用产品侧
        // ComicWorld.Expected* / ComicScenery 的期望公式，避免被测公式自证。
        private const int PanelBasePerSide = 2;
        private const int CaptionBasePerSide = 1;
        private const int PrintPatchMinimum = 6;
        private const int InkLineMinimum = 8;
        private const int FrameMinimum = 3;
        private const float PrintPatchAreaStep = 100f;
        private const float InkLineAreaStep = 120f;
        private const float FrameAreaStep = 300f;

        private static int IndependentPanels(float scale) =>
            4 * Mathf.Max(1, RoomScaleDensity.PerimeterCount(PanelBasePerSide, scale));

        private static int IndependentBlotches(float scale) =>
            Mathf.Max(2, RoomScaleDensity.AreaCount(2, scale));

        private static int IndependentPrintPatches(Vector2 size) =>
            Mathf.Max(PrintPatchMinimum, RoomScaleDensity.FromArea(1f / PrintPatchAreaStep, size));

        private static int IndependentInkLines(Vector2 size) =>
            Mathf.Max(InkLineMinimum, RoomScaleDensity.FromArea(1f / InkLineAreaStep, size));

        private static int IndependentFrames(Vector2 size) =>
            Mathf.Max(FrameMinimum, RoomScaleDensity.FromArea(1f / FrameAreaStep, size));

        private static int IndependentCaptionBoxes(float scale) =>
            4 * Mathf.Max(1, RoomScaleDensity.PerimeterCount(CaptionBasePerSide, scale));

        private readonly List<Room> _rooms = new List<Room>();

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                if (room != null && !room.IsDisposed) room.Dispose();
            }

            _rooms.Clear();
            Views.Exit();
        }

        private Room Build(RoomLayout layout, float originX)
        {
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            _rooms.Add(room);
            return room;
        }

        private static float DotScaleOf(Transform root, string objectName)
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                var renderer = transform.GetComponent<MeshRenderer>();
                if (renderer == null || renderer.sharedMaterial == null) continue;
                if (!transform.name.StartsWith(objectName, StringComparison.Ordinal)
                    && !renderer.sharedMaterial.name.StartsWith(objectName, StringComparison.Ordinal)) continue;
                return renderer.sharedMaterial.GetFloat("_DotScale");
            }

            return -1f;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ScaledComicTemplates_BuildEnterValidateAndDressByArea()
        {
            SpawnPlayer();
            var templates = Bootstrap.RoomTemplates.Templates
                .Where(template => template.World == ComicContent.WorldId)
                .OrderBy(template => template.Id, StringComparer.Ordinal)
                .ToList();
            Assert.That(templates.Count, Is.GreaterThanOrEqualTo(7), "共享池里应有美漫世界全部模板（6 战斗 + 1 休整）。");

            var originX = 320f;
            var combatChecked = 0;
            var restChecked = 0;
            foreach (var item in templates)
            {
                var template = item as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, item.Id + " 应是布局模板。");
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(template.Id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id + " 应已按 ×5 放大。");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f), template.Id + " 宽度应 ×5。");
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f), template.Id + " 深度应 ×5。");

                var room = Build(layout, originX);
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, $"{template.Id}(×5 搭好): " + RoomTestSupport.Describe(issues));

                if (layout.Function == RoomFunction.Combat)
                {
                    combatChecked++;
                    Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), template.Id + " 战斗房核心层应按面积补掩体。");
                    Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), template.Id + " 战斗房核心层应生成中场簇。");
                    Assert.That(layout.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), template.Id + " 战斗房核心层应补中场落点。");
                    Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), template.Id + " 战斗房最多补 8 个中场落点。");
                    Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), template.Id + " 门数不变。");
                }
                else
                {
                    restChecked++;
                    // 非战斗房（休整）不按面积补掩体与中场簇，只随房间放大。
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + " 非战斗房不应按面积补掩体。");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + " 非战斗房出现点数量不变。");
                    Assert.That(layout.MidfieldClusters.Count, Is.Zero, template.Id + " 非战斗房不应生成中场掩体簇。");
                    if (raw.Cover.Count > 0 && layout.Cover.Count == raw.Cover.Count)
                    {
                        Assert.That(layout.Cover[0].Center.x, Is.EqualTo(raw.Cover[0].Center.x * Factor).Within(0.05f), template.Id + " 原掩体坐标应随房间 ×5。");
                        Assert.That(layout.Cover[0].Size.x, Is.EqualTo(raw.Cover[0].Size.x * Factor).Within(0.05f), template.Id + " 原掩体尺寸应随房间 ×5。");
                    }
                }

                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    var size = new Vector2(room.Bounds.size.x, room.Bounds.size.z);
                    var scale = room.ScaleFactor;
                    Assert.That(comic.PanelCount, Is.EqualTo(IndependentPanels(scale)), template.Id + " 背景画格板应按周长生成。");
                    Assert.That(comic.BlotchCount, Is.EqualTo(IndependentBlotches(scale)), template.Id + " 地面印渍应按面积生成。");
                    Assert.That(comic.PrintPatchCount, Is.EqualTo(IndependentPrintPatches(size)), template.Id + " 半调色块应按面积生成。");
                    Assert.That(comic.InkLineCount, Is.EqualTo(IndependentInkLines(size)), template.Id + " 地面墨线应按面积生成。");
                    Assert.That(comic.FrameCount, Is.EqualTo(IndependentFrames(size)), template.Id + " 地面分格框应按面积生成。");
                    Assert.That(comic.CaptionBoxCount, Is.EqualTo(IndependentCaptionBoxes(scale)), template.Id + " 标题框应按周长生成。");
                    if (layout.Function == RoomFunction.Combat)
                    {
                        Assert.That(comic.MidfieldClusterCount, Is.EqualTo(layout.MidfieldClusters.Count), template.Id + " 应复用核心层全部中场簇。");
                        Assert.That(comic.MidfieldDressingCount, Is.GreaterThanOrEqualTo(comic.MidfieldClusterCount), template.Id + " 每处中场簇都应摆上美漫布景。");
                    }
                    else
                    {
                        Assert.That(comic.MidfieldClusterCount, Is.Zero, template.Id + " 非战斗房不应复用/生成中场簇。");
                    }

                    Assert.That(comic.GroundDecalCount, Is.GreaterThanOrEqualTo(comic.PrintPatchCount + comic.MidfieldClusterCount), template.Id + " 地面布景应含色块与中场标记。");
                    var nearest = comic.NearestSceneryDistance(room.PlayerSpawn);
                    var within40 = comic.SceneryWithin(room.PlayerSpawn, 40f);
                    Assert.That(nearest, Is.LessThanOrEqualTo(12f), template.Id + " 玩家出生点附近应有地面布景。");
                    Assert.That(within40, Is.GreaterThanOrEqualTo(15), template.Id + " 玩家周围 40 米内应有足够地面布景。");

                    // 地面与网点按世界米固定:半调着色器用世界坐标除 _DotScale,房间放大不改变格距。
                    var ground = room.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>();
                    Assert.That(ground, Is.Not.Null, template.Id);
                    Assert.That(ground.sharedMaterial.name, Is.EqualTo("Comic Ground"), template.Id);
                    Assert.That(ground.sharedMaterial.shader.name, Is.EqualTo("Shards/Comic/Halftone"), template.Id);
                    Assert.That(ground.sharedMaterial.GetFloat("_DotScale"), Is.EqualTo(0.9f).Within(0.001f), template.Id + " 地面网点格距按米固定。");
                    Assert.That(DotScaleOf(room.PropRoot.Find("Comic Landscape"), "Comic Print Patch"), Is.EqualTo(0.45f).Within(0.001f), template.Id + " 地面色块网点按米固定。");
                    Assert.That(DotScaleOf(room.PropRoot.Find("Comic Landscape"), "Comic Blotch"), Is.EqualTo(0.38f).Within(0.001f), template.Id + " 地面印渍网点按米固定。");

                    Debug.Log($"[Shards][Comic][Scale] template={template.Id} view={layout.ViewMode} function={layout.Function} " +
                              $"bounds={size.x:0}x{size.y:0} cover={layout.Cover.Count} spawns={layout.EnemySpawns.Count} " +
                              $"midfield={layout.MidfieldClusters.Count} panels={comic.PanelCount} patches={comic.PrintPatchCount} " +
                              $"lines={comic.InkLineCount} frames={comic.FrameCount} captions={comic.CaptionBoxCount} blotches={comic.BlotchCount} " +
                              $"midfield_dress={comic.MidfieldDressingCount} decals={comic.GroundDecalCount} " +
                              $"nearest={nearest:0.0}m within40={within40}");

                    // 进入:各档位都能把玩家放进放大后的房间并落到地面。
                    Player.Teleport(room.PlayerSpawn);
                    Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                    yield return WaitUntilGrounded();
                    Assert.That(ViewModeCatalog.Get(Views.Current.Id).Id, Is.EqualTo(room.ViewMode), template.Id + " 应能进入模板对应视角档位。");
                    Views.Exit();
                }

                originX += 240f;
                yield return null;
            }

            Assert.That(combatChecked, Is.EqualTo(6), "应检查美漫 6 张战斗房模板。");
            Assert.That(restChecked, Is.EqualTo(1), "应检查美漫 1 张休整房模板。");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator UnscaledVsScaled_KeepSameWorldMeterTextureCell_AndScaleDecorByArea()
        {
            SpawnPlayer();
            var raw = RoomTestSupport.LoadLayout("comic.ots.combat.newsstand");
            Assert.That(raw.ScaleFactor, Is.EqualTo(1f), "原始布局默认比例因子为 1。");
            var x1Room = Build(raw, 1800f);
            Assert.That(x1Room.ScaleFactor, Is.EqualTo(1f));
            var x1Issues = RoomValidator.Validate(x1Room, Bootstrap.Tuning.Rooms);
            Assert.That(x1Issues, Is.Empty, "×1 布局应通过校验: " + RoomTestSupport.Describe(x1Issues));
            var x1Size = new Vector2(x1Room.Bounds.size.x, x1Room.Bounds.size.z);
            int x1Panels, x1Patches, x1Lines, x1Frames, x1Captions, x1Blotches, x1Decals;
            float x1DotScale;
            using (var x1 = new ComicWorld(Bootstrap, x1Room))
            {
                x1Panels = x1.PanelCount;
                x1Patches = x1.PrintPatchCount;
                x1Lines = x1.InkLineCount;
                x1Frames = x1.FrameCount;
                x1Captions = x1.CaptionBoxCount;
                x1Blotches = x1.BlotchCount;
                x1Decals = x1.GroundDecalCount;
                Assert.That(x1Panels, Is.EqualTo(IndependentPanels(1f)), "×1 背景画格按基准周长。");
                Assert.That(x1Blotches, Is.EqualTo(IndependentBlotches(1f)), "×1 地面印渍按基准面积。");
                Assert.That(x1Patches, Is.EqualTo(IndependentPrintPatches(x1Size)), "×1 色块按基准面积。");
                Assert.That(x1Lines, Is.EqualTo(IndependentInkLines(x1Size)), "×1 墨线按基准面积。");
                Assert.That(x1Frames, Is.EqualTo(IndependentFrames(x1Size)), "×1 分格框按基准面积。");
                Assert.That(x1Captions, Is.EqualTo(IndependentCaptionBoxes(1f)), "×1 标题框按基准周长。");
                Assert.That(x1.MidfieldClusterCount, Is.Zero, "×1 房间核心层不生成中场簇。");
                var x1Ground = x1Room.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>().sharedMaterial;
                x1DotScale = x1Ground.GetFloat("_DotScale");
                Assert.That(x1DotScale, Is.EqualTo(0.9f).Within(0.001f), "×1 地面网点格距仍是 0.9 米。");
                Assert.That(DotScaleOf(x1Room.PropRoot.Find("Comic Landscape"), "Comic Print Patch"), Is.EqualTo(0.45f).Within(0.001f), "×1 色块网点格距不变。");
                Debug.Log($"[Shards][Comic][Scale] unscaled template=comic.ots.combat.newsstand bounds={x1Size.x:0}x{x1Size.y:0} " +
                          $"panels={x1Panels} patches={x1Patches} lines={x1Lines} frames={x1Frames} " +
                          $"captions={x1Captions} blotches={x1Blotches} decals={x1Decals} dot_scale={x1DotScale:0.00}");
            }

            var template = Bootstrap.RoomTemplates.Find("comic.ots.combat.newsstand") as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null);
            var x5Room = Build(template.Layout, 2100f);
            var x5Size = new Vector2(x5Room.Bounds.size.x, x5Room.Bounds.size.z);
            using (var x5 = new ComicWorld(Bootstrap, x5Room))
            {
                Assert.That(x5Size.x, Is.EqualTo(x1Size.x * Factor).Within(0.05f));
                Assert.That(x5Size.y, Is.EqualTo(x1Size.y * Factor).Within(0.05f));
                Assert.That(x5.PanelCount, Is.GreaterThan(x1Panels), "背景画格随周长增加。");
                Assert.That(x5.PrintPatchCount, Is.GreaterThanOrEqualTo(x1Patches * 25 - 25), "半调色块按面积 ×25 增加,不得被上限截断。");
                Assert.That(x5.InkLineCount, Is.GreaterThanOrEqualTo(x1Lines * 25 - 25), "地面墨线按面积 ×25 增加。");
                Assert.That(x5.FrameCount, Is.GreaterThanOrEqualTo(x1Frames * 25 - 25), "地面分格框按面积 ×25 增加。");
                Assert.That(x5.BlotchCount, Is.GreaterThan(x1Blotches), "地面印渍随面积增加。");
                Assert.That(x5.CaptionBoxCount, Is.GreaterThan(x1Captions), "标题框随周长增加。");
                var x5Ground = x5Room.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>().sharedMaterial;
                Assert.That(x5Ground.GetFloat("_DotScale"), Is.EqualTo(x1DotScale).Within(0.001f), "×5 地面网点格距与 ×1 相同,按米固定,不明显变粗。");
                Assert.That(DotScaleOf(x5Room.PropRoot.Find("Comic Landscape"), "Comic Print Patch"), Is.EqualTo(0.45f).Within(0.001f), "×5 色块网点格距不变。");
                Debug.Log($"[Shards][Comic][Scale] scaled template=comic.ots.combat.newsstand bounds={x5Size.x:0}x{x5Size.y:0} " +
                          $"panels={x5.PanelCount} patches={x5.PrintPatchCount} lines={x5.InkLineCount} frames={x5.FrameCount} " +
                          $"captions={x5.CaptionBoxCount} blotches={x5.BlotchCount} midfield={x5.MidfieldClusterCount} " +
                          $"decals={x5.GroundDecalCount} nearest={x5.NearestSceneryDistance(x5Room.PlayerSpawn):0.0}m dot_scale={x5Ground.GetFloat("_DotScale"):0.00}");
                Assert.That(x5.NearestSceneryDistance(x5Room.PlayerSpawn), Is.LessThanOrEqualTo(12f), "×5 玩家出生点附近应有布景。");
            }

            yield return null;
        }
    }

    /// <summary>
    /// 美漫世界 6 张战斗房模板的真实旅程实跑（种子自动筛选）：首战门进入美漫房间，
    /// 按 ×5 比例构建、进入（规则横幅/相机裁剪面）、清房并换到下一间不同房间。
    /// </summary>
    public sealed class ComicJourneyTests : SimulatedInputTestBase
    {
        private const string WorldId = "world.comic";

        private static readonly (string Plan, string Layout, Vector2 Base)[] Templates =
        {
            ("room.comic.ots.a", "comic.ots.combat.newsstand", new Vector2(30f, 28f)),
            ("room.comic.ots.b", "comic.ots.combat.rooftop", new Vector2(32f, 30f)),
            ("room.comic.fp.a", "comic.fp.combat.grandstreet", new Vector2(30f, 34f)),
            ("room.comic.fp.b", "comic.fp.combat.printworks", new Vector2(30f, 30f)),
            ("room.comic.td2d.a", "comic.td2d.combat.panels", new Vector2(30f, 18f)),
            ("room.comic.td2d.b", "comic.td2d.combat.halftone", new Vector2(32f, 20f)),
        };

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Newsstand_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.ots.a", "comic.ots.combat.newsstand", new Vector2(30f, 28f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Rooftop_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.ots.b", "comic.ots.combat.rooftop", new Vector2(32f, 30f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_GrandStreet_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.fp.a", "comic.fp.combat.grandstreet", new Vector2(30f, 34f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Printworks_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.fp.b", "comic.fp.combat.printworks", new Vector2(30f, 30f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Panels_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.td2d.a", "comic.td2d.combat.panels", new Vector2(30f, 18f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Halftone_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.comic.td2d.b", "comic.td2d.combat.halftone", new Vector2(32f, 20f));

        private IEnumerator JourneysThrough(string planId, string layoutId, Vector2 baseSize)
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, WorldId, "overShoulder", "firstPerson", "topDown2D");
            var seed = FindSeed(WorldId, planId);
            Assert.That(seed, Is.GreaterThan(0), "在 2000 个种子里应能筛到首战门通向 " + planId + " 的局");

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

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入首个战斗房");
            Assert.That(game.Run, Is.Not.Null, pilot.Diagnostic ?? "旅程未开局");
            Assert.That(game.Run.CurrentRoom.WorldId, Is.EqualTo(WorldId), "首战应落在美漫世界");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.EqualTo(layoutId), "首战房间应是 " + layoutId);
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(5f), "真实旅程进入的房间应按 ×5 放大");
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(baseSize.x * 5f).Within(0.1f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(baseSize.y * 5f).Within(0.1f));
            // 透视档（越肩/第一人称）远景裁剪面按 ×5 放大到 1500；正交俯视档保持自己的 500 裁剪面。
            var expectedFarClip = game.Room.ViewMode == ViewModeId.TopDown2D ? 500f : 1500f;
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(expectedFarClip).Within(0.5f), "放大房间的远景裁剪面应按档位换算");
            Assert.That(game.WorldRuleBanner(game.Run.CurrentRoom), Is.EqualTo(Bootstrap.Localizer.Get("world.comic.rule.name")), "进房横幅应是美漫规则名");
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
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(layoutId), "换房后应进入下一间不同的房间");
            Debug.Log($"[Shards][Comic][Journey] real-flow seed={seed} room={layoutId} scale=5 bounds={baseSize.x * 5f}x{baseSize.y * 5f} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} transition_game_seconds={Time.time - clearedAt:0.00} next={game.Room.TemplateId}");
        }

        /// <summary>按 JourneyPilot 的默认选门策略,找一个首战门通向指定房间计划的种子。</summary>
        private int FindSeed(string worldId, string planId)
        {
            var content = Bootstrap.Combat.Content;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("comic-scan", 100f));
            for (ulong seed = 1; seed <= 2000; seed++)
            {
                var run = RunState.Start(content, seed, Fresh());
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                var doors = run.Doors;
                if (doors == null || doors.Count == 0) continue;
                var pick = PickPilotDoor(doors);
                if (pick < 0 || pick >= doors.Count) continue;
                var door = doors[pick];
                if (door.Function == Shards.Core.Difficulty.RoomFunction.Combat && door.WorldId == worldId && door.TemplateId == planId) return (int)seed;
            }

            return -1;
        }

        private static int PickPilotDoor(IReadOnlyList<RoomPlan> doors)
        {
            var normal = 0;
            for (var i = 0; i < doors.Count; i++)
            {
                if (doors[i].Function != Shards.Core.Difficulty.RoomFunction.Combat) continue;
                normal = i;
                if (doors[i].Reward != RewardCategory.Heal) return i;
            }

            return normal;
        }
    }
}
