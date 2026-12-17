using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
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
    /// <summary>
    /// 水彩世界(world.watercolor)的定向验证:登记与中文键、规则横幅与暂停页文案、
    /// 面积 ×25 放大下的数据与导航校验、按面积/周长生成的布景密度与地面世界空间平铺、
    /// 以及三张战斗房的构建/进入/清房/换房实跑。
    /// </summary>
    public sealed class WatercolorWorldTests : GameplayTestBase
    {
        private const float Factor = 5f;
        private static readonly string[] TemplateIds = WatercolorPlaytest.TemplateIds;

        private Material ResolveStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        [UnityTest]
        public IEnumerator Registration_WorldAndTemplates_AllKeysPresent()
        {
            var content = Bootstrap.Combat.Content;
            Assert.That(content.Worlds.Contains("world.watercolor"), Is.True, "worlds.json 应登记 world.watercolor");
            var world = content.Worlds.Get("world.watercolor");
            Assert.That(world.NameKey, Is.EqualTo("world.watercolor.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.watercolor.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.watercolor.rule.desc"));
            Assert.That(world.Allows(ViewMode.OverShoulder), Is.True, "水彩世界应支持越肩档位");

            var loc = Bootstrap.Localizer;
            foreach (var key in new[] { "world.watercolor.name", "world.watercolor.rule.name", "world.watercolor.rule.desc" })
            {
                Assert.That(loc.HasKey(key), Is.True, key + " 应存在于 zh-Hans");
                Assert.That(loc.Get(key), Does.Not.Contain("⟦"));
            }

            Assert.That(loc.Get("world.watercolor.name"), Is.EqualTo("水彩"));
            Assert.That(loc.Get("room.watercolor.combat.a.name"), Is.EqualTo("雨后街心公园"));
            Assert.That(loc.Get("room.watercolor.combat.b.name"), Is.EqualTo("荷塘栈桥"));
            Assert.That(loc.Get("room.watercolor.combat.c.name"), Is.EqualTo("坡地茶园"));

            foreach (var id in new[] { "room.watercolor.combat.a", "room.watercolor.combat.b", "room.watercolor.combat.c" })
            {
                Assert.That(content.RoomTemplates.Contains(id), Is.True, id + " 应登记在 room_templates");
                var def = content.RoomTemplates.Get(id);
                Assert.That(def.World, Is.EqualTo("world.watercolor"));
                Assert.That(def.ViewMode, Is.EqualTo(ViewMode.OverShoulder));
                Assert.That(def.Supports(Shards.Core.Difficulty.RoomFunction.Combat), Is.True);
                Assert.That(loc.HasKey(def.NameKey), Is.True, def.NameKey + " 应存在于 zh-Hans");
            }

            foreach (var id in TemplateIds)
            {
                Assert.That(Bootstrap.RoomTemplates.Find(id), Is.Not.Null, id + " 应在共享布局池中");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator Templates_ScaledFiveTimes_PassDataAndNavigationValidation()
        {
            var signatures = new HashSet<string>();
            foreach (var id in TemplateIds)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                var layout = template.Layout;
                var raw = RoomTestSupport.LoadLayout(id);

                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 应按核心层比例放大 5 倍");
                Assert.That(layout.World, Is.EqualTo("world.watercolor"));
                Assert.That(layout.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 长宽各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高与角色尺度不放大");
                // 核心层按面积给战斗房补中场掩体簇:覆盖数不少于原值,并记录供布景复用的簇中心。
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 放大后掩体覆盖数不应少于原值");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房放大后应有中场掩体簇");
                // 核心层在玩家半场补最多 8 个近场出现点,原有出现点按比例放大在前。
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), id + " 出现点不应少于原值");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 最多追加 8 个中场出现点");
                Assert.That(layout.Platforms.Count, Is.EqualTo(raw.Platforms.Count));
                Assert.That(layout.Ramps.Count, Is.EqualTo(raw.Ramps.Count));

                var issues = new List<Shards.Core.Data.ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, id + " 数据校验: " + RoomTestSupport.Describe(issues));

                Assert.That(signatures.Add(
                    $"{layout.Arena.Size.x}x{layout.Arena.Size.y}|" +
                    string.Join(",", layout.Doors.Select(d => $"{d.Role}@{d.Position.x:0.#}/{d.Position.y:0.#}")) + "|" +
                    $"{layout.Cover.Count}/{layout.Platforms.Count}/{layout.Ramps.Count}"),
                    Is.True, "三个水彩战斗房应是明显不同的布局");

                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                Debug.Log($"[Shards][Watercolor] build {id} scale={room.ScaleFactor} bounds={room.Bounds.size} geoMs={room.Stats.GeometryMilliseconds:0.0} navMs={room.Stats.NavMeshMilliseconds:0.0} totalMs={room.Stats.TotalMilliseconds:0.0} covers={layout.Cover.Count} rawCovers={raw.Cover.Count} clusters={layout.MidfieldClusters.Count} platforms={layout.Platforms.Count} ramps={layout.Ramps.Count} walls={layout.Walls.Count} spawns={room.EnemySpawns.Count} rawSpawns={raw.EnemySpawns.Count} exits={room.Exits.Count}");
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor));
                Assert.That(room.World, Is.EqualTo("world.watercolor"));
                Assert.That(room.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
                Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.01f));
                Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.01f));
                var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(nav, Is.Empty, id + " 房间校验: " + RoomTestSupport.Describe(nav));
                Assert.That(room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), id + " 战斗房至少 8 个敌人出现点");
                Assert.That(room.Exits.Count, Is.EqualTo(3), id + " 战斗房应有 3 扇出口");
                Assert.That(room.Stats.TotalMilliseconds, Is.LessThan(3000.0 * 0.1), id + " 放大后搭建加烘焙仍应远低于 3 秒换房时限");

                // 放大后玩家出生点 30–40 米内要有掩体(不能全退到墙边和中场之外)。
                var nearestCover = float.MaxValue;
                var coversWithinForty = 0;
                foreach (var box in layout.Cover)
                {
                    var distance = DistanceToFootprint(box, room.PlayerSpawn);
                    if (distance < nearestCover) nearestCover = distance;
                    if (distance <= 40f) coversWithinForty++;
                }

                Assert.That(nearestCover, Is.LessThanOrEqualTo(35f), id + $" 最近掩体应进入 30–40 米圈,现在 {nearestCover:0.0} 米");
                Assert.That(coversWithinForty, Is.GreaterThanOrEqualTo(3), id + " 放大后玩家 40 米内至少要有 3 件掩体");
                Debug.Log($"[Shards][Watercolor] near {id} nearestCover={nearestCover:0.0}m coversWithin40={coversWithinForty} coverCount={layout.Cover.Count}");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Scenery_GeneratedByAreaAndPerimeter_GroundStaysWorldSpaceTiled()
        {
            var style = Bootstrap.Rendering.Style;
            style.SetProfile(WatercolorStyles.Profile);
            try
            {
                foreach (var id in TemplateIds)
                {
                    // 放大前:直接搭原始 1:1 布局。
                    var raw = RoomTestSupport.LoadLayout(id);
                    using var plain = RoomBuilder.Build(raw, new RoomBuildContext
                    {
                        Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 400f, Style = ResolveStyle,
                    });
                    using var plainWorld = new WatercolorWorld(Bootstrap, plain, null, 11UL);

                    // 放大后:共享池里已按核心层比例 ×5 的布局,并把布局传给布景以复用中场掩体簇。
                    var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                    using var scaled = template.Build(new RoomBuildContext
                    {
                        Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 900f, Style = ResolveStyle,
                    });
                    using var scaledWorld = new WatercolorWorld(Bootstrap, scaled, template.Layout, 11UL);

                    var plainCount = plainWorld.DecorationCount;
                    var scaledCount = scaledWorld.DecorationCount;
                    var areaX = Factor * Factor;

                    Assert.That(plainCount, Is.GreaterThan(0), id + " 未放大时也应有按面积/周长生成的装饰");
                    Assert.That(scaledCount, Is.GreaterThanOrEqualTo(200), id + " 放大后装饰件数应足够填满房间");
                    // 布景数量没有上限:×5 算出来的件数不会被截断(对照油画厚涂被砍到 240 的问题)。
                    Assert.That(scaledCount, Is.GreaterThan(240), id + " ×5 的装饰数量不应被上限截断");
                    Assert.That(scaledCount, Is.GreaterThanOrEqualTo(plainCount * 18), id + " 放大后装饰件数应随面积成倍增长(面积 ×" + areaX + ")");
                    Assert.That(scaledWorld.BatchCount, Is.LessThanOrEqualTo(12), "同材质合并后渲染批次应保持个位数");

                    // 布景应与房间同处一地:房间原点偏移时布景顶点不能被再平移一次(否则实拍里全在画外)。
                    var sceneryRoot = scaled.PropRoot.Find("Watercolor Scenery");
                    Assert.That(sceneryRoot, Is.Not.Null, id + " 放大后应挂上水彩布景节点");
                    var sceneryBounds = new Bounds(scaled.Bounds.center, scaled.Bounds.size);
                    sceneryBounds.Expand(8f);
                    var sceneryRenderers = sceneryRoot.GetComponentsInChildren<MeshRenderer>();
                    Assert.That(sceneryRenderers.Length, Is.GreaterThan(0), id + " 布景应产出可渲染网格");
                    foreach (var renderer in sceneryRenderers)
                    {
                        Assert.That(sceneryBounds.Contains(renderer.bounds.center), Is.True,
                            id + $" 布景 {renderer.name} 应落在房间范围内,现在中心在 {renderer.bounds.center}");
                    }

                    // 放大后玩家出生点 30–40 米内要有布景(越肩实拍里近处不能是空地)。
                    var nearestDecoration = float.MaxValue;
                    var decorationsWithinForty = 0;
                    foreach (var decoration in scaledWorld.Decorations)
                    {
                        var distance = Vector3.Distance(decoration, scaled.PlayerSpawn);
                        if (distance < nearestDecoration) nearestDecoration = distance;
                        if (distance <= 40f) decorationsWithinForty++;
                    }

                    Assert.That(nearestDecoration, Is.LessThanOrEqualTo(30f), id + $" 最近布景应在 30 米内,现在 {nearestDecoration:0.0} 米");
                    Assert.That(decorationsWithinForty, Is.GreaterThanOrEqualTo(15), id + $" 放大后玩家 40 米内应有成片布景,现在 {decorationsWithinForty} 件");

                    // 布景复用核心层的中场掩体簇:每个簇中心 4.5 米内都要有本世界的装饰(核心层只在簇外围摆掩体)。
                    var clusterShort = 0;
                    foreach (var cluster in template.Layout.MidfieldClusters)
                    {
                        var center = scaled.Origin + new Vector3(cluster.x, 0f, cluster.y);
                        var covered = false;
                        foreach (var decoration in scaledWorld.Decorations)
                        {
                            var dx = decoration.x - center.x;
                            var dz = decoration.z - center.z;
                            if (dx * dx + dz * dz <= 4.5f * 4.5f) { covered = true; break; }
                        }

                        if (!covered) clusterShort++;
                    }

                    Assert.That(template.Layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 应有中场掩体簇");
                    Assert.That(clusterShort, Is.EqualTo(0), id + $" 每个中场簇 4.5 米内都应补上水彩装饰,缺 {clusterShort} 个");
                    Debug.Log($"[Shards][Watercolor] decor {id} plain={plainCount} scaled={scaledCount} nearest={nearestDecoration:0.0}m within40={decorationsWithinForty} batches={scaledWorld.BatchCount} clusters={template.Layout.MidfieldClusters.Count}");

                    var plainDensity = plainCount / (raw.Arena.Size.x * raw.Arena.Size.y);
                    var scaledDensity = scaledCount / (scaled.Bounds.size.x * scaled.Bounds.size.z);
                    Assert.That(scaledDensity, Is.GreaterThan(plainDensity * 0.6f), id + " 放大后单位面积装饰密度不应明显下降");

                    // 地面:水彩着色器按世界空间三向投影取样,平铺尺度不随房间放大而改 → 放大后不粗不糊。
                    var plainGround = plain.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    var scaledGround = scaled.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(scaledGround.shader.name, Does.Contain("Watercolor"), id + " 地面应走水彩着色器");
                    Assert.That(scaledGround.shader.name, Is.EqualTo(plainGround.shader.name));
                    Assert.That(scaledGround.HasProperty("_WashScale"), Is.True);
                    Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(plainGround.GetFloat("_WashScale")).Within(0.001f),
                        "放大前后地面洗色尺度(米)一致:着色器按世界空间取样,不依赖 UV 拉伸");
                    Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(14f).Within(0.001f), "洗色尺度取水彩档案配方值 14 米");
                    yield return null;
                }
            }
            finally
            {
                style.SetProfile(WorldStyles.CreatePastoral());
            }
        }

        [UnityTest]
        public IEnumerator RuleBanner_AndPausePage_ShowWatercolorWording_NoMissingKeys()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var loc = Bootstrap.Localizer;

            var banner = journey.WorldRuleBanner(PlanForWorld("world.watercolor", 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.watercolor.rule.name")), "新增世界应取 WorldId+.rule.name 的规则名");
            Assert.That(banner, Is.EqualTo("晕染"));
            Assert.That(banner, Does.Not.Contain("⟦"));
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "不得回退到田园旧横幅");

            // 既有三档文案不受影响。
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1)), Is.EqualTo(loc.Get("journey.field.rule")));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.papercut", 1)), Is.EqualTo(loc.Get("journey.field.rule.papercut")));

            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            Assert.That(journey.InControl, Is.True, "开局后应取得控制");

            var run = journey.Run;
            var roomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(roomField, Is.Not.Null);
            var original = run.CurrentRoom;
            roomField.SetValue(run, PlanForWorld("world.watercolor", original));
            try
            {
                Assert.That(journey.Run.CurrentRoom.WorldId, Is.EqualTo("world.watercolor"));
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "水彩世界下应能打开暂停页");

                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.watercolor.name")), "暂停页应显示水彩世界名");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.watercolor.rule.name")), "暂停页应显示规则名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.watercolor.rule.desc")), "暂停页规则说明应为水彩文案");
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
                Assert.That(rules, Is.Not.Null, "水彩世界下应能打开规则页");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.watercolor.name")), "规则页应显示水彩世界名");
                Assert.That(text, Does.Contain(loc.Get("world.watercolor.rule.name")), "规则页应显示规则名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.watercolor.rule.desc")), "规则页应显示水彩规则说明");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
                Assert.That(text, Does.Not.Contain("journey.rules.tip"), "田园专属提示不应出现在水彩规则页");
            }
            finally
            {
                roomField.SetValue(run, original);
            }
        }

        [UnityTest]
        public IEnumerator Playtest_BuildsEntersClearsAndSwitchesAllThreeTemplates()
        {
            var harness = WatercolorPlaytest.Install(Bootstrap);
            try
            {
                var frames = 0;
                while (!harness.Entered && frames++ < 900) yield return null;
                Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入水彩房间");
                Assert.That(harness.TemplateId, Is.EqualTo(TemplateIds[0]));
                Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

                for (var round = 0; round < TemplateIds.Length; round++)
                {
                    var id = TemplateIds[round];
                    Assert.That(harness.TemplateId, Is.EqualTo(id), $"第 {round + 1} 间应是 {id}");
                    var room = harness.Room;
                    Assert.That(room, Is.Not.Null);
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id + " 应按核心层比例 ×5 放大");
                    var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(nav, Is.Empty, id + " 房间校验应通过: " + RoomTestSupport.Describe(nav));
                    Assert.That(room.Bounds.size.x, Is.EqualTo(Factor * (id.Contains("rainpark") ? 40f : id.Contains("lotuswalk") ? 44f : 38f)).Within(0.01f));
                    Assert.That(harness.World, Is.Not.Null, id + " 应挂上水彩世界");
                    Assert.That(harness.World.DecorationCount, Is.GreaterThanOrEqualTo(200), id + " 放大后应有按面积/周长生成的布景");
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.GreaterThan(0), id + " 入房后应放出敌人");
                    Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.EqualTo(WatercolorStyles.WatercolorId), "入房应切到水彩风格档案");
                    for (var i = 0; i < 10; i++) yield return null;

                    // 清房:逐个结算血量(不算真实输入,与敦煌试玩验收同一披露口径)。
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
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), id + " 清房应生效");
                    for (var i = 0; i < 240 && !harness.Cleared; i++) yield return null;
                    Assert.That(harness.Cleared, Is.True, id + " 清房后应满足换房条件");

                    // 换房:站到出口站立点,入口的循环在 Update 里换到下一间水彩房。
                    var exit = room.Exits[0].StandPosition;
                    harness.Player.Teleport(exit);
                    var next = TemplateIds[(round + 1) % TemplateIds.Length];
                    frames = 0;
                    while (harness.TemplateId == id && frames++ < 300) yield return null;
                    Assert.That(harness.TemplateId, Is.EqualTo(next), id + " 清房后走到出口应换到下一间房 " + next);
                    Assert.That(harness.World, Is.Not.Null, next + " 换房后应重建水彩世界");
                    yield return null;
                }
            }
            finally
            {
                harness.Shutdown();
            }

            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
            Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.EqualTo(WorldStyles.PastoralId), "离房后风格档案应还原为田园");
        }

        /// <summary>点到轴对齐(或绕 Y 旋转)盒体底面投影的距离;点在盒内时为 0。</summary>
        private static float DistanceToFootprint(RoomBox box, Vector3 point)
        {
            var dx = point.x - box.Center.x;
            var dz = point.z - box.Center.y;
            if (Mathf.Abs(box.Yaw) > 0.001f)
            {
                var radians = -box.Yaw * Mathf.Deg2Rad;
                var cos = Mathf.Cos(radians);
                var sin = Mathf.Sin(radians);
                var rx = dx * cos - dz * sin;
                var rz = dx * sin + dz * cos;
                dx = rx;
                dz = rz;
            }

            var ox = Mathf.Max(Mathf.Abs(dx) - box.Size.x * 0.5f, 0f);
            var oz = Mathf.Max(Mathf.Abs(dz) - box.Size.y * 0.5f, 0f);
            return Mathf.Sqrt(ox * ox + oz * oz);
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "watercolor.ots.combat.rainpark", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        // RoomPlan 构造器在核心程序集里是 internal(测试程序集无 InternalsVisibleTo),用反射按公开属性组一份真实计划(同敦煌用例)。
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
