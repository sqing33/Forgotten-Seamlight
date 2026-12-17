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
using UnityEngine.Rendering;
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
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应按核心层统一比例放大到 ×5");
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * 5f), id + " 长宽各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), "只放长宽,墙高不变");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * 5f, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * 5f)), id + " 出生点水平 ×5");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 门位数量不变");
                Assert.That(layout.Doors.Select(d => d.Position), Is.EqualTo(raw.Doors.Select(d => d.Position * 5f)), id + " 门位水平 ×5");
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 应按面积生成中场掩体簇");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), id + " 应补中场落点");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 中场落点最多补 8 个");

                var room = Build(id, origin);
                origin += 500f;
                Assert.That(room.ScaleFactor, Is.EqualTo(5f), id);
                Assert.That(room.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 建成房间门位数量不变");
                Assert.That(room.EnemySpawns.Count, Is.EqualTo(layout.EnemySpawns.Count), id + " 建成房间落点数与缩放布局一致");
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, id + " 房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));

                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                using (var world = new PorcelainWorld(Bootstrap, room))
                {
                    Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                    yield return WaitUntilGrounded();
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder), id + " 应能进入越肩视角");
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                    Assert.That(world.NearPropCount, Is.GreaterThan(0), id + " ×5 越肩近景应落下瓷景");
                    Assert.That(world.MidfieldClusterProps, Is.GreaterThan(0), id + " ×5 应复用核心中场簇摆瓷景");
                }
                Debug.Log($"[Shards][Porcelain] template={id} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                          $"objects={room.Stats.ObjectCount} covers={layout.Cover.Count} clusters={layout.MidfieldClusters.Count} " +
                          $"spawns={layout.EnemySpawns.Count} doors={room.Doors.Count} total_ms={room.Stats.TotalMilliseconds:0.0} " +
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
                var expectedX5 = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 900f, new Vector2(scaled.Bounds.size.x, scaled.Bounds.size.z)));
                var expectedX1 = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 900f, new Vector2(raw.Bounds.size.x, raw.Bounds.size.z)));
                Assert.That(worldX5.MedallionTarget, Is.EqualTo(expectedX5), "×5 地面团花目标按面积计算,不设数量上限");
                Assert.That(worldX5.MedallionTarget, Is.GreaterThan(24), "×5 团花目标不应被旧上限 24 截断");
                Assert.That(worldX1.MedallionTarget, Is.EqualTo(expectedX1), "×1 地面团花保底 2 朵");
                Assert.That(worldX5.MedallionCount, Is.GreaterThan(worldX1.MedallionCount * 4),
                    $"地面团花按面积增长:×1 落下 {worldX1.MedallionCount} 朵,×5 应显著更多,实际 {worldX5.MedallionCount} 朵");
                Assert.That(worldX1.PropCount, Is.GreaterThanOrEqualTo(3), "×1 房间也应有按面积生成的中场布景");
                Assert.That(worldX5.PropCount, Is.GreaterThan(worldX1.PropCount * 4),
                    $"中场布景按面积增长:×1 {worldX1.PropCount} 件,×5 应显著更多,实际 {worldX5.PropCount} 件");
                Assert.That(worldX5.PropQuads, Is.GreaterThan(worldX1.PropQuads * 4), "×5 布景几何量随面积增长");
                Assert.That(worldX1.MidfieldClusterProps, Is.Zero, "×1 未放大房间没有核心中场簇,不走簇布景");
                Assert.That(worldX1.MidfieldClustersUsed, Is.Zero);
                Assert.That(worldX5.MidfieldClusterProps, Is.GreaterThan(0), "×5 应复用核心层中场簇摆瓷景");
                Assert.That(worldX5.MidfieldClustersUsed, Is.GreaterThan(0), "×5 中场瓷景应至少落在一个核心簇旁");
                Assert.That(worldX5.NearPropCount, Is.GreaterThan(0), "×5 出生点近景瓷景不应被核心掩体全部挤掉");

                // 装饰尺寸随房间比例放大:地面团花半径按 scale、布景高度按 min(scale, 2.4)、掩体/平台装饰按 min(scale, 2.4)、墙面纹样竖向按 min(scale, 墙高/3.1)
                Assert.That(worldX1.VisualScale, Is.EqualTo(1f));
                Assert.That(worldX5.VisualScale, Is.EqualTo(5f));
                Assert.That(worldX1.MedallionRadius, Is.EqualTo(1.2f).Within(0.001f));
                Assert.That(worldX5.MedallionRadius, Is.EqualTo(worldX1.MedallionRadius * 5f).Within(0.001f),
                    "地面团花半径应随房间比例 ×5");
                Assert.That(worldX1.PropHeightScale, Is.EqualTo(1f));
                Assert.That(worldX5.PropHeightScale, Is.EqualTo(2.4f), "布景高度倍率按 min(比例, 2.4) 放大");
                Assert.That(worldX1.PropMaxHeight, Is.GreaterThan(0.9f), "×1 房间应有实际落下的布景");
                Assert.That(worldX5.PropMaxHeight, Is.GreaterThan(worldX1.PropMaxHeight * 2.2f),
                    $"布景高度应随比例放大:×1 {worldX1.PropMaxHeight:0.00}m,×5 {worldX5.PropMaxHeight:0.00}m");
                Assert.That(worldX5.PropMaxHeight, Is.LessThanOrEqualTo(worldX1.PropMaxHeight * 2.7f), "布景高度受 min(比例, 2.4) 约束");
                Assert.That(worldX5.PropMaxWidth, Is.GreaterThan(worldX1.PropMaxWidth * 3f),
                    $"布景水平尺寸应随比例放大:×1 {worldX1.PropMaxWidth:0.00}m,×5 {worldX5.PropMaxWidth:0.00}m");
                Assert.That(worldX1.CoverDecoScale, Is.EqualTo(1f));
                Assert.That(worldX5.CoverDecoScale, Is.EqualTo(2.4f), "掩体装饰倍率按 min(比例, 2.4)");
                Assert.That(worldX1.PlatformDecoScale, Is.EqualTo(1f));
                Assert.That(worldX5.PlatformDecoScale, Is.EqualTo(2.4f), "平台装饰倍率按 min(比例, 2.4)");
                Assert.That(worldX1.WallDecoScale, Is.EqualTo(1f));
                Assert.That(worldX5.WallDecoScale, Is.GreaterThan(worldX1.WallDecoScale * 2f),
                    $"墙面纹样竖向倍率应放大:×1 {worldX1.WallDecoScale:0.##},×5 {worldX5.WallDecoScale:0.##}");
                Assert.That(worldX5.WallDecoScale, Is.LessThanOrEqualTo(2.4f), "墙面竖向倍率受墙高约束");

                Debug.Log($"[Shards][Porcelain] decor_quads x1={worldX1.DecorationQuads} x5={worldX5.DecorationQuads} " +
                          $"medallions x1={worldX1.MedallionCount}/{worldX1.MedallionTarget} x5={worldX5.MedallionCount}/{worldX5.MedallionTarget} " +
                          $"props x1={worldX1.PropCount} x5={worldX5.PropCount} prop_quads x1={worldX1.PropQuads} x5={worldX5.PropQuads} " +
                          $"scale x1={worldX1.VisualScale} x5={worldX5.VisualScale} medallion_r x1={worldX1.MedallionRadius:0.##} x5={worldX5.MedallionRadius:0.##} " +
                          $"prop_size x1={worldX1.PropMaxWidth:0.00}x{worldX1.PropMaxHeight:0.00} x5={worldX5.PropMaxWidth:0.00}x{worldX5.PropMaxHeight:0.00} " +
                          $"deco x1={worldX1.CoverDecoScale}/{worldX1.WallDecoScale:0.##} x5={worldX5.CoverDecoScale}/{worldX5.WallDecoScale:0.##} " +
                          $"clusters x5={worldX5.MidfieldClustersUsed}/{worldX5.MidfieldClusterProps} near x1={worldX1.NearPropCount} x5={worldX5.NearPropCount} " +
                          $"ground_tiling x5={scaled.Bounds.size.x / PorcelainWorld.GroundTileMeters:0.##}x{scaled.Bounds.size.z / PorcelainWorld.GroundTileMeters:0.##}");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PorcelainWorld_Dispose_RestoresCameraEnvironmentAndRoomMaterials()
        {
            const string id = "porcelain.ots.combat.kiln-court";
            var room = Build(id, 1400f);
            var camera = Bootstrap.MainCamera;
            Assert.That(camera, Is.Not.Null, "测试场景应有主相机");

            var oldClearFlags = camera.clearFlags;
            var oldBackground = camera.backgroundColor;
            var oldSky = RenderSettings.skybox;
            var oldSun = RenderSettings.sun;
            var oldAmbientMode = RenderSettings.ambientMode;
            var oldAmbientSky = RenderSettings.ambientSkyColor;
            var oldAmbientEquator = RenderSettings.ambientEquatorColor;
            var oldAmbientGround = RenderSettings.ambientGroundColor;
            var oldFog = RenderSettings.fog;

            var baselineBackground = new Color(0.11f, 0.23f, 0.37f, 1f);
            var baselineSky = new Color(0.10f, 0.20f, 0.30f, 1f);
            var baselineEquator = new Color(0.20f, 0.30f, 0.40f, 1f);
            var baselineGround = new Color(0.30f, 0.40f, 0.50f, 1f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = baselineBackground;
            RenderSettings.fog = true;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientSkyColor = baselineSky;
            RenderSettings.ambientEquatorColor = baselineEquator;
            RenderSettings.ambientGroundColor = baselineGround;
            var baselineSun = RenderSettings.sun;

            var originals = new List<(string Group, MeshRenderer Renderer, Material Material)>();
            foreach (var group in new[]
                     {
                         RoomBuilder.GroundName, RoomBuilder.PerimeterName, RoomBuilder.WallsName,
                         RoomBuilder.CoverName, RoomBuilder.PlatformsName, RoomBuilder.RampsName,
                     })
            {
                var node = room.Root.Find(group);
                Assert.That(node, Is.Not.Null, group + " 节点应存在");
                var renderers = node.GetComponentsInChildren<MeshRenderer>();
                Assert.That(renderers.Length, Is.GreaterThan(0), group + " 应有 MeshRenderer");
                foreach (var renderer in renderers) originals.Add((group, renderer, renderer.sharedMaterial));
            }

            PorcelainWorld world = null;
            try
            {
                world = new PorcelainWorld(Bootstrap, room);
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox), "应接管相机清屏为 Skybox");
                Assert.That(RenderSettings.skybox, Is.Not.Null, "应接管天空盒");
                Assert.That(RenderSettings.skybox.name, Is.EqualTo("Porcelain Sky"));
                Assert.That(RenderSettings.skybox, Is.Not.EqualTo(oldSky), "天空盒应替换为青花瓷天空");
                Assert.That(RenderSettings.sun, Is.Not.Null, "应接管太阳光");
                Assert.That(RenderSettings.sun.name, Is.EqualTo("Porcelain Sun"));
                Assert.That(RenderSettings.sun, Is.Not.EqualTo(baselineSun), "太阳光应替换为青花瓷太阳");
                Assert.That(RenderSettings.fog, Is.False, "青花瓷应关闭雾");
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
                Assert.That(RenderSettings.ambientSkyColor, Is.Not.EqualTo(baselineSky), "环境天光应替换为青花瓷配色");
                Assert.That(RenderSettings.ambientEquatorColor, Is.Not.EqualTo(baselineEquator));
                Assert.That(RenderSettings.ambientGroundColor, Is.Not.EqualTo(baselineGround));
                Assert.That(room.PropRoot.Find("Porcelain Scenery"), Is.Not.Null, "布景根节点应挂在 PropRoot 下");
                foreach (var entry in originals)
                {
                    Assert.That(entry.Renderer.sharedMaterial, Is.Not.EqualTo(entry.Material),
                        entry.Group + " 的材质应被青花瓷材质替换");
                }

                world.Dispose();
                world = null;
                yield return null; // 等一帧让延迟销毁落地

                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor), "离房应还原相机清屏方式");
                Assert.That(camera.backgroundColor, Is.EqualTo(baselineBackground), "离房应还原相机底色");
                Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky), "离房应还原天空盒");
                Assert.That(RenderSettings.sun, Is.EqualTo(baselineSun), "离房应还原太阳光基线");
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Flat), "离房应还原环境光模式");
                Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(baselineSky), "离房应还原环境天光");
                Assert.That(RenderSettings.ambientEquatorColor, Is.EqualTo(baselineEquator), "离房应还原环境侧光");
                Assert.That(RenderSettings.ambientGroundColor, Is.EqualTo(baselineGround), "离房应还原环境底光");
                Assert.That(RenderSettings.fog, Is.True, "离房应还原雾开关");
                foreach (var entry in originals)
                {
                    Assert.That(entry.Renderer.sharedMaterial, Is.EqualTo(entry.Material),
                        entry.Group + " 原因材质应被还原");
                }
                Assert.That(room.PropRoot.Find("Porcelain Scenery"), Is.Null, "离房应销毁青花瓷布景根节点");
                Debug.Log($"[Shards][Porcelain] dispose restored camera={camera.clearFlags} sky={RenderSettings.skybox} " +
                          $"ambient={RenderSettings.ambientMode} fog={RenderSettings.fog} renderers={originals.Count}");
            }
            finally
            {
                if (world != null) world.Dispose();
                camera.clearFlags = oldClearFlags;
                camera.backgroundColor = oldBackground;
                RenderSettings.skybox = oldSky;
                RenderSettings.sun = oldSun;
                RenderSettings.ambientMode = oldAmbientMode;
                RenderSettings.ambientSkyColor = oldAmbientSky;
                RenderSettings.ambientEquatorColor = oldAmbientEquator;
                RenderSettings.ambientGroundColor = oldAmbientGround;
                RenderSettings.fog = oldFog;
            }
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
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, "world.porcelain", "overShoulder");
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
            var encounter = game.Run.CurrentRoom.Encounter;
            Assert.That(encounter, Is.Not.Null, "青花瓷战斗房应有定稿编组");
            Assert.That(encounter.EnemyCount, Is.InRange(24, 32), "核心层缩放口径下放大战斗房每房 24–32 只");
            Assert.That(encounter.Waves.Count, Is.InRange(4, 5), "核心层缩放口径下放大战斗房应分 4–5 波");
            Debug.Log($"[Shards][Porcelain] seed={seed} enter room={game.Run.CurrentRoom} layout={game.Room.TemplateId} " +
                      $"scale={game.Room.ScaleFactor} bounds={game.Room.Bounds.size} alive={Bootstrap.Enemies.AliveCount} " +
                      $"enemies={encounter.EnemyCount} waves={encounter.Waves.Count}");

            route.Dispose();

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
