using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 刺绣织锦世界的实跑验证:×5 缩放房间的构建/校验/导航/进入/清房/换房、静织减伤、
    /// 布景按面积周长增长与地面织纹按比例平铺、横幅与暂停页文案。
    /// </summary>
    public sealed class EmbroideryWorldTests : GameplayTestBase
    {
        private const string World = "world.embroidery";
        private const string Court = "embroidery.ots.combat.embroidery-court";
        private const string Loom = "embroidery.ots.combat.loom-workshop";
        private const string Yard = "embroidery.ots.combat.drying-yard";
        private static readonly string[] Templates = { Court, Loom, Yard };

        private Room BuildScaled(string templateId, float originX)
        {
            var template = Bootstrap.RoomTemplates.Find(templateId);
            Assert.That(template, Is.Not.Null, "模板池里要有 " + templateId);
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
        public IEnumerator ScaledRooms_BuildValidateAndReachEveryDoorAndSpawn()
        {
            var originX = 300f;
            foreach (var id in Templates)
            {
                var room = BuildScaled(id, originX);
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f), id + " 应按比例因子 ×5 放大");
                    var layout = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id)).Layout;
                    var raw = RoomTestSupport.LoadLayout(id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * 5f).Within(0.01f), id + " 场地宽应 ×5");
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * 5f).Within(0.01f), id + " 场地深应 ×5");
                    Assert.That(layout.ScaleFactor, Is.EqualTo(5f));
                    Assert.That(room.Exits.Count, Is.EqualTo(3), id + " 战斗房应有 3 个出口");
                    Assert.That(room.EnemySpawns.Count, Is.EqualTo(layout.EnemySpawns.Count));
                    Assert.That(room.IsReachable(room.PlayerSpawn, room.PlayerSpawn), Is.True, id + " 出生点应在导航网格上");
                    foreach (var exit in room.Exits)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True,
                            $"{id}: 出生点到出口({exit.Position})应有完整导航路径");
                    }
                    foreach (var spawn in room.EnemySpawns)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True,
                            $"{id}: 出生点到敌人出现点({spawn.Position})应有完整导航路径");
                    }
                }
                finally
                {
                    room.Dispose();
                }
                originX += 400f;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Playtest_EntersClearsAndExits_TransitionsThroughAllThreeRoomsAtScaleFive()
        {
            var harness = EmbroideryPlaytest.Install(Bootstrap);
            try
            {
                var frames = 0;
                while (!harness.Entered && frames++ < 900) yield return null;
                Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入房间");
                Assert.That(harness.TemplateId, Is.EqualTo(Templates[0]));

                for (var round = 0; round < Templates.Length; round++)
                {
                    var room = harness.Room;
                    var currentId = harness.TemplateId;
                    Assert.That(room, Is.Not.Null);
                    Assert.That(currentId, Is.EqualTo(Templates[round]), "应按固定顺序循环三张战斗房");
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f), currentId + " 应按 ×5 放大");
                    Assert.That(room.TemplateId, Is.EqualTo(currentId));
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(room.EnemySpawns.Count), "每个出现点都应放出敌人");
                    Assert.That(harness.World, Is.Not.Null, "静织规则与布景应已挂上");
                    Assert.That(room.PropRoot.Find("Embroidery Dressing"), Is.Not.Null, "刺绣布景应挂到房间道具根下");
                    Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

                    // 清房:逐帧结算每个敌人的血量(这一步不算真实输入,披露在交付说明里),避免同帧多死叠卡。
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
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "清房应生效");

                    // 等门前冷却走完,再站到出口站立点:试玩入口的换房判定与正式流程同一条件(已清房且在出口旁)。
                    for (var i = 0; i < 80; i++) yield return null;
                    var exit = room.Exits[0].StandPosition;
                    harness.Player.Teleport(exit);
                    frames = 0;
                    var expectedNext = Templates[(round + 1) % Templates.Length];
                    while (harness.TemplateId == currentId && frames++ < 300) yield return null;
                    Assert.That(harness.TemplateId, Is.EqualTo(expectedNext), "清房后到出口应换到下一间房");
                    Assert.That(room.IsDisposed, Is.True, "离房应清理旧房间");
                    yield return null;
                }
            }
            finally
            {
                harness.Shutdown();
            }

            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
        }

        [UnityTest]
        public IEnumerator StillWeave_ReducesDamageTakenByPlayer_OnlyWhileStationary()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            // 受击保护会让短时间内连挨的第二击被吸收成 0 伤害;这里要数清每次结算,关掉它让伤害确定。
            Player.Unit.HurtProtectionDuration = 0f;
            var room = BuildScaled(Court, 60f);
            try
            {
                Player.Teleport(room.PlayerSpawn);
                yield return WaitUntilGrounded();
                var stages = Bootstrap.Combat.Bus.SubscriberCount<DamageStageEvent>();
                var dummy = CreateEnemyUnit("dummy", 500f);
                using (var world = new EmbroideryWorld(Bootstrap, room, Player))
                {
                    Assert.That(world.Weaving, Is.False);
                    Assert.That(Strike(dummy, Player.Unit, 10f).HealthLost, Is.EqualTo(10f).Within(0.01f), "未站定时不触发静织");

                    // 站定 0.8 秒:不移动,静织应在 48 帧后亮起。
                    for (var i = 0; i < 50; i++)
                    {
                        world.Tick(1f / 60f);
                    }
                    Assert.That(world.Weaving, Is.True, "站定 0.8 秒后应进入静织");
                    Assert.That(Strike(dummy, Player.Unit, 10f).HealthLost,
                        Is.EqualTo(10f * EmbroideryWorld.WeaveDamageScale).Within(0.01f), "静织期间受到的伤害应降低 20%");
                    Assert.That(Strike(Player.Unit, dummy, 10f).HealthLost, Is.EqualTo(10f).Within(0.01f),
                        "静织只减免玩家受到的伤害,不改玩家打出的伤害");

                    // 一移动就解除。
                    Player.Teleport(Player.Position + Vector3.right * 1.5f);
                    world.Tick(1f / 60f);
                    Assert.That(world.Weaving, Is.False, "移动应解除静织");
                    Assert.That(world.StillSecondsElapsed, Is.EqualTo(0f));
                    Assert.That(Strike(dummy, Player.Unit, 10f).HealthLost, Is.EqualTo(10f).Within(0.01f), "解除后不再减免");
                }
                // 布景与天空对象的销毁在帧末生效,等一帧再断言不残留。
                yield return null;
                Assert.That(Bootstrap.Combat.Bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages), "离房应退订世界事件");
                Assert.That(room.PropRoot.Find("Embroidery Dressing"), Is.Null, "离房不残留布景");
            }
            finally
            {
                room.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator Scenery_TilesGroundProportionally_AndGrowsWithAreaAndPerimeter()
        {
            SpawnPlayer();
            var rawConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var rawSource = LayoutRoomTemplateSource.LoadOrThrow(RoomTestSupport.DataSource, rawConfig);
            var raw = ((LayoutRoomTemplate)rawSource.Find(Court)).Build(new RoomBuildContext
            {
                Config = rawConfig,
                Origin = Vector3.right * 420f,
            });
            var scaled = BuildScaled(Court, 60f);
            try
            {
                Assert.That(raw.ScaleFactor, Is.EqualTo(1f));
                Assert.That(scaled.ScaleFactor, Is.EqualTo(5f));

                int rawCount;
                int rawSpools;
                int rawInterior;
                Vector2 rawTiling;
                using (var world = new EmbroideryWorld(Bootstrap, raw, Player))
                {
                    rawCount = world.DecorationCount;
                    rawSpools = world.SpoolCount;
                    rawInterior = world.InteriorPieceCount;
                    rawTiling = world.GroundTiling;
                    Assert.That(raw.PropRoot.Find("Embroidery Dressing"), Is.Not.Null);
                    var ground = raw.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(ground.mainTexture, Is.Not.Null, "地面应换上织纹贴图");
                    Assert.That(ground.mainTextureScale, Is.EqualTo(rawTiling), "地面材质按场地尺寸平铺");
                }

                int scaledCount;
                int scaledSpools;
                int scaledInterior;
                int scaledClusters;
                Vector2 scaledTiling;
                var scaledPositions = new List<Vector3>();
                using (var world = new EmbroideryWorld(Bootstrap, scaled, Player))
                {
                    scaledCount = world.DecorationCount;
                    scaledSpools = world.SpoolCount;
                    scaledInterior = world.InteriorPieceCount;
                    scaledClusters = world.ClusterDressingCount;
                    scaledTiling = world.GroundTiling;
                    scaledPositions.AddRange(world.InteriorPositions);
                    var ground = scaled.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(ground.mainTextureScale, Is.EqualTo(scaledTiling));
                    Assert.That(world.CoverDressed, Is.GreaterThanOrEqualTo(3), "掩体顶面都应盖上锁边布幅");
                    Assert.That(world.WallBandCount, Is.GreaterThan(0));
                }

                var rawArea = raw.Bounds.size.x * raw.Bounds.size.z;
                var scaledArea = scaled.Bounds.size.x * scaled.Bounds.size.z;
                var scaledLayout = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(Court)).Layout;
                var reusedClusters = scaledLayout.MidfieldClusters.Count(cluster =>
                    scaledPositions.Any(p => Mathf.Sqrt((p.x - cluster.x) * (p.x - cluster.x) + (p.z - cluster.y) * (p.z - cluster.y)) <= 5.2f));
                Debug.Log($"[Shards][Embroidery] 布景密度: 放大前 面积 {rawArea:F0} 线轴 {rawSpools} 中场布景 {rawInterior} 装饰总件 {rawCount}; " +
                    $"放大后 面积 {scaledArea:F0} 线轴 {scaledSpools} 中场布景 {scaledInterior} 装饰总件 {scaledCount} " +
                    $"核心中场簇 {scaledLayout.MidfieldClusters.Count} 复用簇装饰 {scaledClusters} 命中簇 {reusedClusters}");
                Assert.That(rawTiling, Is.EqualTo(new Vector2(10f, 8f)), "40×32 基础场地按每 4 米一张织纹平铺");
                Assert.That(scaledTiling, Is.EqualTo(rawTiling * 5f), "放大 5 倍后平铺次数同倍增长,线格密度不变");
                Assert.That(scaledCount, Is.GreaterThan(rawCount * 2),
                    $"装饰数量应按面积/周长增长:放大前 {rawCount} 件,放大后 {scaledCount} 件");
                Assert.That(scaledCount, Is.GreaterThan(200), "放大后房间不应空旷");
                // 数量按面积恒定密度生成、不设会截断 ×5 需求的低上限:线轴每 600 m² 一件,中场布景每 1000 m² 一件。
                var expectedSpools = Mathf.Max(2, Mathf.RoundToInt(scaledArea / 600f));
                var expectedInterior = Mathf.Max(2, Mathf.RoundToInt(scaledArea / 1000f));
                Assert.That(scaledSpools, Is.GreaterThanOrEqualTo(expectedSpools - 1),
                    $"×5 线轴应按面积铺开且不被上限截断(期望约 {expectedSpools} 件,实际 {scaledSpools} 件)");
                Assert.That(scaledSpools, Is.GreaterThan(rawSpools * 10),
                    $"×5 线轴密度不应低于基础房:放大前 {rawSpools} 件,放大后 {scaledSpools} 件");
                Assert.That(scaledInterior, Is.GreaterThanOrEqualTo(expectedInterior - Mathf.Max(2, expectedInterior / 3)),
                    $"×5 中场布景应按面积铺开(期望约 {expectedInterior} 件,实际 {scaledInterior} 件)");
                Assert.That(scaledInterior, Is.GreaterThan(rawInterior * 4),
                    $"×5 中场布景应明显多于基础房:放大前 {rawInterior} 件,放大后 {scaledInterior} 件");
                Assert.That(scaledLayout.MidfieldClusters.Count, Is.GreaterThan(0), "×5 战斗房应由核心层生成中场簇");
                Assert.That(reusedClusters, Is.GreaterThanOrEqualTo(Mathf.Max(1, scaledLayout.MidfieldClusters.Count / 2)),
                    $"布景应复用核心层中场簇摆装饰:簇 {scaledLayout.MidfieldClusters.Count} 个,命中 {reusedClusters} 个");
            }
            finally
            {
                raw.Dispose();
                scaled.Dispose();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ScaledRooms_PlayerHasCoverAndSceneryWithinFortyMeters()
        {
            SpawnPlayer();
            var originX = 200f;
            foreach (var id in Templates)
            {
                var room = BuildScaled(id, originX);
                try
                {
                    var spawn = room.PlayerSpawn - room.Origin;
                    var nearestCover = NearestCoverDistance(room, spawn);
                    using (var world = new EmbroideryWorld(Bootstrap, room, Player))
                    {
                        Assert.That(world.InteriorPieceCount, Is.GreaterThanOrEqualTo(15),
                            $"{id}: ×5 后中场布景应覆盖全场(实际 {world.InteriorPieceCount} 件)");
                        var nearestDecor = float.MaxValue;
                        var within40 = 0;
                        var within60 = 0;
                        foreach (var pos in world.InteriorPositions)
                        {
                            var dx = pos.x - spawn.x;
                            var dz = pos.z - spawn.z;
                            var d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d < nearestDecor) nearestDecor = d;
                            if (d <= 40f) within40++;
                            if (d <= 60f) within60++;
                        }
                        Debug.Log($"[Shards][Embroidery] {id}: ×5 出生点最近掩体 {nearestCover:F1} 米, 最近中场布景 {nearestDecor:F1} 米, " +
                            $"40 米内布景 {within40} 件, 60 米内布景 {within60} 件, 中场布景共 {world.InteriorPieceCount} 件, 线轴 {world.SpoolCount} 件, " +
                            $"复用簇装饰 {world.ClusterDressingCount} 件, 出怪点 {room.EnemySpawns.Count} 个");
                        Assert.That(nearestCover, Is.LessThanOrEqualTo(40f),
                            $"{id}: ×5 后玩家 30–40 米内应有掩体(最近 {nearestCover:F1} 米)");
                        Assert.That(nearestDecor, Is.LessThanOrEqualTo(40f),
                            $"{id}: ×5 后玩家 30–40 米内应有布景(最近 {nearestDecor:F1} 米)");
                        Assert.That(within40, Is.GreaterThanOrEqualTo(1),
                            $"{id}: ×5 后玩家 40 米内应有多件布景(实际 {within40} 件)");
                        Assert.That(within60, Is.GreaterThanOrEqualTo(3),
                            $"{id}: ×5 后玩家 60 米内应有足够的布景(实际 {within60} 件)");
                    }
                }
                finally
                {
                    room.Dispose();
                }
                originX += 400f;
                yield return null;
            }
        }

        private static float NearestCoverDistance(Room room, Vector3 local)
        {
            var node = room.Root.Find(RoomBuilder.CoverName);
            if (node == null) return float.MaxValue;
            var best = float.MaxValue;
            foreach (Transform block in node)
            {
                if (block.GetComponent<MeshRenderer>() == null) continue;
                var c = block.localPosition;
                var s = block.localScale;
                var dx = Mathf.Max(Mathf.Abs(local.x - c.x) - s.x * 0.5f, 0f);
                var dz = Mathf.Max(Mathf.Abs(local.z - c.z) - s.z * 0.5f, 0f);
                var d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < best) best = d;
            }
            return best;
        }

        [UnityTest]
        public IEnumerator Banner_ResolverAndPauseRules_ShowEmbroideryTexts()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");

            // RoomPlan.TemplateId 是 room_templates 里的定义 id(room.embroidery.combat.a),解析器据此找出布局。
            var plan = PlanForWorld(World, "room.embroidery.combat.a", 1);
            var banner = journey.WorldRuleBanner(plan);
            Assert.That(banner, Is.EqualTo(loc.Get("world.embroidery.rule.name")),
                "不在特殊表里的新增世界横幅取 WorldId+.rule.name");
            Assert.That(banner, Is.EqualTo("静织"));
            Assert.That(banner, Does.Not.Contain("⟦"));

            var resolved = Bootstrap.Layouts.Resolve(plan);
            Assert.That(resolved, Is.Not.Null, "生产解析器应把 room.embroidery.combat.* 解析成真布局");
            Assert.That(resolved.Id, Is.EqualTo(Court));
            Assert.That(resolved.World, Is.EqualTo(World));
            Assert.That(((LayoutRoomTemplate)resolved).Layout.ScaleFactor, Is.EqualTo(5f));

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
            currentRoomField.SetValue(run, PlanForWorld(World, original));
            try
            {
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "刺绣织锦世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.embroidery.name")), "暂停页应显示刺绣织锦");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.embroidery.rule.name")), "暂停页应显示规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.embroidery.rule.desc")));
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
                Assert.That(rules, Is.Not.Null);
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.embroidery.name")), "规则页应显示刺绣织锦");
                Assert.That(text, Does.Contain("静织"), "规则页应显示规则名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.embroidery.rule.desc")), "规则页应显示规则说明");
                Assert.That(text, Does.Not.Contain(loc.Get("journey.rules.tip")), "新增世界不追加田园专属提示");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
            }
            finally
            {
                currentRoomField.SetValue(run, original);
            }
        }

        private static RoomPlan PlanForWorld(string worldId, string templateId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            templateId, RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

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
