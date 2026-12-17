using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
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
    /// 面积 ×25 原型：只有果园按长宽 ×5 放大，其余模板不变；放大后的房间能通过数据校验、搭建与导航校验，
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
        public IEnumerator ScaledOrchard_LayoutGeometryAndValidation_ScaleOnlyThatTemplate()
        {
            var template = Bootstrap.RoomTemplates.Find(Orchard) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, "模板池里要有果园。");
            var scaled = template.Layout;
            Assert.That(scaled.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(scaled.Arena.Size, Is.EqualTo(new Vector2(180f, 140f)), "36×28 放大后应是 180×140。");
            Assert.That(scaled.Arena.WallHeight, Is.EqualTo(6f), "只放长宽，墙高不变。");
            Assert.That(scaled.PlayerSpawn.Position, Is.EqualTo(new Vector3(0f, 0f, -55f)));
            Assert.That(scaled.Doors.Count, Is.EqualTo(4));
            Assert.That(scaled.Doors.Single(door => door.Role == RoomDoorRole.Entry).Position, Is.EqualTo(new Vector2(0f, -70f)));
            Assert.That(scaled.EnemySpawns[7].Position, Is.EqualTo(new Vector3(-12.5f, 1f, 10f)), "水平坐标 ×5，高度保持 1。");
            Assert.That(scaled.Props.GrassPatches[0].Radius, Is.EqualTo(12.5f), "平面半径同步 ×5。");

            foreach (var item in Bootstrap.RoomTemplates.Templates)
            {
                var layout = ((LayoutRoomTemplate)item).Layout;
                var raw = RoomTestSupport.LoadLayout(item.Id);
                var scale = item.Id == Orchard ? Factor : Bootstrap.Tuning.Rooms.Scale.FactorFor(item.Id);
                if (scale > 1f)
                {
                    Assert.That(layout.ScaleFactor, Is.EqualTo(scale), item.Id + " 在放大白名单内时按同一比例缩放。");
                    Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * scale));
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count));
                    Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count));
                    continue;
                }

                Assert.That(layout.ScaleFactor, Is.EqualTo(1f), item.Id + " 不应被放大。");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size), item.Id + " 的场地尺寸应保持原样。");
                Assert.That(layout.PlayerSpawn.Position, Is.EqualTo(raw.PlayerSpawn.Position), item.Id);
                Assert.That(layout.Doors.Select(door => door.Position), Is.EqualTo(raw.Doors.Select(door => door.Position)), item.Id);
            }

            var issues = new List<Shards.Core.Data.ContentIssue>();
            RoomLayoutValidator.Validate(scaled, Bootstrap.Tuning.Rooms, issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            yield return null;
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
                      $"geometry_ms={room.Stats.GeometryMilliseconds:0.0} navmesh_ms={room.Stats.NavMeshMilliseconds:0.0}");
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
            Assert.That(views.TopDown2D.OrthographicSizeFor(Factor), Is.EqualTo(45f));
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

        [UnityTest, Timeout(180000)]
        public IEnumerator ScaledOrchard_RealJourney_FirstRoomEntersClearsAndTransitions()
        {
            // 按 JourneyPilot 的默认选门策略筛一个首个战斗门通向果园的种子（房间类别池增减后种子会漂移，不再写死 4）。
            var seed = FindOrchardSeed();
            Assert.That(seed, Is.GreaterThan(0), "在 400 个种子里应能筛到首个战斗门通向果园的局。");
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", seed.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null);
            for (var i = 0; i < 20000 && !pilot.Finished && (game.Run == null || !game.InControl || game.Run.RoomsReached < 1); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入首个战斗房");
            Assert.That(game.Run.CurrentRoom.TemplateId, Is.EqualTo("room.pastoral.shoulder.b"));
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.EqualTo(Orchard));
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(180f).Within(0.01f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(140f).Within(0.01f));
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(1500f).Within(0.5f));

            var enteredAt = Time.time;
            for (var i = 0; i < 60000 && !pilot.Finished && !(game.Run.RoomsReached == 1 && game.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "果园清房超时");
            Assert.That(game.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), pilot.Diagnostic ?? "清房状态未到达");
            var clearedAt = Time.time;
            for (var i = 0; i < 30000 && !pilot.Finished && !(game.Run.RoomsReached >= 2 && game.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "果园换房超时");
            Assert.That(game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房。");
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(Orchard));
            Debug.Log($"[Shards][RoomScale] real-flow orchard scale={Factor} clear_game_seconds={clearedAt - enteredAt:0.00} " +
                      $"transition_game_seconds={Time.time - clearedAt:0.00} next={game.Room.TemplateId}");
        }

        private int FindOrchardSeed()
        {
            var content = Bootstrap.Combat.Content;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("orchard-seed-scan", 100f));
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var run = RunState.Start(content, seed, Fresh());
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                var doors = run.Doors;
                if (doors == null || doors.Count == 0) continue;
                var pick = -1;
                for (var i = 0; i < doors.Count; i++)
                {
                    if (doors[i].Function != Shards.Core.Difficulty.RoomFunction.Combat) continue;
                    pick = i;
                    if (doors[i].Reward != RewardCategory.Heal) break;
                }

                if (pick < 0) continue;
                var door = doors[pick];
                if (door.WorldId == "world.pastoral" && door.TemplateId == "room.pastoral.shoulder.b") return (int)seed;
            }

            return -1;
        }

        private Room Build(IRoomTemplate template)
        {
            var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            _rooms.Add(room);
            return room;
        }
    }
}
