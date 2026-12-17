using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 油画厚涂世界(world.impasto)的实跑验收:世界登记与中文键、规则横幅、×5 构建/导航校验、
    /// 场景装饰按面积/周长生成与离房还原、试玩入口的进入/清房/换房。
    /// </summary>
    public sealed class ImpastoWorldTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private static readonly string[] Templates =
        {
            "impasto.ots.combat.wheat-slope",
            "impasto.ots.combat.harbor-quay",
            "impasto.ots.combat.garden-court",
        };

        [UnityTest]
        public IEnumerator WorldRegistration_Keys_AndBanner_ResolveImpastoWithoutFallback()
        {
            var content = Bootstrap.Combat.Content;
            Assert.That(content.Worlds.Contains(ImpastoWorld.Id), Is.True, "world.impasto 应登记在内容库世界表里");
            var world = content.Worlds.Get(ImpastoWorld.Id);
            Assert.That(world.NameKey, Is.EqualTo("world.impasto.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.impasto.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.impasto.rule.desc"));

            var loc = Bootstrap.Localizer;
            var keys = new[]
            {
                "world.impasto.name", "world.impasto.rule.name", "world.impasto.rule.desc",
                "room.impasto.combat.a.name", "room.impasto.combat.b.name", "room.impasto.combat.c.name",
            };
            foreach (var key in keys)
            {
                Assert.That(loc.HasKey(key), Is.True, "缺中文键: " + key);
                var text = loc.Get(key);
                Assert.That(text, Is.Not.Empty.And.Not.Contain("⟦"), key + " 应解析成真实文案而不是键名占位");
            }

            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var banner = journey.WorldRuleBanner(PlanForWorld("world.impasto", 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.impasto.rule.name")), "新增世界应取 WorldId + .rule.name 的规则名");
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "厚涂横幅不应落回田园旧文案");
            Assert.That(banner, Does.Not.Contain("⟦"));

            // 既有三档口径不变:田园仍取旧横幅,剪纸仍取整句,水墨仍取 crossing.ink。
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.pastoral", 1)), Is.EqualTo(loc.Get("journey.field.rule")));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.papercut", 1)), Is.EqualTo(loc.Get("journey.field.rule.papercut")));
            Assert.That(journey.WorldRuleBanner(PlanForWorld("world.ink", 1)), Is.EqualTo(loc.Get("crossing.ink")));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pause_And_Rules_Pages_ShowImpastoWording()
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
            var loc = Bootstrap.Localizer;

            // 把当前房间换成 world.impasto 的真实计划,其余字段沿用当前房间,让暂停页与规则页按当前世界取文案。
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var originalRoom = run.CurrentRoom;
            currentRoomField.SetValue(run, PlanForWorld("world.impasto", originalRoom));
            try
            {
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "厚涂世界下应能打开暂停页");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.impasto.name")), "暂停页应显示世界名「油画厚涂」");
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.impasto.rule.name")), "暂停页应显示规则名「厚涂」");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.impasto.rule.desc")), "暂停页规则说明应是厚涂世界的文案");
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
                Assert.That(rules, Is.Not.Null, "厚涂世界下应能打开规则页");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.impasto.name")), "规则页应显示世界名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.impasto.rule.desc")), "规则页应显示厚涂规则说明");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
                Assert.That(text, Does.Not.Contain(Bootstrap.Ui.Text.Format("journey.rules.tip")), "journey.rules.tip 只在田园规则页追加");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }
        }

        [UnityTest]
        public IEnumerator Templates_ScaleToFive_AndPassBuildAndNavigationValidation()
        {
            foreach (var id in Templates)
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id + " 应登记在主模板目录");
                var raw = RoomTestSupport.LoadLayout(id);
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应按核心层统一口径 ×5 放大");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * 5f), id);
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * 5f), id);

                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 400f });
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f), id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.5f), id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.5f), id);
                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, id + " ×5 房间导航校验: " + RoomTestSupport.Describe(issues));
                    Debug.Log($"[Shards][Impasto] build+nav ok template={id} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                              $"total_ms={room.Stats.TotalMilliseconds:0.0} navmesh_ms={room.Stats.NavMeshMilliseconds:0.0}");
                }
                finally
                {
                    room.Dispose();
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Scenery_Decorations_FollowAreaAndPerimeter_AndDisposeRestoresRoom()
        {
            const string id = "impasto.ots.combat.wheat-slope";
            var template = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(id);
            var raw = RoomTestSupport.LoadLayout(id);
            using var baseRoom = RoomBuilder.Build(raw, new RoomBuildContext { Config = new RoomBuildConfig(), Origin = Vector3.right * 600f });
            using var scaledRoom = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 900f });

            var oldSky = RenderSettings.skybox;
            var camera = Bootstrap.MainCamera;
            var oldFlags = camera.clearFlags;
            ImpastoWorld baseWorld = null;
            ImpastoWorld scaledWorld = null;
            try
            {
                baseWorld = new ImpastoWorld(Bootstrap, baseRoom);
                scaledWorld = new ImpastoWorld(Bootstrap, scaledRoom);
                Assert.That(baseRoom.PropRoot.Find("Impasto Scenery"), Is.Not.Null, "厚涂装饰应挂在房间布景根下");
                Assert.That(scaledRoom.PropRoot.Find("Impasto Scenery"), Is.Not.Null);
                Assert.That(RenderSettings.skybox, Is.Not.EqualTo(oldSky), "厚涂天空应接管");
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox), "相机清屏应切到天空盒");

                var baseW = raw.Arena.Size.x;
                var baseD = raw.Arena.Size.y;
                var basePerimeter = 2f * (baseW + baseD);
                var scaledW = baseW * Factor;
                var scaledD = baseD * Factor;

                // 数量口径(核心层 RoomScaleDensity,不设硬上限):
                // 色块 = max(12, 面积密度每 70 ㎡ 1 块);棱脊 = max(8, 周长密度 每 5m 1 条);笔触带 = 每面墙基础每 4m 一条按 PerimeterCount 换算。
                var expectedBaseDabs = Mathf.Max(12, RoomScaleDensity.FromArea(1f / 70f, new Vector2(baseW, baseD)));
                var expectedScaledDabs = Mathf.Max(12, RoomScaleDensity.FromArea(1f / 70f, new Vector2(scaledW, scaledD)));
                var baseRidgeSeed = Mathf.Max(8, Mathf.RoundToInt(basePerimeter / 5f));
                var expectedBaseRidges = Mathf.Max(8, RoomScaleDensity.PerimeterCount(baseRidgeSeed, 1f));
                var expectedScaledRidges = Mathf.Max(8, RoomScaleDensity.PerimeterCount(baseRidgeSeed, Factor));
                var baseWidthBands = Mathf.Max(1, RoomScaleDensity.PerimeterCount(Mathf.Max(1, Mathf.RoundToInt(baseW / 4f)), 1f));
                var baseDepthBands = Mathf.Max(1, RoomScaleDensity.PerimeterCount(Mathf.Max(1, Mathf.RoundToInt(baseD / 4f)), 1f));
                var scaledWidthBands = Mathf.Max(1, RoomScaleDensity.PerimeterCount(Mathf.Max(1, Mathf.RoundToInt(baseW / 4f)), Factor));
                var scaledDepthBands = Mathf.Max(1, RoomScaleDensity.PerimeterCount(Mathf.Max(1, Mathf.RoundToInt(baseD / 4f)), Factor));
                var expectedBaseBands = 2 * baseWidthBands + 2 * baseDepthBands;
                var expectedScaledBands = 2 * scaledWidthBands + 2 * scaledDepthBands;

                Assert.That(baseWorld.DabCount, Is.EqualTo(expectedBaseDabs), "基础房色块数量按面积密度");
                Assert.That(scaledWorld.DabCount, Is.EqualTo(expectedScaledDabs), "×5 房色块数量按面积密度（不截断）");
                Assert.That(scaledWorld.DabCount, Is.GreaterThan(240), "×5 房色块数量不设 240 硬上限");
                Assert.That(baseWorld.RidgeCount, Is.EqualTo(expectedBaseRidges), "基础房棱脊数量按周长密度");
                Assert.That(scaledWorld.RidgeCount, Is.EqualTo(expectedScaledRidges), "×5 房棱脊数量按周长密度（不截断）");
                Assert.That(baseWorld.BandCount, Is.EqualTo(expectedBaseBands), "基础房笔触带按墙长每 4m 一条");
                Assert.That(scaledWorld.BandCount, Is.EqualTo(expectedScaledBands), "×5 房笔触带按 PerimeterCount 换算");
                Assert.That(baseWorld.DecorationScale, Is.EqualTo(1f), "基础房装饰尺寸比例 1");
                Assert.That(scaledWorld.DecorationScale, Is.EqualTo(Factor), "×5 房装饰尺寸随房间放大 5 倍");
                Assert.That(baseWorld.MidfieldClusterCount, Is.Zero, "基础房没有核心层补的中场簇");
                var clusterCount = template.Layout.MidfieldClusters.Count;
                Assert.That(clusterCount, Is.GreaterThanOrEqualTo(3), "×5 战斗房应生成中场掩体簇");
                Assert.That(scaledWorld.MidfieldClusterCount, Is.EqualTo(clusterCount), "布景应复用核心层 RoomLayout.MidfieldClusters");
                Assert.That(baseWorld.ClusterDecorationCount, Is.Zero, "基础房不在中场簇旁摆装饰");
                Assert.That(scaledWorld.ClusterDecorationCount, Is.GreaterThanOrEqualTo(clusterCount * 4), "×5 房应在每个中场簇旁摆色块与棱脊");
                Assert.That(scaledWorld.DecorationCount, Is.GreaterThan(baseWorld.DecorationCount * 5), "×5 后装饰总数成倍增加");

                var ground = scaledRoom.Root.Find(RoomBuilder.GroundName).GetComponentInChildren<MeshRenderer>();
                Assert.That(ground.sharedMaterial.name, Does.StartWith("Impasto Ground"), "地面材质应换成厚涂颜料");
                Debug.Log($"[Shards][Impasto] scenery base dabs={baseWorld.DabCount} ridges={baseWorld.RidgeCount} bands={baseWorld.BandCount} scale={baseWorld.DecorationScale} clusters={baseWorld.MidfieldClusterCount} clusterDecor={baseWorld.ClusterDecorationCount} " +
                          $"scaled dabs={scaledWorld.DabCount} ridges={scaledWorld.RidgeCount} bands={scaledWorld.BandCount} scale={scaledWorld.DecorationScale} clusters={scaledWorld.MidfieldClusterCount} clusterDecor={scaledWorld.ClusterDecorationCount}");

                scaledWorld.Dispose();
                baseWorld.Dispose();
                scaledWorld = null;
                baseWorld = null;
                yield return null;

                Assert.That(scaledRoom.PropRoot.Find("Impasto Scenery"), Is.Null, "离房不残留厚涂装饰");
                Assert.That(ground.sharedMaterial.name, Does.Not.StartWith("Impasto"), "离房还原地面材质");
                Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky), "离房还原天空盒");
                Assert.That(camera.clearFlags, Is.EqualTo(oldFlags), "离房还原相机清屏");
            }
            finally
            {
                scaledWorld?.Dispose();
                baseWorld?.Dispose();
                RenderSettings.skybox = oldSky;
                camera.clearFlags = oldFlags;
            }
        }

        [UnityTest]
        public IEnumerator Playtest_EntersRoom_ClearsEnemies_AndSwitchesToNextRoom()
        {
            var harness = ImpastoPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "厚涂试玩入口应能实际进入房间");
            Assert.That(harness.TemplateIds.Count, Is.GreaterThanOrEqualTo(2), "至少有 2 个厚涂战斗房模板");
            Assert.That(harness.TemplateIds, Is.EquivalentTo(Templates), "试玩入口应遍历全部厚涂战斗房");
            Assert.That(harness.Room.ScaleFactor, Is.EqualTo(5f), "试玩入口进入的是核心层统一 ×5 后的房间");
            Assert.That(harness.World, Is.Not.Null, "厚涂世界规则应挂上");
            Assert.That(harness.World.DecorationCount, Is.GreaterThan(0), "厚涂装饰应已生成");
            Assert.That(harness.World.MidfieldClusterCount, Is.GreaterThanOrEqualTo(3), "试玩的 ×5 房间应复用核心层中场簇");
            Assert.That(harness.World.ClusterDecorationCount, Is.GreaterThan(0), "中场簇旁应摆上厚涂装饰");
            Assert.That(RoomValidator.Validate(harness.Room, Bootstrap.Tuning.Rooms), Is.Empty, "进入的房间应通过导航校验");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "每个出现点放出一只共享池敌人");
            var firstId = harness.TemplateId;
            var secondId = harness.TemplateIds.First(other => other != firstId);
            for (var i = 0; i < 30; i++) yield return null;

            // 真实输入:按住 W 前进,角色应真的移动。
            var player = harness.Player;
            var before = player.Position;
            Press(Keyboard.wKey);
            for (var i = 0; i < 30; i++) yield return null;
            Release(Keyboard.wKey);
            Assert.That(Vector3.Distance(before, player.Position), Is.GreaterThan(0.5f), "W 应在真实输入下推动角色");

            // 清房:逐帧把敌人血量清零(与敦煌试玩用例同口径;不算真实输入,已披露在交付说明里)。
            foreach (var actor in Bootstrap.Enemies.Enemies)
            {
                if (actor.Unit != null && actor.Unit.Health > 0f) actor.Unit.SetHealth(0f);
                yield return null;
            }

            for (var i = 0; i < 30; i++) yield return null;
            Time.timeScale = 1f;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "清房应生效");

            // 真实输入:贴出口内侧朝出口走,清房后试玩入口应换到下一张厚涂图。
            var exit = harness.Room.Exits[0].StandPosition;
            var standDir = harness.Room.Bounds.center - exit;
            standDir.y = 0f;
            standDir.Normalize();
            player.Teleport(exit + standDir * 1.2f);
            player.SnapFacing(-standDir);
            yield return null;

            // 模拟输入实测映射:W=-Z、D=+Z、A=+X、S=-X(世界轴固定)。按出口方向解算单键,每 30 帧脉冲一次。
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

            ButtonControl held = Keyboard.wKey;
            frames = 0;
            while (harness.TemplateId == firstId && frames++ < 900)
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
            Assert.That(harness.TemplateId, Is.Not.EqualTo(firstId), "清房后走到出口应换到下一张图");
            Assert.That(harness.TemplateId, Is.EqualTo(secondId), "换房顺序应沿模板清单前进");
            Assert.That(harness.Room.ScaleFactor, Is.EqualTo(5f), "换到的房间同样按 ×5 放大");
            Assert.That(RoomValidator.Validate(harness.Room, Bootstrap.Tuning.Rooms), Is.Empty, "换到的房间应通过导航校验");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "换房后重新按出现点放怪");
            Debug.Log($"[Shards][Impasto] playtest switched {firstId} -> {harness.TemplateId} scale={harness.Room.ScaleFactor}");
            harness.Shutdown();
            yield return null;
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId, Shards.Core.Difficulty.ViewMode.OverShoulder,
            "impasto.ots.combat.wheat-slope", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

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
