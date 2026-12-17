using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Shards.Tests.PorcelainLayoutTests;

namespace Shards.Tests
{
    /// <summary>
    /// 青花瓷世界的实跑验证:×5 放大后的构建/校验/进入、布景按面积/周长生成与地面贴图密度、
    /// 规则横幅与暂停页文案、以及在真实旅程回放里清房并换到下一间房。
    /// </summary>
    public sealed class PorcelainWorldTests : GameplayTestBase
    {
        private readonly List<Room> _rooms = new List<Room>();

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                if (room != null) room.Dispose();
            }
            _rooms.Clear();
        }

        private Room Build(string id, float originX)
        {
            var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, id + " 应在共享模板池中");
            var room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            _rooms.Add(room);
            return room;
        }

        [UnityTest]
        public IEnumerator ScaledPorcelainTemplates_BuildValidateAndEnter_AtFactorFive()
        {
            var origin = 400f;
            foreach (var id in TemplateIds)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id + " 应在共享模板池中");
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应按白名单放大到 ×5");
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * 5f), id + " 长宽各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), "只放长宽,墙高不变");

                var room = Build(id, origin);
                origin += 500f;
                Assert.That(room.ScaleFactor, Is.EqualTo(5f), id);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, id + " 房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));

                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                using (var world = new PorcelainWorld(Bootstrap, room))
                {
                    Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                    yield return WaitUntilGrounded();
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder), id + " 应能进入越肩视角");
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                }
                Debug.Log($"[Shards][Porcelain] template={id} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                          $"objects={room.Stats.ObjectCount} total_ms={room.Stats.TotalMilliseconds:0.0} " +
                          $"geometry_ms={room.Stats.GeometryMilliseconds:0.0} navmesh_ms={room.Stats.NavMeshMilliseconds:0.0} issues=0");
            }
        }

        [UnityTest]
        public IEnumerator Scenery_GrowsWithAreaAndPerimeter_AndGroundTilingKeepsDensity()
        {
            const string id = "porcelain.ots.combat.kiln-court";
            var scaled = Build(id, 600f);
            var raw = RoomBuilder.Build(RoomTestSupport.LoadLayout(id), new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 900f,
            });
            _rooms.Add(raw);
            using (var worldX5 = new PorcelainWorld(Bootstrap, scaled))
            using (var worldX1 = new PorcelainWorld(Bootstrap, raw))
            {
                Assert.That(worldX1.DecorationQuads, Is.GreaterThan(0), "×1 房间也应有布景装饰");
                Assert.That(worldX5.DecorationQuads, Is.GreaterThan(worldX1.DecorationQuads * 3),
                    $"布景按面积/周长生成:×5 房间 {worldX5.DecorationQuads} 个四边形应显著多于 ×1 的 {worldX1.DecorationQuads} 个");

                foreach (var pair in new[] { (Room: scaled, Scale: 5f), (Room: raw, Scale: 1f) })
                {
                    var groundNode = pair.Room.Root.Find(RoomBuilder.GroundName);
                    Assert.That(groundNode, Is.Not.Null);
                    var material = groundNode.GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(material.HasProperty("_BaseMap"), Is.True, "地面应使用带釉面贴图的材质");
                    var expectedX = pair.Room.Bounds.size.x / PorcelainWorld.GroundTileMeters;
                    var expectedZ = pair.Room.Bounds.size.z / PorcelainWorld.GroundTileMeters;
                    Assert.That(material.mainTextureScale.x, Is.EqualTo(expectedX).Within(0.01f), $"×{pair.Scale} 地面横向平铺次数应随边长增长");
                    Assert.That(material.mainTextureScale.y, Is.EqualTo(expectedZ).Within(0.01f), $"×{pair.Scale} 地面纵向平铺次数应随边长增长");
                    Assert.That(pair.Room.Bounds.size.x / material.mainTextureScale.x, Is.EqualTo(PorcelainWorld.GroundTileMeters).Within(0.01f),
                        "每块地面贴图覆盖的世界尺寸固定,放大后不变粗");
                }
                var expectedX5 = Mathf.Max(2, Mathf.RoundToInt(scaled.Bounds.size.x * scaled.Bounds.size.z / 900f));
                var expectedX1 = Mathf.Max(2, Mathf.RoundToInt(raw.Bounds.size.x * raw.Bounds.size.z / 900f));
                Assert.That(worldX5.MedallionTarget, Is.EqualTo(expectedX5), "×5 地面团花目标按面积计算,不设数量上限");
                Assert.That(worldX5.MedallionTarget, Is.GreaterThan(24), "×5 团花目标不应被旧上限 24 截断");
                Assert.That(worldX1.MedallionTarget, Is.EqualTo(expectedX1), "×1 地面团花保底 2 朵");
                Assert.That(worldX5.MedallionCount, Is.GreaterThan(worldX1.MedallionCount * 4),
                    $"地面团花按面积增长:×1 落下 {worldX1.MedallionCount} 朵,×5 应显著更多,实际 {worldX5.MedallionCount} 朵");
                Assert.That(worldX1.PropCount, Is.GreaterThanOrEqualTo(3), "×1 房间也应有按面积生成的中场布景");
                Assert.That(worldX5.PropCount, Is.GreaterThan(worldX1.PropCount * 4),
                    $"中场布景按面积增长:×1 {worldX1.PropCount} 件,×5 应显著更多,实际 {worldX5.PropCount} 件");
                Assert.That(worldX5.PropQuads, Is.GreaterThan(worldX1.PropQuads * 4), "×5 布景几何量随面积增长");
                Debug.Log($"[Shards][Porcelain] decor_quads x1={worldX1.DecorationQuads} x5={worldX5.DecorationQuads} " +
                          $"medallions x1={worldX1.MedallionCount}/{worldX1.MedallionTarget} x5={worldX5.MedallionCount}/{worldX5.MedallionTarget} " +
                          $"props x1={worldX1.PropCount} x5={worldX5.PropCount} prop_quads x1={worldX1.PropQuads} x5={worldX5.PropQuads} " +
                          $"ground_tiling x5={scaled.Bounds.size.x / PorcelainWorld.GroundTileMeters:0.##}x{scaled.Bounds.size.z / PorcelainWorld.GroundTileMeters:0.##}");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RuleBanner_Porcelain_UsesWorldIdRuleName()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            Assert.That(loc.HasKey("world.porcelain.rule.name"), Is.True);
            var banner = journey.WorldRuleBanner(PlanForWorld("world.porcelain", 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.porcelain.rule.name")),
                "青花瓷不在特殊表里,应按 WorldId + .rule.name 取值");
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "不应退回田园旧横幅");
            Assert.That(banner, Does.Not.Contain("⟦"), "不应出现缺键占位符");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pause_And_Rules_WithPorcelainWorld_ShowNameAndRuleDesc()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null);
            var loc = Bootstrap.Localizer;
            Assert.That(loc.HasKey("world.porcelain.name"), Is.True);
            Assert.That(loc.HasKey("world.porcelain.rule.desc"), Is.True);
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            var run = journey.Run;
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var originalRoom = run.CurrentRoom;
            currentRoomField.SetValue(run, PlanForWorld("world.porcelain", originalRoom));
            try
            {
                Assert.That(journey.Run.CurrentRoom.WorldId, Is.EqualTo("world.porcelain"));
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "青花瓷世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.porcelain.name")), "暂停页应显示青花瓷");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.porcelain.rule.name")), "暂停页应显示青花瓷规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.porcelain.rule.desc")));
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
                Assert.That(rules, Is.Not.Null, "青花瓷世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.porcelain.name")), "规则页应显示青花瓷");
                Assert.That(text, Does.Contain(loc.Get("world.porcelain.rule.name")), "规则页应显示规则名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.porcelain.rule.desc")), "规则页应显示规则说明");
                Assert.That(text, Does.Not.Contain(Bootstrap.Ui.Text.Format("journey.rules.tip")), "journey.rules.tip 只在田园追加");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }
            yield return null;
        }

        /// <summary>
        /// 找一扇首门就通往青花瓷指定布局的种子:起始房只有一扇门,JourneyPilot 没有选择余地。
        /// RoomPlan.TemplateId 是房间目录 id(room.porcelain.ots.a/b/c),布局 id 靠 PlanLayouts.Bindings() 对应。
        /// </summary>
        private ulong FindSeedWithPorcelainFirstDoor(string layoutTemplateId)
        {
            var catalogId = PlanLayouts.Bindings().First(pair => pair.Value == layoutTemplateId).Key;
            var context = Bootstrap.Combat.Context;
            var content = context.Content;
            for (ulong seed = 1; seed <= 600; seed++)
            {
                var build = new PlayerBuild(context, context.CreatePlayer("porcelain-probe-" + seed, 100f));
                var run = RunState.Start(content, seed, build);
                // 起始房没有敌人,RunState.Start 进门时已开门并进入 RoomCleared。
                if (run.Doors.Count == 0) continue;
                var door = run.Doors[0];
                if (door.WorldId == "world.porcelain" && door.TemplateId == catalogId) return seed;
            }
            return 0UL;
        }

        private IEnumerator RunPorcelainClearAndTransition(string templateId)
        {
            // GameplayTestBase 会在原点搭一块 30×30 的测试夹具(围墙 ±15.5、平台与高块),
            // 真实旅程房间也以原点为中心,不撤掉会在房间里撞上夹具墙。本用例不依赖夹具,先销毁它。
            if (Arena != null && Arena.Root != null)
            {
                UnityEngine.Object.Destroy(Arena.Root.gameObject);
                yield return null;
            }

            var seed = FindSeedWithPorcelainFirstDoor(templateId);
            Assert.That(seed, Is.GreaterThan(0UL), "应能在前 600 个种子里找到首门通往 " + templateId + " 的种子");
            Bootstrap.ConfigureReplay(new[]
            {
                "-shardsSeed", seed.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused",
                "-shardsFixedStep", "-shardsGod",
            });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null, "ConfigureReplay 应挂上 JourneyPilot");
            var game = Bootstrap.Journey;
            Assert.That(game, Is.Not.Null);

            // GameplayTestBase 会把输入切到 Gameplay,主菜单页随之收起;这里走生产开局入口,种子取自 ConfigureReplay。
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(game, new object[] { false });

            // 1) 进入青花瓷房间:真实建房 + 进入 + 出怪
            for (var i = 0; i < 60000 && !pilot.Finished; i++)
            {
                if (game.Run != null && game.Run.CurrentRoom != null
                    && game.Run.CurrentRoom.WorldId == "world.porcelain" && game.InControl
                    && game.Room != null && game.Room.TemplateId == templateId
                    && Bootstrap.Enemies.AliveCount > 0) break;
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(game.Run, Is.Not.Null, pilot.Diagnostic ?? "未开局");
            Assert.That(game.Run.CurrentRoom.WorldId, Is.EqualTo("world.porcelain"), pilot.Diagnostic ?? game.Run.CurrentRoom.ToString());
            Assert.That(game.Room, Is.Not.Null, "青花瓷战斗房应已构建完成");
            Assert.That(game.Room.TemplateId, Is.EqualTo(templateId), "进入的应是目标青花瓷布局");
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(5f), "进入的房间应是 ×5 放大后的房间");
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.RoomWaves), "进房后应进入出怪阶段");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.GreaterThan(0), "青花瓷战斗房应刷出敌人");
            Debug.Log($"[Shards][Porcelain] seed={seed} enter room={game.Run.CurrentRoom} layout={game.Room.TemplateId} " +
                      $"scale={game.Room.ScaleFactor} bounds={game.Room.Bounds.size} alive={Bootstrap.Enemies.AliveCount}");

            // 2) 清房
            var beforeClear = game.Run.RoomsCleared;
            for (var i = 0; i < 300000 && !pilot.Finished; i++)
            {
                if (game.Run.RoomsCleared > beforeClear) break;
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(game.Run.RoomsCleared, Is.GreaterThan(beforeClear), pilot.Diagnostic ?? "青花瓷房间应被清空");
            Debug.Log($"[Shards][Porcelain] cleared template={templateId} roomsCleared={game.Run.RoomsCleared} kills={game.Run.Kills}");

            // 3) 换到下一间房
            var reachedBefore = game.Run.RoomsReached;
            for (var i = 0; i < 300000 && !pilot.Finished; i++)
            {
                if (game.Run.RoomsReached > reachedBefore && game.InControl) break;
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(game.Run.RoomsReached, Is.GreaterThan(reachedBefore), pilot.Diagnostic ?? "清房领奖后应换到下一间房");
            Assert.That(game.Room, Is.Not.Null);
            Debug.Log($"[Shards][Porcelain] transition ok reached={game.Run.RoomsReached} next={game.Run.CurrentRoom} layout={game.Room.TemplateId} scale={game.Room.ScaleFactor}");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator KilnCourt_ClearsAndTransitions_AtFactorFive()
        {
            yield return RunPorcelainClearAndTransition("porcelain.ots.combat.kiln-court");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator DryingYard_ClearsAndTransitions_AtFactorFive()
        {
            yield return RunPorcelainClearAndTransition("porcelain.ots.combat.drying-yard");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator GalleryCorridor_ClearsAndTransitions_AtFactorFive()
        {
            yield return RunPorcelainClearAndTransition("porcelain.ots.combat.gallery-corridor");
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "porcelain.ots.combat.kiln-court", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        // RoomPlan 构造器在核心程序集里是 internal(测试程序集无 InternalsVisibleTo),用反射按公开属性组一份真实计划。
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
