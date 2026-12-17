using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Tests
{
    public sealed class CrossingLayoutTests : GameplayTestBase
    {
        // 只用待测房间的碰撞体和导航网格，不搭 TestArena。
        protected override IEnumerator OnSceneReady() { yield break; }

        private Room Build(string id) => CrossingLayouts.Resolve(id).Build(
            new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });

        [TestCase("pastoral.td2d.start.yard", ViewModeId.TopDown2D, RoomFunction.Start)]
        [TestCase("pastoral.td2d.rest.well", ViewModeId.TopDown2D, RoomFunction.Rest)]
        [TestCase("ink.ots.combat.bay", ViewModeId.OverTheShoulder, RoomFunction.Combat)]
        [TestCase("ink.ots.combat.bridge", ViewModeId.OverTheShoulder, RoomFunction.Combat)]
        [TestCase("ink.fp.combat.gallery", ViewModeId.FirstPerson, RoomFunction.Combat)]
        [TestCase("ink.fp.combat.ferry", ViewModeId.FirstPerson, RoomFunction.Combat)]
        [TestCase("ink.fp.boss.pool", ViewModeId.FirstPerson, RoomFunction.Boss)]
        [TestCase("glass.ots.combat.rose-nave", ViewModeId.OverTheShoulder, RoomFunction.Combat)]
        [TestCase("glass.ots.combat.triforium", ViewModeId.OverTheShoulder, RoomFunction.Combat)]
        [TestCase("glass.fp.combat.choir", ViewModeId.FirstPerson, RoomFunction.Combat)]
        [TestCase("glass.fp.combat.lantern", ViewModeId.FirstPerson, RoomFunction.Combat)]
        [TestCase("glass.td2d.combat.lattice", ViewModeId.TopDown2D, RoomFunction.Combat)]
        [TestCase("glass.td2d.combat.fountain", ViewModeId.TopDown2D, RoomFunction.Combat)]
        public void BuildsOutsideP1_AndSupportsRoomEntryAndSpawns(string id, ViewModeId mode, RoomFunction function)
        {
            Assert.That(Bootstrap.RoomTemplates.Templates.Count, Is.EqualTo(Bootstrap.Combat.Content.RoomTemplates.Items.Count),
                "共享池模板数应与 room_templates 计划登记数一致");
            Assert.That(Bootstrap.RoomTemplates.Find(id), Is.Null);
            using var room = Build(id);
            Assert.That(room.TemplateId, Is.EqualTo(id));
            Assert.That(room.World, Is.EqualTo(id.StartsWith("glass.") ? "world.stainedglass" : mode == ViewModeId.TopDown2D ? "world.pastoral" : "world.ink"));
            Assert.That(room.Function, Is.EqualTo(function));
            Assert.That(room.Exits.Count, Is.EqualTo(function == RoomFunction.Combat ? 3 : 1));
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));

            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            Assert.That(Views.Current.Id, Is.EqualTo(mode));
            Assert.That(Bootstrap.Displacement.AllowsVerticalMotion, Is.EqualTo(mode != ViewModeId.TopDown2D));
            using var sites = new RiftSites(Bootstrap, room);
            sites.SealEntrance();
            if (function == RoomFunction.Rest) sites.AddRest(() => { });
            if (mode == ViewModeId.TopDown2D && function != RoomFunction.Combat)
            {
                Assert.That(room.EnemySpawns, Is.Empty);
                Assert.That(room.WindFlags, Is.Not.Empty);
                return;
            }

            Assert.That(room.WindFlags, Is.Empty);
            Bootstrap.Enemies.BindRoom(room);
            try
            {
                // 用已有敌人验证锚点能实际生成并绑定导航，不依赖样局编组或水墨敌人。
                foreach (var spawn in room.EnemySpawns)
                {
                    var enemyId = spawn.HasTag(RoomSpawnTags.Boss) ? "enemy.boss.scarecrow" :
                        spawn.HasTag(RoomSpawnTags.Elevated) ? "enemy.shooter" : "enemy.chaser";
                    var enemy = Bootstrap.Enemies.Spawn(enemyId, spawn.Position);
                    Assert.That(enemy.Navigator.UsesNavMesh, Is.True, spawn.Position.ToString());
                    Assert.That(Vector3.Distance(enemy.Position, spawn.Position), Is.LessThan(0.05f));
                }
            }
            finally
            {
                Bootstrap.Enemies.Clear();
            }
        }

        // 模板里写死的战术坐标按未放大场地书写；房间放大后按 room.ScaleFactor 换算到同一相对位置。
        private static Vector3 P(Room room, float x, float y, float z)
        {
            var s = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            return new Vector3(x * s, y, z * s);
        }

        [Test]
        public void Bay_WestCoverBlocksSightButLeavesAnOuterRetreat()
        {
            using var room = Build("ink.ots.combat.bay");
            var scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            Assert.That(room.EnemySpawns[0].Position.z, Is.Positive);
            Assert.That(room.EnemySpawns[1].HasTag(RoomSpawnTags.Elevated), Is.True);
            Assert.That(room.EnemySpawns.All(s => s.Position.x > -8.5f * scale), Is.True);
            Assert.That(Physics.Linecast(P(room, -6, 1.6f, -5), P(room, -6, 1.6f, 7)), Is.True);
            AssertClearPath(room, P(room, -12, 0, -6), P(room, -12, 0, 8));
            AssertClearPath(room, room.PlayerSpawn, room.EnemySpawns[0].Position);
        }

        [Test]
        public void Bridge_CentralBreakForcesADetourAndRecoversNearby()
        {
            using var room = Build("ink.ots.combat.bridge");
            Assert.That(room.EnemySpawns[0].Position.y, Is.GreaterThan(room.PlayerSpawn.y));
            Assert.That(room.EnemySpawns[1].HasTag(RoomSpawnTags.Ground), Is.True);
            Assert.That(Physics.Linecast(room.PlayerSpawn + Vector3.up, room.RewardSpot + Vector3.up), Is.True);
            AssertClearPath(room, P(room, -12, 0, 9), P(room, 14, 0, 9));
            AssertClearPath(room, P(room, -12, 0, -12), P(room, 14, 0, -12));
            var fallen = new Vector3(0, room.FallPlaneHeight - 1, 0);
            Assert.That(room.IsOutOfBounds(fallen), Is.True);
            var recovered = room.NearestValidPosition(fallen);
            Assert.That(recovered.magnitude, Is.LessThan(5f * room.ScaleFactor));
            Assert.That(room.IsReachable(recovered, room.PlayerSpawn), Is.True);
        }

        [TestCase("ink.fp.combat.gallery")]
        [TestCase("ink.fp.combat.ferry")]
        [TestCase("ink.fp.boss.pool")]
        [TestCase("glass.fp.combat.lantern")]
        public void FirstPerson_SeesOpeningTargetAndCanSidestep(string id)
        {
            using var room = Build(id);
            var target = room.EnemySpawns[0];
            var forward = Quaternion.Euler(0, room.PlayerSpawnYaw, 0) * Vector3.forward;
            Assert.That(Vector3.Dot(forward, (target.Position - room.PlayerSpawn).normalized), Is.GreaterThan(0.99f));
            var eye = Vector3.up * 1.6f;
            Assert.That(Physics.Linecast(room.PlayerSpawn + eye, target.Position + eye), Is.False);
            AssertClearPath(room, room.PlayerSpawn - Vector3.right * 2.5f, room.PlayerSpawn + Vector3.right * 2.5f);
            if (id == "ink.fp.combat.gallery")
            {
                Assert.That(room.EnemySpawns[1].HasTag(RoomSpawnTags.Elevated), Is.True);
                AssertClearPath(room, P(room, 10, 0, -8), P(room, 10, 0, 16));
                Assert.That(Physics.Linecast(P(room, -4, 1.6f, -11), P(room, -4, 1.6f, -5)), Is.True);
                return;
            }

            if (id == "glass.fp.combat.lantern")
            {
                // 灯楼是十字回廊:中央圣水台高台 + 四臂地面位,没有水墨/剪纸式双翼楼。
                Assert.That(room.EnemySpawns.Any(s => s.HasTag(RoomSpawnTags.Elevated)), Is.True);
                Assert.That(room.IsReachable(room.PlayerSpawn, room.EnemySpawns[0].Position), Is.True, "灯楼中央高台应可达");
                return;
            }

            var wings = room.EnemySpawns.Where(s => s.HasTag(RoomSpawnTags.Elevated)).ToArray();
            Assert.That(wings.Count(s => s.Position.x < 0), Is.EqualTo(1));
            Assert.That(wings.Count(s => s.Position.x > 0), Is.EqualTo(1));
            foreach (var wing in wings)
            {
                var x = wing.Position.x;
                var z = 13f * (room.ScaleFactor > 0f ? room.ScaleFactor : 1f);
                AssertClearPath(room, new Vector3(x, 0, -z), new Vector3(x, 0, z));
                Assert.That(room.IsReachable(wing.Position, room.RewardSpot), Is.True);
                if (room.Function == RoomFunction.Boss)
                {
                    Assert.That(target.HasTag(RoomSpawnTags.Boss), Is.True);
                    Assert.That(Physics.Linecast(wing.Position + eye, target.Position + eye), Is.False);
                }
            }
        }

        private static void AssertClearPath(Room room, Vector3 from, Vector3 to)
        {
            Assert.That(room.TryProjectToNavMesh(from, out var a), Is.True, from.ToString());
            Assert.That(room.TryProjectToNavMesh(to, out var b), Is.True, to.ToString());
            Assert.That(NavMesh.Raycast(a, b, out _, NavMesh.AllAreas), Is.False, $"{from} -> {to}");
        }
    }
}
