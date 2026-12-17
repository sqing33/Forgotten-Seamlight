using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 面积 ×25 缩放：全部房间模板（共享池与各世界专属池）都按长宽 ×5 放大；
    /// 放大后的房间能通过数据校验、搭建与导航校验，坡道坡度回到放大前，场地内按面积补掩体与中场落点簇，
    /// 进入时视野/裁剪/瞄准常量按同一比例放大。
    /// </summary>
    public sealed class RoomScalePrototypeTests : SimulatedInputTestBase
    {
        private const string Orchard = "pastoral.ots.combat.orchard";
        private const float Factor = 5f;
        private readonly List<Room> _rooms = new List<Room>();

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                room.Dispose();
            }

            _rooms.Clear();
        }

        [UnityTest]
        public IEnumerator ScaledRooms_LayoutGeometryAndValidation_ApplyFactorToEveryTemplate()
        {
            var template = Bootstrap.RoomTemplates.Find(Orchard) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, "模板池里要有果园。");
            var scaled = template.Layout;
            var rawOrchard = RoomTestSupport.LoadLayout(Orchard);
            Assert.That(scaled.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(scaled.Arena.Size, Is.EqualTo(new Vector2(180f, 140f)), "36×28 放大后应是 180×140。");
            Assert.That(scaled.Arena.WallHeight, Is.EqualTo(rawOrchard.Arena.WallHeight), "只放长宽，墙高不变。");
            Assert.That(scaled.PlayerSpawn.Position, Is.EqualTo(new Vector3(0f, 0f, -55f)));
            Assert.That(scaled.Doors.Count, Is.EqualTo(rawOrchard.Doors.Count));
            Assert.That(scaled.Doors.Single(door => door.Role == RoomDoorRole.Entry).Position, Is.EqualTo(new Vector2(0f, -70f)));
            Assert.That(scaled.EnemySpawns[7].Position, Is.EqualTo(new Vector3(-12.5f, 1f, 10f)), "水平坐标 ×5，高度保持 1。");
            Assert.That(scaled.Props.GrassPatches[0].Radius, Is.EqualTo(rawOrchard.Props.GrassPatches[0].Radius * Factor), "平面半径同步 ×5。");

            // 坡道坡度补偿：宽度 ×5、跑长与升高保持原值，坡度回到放大前；高端仍贴在放大后的平台边缘。
            for (var i = 0; i < rawOrchard.Ramps.Count; i++)
            {
                var rawRamp = rawOrchard.Ramps[i];
                var ramp = scaled.Ramps[i];
                var rawSlope = Mathf.Atan2(rawRamp.Rise, rawRamp.Size.y) * Mathf.Rad2Deg;
                Assert.That(ramp.SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), $"ramps[{i}] 坡度应补偿回放大前。");
                Assert.That(ramp.Size.y, Is.EqualTo(rawRamp.Size.y).Within(0.001f), "坡道跑长不随水平比例放大。");
                Assert.That(ramp.Size.x, Is.EqualTo(rawRamp.Size.x * Factor).Within(0.001f), "坡道宽度随水平比例放大。");
                Assert.That(ramp.Rise, Is.EqualTo(rawRamp.Rise).Within(0.001f));
            }

            // 掩体按面积补充、中场补落点簇。
            Assert.That(scaled.Cover.Count, Is.GreaterThan(rawOrchard.Cover.Count), "放大后应按面积补掩体，密度不降。");
            Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), "放大后中场应按面积生成若干簇。");
            foreach (var cluster in scaled.MidfieldClusters)
            {
                Assert.That(scaled.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True, $"中场簇 {cluster} 周围应有掩体");
            }
            Assert.That(scaled.EnemySpawns.Count, Is.GreaterThan(rawOrchard.EnemySpawns.Count), "放大后应补中场落点簇。");
            var player = new Vector2(scaled.PlayerSpawn.Position.x, scaled.PlayerSpawn.Position.z);
            Assert.That(scaled.EnemySpawns.Count(s => Vector2.Distance(new Vector2(s.Position.x, s.Position.z), player) <= Bootstrap.Tuning.Rooms.Rules.EnemySpawnMaxDistanceFromPlayer),
                Is.GreaterThanOrEqualTo(3), "玩家半场内要有足够的近场落点。");

            foreach (var item in Bootstrap.RoomTemplates.Templates)
            {
                var layout = ((LayoutRoomTemplate)item).Layout;
                var raw = RoomTestSupport.LoadLayout(item.Id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), item.Id + " 应被放大。");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), item.Id + " 的场地尺寸应 ×5。");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), item.Id + " 的墙高不变。");
                Assert.That(layout.PlayerSpawn.Position, Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)), item.Id);
                Assert.That(layout.Doors.Select(door => door.Position), Is.EqualTo(raw.Doors.Select(door => door.Position * Factor)), item.Id);
                if (layout.Function == RoomFunction.Combat)
                {
                    Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), item.Id + " 战斗房应按面积补掩体，数量不减少。");
                }
                else
                {
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), item.Id + " 非战斗房保持原模板掩体（只随房间缩放），不按面积增加。");
                    Assert.That(layout.MidfieldClusters.Count, Is.Zero, item.Id + " 非战斗房不应生成中场掩体簇。");
                }
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(layout.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), item.Id + $" ramps[{i}] 坡度应补偿回放大前。");
                }
                if (layout.Function != RoomFunction.Combat)
                {
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), item.Id + " 非战斗房保持原出现点数量。");
                }

                if (raw.EnemySpawns.Count > 0)
                {
                    if (layout.Function == RoomFunction.Combat)
                    {
                        Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), item.Id + " 的出现点数量不减少。");
                    }
                    for (var i = 0; i < raw.EnemySpawns.Count; i++)
                    {
                        var expected = raw.EnemySpawns[i].Position;
                        Assert.That(layout.EnemySpawns[i].Position, Is.EqualTo(new Vector3(expected.x * Factor, expected.y, expected.z * Factor)), item.Id + $" enemySpawns[{i}]");
                    }
                }

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
                Debug.Log($"[Shards][RoomScale][Layout] {item.Id} world={layout.World} arena={raw.Arena.Size.x:0}x{raw.Arena.Size.y:0}->{layout.Arena.Size.x:0}x{layout.Arena.Size.y:0} " +
                          $"cover={raw.Cover.Count}->{layout.Cover.Count} spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} clusters={layout.MidfieldClusters.Count}");
            }

            yield return null;
        }

        [Test]
        public void ScaleDensityHelpers_DoNotCapAreaCounts_AndScaleTextureTiling()
        {
            // 画风世界的装饰数量按面积密度换算，不设会吃掉放大后密度的固定上限（例如基础 17 个 → 17×25 = 425）。
            Assert.That(RoomScaleDensity.AreaCount(17, 5f), Is.EqualTo(425));
            Assert.That(RoomScaleDensity.AreaCount(17, 5f), Is.GreaterThan(240));
            Assert.That(RoomScaleDensity.PerimeterCount(14, 5f), Is.EqualTo(70));
            Assert.That(RoomScaleDensity.FromArea(1f / 550f, new Vector2(180f, 140f)), Is.EqualTo(46));
            Assert.That(RoomScaleDensity.TextureTiles(7f, 5f), Is.EqualTo(35f));
        }

        [Test]
        public void InkCoverRules_KeepCharacterScaleSplit_OnScaledCovers()
        {
            // 水墨两类掩体装饰（墙面纹样的方砚/印石分支与 RoomKit 的方柱浮雕分支）都按角色尺度阈值判断。
            // 缩放 ×5 后原方砚掩体仍归大方砚，按面积新加的中场小掩体仍归小掩体，与原尺寸口径一致。
            var streaming = Application.streamingAssetsPath;
            var source = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(streaming, "Crossing")), Bootstrap.Tuning.Rooms);
            var checkedTemplates = 0;
            foreach (var template in source.Templates.Where(t => t.World == "world.ink"))
            {
                var layout = ((LayoutRoomTemplate)template).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var raw = LoadRawTemplate(template.Id);
                Assert.That(raw, Is.Not.Null, template.Id);
                for (var i = 0; i < raw.Cover.Count; i++)
                {
                    var rawBig = InkSceneryRules.UsesInkwell(raw.Cover[i].Size.x, 1f);
                    var scaledBig = InkSceneryRules.UsesInkwell(layout.Cover[i].Size.x, Factor);
                    Assert.That(scaledBig, Is.EqualTo(rawBig),
                        template.Id + $" cover[{i}] 原宽 {raw.Cover[i].Size.x}，放大后宽 {layout.Cover[i].Size.x}，应走同一类掩体装饰。");
                }

                foreach (var added in layout.Cover.Skip(raw.Cover.Count))
                {
                    Assert.That(InkSceneryRules.UsesInkwell(added.Size.x, Factor), Is.False,
                        template.Id + $" 按面积补的中场小掩体（宽 {added.Size.x}）应走小掩体装饰分支。");
                }

                checkedTemplates++;
            }

            Assert.That(checkedTemplates, Is.GreaterThanOrEqualTo(5), "应覆盖水墨全部房间模板。");
            Assert.That(InkSceneryRules.UsesInkwell(3.2f * Factor, Factor), Is.False,
                "3.2 米宽的中场小掩体放大 ×5 后（16 米）仍应按角色尺度算小掩体，不能被旧的 4 米绝对阈值误判成方砚。");
            Assert.That(InkSceneryRules.UsesInkwell(4f * Factor, Factor), Is.True, "原 4 米以上方砚掩体放大后仍走方砚分支。");
        }

        [UnityTest]
        public IEnumerator ScaledRooms_OtherPools_BuildAndPassNavigationValidation()
        {
            var streaming = Application.streamingAssetsPath;
            var sources = new List<(string Name, IRoomTemplateSource Source)>
            {
                ("Crossing", LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(Path.Combine(streaming, "Crossing")), Bootstrap.Tuning.Rooms)),
                ("Clay", ClayLayouts.Source),
                ("Dunhuang", DunhuangLayouts.Source),
                ("StainedGlass", StainedGlassLayouts.Source),
            };

            foreach (var (name, source) in sources)
            {
                foreach (var template in source.Templates)
                {
                    var layout = ((LayoutRoomTemplate)template).Layout;
                    Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), name + "/" + template.Id + " 应被放大。");
                    var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                    try
                    {
                        var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                        Assert.That(navIssues, Is.Empty, name + "/" + template.Id + " 放大后导航校验:\n" + RoomTestSupport.Describe(navIssues));
                    }
                    finally
                    {
                        room.Dispose();
                    }

                    yield return null;
                }
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ScaledRooms_SharedPool_BuildAndPassNavigationValidation_ForEveryTemplate()
        {
            // 共享池全部模板在 ×5 下逐个真实搭建并跑导航校验：不只验证数据字段，也不只抽样果园。
            var templates = Bootstrap.RoomTemplates.Templates.ToList();
            Assert.That(templates.Count, Is.EqualTo(RoomTemplateCatalogTests.ExpectedIds.Length), "共享池模板数应与房间清单一致，逐个纳入导航断言。");
            var checkedTemplates = 0;
            foreach (var template in templates)
            {
                var layout = ((LayoutRoomTemplate)template).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id + " 应先应用 ×5 缩放。");
                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                    var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(navIssues, Is.Empty,
                        template.Id + " 放大后导航校验:\n" + RoomTestSupport.Describe(navIssues));
                    checkedTemplates++;
                    Debug.Log($"[Shards][RoomScale][Nav] template={template.Id} world={layout.World} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} issues=0 " +
                              $"total_ms={room.Stats.TotalMilliseconds:0.0}");
                }
                finally
                {
                    room.Dispose();
                }

                yield return null;
            }

            Assert.That(checkedTemplates, Is.EqualTo(templates.Count), "共享池全部模板都应完成构建与导航校验。");
        }

        [UnityTest]
        public IEnumerator ScaledOrchard_BuildsAndPassesNavigationValidation_WithScaledGeometry()
        {
            var template = Bootstrap.RoomTemplates.Find(Orchard);
            var room = Build(template);
            yield return null;

            Assert.That(room.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(room.Bounds.size, Is.EqualTo(new Vector3(180f, 6f, 140f)));
            var platform = room.Root.Find($"{RoomBuilder.PlatformsName}/{RoomBuilder.PlatformsName} 0");
            Assert.That(platform, Is.Not.Null);
            Assert.That(platform.localScale, Is.EqualTo(new Vector3(50f, 1f, 30f)), "平台底面 10×6 放大到 50×30，高度仍为 1。");
            Assert.That(platform.localPosition, Is.EqualTo(new Vector3(0f, 0.5f, 15f)));

            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Assert.That(room.Stats.TotalMilliseconds, Is.LessThan(3000.0 * 0.1), "放大后的房间搭建加烘焙仍应远低于 3 秒换房时限。");
            Debug.Log($"[Shards][RoomScale] template={Orchard} scale={Factor} bounds={room.Bounds.size} " +
                      $"objects={room.Stats.ObjectCount} total_ms={room.Stats.TotalMilliseconds:0.0} " +
                      $"geometry_ms={room.Stats.GeometryMilliseconds:0.0} navmesh_ms={room.Stats.NavMeshMilliseconds:0.0} " +
                      $"covers={((LayoutRoomTemplate)template).Layout.Cover.Count} spawns={room.EnemySpawns.Count}");
        }

        [UnityTest]
        public IEnumerator ScaledRoom_AppliesSameFactorToViewClipAimConstants_AndUnscaledKeepsBase()
        {
            var views = Bootstrap.Tuning.Views;
            Assert.That(views.TopDown2D.OrthographicSize, Is.EqualTo(9f));
            Assert.That(views.TopDown2D.CameraHeight, Is.EqualTo(30f));
            Assert.That(views.TopDown2D.FarClip, Is.EqualTo(100f));
            Assert.That(views.OverShoulder.FarClip, Is.EqualTo(300f));
            Assert.That(views.FirstPerson.FarClip, Is.EqualTo(300f));
            Assert.That(views.Aim.MaxDistance, Is.EqualTo(100f));

            Assert.That(views.TopDown2D.OrthographicSizeFor(1f), Is.EqualTo(9f));
            // 俯视正交范围不随房间比例拉远：保持基线 9（棋盘 32×18 米一屏），角色尺度的子弹/箭纹/预警像素大小不缩水。
            Assert.That(views.TopDown2D.OrthographicSizeFor(Factor), Is.EqualTo(9f));
            Assert.That(views.TopDown2D.CameraHeightFor(Factor), Is.EqualTo(150f));
            Assert.That(views.TopDown2D.FarClipFor(Factor), Is.EqualTo(500f));
            Assert.That(views.OverShoulder.FarClipFor(Factor), Is.EqualTo(1500f));
            Assert.That(views.FirstPerson.FarClipFor(Factor), Is.EqualTo(1500f));
            Assert.That(views.Aim.MaxDistanceFor(Factor), Is.EqualTo(500f));

            var room = Build(Bootstrap.RoomTemplates.Find(Orchard));
            GameInput.SetMode(InputMode.Gameplay);
            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = Bootstrap.Tuning.Player,
                Input = GameInput,
                Displacement = Bootstrap.Displacement,
                Combat = Bootstrap.Combat,
                Interactions = Bootstrap.Interactions,
                View = Bootstrap.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            var context = room.CreateViewContext(player);
            Assert.That(context.RoomScale, Is.EqualTo(Factor));
            Bootstrap.Views.Enter(room.ViewMode, context);
            yield return WaitFrames(5);
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(1500f).Within(0.1f), "越肩镜头在放大房间里的远景裁剪面按 ×5 放大。");
            Assert.That(Bootstrap.MainCamera.orthographic, Is.False);

            // 未放大房间仍拿基准值。
            var arena = new ViewModeContext { Subject = player, RoomBounds = new Bounds(Vector3.zero, new Vector3(30f, 4f, 30f)), RoomScale = 1f };
            Bootstrap.Views.Enter(ViewModeId.OverTheShoulder, arena);
            yield return WaitFrames(3);
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(300f).Within(0.1f));
            Bootstrap.Views.Exit();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ScaledRoom_RealJourney_FirstCombatEntersClearsAndTransitions()
        {
            // WP-02 起默认首层只含田园；本用例要实跑两个不同世界的放大房间，临时给首层补剪纸（越肩）类别，退出即还原。
            using var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, "world.papercut", "overShoulder");
            // 不依赖类别池数量或某个种子固定选中的首房模板：类别池扩容后仍然成立；按实际路线清房并换房，
            // 至少实跑两个不同世界的放大房间，记录每个房间的构建、进入、清房与换房耗时。
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "4", "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null);
            var worlds = new HashSet<string>();
            RoomPlan activePlan = null;
            RoomPlan lastCleared = null;
            var pendingTransition = false;
            var clearedRoomsReached = 0;
            var transitions = 0;
            var enteredAt = 0f;
            var clearedAt = 0f;
            for (var i = 0; i < 240000 && !pilot.Finished && (worlds.Count < 2 || pendingTransition); i++)
            {
                yield return null;
                UiInputPump.Pump();
                if (game.Run == null)
                {
                    continue;
                }

                if (pendingTransition && game.InControl && game.Run.RoomsReached > clearedRoomsReached)
                {
                    Debug.Log($"[Shards][RoomScale][RealRun] transition_seconds={Time.time - clearedAt:0.00} rooms={game.Run.RoomsReached} " +
                              $"to={game.Run.CurrentRoom?.TemplateId} world={game.Run.CurrentRoom?.WorldId}");
                    transitions++;
                    pendingTransition = false;
                }

                if (!game.InControl)
                {
                    continue;
                }

                var plan = game.Run.CurrentRoom;
                if (plan == null || plan == lastCleared)
                {
                    continue;
                }

                if (plan.HasEnemies && plan != activePlan)
                {
                    activePlan = plan;
                    var room = game.Room;
                    Assert.That(room, Is.Not.Null);
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), room.TemplateId + " 应处于 ×5 缩放房间。");
                    var raw = LoadRawTemplate(room.TemplateId);
                    Assert.That(raw, Is.Not.Null, "找不到模板 " + room.TemplateId + " 的原始布局。");
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f));
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f));
                    Assert.That(plan.Encounter, Is.Not.Null);
                    if (plan.Function == Shards.Core.Difficulty.RoomFunction.Boss)
                    {
                        Assert.That(plan.Encounter.EnemyCount, Is.EqualTo(1), "放大后 Boss 房应只有 1 个首领。");
                    }
                    else
                    {
                        Assert.That(plan.Encounter.EnemyCount, Is.InRange(24, 32), "放大后每房敌人应为 24–32 只。");
                    }
                    enteredAt = Time.time;
                    Debug.Log($"[Shards][RoomScale][RealRun] enter world={plan.WorldId} template={room.TemplateId} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                              $"build_ms={room.Stats.TotalMilliseconds:0.0} enemies={plan.Encounter.EnemyCount} waves={plan.Encounter.Waves.Count}");
                }

                if (activePlan != null && plan == activePlan && game.Run.Phase == RunPhase.RoomCleared)
                {
                    clearedAt = Time.time;
                    worlds.Add(plan.WorldId);
                    Debug.Log($"[Shards][RoomScale][RealRun] cleared world={plan.WorldId} template={game.Room?.TemplateId} clear_seconds={clearedAt - enteredAt:0.00} roomsCleared={game.Run.RoomsCleared}");
                    lastCleared = activePlan;
                    activePlan = null;
                    clearedRoomsReached = game.Run.RoomsReached;
                    pendingTransition = true;
                }
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "真实旅程在跑完两个世界前结束");
            Assert.That(worlds.Count, Is.GreaterThanOrEqualTo(2), "应实跑至少两个不同世界的放大房间");
            Assert.That(transitions, Is.GreaterThanOrEqualTo(2), "两个世界房间清房后都应完成换房");
        }

        private static RoomLayout LoadRawTemplate(string templateId)
        {
            foreach (var directory in new[] { "Data", "Crossing", "Clay", "Dunhuang", "StainedGlass" })
            {
                var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, directory));
                var file = RoomLayoutFiles.FileOf(templateId);
                if (!source.Exists(file))
                {
                    continue;
                }

                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(templateId, source.ReadText(file), issues);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
                return layout;
            }

            return null;
        }

        private Room Build(IRoomTemplate template)
        {
            var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            _rooms.Add(room);
            return room;
        }
    }
}
