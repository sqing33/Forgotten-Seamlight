using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 彩色玻璃世界在面积 ×25（水平 ×5）下的定向验收:六张战斗模板按核心层比例缩放并保持光路夹具一致,
    /// 非战斗房不加掩体簇,布景按 RoomScaleDensity 面积/周长生成并覆盖中场簇,灯楼/唱诗席的旧绝对坐标按比例换算,
    /// 以及全部模板的构建→进入→清房→换房生命周期。
    /// </summary>
    public sealed class StainedGlassScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private static readonly string[] AllIds =
        {
            "glass.ots.combat.rose-nave",
            "glass.ots.combat.triforium",
            "glass.fp.combat.choir",
            "glass.fp.combat.lantern",
            "glass.td2d.combat.lattice",
            "glass.td2d.combat.fountain",
        };

        private static readonly Dictionary<string, Vector2> BaseArena = new Dictionary<string, Vector2>
        {
            ["glass.ots.combat.rose-nave"] = new Vector2(34f, 28f),
            ["glass.ots.combat.triforium"] = new Vector2(30f, 30f),
            ["glass.fp.combat.choir"] = new Vector2(26f, 26f),
            ["glass.fp.combat.lantern"] = new Vector2(28f, 28f),
            ["glass.td2d.combat.lattice"] = new Vector2(36f, 24f),
            ["glass.td2d.combat.fountain"] = new Vector2(28f, 28f),
        };

        private static RoomLayout LoadRawLayout(string id)
        {
            var path = Path.Combine(Application.streamingAssetsPath, StainedGlassLayouts.Folder, "rooms", id + ".json");
            var issues = new List<ContentIssue>();
            var raw = RoomLayoutReader.Read(id, File.ReadAllText(path), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues) + " @" + id);
            Assert.That(raw, Is.Not.Null, id);
            return raw;
        }

        private static (Vector2[] Emitters, Vector2[] Mirrors, float BeamHeight) LoadRawFixture(string id)
        {
            var path = Path.Combine(Application.streamingAssetsPath, StainedGlassLayouts.Folder, "fixtures", id + ".json");
            var document = JObject.Parse(File.ReadAllText(path));
            var emitters = ((JArray)document["emitters"]).Select(token =>
            {
                var position = (JArray)token["position"];
                return new Vector2((float)position[0], (float)position[2]);
            }).ToArray();
            var mirrors = ((JArray)document["mirrors"]).Select(token =>
            {
                var position = (JArray)token["position"];
                return new Vector2((float)position[0], (float)position[1]);
            }).ToArray();
            return (emitters, mirrors, (float)document["beamHeight"]);
        }

        private Room BuildGlassRoom(string id, Vector3 origin) => StainedGlassLayouts.Resolve(id).Build(new RoomBuildContext
        {
            Config = Bootstrap.Tuning.Rooms,
            Origin = origin,
            Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
        });

        [Test]
        public void Templates_FollowCoreScaleFactor_AndFixturesScaleHorizontally()
        {
            Assert.That(StainedGlassLayouts.Source.Templates, Has.Count.EqualTo(6));
            foreach (var id in AllIds)
            {
                var raw = LoadRawLayout(id);
                var expected = BaseArena[id];
                Assert.That(raw.Arena.Size.x, Is.EqualTo(expected.x).Within(0.01f), id + " 原始场地宽");
                Assert.That(raw.Arena.Size.y, Is.EqualTo(expected.y).Within(0.01f), id + " 原始场地深");
                Assert.That(raw.Function, Is.EqualTo(RoomFunction.Combat), id + " 本世界现有六图均为战斗房");

                var layout = StainedGlassLayouts.LayoutOf(id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(layout.Arena.Size.x, Is.EqualTo(expected.x * Factor).Within(0.01f), id + " 场地宽 ×5");
                Assert.That(layout.Arena.Size.y, Is.EqualTo(expected.y * Factor).Within(0.01f), id + " 场地深 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight).Within(0.01f), id + " 墙高不放大");
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat), id);
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体");
                Assert.That(layout.MidfieldClusters, Is.Not.Empty, id + " 战斗房应有中场掩体簇");
                Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8), id + " 中场落点最多 +8");

                Assert.That(layout.PlayerSpawn.Position.x, Is.EqualTo(raw.PlayerSpawn.Position.x * Factor).Within(0.01f), id);
                Assert.That(layout.PlayerSpawn.Position.y, Is.EqualTo(raw.PlayerSpawn.Position.y).Within(0.01f), id + " 出生点高度不变");
                Assert.That(layout.PlayerSpawn.Position.z, Is.EqualTo(raw.PlayerSpawn.Position.z * Factor).Within(0.01f), id);
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(layout.Doors[i].Position.x, Is.EqualTo(raw.Doors[i].Position.x * Factor).Within(0.01f), id + $" 门 {i} x");
                    Assert.That(layout.Doors[i].Position.y, Is.EqualTo(raw.Doors[i].Position.y * Factor).Within(0.01f), id + $" 门 {i} z");
                }

                var rawFixture = LoadRawFixture(id);
                var fixture = StainedGlassLayouts.FixtureOf(id);
                Assert.That(fixture.BeamHeight, Is.EqualTo(rawFixture.BeamHeight).Within(0.001f), id + " 光束高度保持角色尺度");
                Assert.That(fixture.Emitters, Has.Count.EqualTo(rawFixture.Emitters.Length), id);
                for (var i = 0; i < fixture.Emitters.Count; i++)
                {
                    Assert.That(fixture.Emitters[i].From.x, Is.EqualTo(rawFixture.Emitters[i].x * Factor).Within(0.01f), id + $" 窗 {i} x");
                    Assert.That(fixture.Emitters[i].From.y, Is.EqualTo(rawFixture.Emitters[i].y * Factor).Within(0.01f), id + $" 窗 {i} z");
                    Assert.That(fixture.Emitters[i].From.x, Is.LessThanOrEqualTo(layout.Arena.Size.x * 0.5f), id + $" 窗 {i} 在放大场地内");
                    Assert.That(Mathf.Abs(fixture.Emitters[i].From.y), Is.LessThanOrEqualTo(layout.Arena.Size.y * 0.5f), id + $" 窗 {i} 在放大场地内");
                }

                Assert.That(fixture.Mirrors, Has.Count.EqualTo(rawFixture.Mirrors.Length), id);
                for (var i = 0; i < fixture.Mirrors.Count; i++)
                {
                    Assert.That(fixture.Mirrors[i].Position.x, Is.EqualTo(rawFixture.Mirrors[i].x * Factor).Within(0.01f), id + $" 棱镜 {i} x");
                    Assert.That(fixture.Mirrors[i].Position.y, Is.EqualTo(rawFixture.Mirrors[i].y * Factor).Within(0.01f), id + $" 棱镜 {i} z");
                }
            }
        }

        [Test]
        public void NonCombatGlassLayout_DoesNotGetCoverClustersOrExtraCover()
        {
            foreach (var function in new[] { RoomFunction.Start, RoomFunction.Rest, RoomFunction.Boss })
            {
                var raw = LoadRawLayout(AllIds[0]);
                raw.Function = function;
                var coverBefore = raw.Cover.Count;
                var spawnsBefore = raw.EnemySpawns.Count;
                var config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = Factor } };
                RoomLayoutScale.Apply(raw, config);
                Assert.That(raw.ScaleFactor, Is.EqualTo(Factor), function + " 仍按比例放大");
                Assert.That(raw.Cover.Count, Is.EqualTo(coverBefore), function + " 非战斗房不得按面积补掩体");
                Assert.That(raw.MidfieldClusters, Is.Empty, function + " 非战斗房不得生成中场掩体簇");
                Assert.That(raw.EnemySpawns.Count, Is.EqualTo(spawnsBefore), function + " 非战斗房不得补中场落点");
            }
        }

        [Test]
        public void Templates_HaveNoNonCombatRooms_SoCoreOnlyAddsCoverToCombat()
        {
            Assert.That(StainedGlassLayouts.Source.Templates.All(t => ((LayoutRoomTemplate)t).Layout.Function == RoomFunction.Combat), Is.True);
        }

        [UnityTest]
        public IEnumerator Scenery_UsesRoomScaleDensity_AndCoversEveryMidfieldCluster()
        {
            SpawnPlayer();
            var index = 0;
            foreach (var id in AllIds)
            {
                var layout = StainedGlassLayouts.LayoutOf(id);
                var arena = layout.Arena.Size;
                using var room = BuildGlassRoom(id, Vector3.right * (220f * index++));
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues) + " @" + id);
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(room.Bounds.size.x, Is.EqualTo(arena.x).Within(0.05f), id);
                Assert.That(room.Bounds.size.z, Is.EqualTo(arena.y).Within(0.05f), id);

                Bootstrap.Enemies.BindRoom(room);
                using var world = new StainedGlassWorld(Bootstrap, room, 7);
                var scenery = world.Scenery;
                Assert.That(scenery.FloorInlayCount, Is.EqualTo(Mathf.Max(3, RoomScaleDensity.FromArea(1f / 160f, arena))), id + " 地面嵌片按面积生成");
                Assert.That(scenery.CandelabraCount, Is.EqualTo(Mathf.Max(4, RoomScaleDensity.AreaCount(4, room.ScaleFactor))), id + " 烛台按面积生成");
                Assert.That(scenery.PierCount, Is.EqualTo(Mathf.Max(4, RoomScaleDensity.PerimeterCount(4, room.ScaleFactor))), id + " 石柱按周长生成");
                Assert.That(scenery.WallLancetCount, Is.EqualTo(Mathf.Max(4, RoomScaleDensity.PerimeterCount(2, room.ScaleFactor))), id + " 墙彩窗按周长生成");
                Assert.That(scenery.BannerCount, Is.EqualTo(Mathf.Max(2, RoomScaleDensity.PerimeterCount(2, room.ScaleFactor))), id + " 旗帜按周长生成");
                Assert.That(scenery.ClusterDecorCount, Is.EqualTo(layout.MidfieldClusters.Count), id + " 每簇中场掩体旁都应有本世界布景");
                Assert.That(scenery.TotalDecorCount, Is.GreaterThan(100), id + " ×5 房间布景不应空旷");

                // 地面为世界空间三向噪声水彩材质:贴图像素密度以米为单位,不随房间面积放大而被拉粗。
                var ground = room.Root.Find(RoomBuilder.GroundName);
                Assert.That(ground, Is.Not.Null, id);
                var material = ground.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.That(material, Is.Not.Null, id);
                Assert.That(material.shader.name, Does.Contain("Watercolor"), id + " 地面应使用世界空间水彩着色器");
                Assert.That(material.GetFloat("_WashScale"), Is.EqualTo(7f).Within(0.001f), id + " 地面噪声以米为尺度,不随 ×5 变粗");
                if (world.Scenery != null) world.Dispose();
                Bootstrap.Enemies.Clear();
                Views.Exit();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Scenery_GrowsFromScale1ToScale5_WithoutFixedCap()
        {
            SpawnPlayer();
            const string id = "glass.ots.combat.rose-nave";
            int baseInlays, baseCandelabra, basePiers, baseLancets, baseBanners, baseTotal;
            try
            {
                // 先按未放大基准构建一次,拿到 ×1 真实布景数量作为独立对照。
                StainedGlassLayouts.Configure(new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } });
                var baseLayout = StainedGlassLayouts.LayoutOf(id);
                Assert.That(baseLayout.ScaleFactor, Is.EqualTo(1f), "基准对照房应未放大");
                using (var room = BuildGlassRoom(id, Vector3.zero))
                {
                    Bootstrap.Enemies.BindRoom(room);
                    using var world = new StainedGlassWorld(Bootstrap, room, 7);
                    var scenery = world.Scenery;
                    baseInlays = scenery.FloorInlayCount;
                    baseCandelabra = scenery.CandelabraCount;
                    basePiers = scenery.PierCount;
                    baseLancets = scenery.WallLancetCount;
                    baseBanners = scenery.BannerCount;
                    baseTotal = scenery.TotalDecorCount;
                    Assert.That(baseTotal, Is.GreaterThan(0), "×1 基准房应有本世界布景");
                    world.Dispose();
                    Bootstrap.Enemies.Clear();
                }
            }
            finally
            {
                StainedGlassLayouts.Configure(Bootstrap.Tuning.Rooms);
            }

            var scaledLayout = StainedGlassLayouts.LayoutOf(id);
            Assert.That(scaledLayout.ScaleFactor, Is.EqualTo(Factor));
            using (var room = BuildGlassRoom(id, Vector3.right * 220f))
            {
                Bootstrap.Enemies.BindRoom(room);
                using var world = new StainedGlassWorld(Bootstrap, room, 7);
                var scenery = world.Scenery;
                Assert.That(scenery.FloorInlayCount, Is.GreaterThanOrEqualTo(baseInlays * 20), "面积布景地面嵌片随面积 ×25 增长(至少 20 倍)");
                Assert.That(scenery.CandelabraCount, Is.GreaterThanOrEqualTo(baseCandelabra * 20), "面积布景烛台随面积 ×25 增长(至少 20 倍)");
                Assert.That(scenery.PierCount, Is.GreaterThanOrEqualTo(basePiers * 4), "周长布景石柱随周长 ×5 增长(至少 4 倍)");
                Assert.That(scenery.WallLancetCount, Is.GreaterThanOrEqualTo(baseLancets * 2), "周长布景墙彩窗随周长 ×5 增长(至少 2 倍)");
                Assert.That(scenery.BannerCount, Is.GreaterThanOrEqualTo(baseBanners * 4), "周长布景旗帜随周长 ×5 增长(至少 4 倍)");
                Assert.That(scenery.TotalDecorCount, Is.GreaterThanOrEqualTo(baseTotal * 10), "×5 总布景数量应显著高于 ×1 基准(至少 10 倍)");
                Debug.Log($"[Shards][Glass][Scale] growth template={id} x1(inlays={baseInlays},candles={baseCandelabra},piers={basePiers},lancets={baseLancets},banners={baseBanners},total={baseTotal}) " +
                          $"x5(inlays={scenery.FloorInlayCount},candles={scenery.CandelabraCount},piers={scenery.PierCount},lancets={scenery.WallLancetCount},banners={scenery.BannerCount},total={scenery.TotalDecorCount})");
                world.Dispose();
                Bootstrap.Enemies.Clear();
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator LanternAndChoirLighting_FollowRoomScale()
        {
            SpawnPlayer();
            foreach (var id in new[] { "glass.fp.combat.lantern", "glass.fp.combat.choir" })
            {
                var layout = StainedGlassLayouts.LayoutOf(id);
                using var room = BuildGlassRoom(id, Vector3.zero);
                Bootstrap.Enemies.BindRoom(room);
                using var world = new StainedGlassWorld(Bootstrap, room, 7);
                var root = room.PropRoot.Find("Stained Glass Scenery");
                Assert.That(root, Is.Not.Null, id);

                if (id == "glass.fp.combat.lantern")
                {
                    var wash = root.Find("Window Wash N");
                    Assert.That(wash, Is.Not.Null, id + " 应有臂端窗洗光");
                    Assert.That(wash.localPosition.z, Is.EqualTo(13.4f * Factor).Within(0.01f), id + " 旧绝对坐标应按 ×5 换算到墙面");
                    Assert.That(wash.localScale.x, Is.EqualTo(6f * Factor).Within(0.01f), id + " 洗光水平尺寸随房间比例放大");
                    Assert.That(wash.localScale.y, Is.EqualTo(3f).Within(0.01f), id + " 竖向高度保持角色尺度");
                    var arm = root.Find("Arm Glow");
                    Assert.That(arm, Is.Not.Null, id);
                    Assert.That(Mathf.Abs(arm.localPosition.x), Is.LessThanOrEqualTo(layout.Arena.Size.x * 0.5f), id + " 臂端光斑应在放大场地内");
                    Assert.That(arm.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_Intensity"),
                        Is.EqualTo(0.95f / (Factor * Factor)).Within(0.001f), id + " 地面光斑强度按房间面积比例调暗,避免放大后过曝");
                }
                else
                {
                    var wash = root.Find("Wash West");
                    Assert.That(wash, Is.Not.Null, id + " 应有墙面洗光");
                    Assert.That(wash.localPosition.x, Is.EqualTo(-12.92f * Factor).Within(0.01f), id + " 旧绝对坐标应按 ×5 换算到侧墙");
                    Assert.That(wash.localPosition.y, Is.EqualTo(6.75f).Within(0.01f), id + " 竖向高度不放大");
                    var rose = root.Find("Choir Rose Window");
                    Assert.That(rose, Is.Not.Null, id);
                    Assert.That(rose.localPosition.z, Is.EqualTo(10.12f * Factor).Within(0.01f), id + " 玫瑰窗应贴到放大后的祭坛墙");
                    Assert.That(rose.localPosition.x, Is.LessThanOrEqualTo(layout.Arena.Size.x * 0.5f), id);
                    var glow = root.Find("Nave Glow");
                    Assert.That(glow, Is.Not.Null, id);
                    Assert.That(glow.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_Intensity"),
                        Is.EqualTo(0.95f / (Factor * Factor)).Within(0.001f), id + " 地面光斑强度按房间面积比例调暗,避免放大后过曝");
                }

                world.Dispose();
                Bootstrap.Enemies.Clear();
                Views.Exit();
                yield return null;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AllTemplates_BuildEnterClearAndSwitch_AtScale5()
        {
            SpawnPlayer();
            var index = 0;
            string previous = null;
            try
            {
                foreach (var id in AllIds)
                {
                    using var room = BuildGlassRoom(id, Vector3.right * (260f * index++));
                    Assert.That(room.TemplateId, Is.EqualTo(id));
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id + " 应放大 ×5");
                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues) + " @" + id);

                    Player.Motor.Teleport(room.PlayerSpawn);
                    Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                    yield return null;
                    Assert.That(Views.Current.Id, Is.EqualTo(room.ViewMode), id);
                    Bootstrap.Enemies.BindRoom(room);
                    using var world = new StainedGlassWorld(Bootstrap, room, 7);
                    Assert.That(world.IsDisposed, Is.False, id);
                    Assert.That(world.Segments.Count, Is.GreaterThan(0), id + " ×5 后光路仍应解出");
                    Assert.That(world.MirrorCount, Is.EqualTo(StainedGlassLayouts.FixtureOf(id).Mirrors.Count), id);
                    Assert.That(room.PropRoot.Find("Stained Glass Scenery"), Is.Not.Null, id + " 彩窗布景应真实挂载");
                    Assert.That(world.Scenery.TotalDecorCount, Is.GreaterThan(0), id + " ×5 后应有程序化布景");

                    // 事件级清房:生成一只棱镜哨兵并用真实命中击杀,确认敌人清空、世界/场景可拆,再换到下一张图。
                    var spawn = room.EnemySpawns[0];
                    var sentinel = Bootstrap.Enemies.Spawn(StainedGlassWorld.SentinelId, spawn.Position);
                    Assert.That(sentinel, Is.Not.Null, id + " 应能生成棱镜哨兵");
                    sentinel.Unit.HurtProtectionDuration = 0f;
                    var hit = Bootstrap.Combat.ResolveHit(new HitRequest
                    {
                        Attacker = Player.Unit,
                        Target = sentinel.Unit,
                        BaseDamage = sentinel.Unit.MaxHealth * 4f + 1000f,
                        Kind = AttackKind.Melee,
                        AttackId = Bootstrap.Combat.Context.NextAttackId(),
                    }, sentinel.Center, Vector3.forward);
                    Assert.That(sentinel.IsDead, Is.True, id + " 清房击杀应生效: " + hit.Damage);
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), id + " 清房后存活敌人应为 0");

                    world.Dispose();
                    Assert.That(world.IsDisposed, Is.True, id);
                    Assert.That(world.Segments, Is.Empty, id + " 离房后光段应清空");
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                    previous = id;
                    yield return null;
                }
            }
            finally
            {
                Bootstrap.Enemies.Clear();
                Views.Exit();
            }

            Assert.That(previous, Is.EqualTo(AllIds.Last()), "六张模板应依次完成构建→进入→清房→换房生命周期");
        }
    }
}
