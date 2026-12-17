using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using RoomFunction = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 皮影戏世界(world.shadowplay)的定向验证:世界登记与中文键、规则横幅与暂停/规则页文案、
    /// 三个战斗房模板在核心层统一 ×5 比例下的尺寸/校验/建房/导航与核心补掩体/中场簇/落点、
    /// 布景按 RoomScaleDensity 无上限换算并复用 MidfieldClusters、借光规则与离房还原,以及真实旅程进房清房换房。
    /// </summary>
    public sealed class ShadowPlayWorldTests : GameplayTestBase
    {
        private const string WorldId = "world.shadowplay";

        private static readonly (string Layout, string Plan, Vector2 Base, float WallHeight)[] Templates =
        {
            ("shadowplay.ots.combat.stage-backstage", "room.shadowplay.combat.a", new Vector2(40f, 30f), 6.5f),
            ("shadowplay.ots.combat.lantern-corridor", "room.shadowplay.combat.b", new Vector2(46f, 24f), 6f),
            ("shadowplay.ots.combat.prop-vault", "room.shadowplay.combat.c", new Vector2(36f, 32f), 7f),
        };

        [UnityTest]
        public IEnumerator World_RegisteredWithCompleteKeys_AndBannerUsesRuleName()
        {
            var content = Bootstrap.Combat.Content;
            var loc = Bootstrap.Localizer;
            Assert.That(content.Worlds.Contains(WorldId), Is.True, "worlds.json 应登记 world.shadowplay");
            Assert.That(content.Worlds.TryGet(WorldId, out var world), Is.True);
            Assert.That(world.NameKey, Is.EqualTo("world.shadowplay.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.shadowplay.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.shadowplay.rule.desc"));
            Assert.That(world.Allows(ViewMode.OverShoulder), Is.True, "世界应允许越肩档位");

            foreach (var key in new[]
            {
                "world.shadowplay.name", "world.shadowplay.rule.name", "world.shadowplay.rule.desc",
                "room.shadowplay.combat.a.name", "room.shadowplay.combat.b.name", "room.shadowplay.combat.c.name",
            })
            {
                Assert.That(loc.HasKey(key), Is.True, "中文键缺失会让界面回退成键名: " + key);
                Assert.That(loc.Get(key), Does.Not.Contain("⟦"), key + " 应解析成真实文案");
                Assert.That(loc.Get(key), Is.Not.EqualTo(key));
            }

            Assert.That(loc.Get("world.shadowplay.name"), Is.EqualTo("皮影戏"));
            Assert.That(loc.Get("world.shadowplay.rule.name"), Is.EqualTo("借光"));

            foreach (var item in Templates)
            {
                Assert.That(content.RoomTemplates.TryGet(item.Plan, out var def), Is.True, item.Plan + " 应登记在 room_templates.json");
                Assert.That(def.World, Is.EqualTo(WorldId));
                Assert.That(def.ViewMode, Is.EqualTo(ViewMode.OverShoulder));
                Assert.That(def.NameKey, Is.EqualTo(item.Plan + ".name"));
                var template = Bootstrap.RoomTemplates.Find(item.Layout);
                Assert.That(template, Is.Not.Null, item.Layout + " 应在模板池里");
                Assert.That(template.World, Is.EqualTo(WorldId));
            }

            // 规则横幅:新增世界走 WorldId + ".rule.name" 通用取值,缺键才有 HasKey 回退。
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var banner = journey.WorldRuleBanner(PlanForWorld(WorldId, 1));
            Assert.That(banner, Is.EqualTo(loc.Get("world.shadowplay.rule.name")));
            Assert.That(banner, Is.EqualTo("借光"));
            Assert.That(banner, Does.Not.Contain("⟦"));
            Assert.That(banner, Is.Not.EqualTo(loc.Get("journey.field.rule")), "不应回退到田园旧横幅");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Templates_ScaleByFive_ValidateBuildAndPassRoomValidation()
        {
            foreach (var item in Templates)
            {
                var raw = RoomTestSupport.LoadLayout(item.Layout);
                Assert.That(raw.Arena.Size, Is.EqualTo(item.Base), item.Layout + " 基础尺寸");
                Assert.That(raw.Arena.WallHeight, Is.EqualTo(item.WallHeight), item.Layout + " 墙高");
                Assert.That(raw.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), item.Layout + " 敌人出现点至少 8 个(为放大后多波次留足落点)");

                // 放大前的基础布局本身也要通过数据校验。
                var baseIssues = RoomTestSupport.ValidateLayout(raw, Bootstrap.Tuning.Rooms);
                Assert.That(baseIssues, Is.Empty, item.Layout + " 基础布局: " + RoomTestSupport.Describe(baseIssues));

                var template = Bootstrap.RoomTemplates.Find(item.Layout) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, item.Layout + " 应是布局模板");
                var scaled = template.Layout;
                // 核心层已取消 RoomScaleConfig 白名单:全部模板统一按同一比例放大(皮影戏 3 个模板自然包含在内)。
                Assert.That(Bootstrap.Tuning.Rooms.Scale.FactorFor("pastoral.ots.start.meadow"), Is.EqualTo(5f), "核心层应已取消白名单,非皮影戏模板同样放大");
                Assert.That(scaled.ScaleFactor, Is.EqualTo(5f), item.Layout + " 应按 ×5 放大(核心层统一比例)");
                Assert.That(scaled.Arena.Size, Is.EqualTo(item.Base * 5f), item.Layout + " 放大后应是基础尺寸的 5 倍");
                Assert.That(scaled.Arena.WallHeight, Is.EqualTo(item.WallHeight), item.Layout + " 只放长宽,墙高不变");
                Assert.That(scaled.Doors.Count, Is.EqualTo(raw.Doors.Count), item.Layout + " 门位数量不变");
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(scaled.Doors[i].Position, Is.EqualTo(raw.Doors[i].Position * 5f), item.Layout + $" 门位 {i} 应水平 ×5");
                }

                // 出现点:核心层保持模板原落点(水平 ×5)并至多补 8 个中场落点(战斗房 >= 原值且 <= 原值+8)。
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), item.Layout + " 出现点不应减少");
                Assert.That(scaled.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), item.Layout + " 核心层至多补 8 个中场落点");
                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    var p = raw.EnemySpawns[i].Position;
                    Assert.That(scaled.EnemySpawns[i].Position, Is.EqualTo(new Vector3(p.x * 5f, p.y, p.z * 5f)), item.Layout + $" 原出现点 {i} 应水平 ×5");
                }

                // 核心层按面积补中场掩体簇(只对战斗房生效)。
                Assert.That(scaled.Cover.Count, Is.GreaterThan(raw.Cover.Count), item.Layout + " 战斗房应按面积补中场掩体");
                Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), item.Layout + " 放大后应按面积生成若干中场簇");
                foreach (var cluster in scaled.MidfieldClusters)
                {
                    var c = cluster;
                    Assert.That(scaled.Cover.Any(box => Vector2.Distance(box.Center, c) < 7f), Is.True, item.Layout + $" 中场簇 {c} 周围应有掩体");
                }

                // 放大后的布局校验不再被边长/坡度/间距拒绝。
                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(scaled, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, item.Layout + " 放大后数据校验: " + RoomTestSupport.Describe(issues));

                // 按放大后的布局建房,再过房间级校验(导航与可达性)。
                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f));
                    Assert.That(room.Bounds.size.x, Is.EqualTo(item.Base.x * 5f).Within(0.05f), item.Layout + " 建房后的宽度");
                    Assert.That(room.Bounds.size.z, Is.EqualTo(item.Base.y * 5f).Within(0.05f), item.Layout + " 建房后的长度");
                    var roomIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(roomIssues, Is.Empty, item.Layout + " 房间校验: " + RoomTestSupport.Describe(roomIssues));
                    Assert.That(room.Stats.TotalMilliseconds, Is.LessThan(3000.0 * 0.5), item.Layout + " 搭建加烘焙应在换房时限内");
                    Debug.Log($"[Shards][ShadowPlay] template={item.Layout} base={item.Base.x}x{item.Base.y} scaled={room.Bounds.size.x}x{room.Bounds.size.z} " +
                              $"scale={room.ScaleFactor} spawns={room.EnemySpawns.Count} doors={room.Doors.Count} " +
                              $"objects={room.Stats.ObjectCount} total_ms={room.Stats.TotalMilliseconds:0.0}");
                    yield return null;
                }
                finally
                {
                    room.Dispose();
                }
            }
        }

        [UnityTest]
        public IEnumerator Scenery_CountsScaleByPerimeterDensity_AndMidfieldClustersAreDressed()
        {
            SpawnPlayer();

            // 灯影长廊:基础尺寸与 ×5 房间各跑一遍皮影戏布景,比较外墙灯笼/剪影候选数与中场簇装饰。
            var corridor = "shadowplay.ots.combat.lantern-corridor";
            var rawCorridor = RoomTestSupport.LoadLayout(corridor);
            using (var baseRoom = RoomBuilder.Build(rawCorridor, new RoomBuildContext
                   {
                       Config = Bootstrap.Tuning.Rooms,
                       Origin = Vector3.right * 600f,
                       Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                   }))
            using (var baseWorld = new ShadowPlayWorld(Bootstrap, baseRoom, Player, 1UL))
            {
                Assert.That(baseWorld.ClusterDecorationCount, Is.Zero, "基础尺寸房间没有核心层中场簇,不摆簇装饰");
                var expectedLanterns = RoomScaleDensity.PerimeterCount(baseWorld.LanternCandidateCount, 5f);
                var expectedSilhouettes = RoomScaleDensity.PerimeterCount(baseWorld.SilhouetteCandidateCount, 5f);
                var template = Bootstrap.RoomTemplates.Find(corridor) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null);
                using var scaledRoom = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 900f });
                using var scaledWorld = new ShadowPlayWorld(Bootstrap, scaledRoom, Player, 1UL);
                Assert.That(scaledWorld.LanternCandidateCount, Is.EqualTo(expectedLanterns), "外墙灯笼候选数应按 RoomScaleDensity 周长换算(×5 为基准的 5 倍)");
                Assert.That(scaledWorld.SilhouetteCandidateCount, Is.EqualTo(expectedSilhouettes), "外墙剪影候选数应按 RoomScaleDensity 周长换算");
                Assert.That(scaledWorld.Lanterns.Count, Is.GreaterThanOrEqualTo(expectedLanterns - 12), "实际灯笼只应因门前避让少量减少,不得被截断");
                Assert.That(scaledWorld.Lanterns.Count, Is.GreaterThan(baseWorld.Lanterns.Count * 3), "放大后灯笼数量应显著高于基础房间");
                var clusters = template.Layout.MidfieldClusters;
                Assert.That(clusters.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(scaledWorld.ClusterCount, Is.GreaterThanOrEqualTo(clusters.Count), "核心层生成的每个中场簇都应摆上皮影戏装饰");
                Assert.That(scaledWorld.ClusterDecorationCount, Is.GreaterThanOrEqualTo(clusters.Count * 2), "每个中场簇至少两只装饰(立牌+戏箱)");
                Debug.Log($"[Shards][ShadowPlay][Density] template={corridor} base_lanterns={baseWorld.Lanterns.Count} scaled_lanterns={scaledWorld.Lanterns.Count} " +
                          $"candidates={baseWorld.LanternCandidateCount}->{scaledWorld.LanternCandidateCount} silhouettes={baseWorld.SilhouetteCount}->{scaledWorld.SilhouetteCount} " +
                          $"cluster_decor={scaledWorld.ClusterDecorationCount} clusters={scaledWorld.ClusterCount}/{clusters.Count}");
                yield return null;
            }

            // 戏台前后台:平台脚灯按周长换算(×5 恰为基准脚灯数的 5 倍),剪影同样随周长放大。
            var stage = "shadowplay.ots.combat.stage-backstage";
            var rawStage = RoomTestSupport.LoadLayout(stage);
            using (var baseStage = RoomBuilder.Build(rawStage, new RoomBuildContext
                   {
                       Config = Bootstrap.Tuning.Rooms,
                       Origin = Vector3.right * 1200f,
                       Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                   }))
            using (var baseStageWorld = new ShadowPlayWorld(Bootstrap, baseStage, Player, 1UL))
            {
                var expectedFootlights = RoomScaleDensity.PerimeterCount(baseStageWorld.FootlightCount, 5f);
                var stageTemplate = Bootstrap.RoomTemplates.Find(stage) as LayoutRoomTemplate;
                Assert.That(stageTemplate, Is.Not.Null);
                using var scaledStage = stageTemplate.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 1500f });
                using var scaledStageWorld = new ShadowPlayWorld(Bootstrap, scaledStage, Player, 1UL);
                Assert.That(scaledStageWorld.FootlightCount, Is.EqualTo(expectedFootlights), "平台脚灯数量应按 RoomScaleDensity 周长换算");
                Assert.That(scaledStageWorld.SilhouetteCandidateCount, Is.EqualTo(RoomScaleDensity.PerimeterCount(baseStageWorld.SilhouetteCandidateCount, 5f)));
                Assert.That(scaledStageWorld.ClusterDecorationCount, Is.GreaterThanOrEqualTo(stageTemplate.Layout.MidfieldClusters.Count * 2));
                Debug.Log($"[Shards][ShadowPlay][Density] template={stage} base_footlights={baseStageWorld.FootlightCount} scaled_footlights={scaledStageWorld.FootlightCount} " +
                          $"silhouettes={baseStageWorld.SilhouetteCount}->{scaledStageWorld.SilhouetteCount} cluster_decor={scaledStageWorld.ClusterDecorationCount} " +
                          $"clusters={scaledStageWorld.ClusterCount}/{stageTemplate.Layout.MidfieldClusters.Count}");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator BorrowLight_RaisesDamageInHalo_AndDisposeRestores()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            var template = Bootstrap.RoomTemplates.Find("shadowplay.ots.combat.lantern-corridor") as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null);
            var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            try
            {
                var roomIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(roomIssues, Is.Empty, RoomTestSupport.Describe(roomIssues));
                Player.Teleport(room.PlayerSpawn);
                yield return WaitUntilGrounded();
                var target = CreateEnemyUnit("dummy", 500f);
                var oldSky = RenderSettings.skybox;
                var oldClear = Bootstrap.MainCamera.clearFlags;
                var bus = Bootstrap.Combat.Bus;
                var stages = bus.SubscriberCount<DamageStageEvent>();

                var litPoint = Vector3.zero;
                var darkPoint = Vector3.zero;
                using (var world = new ShadowPlayWorld(Bootstrap, room, Player, 1UL))
                {
                    Assert.That(world.Lanterns.Count, Is.GreaterThan(0), "场景应按周长生成灯笼");
                    Assert.That(Bootstrap.MainCamera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox), "皮影戏房间切到暖色天空清屏");
                    Assert.That(RenderSettings.skybox, Is.Not.EqualTo(oldSky), "暖色幕布天空应接管");

                    litPoint = room.NearestValidPosition(new Vector3(world.Lanterns[0].x, room.PlayerSpawn.y, world.Lanterns[0].z));
                    Assert.That(world.IsLit(litPoint), Is.True, "灯笼脚下应在光晕内");

                    // 在缩小后的场地网格里找一个暗点(前景暗区)。
                    var found = false;
                    var half = new Vector2(room.Bounds.extents.x, room.Bounds.extents.z);
                    for (var z = -half.y + 4f; z <= half.y - 4f && !found; z += 4f)
                    {
                        for (var x = -half.x + 4f; x <= half.x - 4f; x += 4f)
                        {
                            var candidate = room.NearestValidPosition(room.Origin + new Vector3(x, room.PlayerSpawn.y, z));
                            if (world.IsLit(candidate)) continue;
                            darkPoint = candidate;
                            found = true;
                            break;
                        }
                    }

                    Assert.That(found, Is.True, "长廊场地应存在灯影暗区(前景偏暗)");
                    Assert.That(world.DamageMultiplierAt(litPoint), Is.EqualTo(ShadowPlayWorld.LightDamageMultiplier));
                    Assert.That(world.DamageMultiplierAt(darkPoint), Is.EqualTo(1f));

                    // 暗处出手:无加成。
                    Player.Teleport(darkPoint);
                    Physics.SyncTransforms();
                    yield return null;
                    Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f), "暗处出手不应有加成");

                    // 光晕内出手:×1.2。
                    Player.Teleport(litPoint);
                    Physics.SyncTransforms();
                    yield return null;
                    Assert.That(Strike(Player.Unit, target, 20f).HealthLost,
                        Is.EqualTo(20f * ShadowPlayWorld.LightDamageMultiplier).Within(0.01f), "光晕内出手伤害应提高 20%");
                }

                // 离房还原:镜头清屏、天空盒、规则加成都撤掉。
                Assert.That(Bootstrap.MainCamera.clearFlags, Is.EqualTo(oldClear));
                Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky));
                Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages), "离房后应退订伤害阶段事件");
                Player.Teleport(litPoint);
                Physics.SyncTransforms();
                yield return null;
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f), "离房后借光加成应消失");
            }
            finally
            {
                room.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator Pause_And_Rules_UseShadowPlayText()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null);
            Assert.That(journey.InControl, Is.True);
            var run = journey.Run;
            var originalRoom = run.CurrentRoom;
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            currentRoomField.SetValue(run, PlanForWorld(WorldId, originalRoom));
            try
            {
                var loc = Bootstrap.Localizer;
                var world = Bootstrap.Combat.Content.Worlds.Get(WorldId);
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "皮影戏房间应能打开暂停页");
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get("world.shadowplay.name")), "暂停页应显示皮影戏世界名");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format("world.shadowplay.rule.desc")), "暂停页应显示皮影戏规则说明");
                Assert.That(pauseRule, Does.Not.Contain("⟦"));
                Assert.That(modal.Root.Q<Button>("pause-rules"), Is.Not.Null, "暂停页应有 pause-rules 按钮");

                // 规则页:沿用 main 形态,不追加田园 tip;文案取世界定义键。
                var rules = typeof(JourneyMenus).GetMethod("Rules", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(rules, Is.Not.Null, "JourneyMenus.Rules 形态应保持 main 版本");
                rules.Invoke(menus, new object[] { world });
                for (var i = 0; i < 3; i++) yield return null;
                var page = Bootstrap.Ui.TopModal;
                Assert.That(page, Is.Not.Null, "应能打开规则页");
                var text = string.Join("\n", page.Root.Query<Label>().ToList().Select(l => l.text));
                Assert.That(text, Does.Contain(loc.Get("world.shadowplay.name")), "规则页应显示皮影戏世界名");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format("world.shadowplay.rule.desc")), "规则页应显示皮影戏规则说明");
                Assert.That(text, Does.Not.Contain("⟦"));
                Assert.That(text, Does.Not.Contain(Bootstrap.Ui.Text.Format("journey.rules.tip")), "journey.rules.tip 只在田园追加");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
                Bootstrap.Ui.CloseAllModals();
            }
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, RoomFunction.Combat, worldId, ViewMode.OverShoulder,
            "shadowplay.ots.combat.stage-backstage", RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        // RoomPlan 构造器在核心程序集里是 internal(测试程序集无 InternalsVisibleTo),用反射按公开属性组一份真实计划。
        private static RoomPlan ConstructPlan(int layer, int step, int roomIndex, int doorIndex,
            RoomFunction function, string worldId, ViewMode viewMode,
            string templateId, RewardCategory reward, HardRewardBonus bonus, float playerPower, float expectedPower,
            EncounterPlan encounter, ulong seed)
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
