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
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>敦煌"飞天"规则的实跑验证:跳跃高度、滑翔、空中加成、飘带灵、离房清理与试玩入口。</summary>
    public sealed class DunhuangWorldTests : GameplayTestBase
    {
        private const string FirstMap = "dunhuang.ots.combat.niche-court";

        private Room BuildDunhuangRoom(string templateId = FirstMap, float originX = 300f)
        {
            var layout = DunhuangLayouts.Resolve(templateId).Layout;
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"{templateId}: " + RoomTestSupport.Describe(issues));
            return room;
        }

        [UnityTest]
        public IEnumerator Flight_RaisesTheJump_AndGlidingCapsTheFall()
        {
            SpawnPlayer();
            using var room = BuildDunhuangRoom();
            var baseGravity = Player.Motor.Settings.Gravity;
            var baseJump = Player.Motor.Settings.JumpHeight;
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();

            using (var world = new DunhuangWorld(Bootstrap, room, Player))
            {
                Assert.That(Player.Motor.Settings.Gravity, Is.LessThan(baseGravity), "洞里重力应当降低");
                Assert.That(Player.Motor.Settings.JumpHeight, Is.GreaterThan(baseJump), "跳跃应当更高");

                // 跳跃顶点实measure。
                Assert.That(Player.Motor.TryJump(), Is.True);
                var apex = 0f;
                for (var i = 0; i < 300 && !Player.Motor.IsGrounded; i++)
                {
                    world.Tick(1f / 60f);
                    Player.Motor.Simulate(Vector3.zero, 1f / 60f);
                    Physics.SyncTransforms();
                    apex = Mathf.Max(apex, Player.Position.y - room.PlayerSpawn.y);
                }
                Assert.That(apex, Is.GreaterThanOrEqualTo(2.2f), $"飞天跳跃顶点应接近 {DunhuangWorld.WorldJumpHeight} 米,实测 {apex:0.##}");

                // 滑翔:按住跳跃下落被明显托慢。
                Player.Teleport(room.PlayerSpawn + Vector3.up * 3f);
                Player.Motor.Simulate(Vector3.zero, 0.02f);
                Assert.That(Player.Motor.IsGrounded, Is.False);
                world.GlideHeldOverride = () => true;
                var before = Player.Position.y;
                for (var i = 0; i < 30; i++)
                {
                    world.Tick(1f / 60f);
                    Player.Motor.Simulate(Vector3.zero, 1f / 60f);
                    Physics.SyncTransforms();
                }
                var glideFall = before - Player.Position.y;
                Assert.That(world.Gliding, Is.True);
                Assert.That(glideFall, Is.LessThan(0.9f), $"滑翔应飘落,半秒只落了 {glideFall:0.##} 米");

                // 松手即止,重力回到敦煌基准。
                world.GlideHeldOverride = null;
                world.Tick(1f / 60f);
                Assert.That(world.Gliding, Is.False);
                Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(DunhuangWorld.WorldGravity).Within(0.001f));
            }

            // 离房还原成常态重力与跳跃。
            Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(baseGravity).Within(0.001f));
            Assert.That(Player.Motor.Settings.JumpHeight, Is.EqualTo(baseJump).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator AirAttacks_DealBonusDamage_ForPlayerAndGlidingSpirit()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            using var room = BuildDunhuangRoom();
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();
            var target = CreateEnemyUnit("dummy", 500f);

            using (var world = new DunhuangWorld(Bootstrap, room, Player))
            {
                // 地面同招:无加成。
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f));

                // 空中同招:加成。
                Player.Teleport(Player.Position + Vector3.up * 1.2f);
                Player.Motor.Simulate(Vector3.zero, 0.02f);
                Assert.That(Player.Motor.IsGrounded, Is.False);
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost,
                    Is.EqualTo(20f * DunhuangWorld.AirDamageMultiplier).Within(0.01f));

                // 飘带灵滑翔中出手:同一套加成。
                Bootstrap.Enemies.BindRoom(room);
                var spirit = Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 8f);
                var ribbon = spirit.GetComponent<DunhuangRibbonSpirit>();
                Assert.That(ribbon, Is.Not.Null, "敦煌世界应自动挂上飘带灵行为");
                var frames = 0;
                while (!ribbon.Gliding && frames++ < 300) yield return null;
                Assert.That(ribbon.Gliding, Is.True, "飘带灵悬空滑翔");
                Assert.That(Strike(spirit.Unit, Player.Unit, 20f).HealthLost,
                    Is.EqualTo(20f * DunhuangWorld.AirDamageMultiplier).Within(0.01f));
            }

            // 离房后加成消失。
            Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator RoomExit_LeavesNoDunhuangState()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Assert.That(Bootstrap.Combat.Content.Enemies.Contains(DunhuangContent.RibbonEnemyId), Is.True,
                "前提:飘带灵定义已在共享库中,出怪与行为断言才有意义");
            SpawnPlayer();
            using var room = BuildDunhuangRoom();
            var oldSky = RenderSettings.skybox;
            var bus = Bootstrap.Combat.Bus;
            var stages = bus.SubscriberCount<DamageStageEvent>();
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();

            var world = new DunhuangWorld(Bootstrap, room, Player);
            Bootstrap.Enemies.BindRoom(room);
            Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 6f);
            yield return null;
            Assert.That(room.PropRoot.Find("Dunhuang Scenery"), Is.Not.Null);
            Assert.That(RenderSettings.skybox, Is.Not.EqualTo(oldSky), "敦煌天空应当接管");

            world.Dispose();
            yield return null;
            Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky), "离房还原天空");
            Assert.That(room.PropRoot.Find("Dunhuang Scenery"), Is.Null, "离房不残留装饰");
            Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages), "离房退订全部事件");
            Assert.That(Bootstrap.Combat.Content.Enemies.Contains(DunhuangContent.RibbonEnemyId), Is.True,
                "定义幂等常驻共享库:离房不删除(还原逻辑与 Remove API 已按核验回退)");

            // 离房后再放飘带灵,不再挂行为、不再吃加成。
            Bootstrap.Enemies.Clear();
            var stray = Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 6f);
            yield return null;
            Assert.That(stray.GetComponent<DunhuangRibbonSpirit>(), Is.Null);
            Bootstrap.Enemies.Clear();
            room.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator RuleBanner_ResolvesRealTextPerWorldTier()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var pastoral = journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1));
            Assert.That(pastoral, Is.EqualTo(loc.Get("journey.field.rule")));
            Assert.That(pastoral, Is.Not.EqualTo("journey.field.rule"), "田园档应解析成真实文案而不是键名");
            Assert.That(pastoral, Does.Not.Contain("⟦"));

            var ink = journey.WorldRuleBanner(PlanForWorld("world.ink", 1));
            Assert.That(ink, Is.EqualTo(loc.Get("crossing.ink")));
            Assert.That(ink, Is.Not.EqualTo("crossing.ink"), "水墨档应解析成真实文案而不是键名");
            Assert.That(ink, Does.Not.Contain("⟦"));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.ink", 3)),
                Is.EqualTo(ink + "\n" + loc.Get("crossing.line")),
                "合并后 WorldRuleBanner 在方法内追加 Step 3 的 crossing.line,不再与 GrantControl 重复追加");
            Assert.That(loc.HasKey("crossing.line"), Is.True, "crossing.line 追加句键应存在");
            Assert.That(loc.HasKey("crossing.retrace"), Is.True, "crossing.retrace 追加句键应存在");

            Assert.That(Bootstrap.Combat.Content.Worlds.Contains("world.not_registered"), Is.False,
                "worlds 表不应含未登记 id,回退由菜单取值行的 Contains 守卫承担");
            var missing = journey.WorldRuleBanner(PlanForWorld("world.not_registered", 1));
            Assert.That(missing, Is.EqualTo(loc.Get("journey.field.rule")),
                "未登记世界缺规则键时应回退场域规则而不是抛异常或显示键名");
            Assert.That(missing, Does.Not.Contain("⟦"));

            var dunhuang = journey.WorldRuleBanner(PlanForWorld("world.dunhuang", 1));
            Assert.That(dunhuang, Is.EqualTo(loc.Get("world.dunhuang.rule.name")),
                "已登记的新增世界应取 WorldId+.rule.name 的规则名(合并补齐键后为飞天)");
            Assert.That(dunhuang, Does.Not.Contain("⟦"), "已登记世界也不应显示键名占位");

            // 新增世界 HasKey 正例:分支基线世界表只有田园时没有可测的新增世界;
            // 合并 main、世界表出现非特殊世界且规则名键齐备后自动生效。
            foreach (var world in Bootstrap.Combat.Content.Worlds.Items)
            {
                if (world.Id == "world.pastoral" || world.Id == "world.ink" || world.Id == "world.papercut") continue;
                var key = world.Id + ".rule.name";
                if (!loc.HasKey(key)) continue;
                var name = journey.WorldRuleBanner(PlanForWorld(world.Id, 1));
                Assert.That(name, Is.EqualTo(loc.Get(key)), "新增世界应取 WorldId+.rule.name 的真实文案");
                Assert.That(name, Does.Not.Contain("⟦"));
                break;
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator RuleBanner_PapercutTier_HitsKeyOrIsInconclusiveWhenMissing()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            if (!loc.HasKey("journey.field.rule.papercut"))
            {
                Assert.Inconclusive("本分支基线 45e25bf 的共享 zh-Hans 缺 journey.field.rule.papercut 键(合并 main 后才有此键);" +
                    "缺键时 EqualTo(loc.Get(key)) 两侧同取占位符会恒真,故本用例记 Inconclusive 而不假绿。");
            }

            var pastoral = journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1));
            var papercut = journey.WorldRuleBanner(PlanForWorld("world.papercut", 1));
            Assert.That(papercut, Is.EqualTo(loc.Get("journey.field.rule.papercut")));
            Assert.That(papercut, Does.Not.Contain("⟦"), "剪纸档应解析成真实文案而不是键名占位");
            Assert.That(papercut, Is.Not.EqualTo(pastoral), "剪纸档不应落回田园那句");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pause_And_Rules_WithUnregisteredWorld_FallBackToPastoralWithoutThrowing()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            Assert.That(journey.InControl, Is.True, "开局后应取得控制");
            var run = journey.Run;
            Assert.That(Bootstrap.Combat.Content.Worlds.Contains(run.CurrentRoom.WorldId), Is.True,
                "开局落在已登记的起始世界(田园或敦煌)");
            Assert.That(Bootstrap.Combat.Content.Worlds.Contains("world.not_registered"), Is.False,
                "worlds 表不含未登记 id,暂停页与规则页才会真正走到 Contains 守卫");

            // RoomPlan 构造器是 internal、RunState.CurrentRoom 只有私有 setter;测试把当前房间换成未登记世界 id,
            // 其余字段沿用当前房间,让 Pause/Rules 的无参世界解析真实读到未登记 WorldId。
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var originalRoom = run.CurrentRoom;
            var unregistered = PlanForWorld("world.not_registered", originalRoom);
            currentRoomField.SetValue(run, unregistered);
            try
            {
                Assert.That(journey.Run.CurrentRoom.WorldId, Is.EqualTo("world.not_registered"));
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "未登记世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(Bootstrap.Localizer.Get("world.pastoral.name")),
                    "暂停页应显示田园世界而不是未登记键");
                Assert.That(pauseWorld, Does.Not.Contain("not_registered"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.pastoral.rule.desc")),
                    "暂停页规则说明应显示田园规则");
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
                Assert.That(rules, Is.Not.Null, "未登记世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(Bootstrap.Localizer.Get("world.pastoral.name")), "规则页应显示田园世界");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.pastoral.rule.desc")), "规则页应显示田园规则");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("journey.rules.tip")), "田园规则页应追加 journey.rules.tip");
                Assert.That(text, Does.Not.Contain("not_registered"), "未登记键不得出现在页面上");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }
        }

        [UnityTest]
        public IEnumerator DoorMarkers_ExistOrientedAndColorDistinctFromWalls()
        {
            DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            using var room = BuildDunhuangRoom();
            var materials = new List<Material>();
            var markers = DunhuangPlaytest.BuildDoorMarkers(room, materials);
            yield return null;

            Assert.That(markers.Count, Is.EqualTo(room.Doors.Count * 3), "每个门位应有一对柱加一根梁");
            var wallColors = new List<Color>();
            foreach (var renderer in room.Root.GetComponentsInChildren<Renderer>())
            {
                if (renderer != null && !renderer.gameObject.name.StartsWith("Dunhuang Door"))
                {
                    wallColors.Add(renderer.sharedMaterial.color);
                }
            }

            foreach (var door in room.Doors)
            {
                var posts = markers.Where(m => m.name == "Dunhuang Door Post"
                    && Vector3.Distance(m.transform.position, door.Position) < 3f).ToList();
                Assert.That(posts.Count, Is.EqualTo(2), door.Role + " 门位应有两根柱");
                foreach (var post in posts)
                {
                    Assert.That(Vector3.Dot(post.transform.forward, door.Inward.normalized), Is.GreaterThan(0.99f),
                        "标记朝向应朝门内");
                    var color = post.GetComponent<Renderer>().sharedMaterial.color;
                    foreach (var wall in wallColors)
                    {
                        Assert.That(ColorDistance(color, wall), Is.GreaterThan(0.15f),
                            "门标记颜色应与墙可区分");
                    }
                }
            }

            foreach (var marker in markers)
            {
                if (marker != null) Object.Destroy(marker);
            }

            foreach (var material in materials)
            {
                if (material != null) Object.Destroy(material);
            }

            room.Dispose();
            yield return null;
        }

        private static float ColorDistance(Color a, Color b) => Mathf.Sqrt(
            (a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "dunhuang.ots.combat.niche-court", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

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

        [UnityTest]
        public IEnumerator EveryPackTemplate_BuildsAndValidates()
        {
            var originX = 400f;
            foreach (var template in DunhuangLayouts.Source.Templates)
            {
                var room = BuildDunhuangRoom(template.Id, originX);
                Assert.That(room.Bounds.Contains(room.PlayerSpawn), Is.True, template.Id + " 出生点应在房间范围内");
                Assert.That(UnityEngine.AI.NavMesh.SamplePosition(room.PlayerSpawn, out var spawnNav, 3f, UnityEngine.AI.NavMesh.AllAreas), Is.True, template.Id + " 出生点应落在导航网格上");
                Assert.That(spawnNav.distance, Is.LessThan(1.5f), template.Id + " 出生点应贴近导航面");
                Assert.That(UnityEngine.Physics.OverlapSphere(room.PlayerSpawn + Vector3.up * 1f, 0.45f).Length, Is.EqualTo(0), template.Id + " 出生点不应与碰撞体重叠");
                if (template.Function is RoomFunction.Combat or RoomFunction.Boss)
                {
                    Assert.That(room.EnemySpawns.Count, Is.GreaterThan(0), template.Id + " 战斗/首领房应有敌人出现点");
                }

                Assert.That(room.Exits.Count, Is.GreaterThan(0), template.Id + " 应有出口");
                // 下一张图按本张放大后的实际宽度错开，不写死 ×1 时代的 100m 间距。
                originX += room.Bounds.size.x + 20f;
                room.Dispose();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator EveryPackTemplate_SpawnReachesEveryExitAndEnemySpawn()
        {
            var originX = 600f;
            foreach (var template in DunhuangLayouts.Source.Templates)
            {
                var room = BuildDunhuangRoom(template.Id, originX);
                try
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, room.PlayerSpawn), Is.True,
                        template.Id + " 出生点应落在可通行导航网格上");
                    foreach (var exit in room.Exits)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True,
                            $"{template.Id}: 出生点到出口({exit.Role}@{exit.Position})应有完整导航路径");
                    }

                    foreach (var spawn in room.EnemySpawns)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True,
                            $"{template.Id}: 出生点到出现点({spawn.Position})应有完整导航路径");
                    }
                }
                finally
                {
                    originX += room.Bounds.size.x + 20f;
                    room.Dispose();
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PlaytestEntry_EntersRoom_SpawnsSpirits_AndCleansUp()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var harness = DunhuangPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入房间");
            Assert.That(harness.TemplateId, Is.EqualTo(FirstMap));
            Assert.That(harness.Room, Is.Not.Null);
            Assert.That(harness.Room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), "至少有原八个出现点（放大后另含中场落点簇）");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "全部出现点应放出飘带灵");
            Assert.That(harness.Player.Weapons.Held, Is.Not.Null, "初始武器应已发放");
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

            harness.Shutdown();
            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
        }

        [UnityTest]
        public IEnumerator PlaytestInput_MoveAttackAndExitSwitchesRoom()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var harness = DunhuangPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入房间");
            var player = harness.Player;

            // 真实输入:按住 W 前进,角色应真的移动。
            var before = player.Position;
            Press(Keyboard.wKey);
            for (var i = 0; i < 30; i++) yield return null;
            Release(Keyboard.wKey);
            Assert.That(Vector3.Distance(before, player.Position), Is.GreaterThan(0.5f), "W 应在真实输入下推动角色");

            // 真实输入:贴近一只飘带灵按左键,应打出伤害。
            EnemyActor spirit = null;
            foreach (var actor in Bootstrap.Enemies.Enemies)
            {
                if (actor.Unit != null && actor.Unit.Health > 0f)
                {
                    spirit = actor;
                    break;
                }
            }

            Assert.That(spirit, Is.Not.Null, "房里应有活着的飘带灵");

            // 越肩攻击沿相机朝向结算:把玩家站到相机正前方、面同方向,保证挥出去就在飘带灵身上。
            var forward = Bootstrap.MainCamera.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            player.Teleport(spirit.Position - forward * 1.6f);
            player.SnapFacing(forward);
            yield return null;
            var healthBefore = spirit.Unit.Health;
            for (var swing = 0; swing < 3 && spirit.Unit.Health >= healthBefore; swing++)
            {
                Press(Mouse.leftButton);
                for (var i = 0; i < 60; i++) yield return null;
                Release(Mouse.leftButton);
                for (var i = 0; i < 20; i++) yield return null;
            }

            Assert.That(spirit.Unit.Health, Is.LessThan(healthBefore), "左键应在真实输入下打出伤害");

            // 清房:剩下飘带灵逐帧结算血量(这一步不算真实输入,披露在交付说明里);
            // 逐帧死,避免同帧多死把 hit-stop/时间控制器叠卡。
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

            // 真实输入:站到出口内侧朝出口走,应换下一张图。
            var firstId = harness.TemplateId;
            var exit = harness.Room.Exits[0].StandPosition;
            var inward = harness.Room.Bounds.center - exit;
            inward.y = 0f;
            inward.Normalize();
            // 贴出口内侧起步,少走走廊少撞掩体。
            player.Teleport(exit + inward * 2.5f);
            player.SnapFacing(-inward);

            // 模拟输入实测映射:W=-Z、D=+Z、A=+X、S=-X(世界轴固定)。按出口方向解算双键组合,
            // 跨轴符号变化时换键;按键状态事件只活一帧,每 10 帧重发保持按住。只用真实输入。
            // 走位期间不碰鼠标,越肩 yaw 稳定;先自校准 W/D 的世界方向再脉冲走。
            var origin = player.Position;
            Press(Keyboard.wKey);
            for (var i = 0; i < 30; i++) yield return null;
            Release(Keyboard.wKey);
            var calForward = player.Position - origin;
            calForward.y = 0f;
            origin = player.Position;
            Press(Keyboard.dKey);
            for (var i = 0; i < 30; i++) yield return null;
            Release(Keyboard.dKey);
            var calRight = player.Position - origin;
            calRight.y = 0f;
            if (calForward.sqrMagnitude < 0.01f) calForward = Vector3.forward;
            if (calRight.sqrMagnitude < 0.01f) calRight = Vector3.right;
            calForward.Normalize();
            calRight.Normalize();

            // 贴出口内侧 1.2m 起步:每 30 帧一次按键脉冲(状态事件只活一帧、速度会persist),
            // 按校准基解朝站立点的键;脉冲漂移足够覆盖这段距离。
            var standDir = harness.Room.Bounds.center - exit;
            standDir.y = 0f;
            standDir.Normalize();
            player.Teleport(exit + standDir * 1.2f);
            ButtonControl held = Keyboard.wKey;
            frames = 0;
            while (harness.TemplateId == firstId && frames++ < 600)
            {
                var toExit = exit - player.Position;
                toExit.y = 0f;
                if (frames % 30 == 1)
                {
                    var flat = toExit.sqrMagnitude > 0.01f ? toExit.normalized : standDir;
                    var dotF = Vector3.Dot(flat, calForward);
                    var dotR = Vector3.Dot(flat, calRight);
                    held = Mathf.Abs(dotF) >= Mathf.Abs(dotR)
                        ? (dotF >= 0f ? Keyboard.wKey : Keyboard.sKey)
                        : (dotR >= 0f ? Keyboard.dKey : Keyboard.aKey);
                    Press(held);
                }

                yield return null;
            }

            Release(held);
            Assert.That(harness.TemplateId, Is.Not.EqualTo(firstId), "清房后真实输入走到出口应换图");
            harness.Shutdown();
        }
    }
}
