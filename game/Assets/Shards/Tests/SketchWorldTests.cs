using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 铅笔素描世界的实跑验证:×5 放大后三张战斗房能搭建、通过导航校验并进入;布景与掩体簇按面积/周长生成,
    /// 放大后不空旷;地面纸纹与排线按米平铺,不随放大改变;规则"石墨显影"命中留痕、淡出与离房清理;
    /// 规则横幅与暂停页文案正确、无缺键回退。
    /// </summary>
    public sealed class SketchWorldTests : GameplayTestBase
    {
        private const string WorldId = "world.sketch";
        private readonly List<Room> _rooms = new List<Room>();

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                if (room != null && !room.IsDisposed) room.Dispose();
            }

            _rooms.Clear();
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

        [UnityTest]
        public IEnumerator ScaledTemplates_BuildEnterAndPassNavigationValidation_WithAreaBasedScenery()
        {
            SpawnPlayer();
            var originX = 300f;
            var clusterCounts = new List<int>();
            foreach (var id in SketchLayoutTests.LayoutIds)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, "模板池里要有 " + id);
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(SketchLayoutTests.Factor), id + " 应已按 ×5 放大");
                var raw = RoomTestSupport.LoadLayout(id);

                // 核心层口径:×5 战斗房已按面积补掩体、中场簇与最多 8 个中场落点,门位不变。
                Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 核心层应按面积补掩体");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), id + " 核心层应生成中场簇");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), id + " 核心层应补中场落点");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 战斗房最多补 8 个中场落点");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 门数不变");

                var room = Build(layout, originX);
                using (var world = new SketchWorld(Bootstrap, room, Player, layout))
                {
                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, $"{id}(×5 搭好+布景): " + RoomTestSupport.Describe(issues));

                    // 布景数量走无上限的 RoomScaleDensity,并复用核心层中场簇做素描点缀。
                    var width = layout.Arena.Size.x;
                    var depth = layout.Arena.Size.y;
                    var scale = layout.ScaleFactor;
                    Assert.That(world.CoverClusterCount, Is.EqualTo(SketchWorld.ExpectedCoverClusters(width, depth, scale)),
                        id + " 掩体簇数应等于 RoomScaleDensity 按面积+周长算出的值,×5 不应被上限截断");
                    Assert.That(world.MidfieldClusterCount, Is.EqualTo(layout.MidfieldClusters.Count),
                        id + " 应复用核心层全部中场簇");
                    Assert.That(world.MidfieldDressingCount, Is.GreaterThanOrEqualTo(world.MidfieldClusterCount),
                        id + " 每处核心层中场簇都应摆上素描点缀");
                    Assert.That(world.ScribbleCount, Is.EqualTo(SketchWorld.ExpectedScribbles(width, depth)),
                        id + " 地面涂鸦数应等于 RoomScaleDensity 按面积算出的值,×5 不应被上限截断");
                    Assert.That(world.GroundDecalCount, Is.GreaterThanOrEqualTo(world.ScribbleCount + world.MidfieldClusterCount),
                        id + " 地面贴花应含随机涂鸦、模板点缀与中场簇记号");
                    Assert.That(world.DecorationCount, Is.EqualTo(SketchWorld.ExpectedDecorations(width, depth)),
                        id + " 点缀物数应等于 RoomScaleDensity 按面积算出的值,×5 不应被上限截断");
                    Assert.That(world.HatchedBoxCount, Is.GreaterThanOrEqualTo(layout.Cover.Count),
                        id + " 核心层补的掩体也都应铺上排线阴影片");
                    var nearestCover = world.NearestCoverDistance(room.PlayerSpawn);
                    var coversIn40 = world.CoverClustersWithin(room.PlayerSpawn, 40f);
                    var nearestScenery = world.NearestSceneryDistance(room.PlayerSpawn);
                    var sceneryIn40 = world.SceneryWithin(room.PlayerSpawn, 40f);
                    Debug.Log($"[Shards][Sketch] scenery template={id} scale={scale} covers={layout.Cover.Count} spawns={layout.EnemySpawns.Count} " +
                              $"midfield={world.MidfieldClusterCount} midfield_dress={world.MidfieldDressingCount} " +
                              $"clusters={world.CoverClusterCount} scribbles={world.ScribbleCount} decals={world.GroundDecalCount} " +
                              $"decor={world.DecorationCount} hatched={world.HatchedBoxCount} " +
                              $"nearest_cover={nearestCover:0.0}m cover_within_40m={coversIn40} " +
                              $"nearest_scenery={nearestScenery:0.0}m scenery_within_40m={sceneryIn40}");
                    Assert.That(nearestCover, Is.LessThanOrEqualTo(25f), id + " 玩家出生点周围 25 米内应有掩体簇");
                    Assert.That(coversIn40, Is.GreaterThanOrEqualTo(5), id + " 玩家周围 40 米内应有足够掩体簇");
                    Assert.That(nearestScenery, Is.LessThanOrEqualTo(10f), id + " 玩家出生点周围应有布景");
                    Assert.That(sceneryIn40, Is.GreaterThanOrEqualTo(20), id + " 玩家周围 40 米内应有足够布景");
                    clusterCounts.Add(world.CoverClusterCount);

                    // 地面换成素描纸材质,纸纹按米平铺(周期不随放大变化)
                    var ground = room.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>();
                    Assert.That(ground.sharedMaterial.name, Does.StartWith("Sketch Ground"), id);
                    Assert.That(ground.sharedMaterial.GetFloat("_HatchMeters"), Is.EqualTo(0.95f).Within(0.001f), id + " 地面排线周期按米固定");
                    var wallMat = room.Root.Find(RoomBuilder.PerimeterName).GetComponentInChildren<MeshRenderer>().sharedMaterial;
                    Assert.That(wallMat.name, Does.StartWith("Sketch Wall"), id);
                    Assert.That(wallMat.GetFloat("_HatchMeters"), Is.EqualTo(0.34f).Within(0.001f), id);
                    Assert.That(Bootstrap.MainCamera.backgroundColor, Is.EqualTo(SketchWorld.PaperBackdrop), id + " 相机底色应为素描纸");

                    // 进入:角色站到出生点并等落地
                    Player.Teleport(room.PlayerSpawn);
                    Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                    yield return WaitUntilGrounded();
                    Assert.That(ViewModeCatalog.Get(Views.Current.Id).Id, Is.EqualTo(ViewModeId.OverTheShoulder));
                }

                room.Dispose();
                originX += 250f;
                yield return null;
            }

            Assert.That(clusterCounts.Distinct().Count(), Is.GreaterThanOrEqualTo(2), "三张图面积不同,掩体簇数量应随面积变化");
        }

        [UnityTest]
        public IEnumerator UnscaledTemplates_HaveFewerProps_ButSamePaperTiling_AndWorldLeavesNoState()
        {
            SpawnPlayer();
            var originX = 1400f;
            foreach (var id in SketchLayoutTests.LayoutIds)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(raw.ScaleFactor, Is.EqualTo(1f), id);
                var room = Build(raw, originX);
                var bus = Bootstrap.Combat.Bus;
                var background = Bootstrap.MainCamera.backgroundColor;
                var world = new SketchWorld(Bootstrap, room, Player, raw);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, $"{id}(未放大): " + RoomTestSupport.Describe(issues));
                Assert.That(raw.MidfieldClusters.Count, Is.Zero, id + " 未放大房没有核心层中场簇");
                Assert.That(world.MidfieldClusterCount, Is.Zero, id + " 未放大房没有中场簇点缀");
                Assert.That(world.MidfieldDressingCount, Is.Zero, id + " 未放大房没有中场簇点缀物");
                Assert.That(world.CoverClusterCount, Is.EqualTo(SketchWorld.ExpectedCoverClusters(raw.Arena.Size.x, raw.Arena.Size.y, raw.ScaleFactor)),
                    id + " 未放大房掩体簇也应等于 RoomScaleDensity 按面积+周长算出的值");
                Assert.That(world.ScribbleCount, Is.EqualTo(SketchWorld.ExpectedScribbles(raw.Arena.Size.x, raw.Arena.Size.y)),
                    id + " 未放大房涂鸦数也应等于 RoomScaleDensity 按面积算出的值");
                Assert.That(world.DecorationCount, Is.EqualTo(SketchWorld.ExpectedDecorations(raw.Arena.Size.x, raw.Arena.Size.y)),
                    id + " 未放大房点缀物数也应等于 RoomScaleDensity 按面积算出的值");
                Assert.That(world.CoverClusterCount, Is.GreaterThanOrEqualTo(4), id + " 未放大房也应有掩体簇");
                Assert.That(world.CoverClusterCount, Is.LessThan(12), id + " 未放大房面积小,掩体簇应明显少于 ×5 房");
                var ground = room.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>();
                Assert.That(ground.sharedMaterial.GetFloat("_HatchMeters"), Is.EqualTo(0.95f).Within(0.001f), id + " 纸纹按米平铺,与放大无关");

                world.Dispose();
                yield return null;
                Assert.That(room.PropRoot.Find(SketchWorld.SceneryRootName), Is.Null, "离房不残留布景");
                Assert.That(Bootstrap.MainCamera.backgroundColor, Is.EqualTo(background), "离房还原相机底色");
                room.Dispose();
                originX += 150f;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator GraphiteSmudges_AppearOnRealHits_FadeOut_AndLeaveNoState()
        {
            SpawnPlayer();
            var layout = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(SketchLayoutTests.LayoutIds[0])).Layout;
            var room = Build(layout, 1800f);
            var bus = Bootstrap.Combat.Bus;
            var subscribers = bus.SubscriberCount<AfterHitEvent>();
            var world = new SketchWorld(Bootstrap, room, Player, layout);
            Bootstrap.Enemies.BindRoom(room);
            Assert.That(bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(subscribers + 1), "规则应订阅命中事件");
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();

            var actor = Bootstrap.Enemies.Spawn("enemy.chaser", room.EnemySpawns[0].Position);
            yield return null;
            Assert.That(actor, Is.Not.Null, "共享敌人池里的基础敌人应能出生");
            Assert.That(world.SmudgeCount, Is.Zero, "还没命中时纸上没有擦痕");

            HitActor(actor, 5f);
            Assert.That(world.SmudgeCount, Is.EqualTo(1), "命中掉血应留下一道炭笔擦痕");
            HitActor(actor, 5f);
            Assert.That(world.SmudgeCount, Is.EqualTo(2), "每次命中各留一道");

            world.Tick(SketchWorld.SmudgeLifetime + 0.5f);
            Assert.That(world.SmudgeCount, Is.Zero, "擦痕超过寿命后淡出擦去");

            world.Dispose();
            yield return null;
            Assert.That(bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(subscribers), "离房退订事件");
            Assert.That(room.PropRoot.Find(SketchWorld.TraceRootName), Is.Null, "离房不残留擦痕");
            Assert.That(room.PropRoot.Find(SketchWorld.SceneryRootName), Is.Null, "离房不残留布景");
            room.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator BannerAndPausePage_ShowSketchRuleText_WithoutMissingKey()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var loc = Bootstrap.Localizer;
            var banner = journey.WorldRuleBanner(PlanForWorld(WorldId, 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.sketch.rule.name")), "新增世界按 WorldId+.rule.name 取值");
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "素描档不应落回田园旧横幅");
            Assert.That(banner, Does.Not.Contain("⟦"), "不应显示缺键占位");
            Assert.That(banner, Is.EqualTo("石墨显影"));

            // 真实开局,再把当前房间换成素描世界的计划,走生产暂停页与规则页
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            var run = journey.Run;
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var original = run.CurrentRoom;
            currentRoomField.SetValue(run, PlanForWorld(WorldId, original));
            try
            {
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "素描世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.sketch.name")), "暂停页应显示铅笔素描");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.sketch.rule.name")), "暂停页应显示规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.sketch.rule.desc")), "暂停页规则说明应为素描规则");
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
                Assert.That(rules, Is.Not.Null, "素描世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.sketch.name")));
                Assert.That(text, Does.Contain(loc.Get("world.sketch.rule.name")));
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.sketch.rule.desc")));
                Assert.That(text, Does.Not.Contain("⟦"));
                Assert.That(text, Does.Not.Contain(loc.Get("journey.rules.tip")), "journey.rules.tip 只在田园追加");
            }
            finally
            {
                currentRoomField.SetValue(run, original);
            }
        }

        private void HitActor(EnemyActor actor, float damage)
        {
            Combat.ResolveHit(new HitRequest
            {
                Attacker = Player.Unit,
                Target = actor.Unit,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = Combat.Context.NextAttackId(),
            }, actor.Center, -actor.Actor.Facing);
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "sketch.ots.combat.classroom", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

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

    /// <summary>
    /// 铅笔素描世界的真实旅程验证:用与正式开局同一份内容扫描种子,找首个战斗门通向素描世界的种子,
    /// 让回放驾驶员(full)走真实进门、波次、清房与出口换房,断言下一间房换出。
    /// </summary>
    public sealed class SketchJourneyTests : SimulatedInputTestBase
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_SketchRoom_EntersClearsAndTransitions()
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, "world.sketch", "overShoulder");
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null);

            // 用同一份内容扫描种子:每个种子都配一份全新的临时构筑(核心要求新局不带上一局的武器与构筑),
            // 第 1 扇门通向 room.sketch.combat.* 的就是目标种子。探测用独立的战斗上下文,不碰实际旅程。
            var probeContext = new CombatContext(Bootstrap.Combat.Content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            ulong found = 0;
            var firstRooms = new List<string>();
            for (ulong seed = 1; seed <= 4000 && found == 0; seed++)
            {
                var freshBuild = new PlayerBuild(probeContext, probeContext.CreatePlayer("sketch-probe", 100f));
                var probe = RunState.Start(Bootstrap.Combat.Content, seed, freshBuild);
                var first = probe.Doors.Count > 0 ? probe.Doors[0] : null;
                if (first == null) continue;
                if (firstRooms.Count < 5) firstRooms.Add(seed + ":" + first.TemplateId);
                if (first.TemplateId.StartsWith("room.sketch.")) found = seed;
            }

            Assert.That(found, Is.Not.EqualTo(0UL), "4000 个种子里应有一个首门通向素描世界;前几个种子: " + string.Join(", ", firstRooms));
            Debug.Log("[Shards][Sketch] real journey seed=" + found + " probe_first_rooms=" + string.Join(", ", firstRooms));

            Bootstrap.ConfigureReplay(new[]
            {
                "-shardsSeed", found.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod",
            });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null);
            for (var i = 0; i < 20000 && !pilot.Finished && (journey.Run == null || !journey.InControl || journey.Run.RoomsReached < 1); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入首个战斗房");
            Assert.That(journey.Run.CurrentRoom.TemplateId, Does.StartWith("room.sketch.combat."), "首个战斗房应是素描模板");
            Assert.That(journey.Room, Is.Not.Null);
            var layoutId = journey.Room.TemplateId;
            Assert.That(layoutId, Does.StartWith("sketch.ots.combat."), "实际搭出来的应是素描布局");
            Assert.That(journey.Room.ScaleFactor, Is.EqualTo(SketchLayoutTests.Factor), "真实旅程里素描房应按 ×5 放大");
            var layout = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(layoutId);
            Assert.That(journey.Room.Bounds.size.x, Is.EqualTo(layout.Layout.Arena.Size.x).Within(0.05f));
            Assert.That(journey.Room.Bounds.size.z, Is.EqualTo(layout.Layout.Arena.Size.y).Within(0.05f));
            route.Dispose();

            var enteredAt = Time.time;
            for (var i = 0; i < 120000 && !pilot.Finished && !(journey.Run.RoomsReached == 1 && journey.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
                if (i > 0 && i % 15000 == 0)
                    Debug.Log("[Shards][Sketch] journey-progress i=" + i + " game=" + Time.time.ToString("0.0") + " " + DescribeFight(journey));
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "素描房清房超时");
            Assert.That(journey.Run.Phase, Is.EqualTo(RunPhase.RoomCleared),
                (pilot.Diagnostic ?? "清房状态未到达") + " | " + DescribeFight(journey));
            var clearedAt = Time.time;
            for (var i = 0; i < 30000 && !pilot.Finished && !(journey.Run.RoomsReached >= 2 && journey.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "素描房换房超时");
            Assert.That(journey.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房");
            Assert.That(journey.Room.TemplateId, Is.Not.EqualTo(layoutId), "下一间房应是另一张模板");
            Debug.Log($"[Shards][Sketch] real-flow template={layoutId} run_seed={journey.Run.CurrentRoom.Seed} clear_game_seconds={clearedAt - enteredAt:0.00} " +
                      $"transition_game_seconds={Time.time - clearedAt:0.00} next={journey.Room.TemplateId}");
        }

        private string DescribeFight(JourneyController journey)
        {
            var player = journey.Player;
            var p = player != null ? player.Position : Vector3.zero;
            var parts = new List<string>();
            foreach (var enemy in Bootstrap.Enemies.Enemies)
            {
                if (enemy == null || enemy.IsDead || enemy.Unit.IsDead) continue;
                parts.Add($"{enemy.Def.Id}@({enemy.Position.x:0.0},{enemy.Position.y:0.0},{enemy.Position.z:0.0}) d={Vector3.Distance(p, enemy.Position):0.0}");
            }

            return $"phase={journey.Run.Phase} player=({p.x:0.0},{p.y:0.0},{p.z:0.0}) alive={parts.Count} [{string.Join("; ", parts)}]";
        }
    }
}
