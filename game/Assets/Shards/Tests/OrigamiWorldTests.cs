using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Game.Boot;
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
    /// 折纸世界(world.origami)定向验收:登记与中文键、比例因子 ×5 下的三张战斗房数据与搭建、
    /// 纸轻规则与程序化布景、规则横幅与暂停页文案、试玩入口的进入/清房/换房实跑。
    /// </summary>
    public sealed class OrigamiWorldTests : GameplayTestBase
    {
        private const float Factor = 5f;
        private const string CraneForest = "origami.ots.combat.crane-forest";
        private const string FoldedValley = "origami.ots.combat.folded-valley";
        private const string BridgeCourt = "origami.ots.combat.bridge-court";
        private static readonly string[] TemplateIds = { CraneForest, FoldedValley, BridgeCourt };
        private static readonly string[] NameKeys =
        {
            "world.origami.name", "world.origami.rule.name", "world.origami.rule.desc",
            "room.origami.combat.a.name", "room.origami.combat.b.name", "room.origami.combat.c.name",
        };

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

        private Room BuildRoom(string templateId, float originX = 300f)
        {
            var template = Bootstrap.RoomTemplates.Find(templateId);
            Assert.That(template, Is.Not.Null, "模板池里要有 " + templateId);
            var room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            _rooms.Add(room);
            return room;
        }

        private static int CountNamed(Transform root, string name)
        {
            var count = 0;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name) count++;
            }
            return count;
        }

        private static float NearestNamed(Transform root, Vector3 origin, params string[] names)
        {
            var best = float.MaxValue;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (!names.Contains(child.name)) continue;
                var dx = child.position.x - origin.x;
                var dz = child.position.z - origin.z;
                var d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < best) best = d;
            }
            return best;
        }

        private static float NearestNamedToCluster(Transform root, Vector2 cluster, params string[] names)
        {
            var best = float.MaxValue;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (!names.Contains(child.name)) continue;
                var local = root.InverseTransformPoint(child.position);
                var d = Vector2.Distance(cluster, new Vector2(local.x, local.z));
                if (d < best) best = d;
            }
            return best;
        }

        [UnityTest]
        public IEnumerator Catalog_OrigamiWorldRegistered_WithCompleteChineseKeys()
        {
            var content = Bootstrap.Combat.Content;
            Assert.That(content.Worlds.Contains("world.origami"), Is.True, "worlds.json 应登记 world.origami");
            var world = content.Worlds.Get("world.origami");
            Assert.That(world.NameKey, Is.EqualTo("world.origami.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.origami.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.origami.rule.desc"));
            Assert.That(world.Allows(Shards.Core.Difficulty.ViewMode.OverShoulder), Is.True, "折纸世界应启用越肩档");

            var loc = Bootstrap.Localizer;
            foreach (var key in NameKeys)
            {
                Assert.That(loc.HasKey(key), Is.True, "zh-Hans 应有键 " + key);
                var text = loc.Get(key);
                Assert.That(text, Is.Not.Null.And.Not.Empty, key);
                Assert.That(text, Does.Not.Contain("⟦"), key + " 不应缺键回退");
                Assert.That(text, Is.Not.EqualTo(key), key + " 应解析成真实文案");
            }

            var expected = new Dictionary<string, string>
            {
                ["room.origami.combat.a"] = CraneForest,
                ["room.origami.combat.b"] = FoldedValley,
                ["room.origami.combat.c"] = BridgeCourt,
            };
            foreach (var pair in expected)
            {
                Assert.That(content.RoomTemplates.Contains(pair.Key), Is.True, "room_templates 应登记 " + pair.Key);
                var def = content.RoomTemplates.Get(pair.Key);
                Assert.That(def.World, Is.EqualTo("world.origami"));
                Assert.That(def.ViewMode, Is.EqualTo(Shards.Core.Difficulty.ViewMode.OverShoulder));
                Assert.That(def.Functions.Contains(Shards.Core.Difficulty.RoomFunction.Combat), Is.True, pair.Key + " 应含 combat");
                Assert.That(loc.HasKey(def.NameKey), Is.True, "房名键 " + def.NameKey);
                Assert.That(Bootstrap.Layouts.Resolve(pair.Key, Shards.Core.Difficulty.RoomFunction.Combat).Id, Is.EqualTo(pair.Value));
                Assert.That(Bootstrap.RoomTemplates.Find(pair.Value), Is.Not.Null, "rooms/index 应登记 " + pair.Value);
            }

            Assert.That(content.Run.Layers.SelectMany(layer => layer.RoomCategories)
                .Any(c => c.World == "world.origami" && c.ViewMode == Shards.Core.Difficulty.ViewMode.OverShoulder), Is.False,
                "折纸按 D01 属于发售后储备世界,不进入首发五层路线池");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Templates_ScaledWithCoreFactor_AndLayoutsMatchCoreSemantics()
        {
            var scale = Bootstrap.Tuning.Rooms.Scale;
            Assert.That(scale.FactorFor(CraneForest), Is.EqualTo(Factor));
            Assert.That(scale.FactorFor(FoldedValley), Is.EqualTo(Factor));
            Assert.That(scale.FactorFor(BridgeCourt), Is.EqualTo(Factor));
            // 核心层已取消 Templates 白名单：比例因子 ×5 对所有模板生效，折纸世界不再往白名单加条目。
            Assert.That(scale.FactorFor("pastoral.ots.combat.terrace"), Is.EqualTo(Factor), "核心层口径：全部模板统一按 Factor 放大，不再有白名单");
            Assert.That(typeof(RoomScaleConfig).GetField("Templates"), Is.Null, "RoomScaleConfig 不应再有白名单字段");

            foreach (var id in TemplateIds)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat), id + " 折纸三张均为战斗房");
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 应按 ×5 放大");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 场地长宽各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不放大");
                Assert.That(layout.PlayerSpawn.Position, Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)), id);
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                Assert.That(layout.Doors.Select(d => d.Position), Is.EqualTo(raw.Doors.Select(d => d.Position * Factor)), id + " 门位坐标 ×5");
                Assert.That(layout.Platforms.Count, Is.EqualTo(raw.Platforms.Count), id);
                Assert.That(layout.Ramps.Count, Is.EqualTo(raw.Ramps.Count), id);
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(layout.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度补偿回放大前");
                }

                // 核心层口径：战斗房按面积补掩体与中场簇；出现点在原模板基础上最多 +8。
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体，数量不减少");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房按面积生成中场簇");
                foreach (var cluster in layout.MidfieldClusters)
                {
                    Assert.That(layout.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True, id + $" 中场簇 {cluster} 周围应有核心层补的掩体");
                }
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), id + " 战斗房出现点不减少");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 战斗房出现点最多增加 8 个（核心层中场落点簇）");
                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    var expected = raw.EnemySpawns[i].Position;
                    Assert.That(layout.EnemySpawns[i].Position, Is.EqualTo(new Vector3(expected.x * Factor, expected.y, expected.z * Factor)), id + $" 原 enemySpawns[{i}] 水平 ×5、高度不变");
                }
                Assert.That(layout.Doors.Count, Is.EqualTo(4), id + " 1 入口 + 3 出口");
                Assert.That(layout.EnemySpawns.Select(s => s.Position.x).Distinct().Count(), Is.GreaterThan(1), id + " 出现点应分散");

                // ×5 后出生点 30–40 米内必须有掩体,否则越肩近场只剩空地与远处墙面。
                var spawnXZ = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
                var nearCovers = layout.Cover.Count(c => Vector2.Distance(spawnXZ, c.Center) <= 40f);
                var nearestCover = layout.Cover.Min(c => Vector2.Distance(spawnXZ, c.Center));
                Assert.That(nearCovers, Is.GreaterThanOrEqualTo(2), id + " 出生点 40 米内应有至少 2 处掩体(×5 后近场不空旷)");
                Assert.That(nearestCover, Is.LessThanOrEqualTo(40f), id + " 最近掩体应在 40 米内");
                Debug.Log($"[Shards][Origami] near-cover template={id} covers={layout.Cover.Count} within40={nearCovers} nearest={nearestCover:0.0}m clusters={layout.MidfieldClusters.Count} spawns={layout.EnemySpawns.Count}");

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator EachTemplate_Builds_PassesNavigationValidation_AndStaysReachable()
        {
            var originX = 300f;
            foreach (var id in TemplateIds)
            {
                var room = BuildRoom(id, originX);
                originX += 300f;
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(room.World, Is.EqualTo("world.origami"), id);
                Assert.That(room.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), id);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
                Assert.That(room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(12), id + " 出现点应覆盖大场地");
                Assert.That(room.Exits.Count, Is.EqualTo(3), id);
                Assert.That(room.IsReachable(room.PlayerSpawn, room.PlayerSpawn), Is.True, id);
                foreach (var exit in room.Exits)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True, id + " 出生点到出口应可达");
                }
                foreach (var spawn in room.EnemySpawns)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True, id + " 出生点到出现点应可达");
                }
                Assert.That(room.Stats.TotalMilliseconds, Is.LessThan(3000.0 * 0.1), id + " 搭建加烘焙应远低于 3 秒换房时限");
                Debug.Log($"[Shards][Origami] template={id} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                          $"spawns={room.EnemySpawns.Count} objects={room.Stats.ObjectCount} total_ms={room.Stats.TotalMilliseconds:0.0}");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator World_AppliesPaperLight_DressesByArea_AndRestoresOnDispose()
        {
            SpawnPlayer();
            var originX = 300f;
            foreach (var id in TemplateIds)
            {
                var room = BuildRoom(id, originX);
                originX += 300f;
                var baseGravity = Player.Motor.Settings.Gravity;
                var baseJump = Player.Motor.Settings.JumpHeight;
                var oldSky = RenderSettings.skybox;

                var world = new OrigamiWorld(Bootstrap, room, Player);
                yield return null; // 等装饰碰撞体的 Destroy 在帧末生效
                try
                {
                    Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(OrigamiWorld.WorldGravity), id);
                    Assert.That(Player.Motor.Settings.JumpHeight, Is.EqualTo(OrigamiWorld.WorldJumpHeight), id);

                    var scenery = room.PropRoot.Find("Origami Scenery");
                    Assert.That(scenery, Is.Not.Null, id + " 应挂上折纸布景");
                    Assert.That(room.Root.Find(RoomBuilder.SceneryName) == null || !room.Root.Find(RoomBuilder.SceneryName).gameObject.activeSelf,
                        Is.True, id + " 默认布景组应让位给折纸布景");
                    Assert.That(CountNamed(scenery, "Origami Crease"), Is.GreaterThan(0), id + " 应有地面折痕");
                    Assert.That(CountNamed(scenery, "Origami Lantern"), Is.GreaterThan(0), id + " 应有纸灯柱");
                    var scale = room.ScaleFactor;
                    var layout = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id)).Layout;
                    var clusters = layout.MidfieldClusters;
                    Assert.That(clusters.Count, Is.GreaterThan(0), id + " 应有核心层按面积生成的中场簇可供复用");
                    var nearestDeco = float.MaxValue;
                    string[] clusterNames;
                    if (id == CraneForest)
                    {
                        Assert.That(CountNamed(scenery, "Origami Tree Crown"), Is.GreaterThanOrEqualTo(Mathf.Max(6, RoomScaleDensity.AreaCount(2, scale))), id + " 纸树按 RoomScaleDensity 足额生成,不被上限截断");
                        Assert.That(CountNamed(scenery, "Origami Crane"), Is.GreaterThanOrEqualTo(Mathf.Max(8, RoomScaleDensity.AreaCount(3, scale))), id + " 纸鹤按 RoomScaleDensity 足额生成,不被上限截断");
                        nearestDeco = NearestNamed(scenery, room.PlayerSpawn, "Origami Tree Crown", "Origami Crane");
                        Assert.That(nearestDeco, Is.LessThanOrEqualTo(40f), id + " 出生点 40 米内应有布景");
                        clusterNames = new[] { "Origami Tree Crown" };
                    }
                    else if (id == FoldedValley)
                    {
                        Assert.That(CountNamed(scenery, "Origami Peak"), Is.GreaterThanOrEqualTo(Mathf.Max(4, RoomScaleDensity.PerimeterCount(7, scale))), id + " 山脊按 RoomScaleDensity 周长足额生成");
                        Assert.That(CountNamed(scenery, "Origami Fold Rock"), Is.GreaterThanOrEqualTo(Mathf.Max(6, RoomScaleDensity.AreaCount(2, scale))), id + " 谷地折面石丘按 RoomScaleDensity 面积足额生成");
                        nearestDeco = NearestNamed(scenery, room.PlayerSpawn, "Origami Peak", "Origami Fold Rock");
                        Assert.That(nearestDeco, Is.LessThanOrEqualTo(40f), id + " 出生点 40 米内应有布景");
                        clusterNames = new[] { "Origami Fold Rock" };
                    }
                    else
                    {
                        Assert.That(CountNamed(scenery, "Origami Gate Beam"), Is.GreaterThan(0), id + " 纸桥应有纸门楼");
                        Assert.That(CountNamed(scenery, "Origami Court Lantern"), Is.GreaterThanOrEqualTo(Mathf.Max(6, RoomScaleDensity.AreaCount(2, scale))), id + " 院内灯柱按 RoomScaleDensity 面积足额生成");
                        nearestDeco = NearestNamed(scenery, room.PlayerSpawn, "Origami Gate Post", "Origami Court Lantern", "Origami Post Lamp");
                        Assert.That(nearestDeco, Is.LessThanOrEqualTo(40f), id + " 出生点 40 米内应有布景");
                        clusterNames = new[] { "Origami Court Lantern" };
                    }
                    var coveredClusters = clusters.Count(c => NearestNamedToCluster(scenery, c, clusterNames) <= 12f);
                    Assert.That(coveredClusters, Is.GreaterThanOrEqualTo(Mathf.Max(1, clusters.Count / 2)), id + " 至少一半中场簇旁应摆上本世界布景（复用 MidfieldClusters）");
                    Debug.Log($"[Shards][Origami] scenery template={id} trees={CountNamed(scenery, "Origami Tree Crown")} cranes={CountNamed(scenery, "Origami Crane")} peaks={CountNamed(scenery, "Origami Peak")} rocks={CountNamed(scenery, "Origami Fold Rock")} court_lanterns={CountNamed(scenery, "Origami Court Lantern")} clusters={clusters.Count} cluster_deco={coveredClusters} nearest_deco={nearestDeco:0.0}m");

                    Assert.That(scenery.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0), id + " 装饰不应带碰撞体");

                    // 地面用世界空间三向投影的纸材质(以米为单位平铺),放大后密度不变;不随 ×5 放大采样尺度。
                    var ground = room.Root.Find(RoomBuilder.GroundName);
                    var renderer = ground != null ? ground.GetComponent<MeshRenderer>() : null;
                    Assert.That(renderer, Is.Not.Null, id);
                    Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("Shards/Watercolor"), id + " 地面材质应为世界空间投影");
                    Assert.That(renderer.sharedMaterial.GetFloat("_WashScale"), Is.LessThan(30f), id + " 平铺尺度按米写,不随比例放大");
                    Assert.That(renderer.sharedMaterial.GetTexture("_PaperNoise"), Is.Not.Null, id);
                }
                finally
                {
                    world.Dispose();
                }

                yield return null; // 装饰根的 Destroy 在帧末生效
                Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(baseGravity), id + " 离房还原重力");
                Assert.That(Player.Motor.Settings.JumpHeight, Is.EqualTo(baseJump), id + " 离房还原跳跃高度");
                Assert.That(room.PropRoot.Find("Origami Scenery"), Is.Null, id + " 离房不残留折纸布景");
                Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky), id + " 离房还原天空");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator RuleBannerAndPauseRules_UseOrigamiKeysWithoutMissingKeyFallback()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var banner = journey.WorldRuleBanner(PlanForWorld("world.origami", 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.origami.rule.name")), "横幅应取 world.origami.rule.name");
            Assert.That(banner, Does.Not.Contain("⟦"), "横幅不应缺键回退");
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "折纸横幅不应落回田园那句");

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
            var origamiPlan = PlanForWorld("world.origami", originalRoom);
            currentRoomField.SetValue(run, origamiPlan);
            try
            {
                Assert.That(run.CurrentRoom.WorldId, Is.EqualTo("world.origami"));
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "折纸世界下开暂停页不应抛异常");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.origami.name")), "暂停页应显示折纸世界名");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.origami.rule.name")), "暂停页应显示纸轻规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.origami.rule.desc")), "暂停页应显示折纸规则说明");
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
                Assert.That(rules, Is.Not.Null, "折纸世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.origami.name")), "规则页应显示折纸世界名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.origami.rule.desc")), "规则页应显示纸轻规则说明");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
                Assert.That(text, Does.Not.Contain("journey.field.rule"), "折纸规则页不应追加田园提示");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }
            yield return null;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Playtest_Enters_Clears_AndSwitchesBetweenTwoOrigamiRooms()
        {
            var harness = OrigamiPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "折纸试玩入口应能实际进入房间");
            Assert.That(harness.TemplateIds.Count, Is.EqualTo(3), "应找到三张折纸战斗模板");
            var firstId = harness.TemplateId;
            Assert.That(firstId, Is.EqualTo(CraneForest), "按清单顺序第一张是纸鹤林");
            Assert.That(harness.Room, Is.Not.Null);
            Assert.That(harness.Room.ScaleFactor, Is.EqualTo(Factor), "进入的房间应按 ×5 搭建");
            Assert.That(harness.Room.Bounds.size, Is.EqualTo(new Vector3(200f, 6f, 150f)), "纸鹤林 40×30 放大后应为 200×150");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "每个出现点应放出一只敌人");
            Assert.That(harness.Room.PropRoot.Find("Origami Scenery"), Is.Not.Null, "房内应有折纸布景");
            Assert.That(harness.Player.Motor.Settings.Gravity, Is.EqualTo(OrigamiWorld.WorldGravity), "纸轻规则应生效");
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

            // 清房:逐帧结算血量(和敦煌试玩用例同口径,不算真实输入)。
            foreach (var actor in Bootstrap.Enemies.Enemies.ToList())
            {
                if (actor.Unit != null && actor.Unit.Health > 0f) actor.Unit.SetHealth(0f);
                yield return null;
            }
            for (var i = 0; i < 45; i++) yield return null;
            Time.timeScale = 1f;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "清房应生效");
            Assert.That(harness.Room.Exits.Count, Is.EqualTo(3), "应有三扇出口");

            // 走到出口(传送到门前站立点,触发试玩入口的换房判定)。
            frames = 0;
            while (harness.TemplateId == firstId && frames++ < 240)
            {
                if (frames == 1 || frames % 30 == 0)
                {
                    harness.Player.Teleport(harness.Room.Exits[0].StandPosition);
                }
                yield return null;
            }
            Assert.That(harness.TemplateId, Is.Not.EqualTo(firstId), "清房后到出口应换到下一张折纸图");
            Assert.That(harness.SwitchCount, Is.EqualTo(1));
            Assert.That(harness.TemplateId, Is.EqualTo(FoldedValley), "按清单顺序第二张是折纸山谷");
            Assert.That(harness.Room, Is.Not.Null);
            Assert.That(harness.Room.ScaleFactor, Is.EqualTo(Factor));
            Assert.That(harness.Room.Bounds.size, Is.EqualTo(new Vector3(180f, 7f, 180f)), "折纸山谷 36×36 放大后应为 180×180");
            Assert.That(harness.Room.PropRoot.Find("Origami Scenery"), Is.Not.Null, "换房后应有新的折纸布景");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "换房后应放出新一批敌人");
            Assert.That(harness.Player.Motor.Settings.Gravity, Is.EqualTo(OrigamiWorld.WorldGravity), "换房后纸轻仍生效");

            harness.Shutdown();
            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            CraneForest, RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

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
