using System.Collections;
using NUnit.Framework;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class P1EnemyWatchdogTests : EnemyTestBase
    {
        private sealed class PinEnemy : IDisplacementFilter
        {
            public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
                => request.Source is Transform root && root.TryGetComponent<EnemyActor>(out _) ? Vector3.zero : displacement;
        }

        private Room BuildHedges()
        {
            var template = Bootstrap.RoomTemplates.Find("pastoral.td2d.combat.hedges");
            var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 100f });
            SpawnPlayer(Views, room.PlayerSpawn);
            Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            MakePlayerInvincible();
            Enemies.BindRoom(room);
            return room;
        }

        [UnityTest]
        public IEnumerator LastEnemyInsideSolidCover_ReturnsToReachableGroundAndStaysOnPlane()
        {
            using (var room = BuildHedges())
            {
                try
                {
                    yield return WaitUntilGrounded();
                    // 模板里 (10.5, 0) 的树篱掩体随房间 ×5 放大；按房间比例换算落点，不把放大后的坐标写死。
                    var factor = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
                    var trapped = room.Origin + Vector3.right * (10.5f * factor);
                    Assert.That(room.IsReachable(Player.Position, trapped), Is.False);
                    var enemy = Enemies.Spawn("enemy.chaser", room.EnemySpawns[0].Position);
                    enemy.transform.position = trapped;
                    Physics.SyncTransforms();
                    var defeated = 0;
                    Enemies.Defeated += _ => defeated++;
                    yield return WaitGameSeconds(0.5f);
                    Assert.That(enemy.Position, Is.EqualTo(trapped), "非法落点不能直接穿墙走出。");
                    yield return WaitGameSeconds(Enemies.Config.StuckTimeout + 0.4f);
                    Assert.That(Enemies.AliveCount, Is.EqualTo(1));
                    Assert.That(defeated, Is.Zero);
                    Assert.That(room.IsReachable(Player.Position, enemy.Position), Is.True);
                    Assert.That(enemy.Navigator.UsesNavMesh, Is.True);
                    var reset = enemy.Position;
                    enemy.transform.position += Vector3.up * 2f;
                    for (var i = 0; i < 60; i++)
                    {
                        yield return null;
                        Assert.That(enemy.Position.y, Is.EqualTo(room.FloorHeight).Within(0.001f));
                    }
                    Assert.That(Vector3.Distance(reset, enemy.Position), Is.GreaterThan(0.2f));
                    enemy.transform.position = room.Origin + Vector3.right * (12f * factor);
                    yield return null;
                    Assert.That(room.IsOutOfBounds(enemy.Position), Is.False);
                    Assert.That(room.IsReachable(Player.Position, enemy.Position), Is.True);
                }
                finally { Enemies.Clear(); }
            }
        }

        [UnityTest]
        public IEnumerator PersistentlyPinnedEnemy_RelocatesThenRetiresOnceWithoutCountingAKill()
        {
            using (var room = BuildHedges())
            {
                var pin = new PinEnemy();
                Bootstrap.Displacement.AddFilter(pin);
                try
                {
                    yield return WaitUntilGrounded();
                    var start = room.EnemySpawns[0].Position;
                    var enemy = Enemies.Spawn("enemy.chaser", start);
                    var retired = 0;
                    var kills = 0;
                    Enemies.Defeated += e => { if (e.WasRemoved) retired++; };
                    Combat.ActorDied += _ => kills++;
                    yield return WaitGameSeconds(Enemies.Config.StuckTimeout + 0.65f);
                    Assert.That(Enemies.AliveCount, Is.EqualTo(1));
                    Assert.That(Vector3.Distance(start, enemy.Position), Is.GreaterThan(1f));
                    for (var i = 0; i < 720 && Enemies.AliveCount != 0; i++) yield return null;
                    Assert.That(Enemies.AliveCount, Is.Zero);
                    Assert.That(Enemies.PendingEffects, Is.Zero);
                    Assert.That(retired, Is.EqualTo(1));
                    Assert.That(kills, Is.Zero);
                }
                finally
                {
                    Bootstrap.Displacement.RemoveFilter(pin);
                    Enemies.Clear();
                }
            }
        }
    }
}
