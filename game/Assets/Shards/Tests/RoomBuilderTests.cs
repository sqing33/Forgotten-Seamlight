using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Shards.Tests
{
    /// <summary>
    /// <c>RoomBuilder</c> 与 <c>Room</c>(任务 10.1;design.md D12):按布局搭出房间、运行时烘焙导航网格、
    /// 可活动范围与掉落回收平面、在搭好的房间上做的校验,以及反复搭建与销毁不留东西。
    /// </summary>
    public sealed class RoomBuilderTests : SimulatedInputTestBase
    {
        /// <summary>换房间的时限(platform-support 规格"性能目标")。</summary>
        private const double RoomChangeLimitMilliseconds = 3000.0;

        /// <summary>"远低于 3 秒":搭建加烘焙不超过时限的十分之一。</summary>
        private const double FarBelowLimitMilliseconds = RoomChangeLimitMilliseconds / 10.0;

        private readonly List<Room> _rooms = new List<Room>();

        private RoomBuildConfig Config => Bootstrap.Tuning.Rooms;

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                room.Dispose();
            }

            _rooms.Clear();
        }

        [UnityTest]
        public IEnumerator SampleTemplate_BuildsAndPassesValidation_WithBuildPlusBakeFarBelowTheThreeSecondRoomChangeLimit()
        {
            var template = Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId);
            Assert.That(template, Is.Not.Null, "启动时读出的模板来源里要有样例模板。");

            // 第一次搭建包含首次用到的代码与导航系统的初始化开销,单独记录;之后再搭几次取平均与最慢值。
            var watch = Stopwatch.StartNew();
            var first = Build(template);
            var coldMilliseconds = watch.Elapsed.TotalMilliseconds;

            var issues = RoomValidator.Validate(first, Config);
            Assert.That(issues, Is.Empty, "样例模板搭出来的房间要通过校验:\n" + RoomTestSupport.Describe(issues));
            Assert.That(first.Stats.ObjectCount, Is.GreaterThan(10), "房间应当真的搭出了几何体。");
            Assert.That(NavMesh.CalculateTriangulation().indices.Length, Is.GreaterThan(0), "应当烘焙出了导航网格。");
            var firstStats = first.Stats;
            Dispose(first);
            yield return null;

            const int repeats = 5;
            var totals = new List<double>();
            var geometry = new List<double>();
            var navMesh = new List<double>();
            for (var i = 0; i < repeats; i++)
            {
                watch.Restart();
                var room = Build(template);
                totals.Add(watch.Elapsed.TotalMilliseconds);
                geometry.Add(room.Stats.GeometryMilliseconds);
                navMesh.Add(room.Stats.NavMeshMilliseconds);
                Dispose(room);
                yield return null;
            }

            var report = string.Format(
                CultureInfo.InvariantCulture,
                "template={0} objects={1} cold_total_ms={2:0.0} cold_geometry_ms={3:0.0} cold_navmesh_ms={4:0.0} warm_avg_total_ms={5:0.0} warm_max_total_ms={6:0.0} warm_avg_geometry_ms={7:0.0} warm_avg_navmesh_ms={8:0.0} limit_ms={9:0}",
                template.Id, firstStats.ObjectCount, coldMilliseconds, firstStats.GeometryMilliseconds, firstStats.NavMeshMilliseconds,
                totals.Average(), totals.Max(), geometry.Average(), navMesh.Average(), RoomChangeLimitMilliseconds);
            Debug.Log("[Shards][RoomBuild] " + report);
            WriteTimingRecord("room-build-times.txt", new[] { report });

            Assert.That(coldMilliseconds, Is.LessThan(FarBelowLimitMilliseconds), "第一次搭建加烘焙就要远低于 3 秒的换房时限。");
            Assert.That(totals.Max(), Is.LessThan(FarBelowLimitMilliseconds), "搭建加烘焙要远低于 3 秒的换房时限。");
        }

        [UnityTest]
        public IEnumerator Room_ExposesBoundsFloorFallPlaneSpawnsDoorsPropsAndReward_AtTheRequestedOrigin()
        {
            var layout = RoomTestSupport.LoadLayout();
            var origin = new Vector3(100f, 3f, -50f);
            var room = Build(new LayoutRoomTemplate(layout), origin);
            yield return null;

            Assert.That(room.TemplateId, Is.EqualTo(layout.Id));
            Assert.That(room.World, Is.EqualTo("world.pastoral"));
            Assert.That(room.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
            Assert.That(room.Function, Is.EqualTo(RoomFunction.Combat));

            // 可活动范围:围墙内侧围出的盒子,从地面到墙顶。
            Assert.That(room.FloorHeight, Is.EqualTo(3f));
            Assert.That(room.Bounds.min, Is.EqualTo(new Vector3(100f - 18f, 3f, -50f - 14f)));
            Assert.That(room.Bounds.max, Is.EqualTo(new Vector3(100f + 18f, 3f + 6f, -50f + 14f)));
            Assert.That(room.FallPlaneHeight, Is.EqualTo(3f - Config.FallPlaneDepth));

            Assert.That(room.PlayerSpawn, Is.EqualTo(origin + new Vector3(0f, 0f, -11f)));
            Assert.That(room.EnemySpawns, Has.Count.EqualTo(9));
            Assert.That(room.EnemySpawns[7].Position, Is.EqualTo(origin + new Vector3(-2.5f, 1f, 2f)));
            Assert.That(room.EnemySpawns[7].HasTag(RoomSpawnTags.Elevated), Is.True);
            Assert.That(room.EnemySpawns.Count(spawn => spawn.HasTag(RoomSpawnTags.Ground)), Is.EqualTo(7));

            Assert.That(room.Doors, Has.Count.EqualTo(4));
            Assert.That(room.Entry.Position, Is.EqualTo(origin + new Vector3(0f, 0f, -14f)));
            Assert.That(room.Entry.Inward, Is.EqualTo(Vector3.forward), "南墙上的门朝北(房间内部)开。");
            Assert.That(room.Entry.StandPosition, Is.EqualTo(room.Entry.Position + Vector3.forward * Config.DoorStandOff));
            Assert.That(room.Exits, Has.Count.EqualTo(3));
            Assert.That(room.Exits[0].Inward, Is.EqualTo(Vector3.right), "西墙上的门朝东开。");
            Assert.That(room.Exits.Select(exit => exit.Index), Is.EqualTo(new[] { 0, 1, 2 }));

            Assert.That(room.WindFlags, Has.Count.EqualTo(3));
            Assert.That(room.WindFlags[2], Is.EqualTo(origin + new Vector3(4f, 1f, 5f)));
            Assert.That(room.GrassPatches, Has.Count.EqualTo(4));
            Assert.That(room.GrassPatches[0].Radius, Is.EqualTo(2.5f));
            Assert.That(room.RewardSpot, Is.EqualTo(origin + new Vector3(0f, 0f, -7f)));

            // 交给视角档位的房间信息。
            var context = room.CreateViewContext(null);
            Assert.That(context.RoomBounds, Is.EqualTo(room.Bounds));
            Assert.That(context.FloorHeight, Is.EqualTo(room.FloorHeight));

            // 搬到别处的房间同样要通过校验:导航网格是跟着房间走的。
            var issues = RoomValidator.Validate(room, Config);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
        }

        [UnityTest]
        public IEnumerator Room_EverythingLivesUnderOneRoot_AndStyleSlotsComeFromTheSeam()
        {
            // 风格接缝:调用方给的"材质槽 → 材质"决定几何体的材质;缺的槽用平涂占位并打日志。
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var baseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
            Object.Destroy(probe);
            var provided = new Dictionary<string, Material>
            {
                [RoomStyleSlots.Ground] = new Material(baseMaterial) { name = "Test Ground" },
                [RoomStyleSlots.Wall] = new Material(baseMaterial) { name = "Test Wall" },
                [RoomStyleSlots.Cover] = new Material(baseMaterial) { name = "Test Cover" },
            };
            var asked = new List<string>();

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("风格档案没有材质槽 \"platform\""));
            var room = RoomBuilder.Build(RoomTestSupport.LoadLayout(), new RoomBuildContext
            {
                Config = Config,
                Style = slot =>
                {
                    asked.Add(slot);
                    return provided.TryGetValue(slot, out var material) ? material : null;
                },
            });
            _rooms.Add(room);
            yield return null;

            Assert.That(asked, Is.EquivalentTo(new[] { RoomStyleSlots.Ground, RoomStyleSlots.Wall, RoomStyleSlots.Cover, RoomStyleSlots.Platform }),
                "每个材质槽只问一次。");

            Material MaterialOf(string path) => room.Root.Find(path).GetComponent<Renderer>().sharedMaterial;
            Assert.That(MaterialOf(RoomBuilder.GroundName), Is.SameAs(provided[RoomStyleSlots.Ground]));
            Assert.That(MaterialOf($"{RoomBuilder.PerimeterName}/{RoomBuilder.PerimeterWallNames[0]}"), Is.SameAs(provided[RoomStyleSlots.Wall]));
            Assert.That(MaterialOf($"{RoomBuilder.CoverName}/{RoomBuilder.CoverName} 0"), Is.SameAs(provided[RoomStyleSlots.Cover]));
            Assert.That(MaterialOf($"{RoomBuilder.PlatformsName}/{RoomBuilder.PlatformsName} 0"), Is.Not.Null, "缺的材质槽用占位材质。");
            Assert.That(MaterialOf($"{RoomBuilder.RampsName}/{RoomBuilder.RampsName} 0"), Is.SameAs(MaterialOf($"{RoomBuilder.PlatformsName}/{RoomBuilder.PlatformsName} 0")));
            Assert.That(room.ResolveStyle(RoomStyleSlots.Prop), Is.Not.Null, "摆道具的一方能从房间取到道具槽的材质。");

            // 房间的每个碰撞体都在根物体下面。
            foreach (var collider in room.Root.GetComponentsInChildren<Collider>())
            {
                Assert.That(room.Owns(collider), Is.True);
            }

            Assert.That(room.PropRoot.IsChildOf(room.Root), Is.True);

            // 调用方给的材质归调用方:房间销毁后它们还在。
            Dispose(room);
            yield return null;
            Assert.That(provided.Values.All(material => material != null), Is.True);
            foreach (var material in provided.Values)
            {
                Object.Destroy(material);
            }
        }

        [UnityTest]
        public IEnumerator BuildThenDispose_Repeatedly_LeavesNoObjectsMaterialsMeshesOrNavMeshDataBehind()
        {
            var template = Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId);

            // 先搭一次再销毁:第一次会让引擎加载默认材质之类的共享对象,它们不算泄漏。
            Dispose(Build(template));
            yield return null;
            yield return null;
            var before = ObjectCensus.Take();
            Assert.That(NavMesh.CalculateTriangulation().indices.Length, Is.EqualTo(0), "前提:没有房间时导航系统里没有网格。");

            for (var i = 0; i < 6; i++)
            {
                var room = Build(template);
                Assert.That(NavMesh.CalculateTriangulation().indices.Length, Is.GreaterThan(0));
                Dispose(room);

                // 销毁当帧导航网格就已经摘掉,下一个房间可以马上搭。
                Assert.That(NavMesh.CalculateTriangulation().indices.Length, Is.EqualTo(0), "销毁房间后导航系统里不应当还有它的网格。");
                Assert.That(Physics.OverlapSphere(Vector3.zero, 200f).Count(room.Owns), Is.EqualTo(0), "销毁房间后它的碰撞体不应当还在物理查询里。");
                if (i % 2 == 0)
                {
                    yield return null;
                }
            }

            yield return null;
            yield return null;
            var after = ObjectCensus.Take();
            Assert.That(after.ToString(), Is.EqualTo(before.ToString()), "反复搭建再销毁之后,场景物体、材质、网格、导航网格数据的数量都要回到原来的值。");
        }

        [UnityTest]
        public IEnumerator Dispose_Twice_IsHarmless_AndQueriesAfterDisposeAreRejected()
        {
            var room = Build(Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId));
            yield return null;

            room.Dispose();
            room.Dispose();
            Assert.That(room.IsDisposed, Is.True);
            Assert.That(() => room.NearestValidPosition(Vector3.zero), Throws.TypeOf<System.ObjectDisposedException>());
        }

        [UnityTest]
        public IEnumerator FallenOrEmbeddedCharacter_NearestValidPosition_IsLegalGroundNearby()
        {
            // room-system"房间边界":掉出场景或卡入几何体的角色被送回最近的合法位置。这里验证房间给出的那个位置。
            var room = Build(Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId));
            yield return null;

            // 果园模板按长宽 ×5 放大：探针点从缩放后的真实掩体/平台几何按相对比例推导，不再写死放大后的绝对坐标。
            var layout = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId)).Layout;
            var factor = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            var lowWall = layout.Cover[0];
            var stump = layout.Cover[4];
            var platform = layout.Platforms[0];
            var lowWallPoint = new Vector3(lowWall.Center.x + lowWall.Size.x * 0.44f, 0.5f, lowWall.Center.y);
            var stumpPoint = new Vector3(stump.Center.x - stump.Size.x * 0.4f, 1f, stump.Center.y);
            var platformPoint = new Vector3(platform.Center.x, 0.5f, platform.Center.y + platform.Size.y * 0.133f);
            var cases = new (string Name, Vector3 Point, float MaxDistance)[]
            {
                ("掉到回收平面以下", new Vector3(5f * factor, room.FallPlaneHeight - 10f, -8f * factor), 1f),
                ("在围墙之外", new Vector3(room.Bounds.max.x + 110f, 0f, room.Bounds.max.z + 130f), 4f),
                ("卡在矮墙里", lowWallPoint, 3f),
                ("卡在粗树桩里", stumpPoint, 3f),
                ("卡在平台里面", platformPoint, 2.5f),
                ("站在掩体顶上", new Vector3(lowWallPoint.x, lowWall.Base + lowWall.Height, lowWallPoint.z), 3f),
                ("本来就合法", new Vector3(10f * factor, 0f, -10f * factor), 0.05f),
            };

            foreach (var (name, point, maxDistance) in cases)
            {
                var result = room.NearestValidPosition(point);
                Assert.That(room.IsOutOfBounds(result), Is.False, $"{name}:送回的位置要在房间里。");
                Assert.That(room.TryProjectToNavMesh(result, out _), Is.True, $"{name}:送回的位置要在导航网格上。");
                Assert.That(room.IsReachable(room.PlayerSpawn, result), Is.True, $"{name}:送回的位置要与玩家出生点连通。");

                // 落在真实的表面上:地面是 0,平台顶面是 1。
                Assert.That(result.y, Is.EqualTo(0f).Within(0.01f).Or.EqualTo(1f).Within(0.01f), $"{name}:送回的位置要落在地面或平台顶面上,实际高度 {result.y}。");

                // 是"最近"的:水平方向不会被送到房间另一头。
                var clamped = new Vector3(Mathf.Clamp(point.x, room.Bounds.min.x, room.Bounds.max.x), 0f, Mathf.Clamp(point.z, room.Bounds.min.z, room.Bounds.max.z));
                var horizontal = Vector2.Distance(new Vector2(result.x, result.z), new Vector2(clamped.x, clamped.z));
                Assert.That(horizontal, Is.LessThanOrEqualTo(maxDistance), $"{name}:送回的位置离原处 {horizontal:0.00} 米,太远了。");
            }

            Assert.That(room.IsOutOfBounds(new Vector3(0f, room.FallPlaneHeight - 0.1f, 0f)), Is.True, "低于回收平面算出界。");
            Assert.That(room.IsOutOfBounds(new Vector3(0f, room.FallPlaneHeight + 0.1f, 0f)), Is.False);
            Assert.That(room.IsOutOfBounds(new Vector3(room.Bounds.max.x + 5f, 1f, 0f)), Is.True, "翻到围墙外面算出界。");
            Assert.That(room.IsOutOfBounds(new Vector3(room.Bounds.max.x - 2.5f, 1f, room.Bounds.max.z - 2.5f)), Is.False);
        }

        [UnityTest]
        public IEnumerator Validation_EnemySpawnSealedOffFromThePlayer_IsReportedAsUnreachable()
        {
            // design.md"运行时烘焙导航网格可能出现不可达区域":把一个出现点用四面墙围死,校验要指出它与玩家出生点互相不可达。
            var layout = RoomTestSupport.LoadLayout();
            layout.Walls.Add(RoomTestSupport.Box(-14f, 12.5f, 6f, 1f, 3f));
            layout.Walls.Add(RoomTestSupport.Box(-14f, 7.5f, 6f, 1f, 3f));
            layout.Walls.Add(RoomTestSupport.Box(-16.5f, 10f, 1f, 6f, 3f));
            layout.Walls.Add(RoomTestSupport.Box(-11.5f, 10f, 1f, 6f, 3f));
            Assert.That(RoomTestSupport.ValidateLayout(layout, Config), Is.Empty, "前提:这份布局在数据层面没有问题,毛病只有烘焙之后才看得出来。");

            var room = Build(new LayoutRoomTemplate(layout));
            yield return null;

            var issues = RoomValidator.Validate(room, Config);
            Assert.That(issues, Has.Count.EqualTo(1), RoomTestSupport.Describe(issues));
            RoomTestSupport.AssertIssue(issues, "enemySpawns[0]");
            Assert.That(issues[0].Message, Does.Contain("走不到"));
        }

        [UnityTest]
        public IEnumerator Validation_EnemySpawnOnAPlatformWithNoRamp_IsReportedAsUnreachable()
        {
            // 平台上的出现点只有坡道才能让敌人走下来:拆掉坡道,平台上的两个出现点都不可达。
            var layout = RoomTestSupport.LoadLayout();
            layout.Ramps.Clear();
            Assert.That(RoomTestSupport.ValidateLayout(layout, Config), Is.Empty, "前提:1 米高的平台玩家跳得上去,数据校验放行。");

            var room = Build(new LayoutRoomTemplate(layout));
            yield return null;

            var issues = RoomValidator.Validate(room, Config);
            Assert.That(issues.Select(issue => issue.Field), Is.EquivalentTo(new[] { "enemySpawns[7]", "enemySpawns[8]" }), RoomTestSupport.Describe(issues));
        }

        [UnityTest]
        public IEnumerator Validation_DoorBlockedByAWall_IsReportedAsUnreachable()
        {
            // 在北门前砌一道把它整个围住的墙:数据上门前的站立点是空的,但从玩家出生点走不到。
            var layout = RoomTestSupport.LoadLayout();
            layout.Walls.Add(RoomTestSupport.Box(0f, 9.75f, 9f, 0.5f, 3f));
            layout.Walls.Add(RoomTestSupport.Box(-4.25f, 11.75f, 0.5f, 4.5f, 3f));
            layout.Walls.Add(RoomTestSupport.Box(4.25f, 11.75f, 0.5f, 4.5f, 3f));
            layout.EnemySpawns[4].Position = new Vector3(0f, 0f, 7.5f);
            layout.Cover.RemoveAt(6);
            layout.Cover.RemoveAt(5);
            Assert.That(RoomTestSupport.ValidateLayout(layout, Config), Is.Empty, "前提:这份布局在数据层面没有问题。");

            var room = Build(new LayoutRoomTemplate(layout));
            yield return null;

            var issues = RoomValidator.Validate(room, Config);
            Assert.That(issues, Has.Count.EqualTo(1), RoomTestSupport.Describe(issues));
            RoomTestSupport.AssertIssue(issues, "doors[exit 1]");
        }

        [UnityTest]
        public IEnumerator PlayerSpawnedAtTheRoomSpawn_StandsOnTheFloor_AndCanWalkUpTheRampOntoThePlatform()
        {
            var room = Build(Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId));
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(Shards.Game.Input.InputMode.Gameplay);

            var player = PlayerFactory.Create(
                new PlayerDependencies
                {
                    Config = Bootstrap.Tuning.Player,
                    Input = GameInput,
                    Displacement = Bootstrap.Displacement,
                    Combat = Bootstrap.Combat,
                    Interactions = Bootstrap.Interactions,
                    View = Bootstrap.Views,
                },
                room.PlayerSpawn,
                room.PlayerSpawnYaw);
            Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(player));

            for (var i = 0; i < 120 && !player.Motor.IsGrounded; i++)
            {
                yield return null;
            }

            Assert.That(player.Motor.IsGrounded, Is.True, "角色要落在房间的地面上。");
            Assert.That(player.Position.y, Is.EqualTo(room.FloorHeight).Within(0.05f));
            Assert.That(room.IsOutOfBounds(player.Position), Is.False);

            // 把角色放到西侧坡道低端前 1.5 米,面朝东(镜头也朝东),按住前进:应当沿 ×5 后的坡道走上 1 米高的平台。
            // 起点与平台西缘都从缩放后的真实坡道/平台几何推导,不写死放大后的坐标。
            var orchard = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId)).Layout;
            var platform = orchard.Platforms[0];
            var ramp = orchard.Ramps[0];
            var heading = new Vector2(Mathf.Sin(ramp.Yaw * Mathf.Deg2Rad), Mathf.Cos(ramp.Yaw * Mathf.Deg2Rad));
            var lowEnd = ramp.Center - heading * (ramp.Size.y * 0.5f);
            var start = new Vector3(lowEnd.x - heading.x * 1.5f, room.FloorHeight, lowEnd.y - heading.y * 1.5f);
            var westEdge = platform.Center.x - platform.Size.x * 0.5f;
            player.Motor.Teleport(start);
            Bootstrap.Views.SetLook(90f, 10f);
            yield return null;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(4.6f);
            Release(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);

            Assert.That(player.Position.y, Is.EqualTo(room.FloorHeight + 1f).Within(0.05f), $"角色应当走上了平台,实际位置 {player.Position}。");
            Assert.That(player.Position.x, Is.GreaterThan(westEdge), "角色应当已经过了坡道的高端。");
            Assert.That(player.Motor.IsGrounded, Is.True);
        }

        private Room Build(IRoomTemplate template, Vector3 origin = default)
        {
            var room = template.Build(new RoomBuildContext { Config = Config, Origin = origin });
            _rooms.Add(room);
            return room;
        }

        private void Dispose(Room room)
        {
            room.Dispose();
            _rooms.Remove(room);
        }

        /// <summary>把测得的耗时写到 <c>artifacts/unity/</c> 下,与其余批处理日志放在一起。</summary>
        internal static void WriteTimingRecord(string fileName, IEnumerable<string> lines)
        {
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "unity"));
            Directory.CreateDirectory(directory);
            File.WriteAllLines(Path.Combine(directory, fileName), lines);
        }

        /// <summary>引擎里几类对象的数量:用来确认销毁房间之后没有东西留下。</summary>
        private readonly struct ObjectCensus
        {
            private readonly int _gameObjects;
            private readonly int _materials;
            private readonly int _meshes;
            private readonly int _navMeshData;

            private ObjectCensus(int gameObjects, int materials, int meshes, int navMeshData)
            {
                _gameObjects = gameObjects;
                _materials = materials;
                _meshes = meshes;
                _navMeshData = navMeshData;
            }

            public static ObjectCensus Take()
            {
                return new ObjectCensus(
                    Resources.FindObjectsOfTypeAll<GameObject>().Length,
                    Resources.FindObjectsOfTypeAll<Material>().Length,
                    Resources.FindObjectsOfTypeAll<Mesh>().Length,
                    Resources.FindObjectsOfTypeAll<NavMeshData>().Length);
            }

            public override string ToString()
            {
                return $"GameObject={_gameObjects} Material={_materials} Mesh={_meshes} NavMeshData={_navMeshData}";
            }
        }
    }
}
