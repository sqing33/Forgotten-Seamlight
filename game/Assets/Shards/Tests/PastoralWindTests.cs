using System.Collections;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>用真实模板、马达、导航和池化弹体测位置差,而非直接调用风力公式。</summary>
    public sealed class PastoralWindTests : SimulatedInputTestBase
    {
        private const ulong Seed = 127169;
        private const float Step = 1f / 30f;
        private PlayerCharacter _player;
        private EnemyActor _chaser;
        private EnemyActor _fluff;
        private EnemyActor _shooter;

        [UnityTest]
        public IEnumerator AllThreeRooms_UnitsAndBothShotsFollowWind_FluffRespondsMore_AndForecastLeads()
        {
            foreach (var id in new[] { RoomTestSupport.SampleTemplateId, "pastoral.fp.combat.courtyard", "pastoral.td2d.combat.pillars" })
            {
                using (var room = Build(id))
                {
                    Enter(room);
                    Vector3 initial;
                    Vector3 next;
                    float[] tail;
                    float[] head;
                    float[] cross;
                    float[] diagonal;
                    float[] turned;
                    using (var wind = new PastoralWind(Bootstrap, room, Seed))
                    {
                        initial = wind.Direction;
                        next = wind.Forecast;
                        Assert.That(next, Is.Not.EqualTo(initial));
                        AssertIndicators(room, initial);
                        tail = Measure(room, initial);
                        head = Measure(room, -initial);
                        var across = Vector3.Cross(Vector3.up, initial);
                        cross = Measure(room, across);
                        diagonal = Measure(room, (initial + across).normalized);

                        var warnings = 0;
                        wind.Warning += () =>
                        {
                            warnings++;
                            Assert.That(wind.WarningSeconds, Is.GreaterThanOrEqualTo(2f));
                            Assert.That(wind.Direction, Is.EqualTo(initial));
                            AssertIndicators(room, next);
                        };
                        for (var frame = 0; frame < 900 && warnings == 0; frame++)
                        {
                            wind.Tick(FrameSeconds);
                        }

                        Assert.That(warnings, Is.EqualTo(1));
                        var lead = wind.WarningSeconds;
                        wind.Tick(0f);
                        Assert.That(wind.WarningSeconds, Is.EqualTo(lead));
                        wind.Tick(lead - 0.05f);
                        Assert.That(wind.Direction, Is.EqualTo(initial));
                        Assert.That(Measure(room, initial), Is.EqualTo(tail).Within(0.02f));
                        wind.Tick(0.06f);
                        Assert.That(wind.WarningSeconds, Is.Zero);
                        Assert.That(warnings, Is.EqualTo(1));
                        Assert.That(wind.Direction, Is.EqualTo(next));
                        AssertIndicators(room, next);
                        turned = Measure(room, next);
                    }

                    var calm = Measure(room, initial);
                    var restored = Measure(room, -initial);
                    var subjects = new[] { "player", "chaser", "fluff", "player shot", "enemy shot" };
                    for (var i = 0; i < subjects.Length; i++)
                    {
                        var label = room.ViewMode + " " + subjects[i];
                        Debug.Log($"[Shards][Test] {label} m/s: calm={calm[i]:F3}, tail={tail[i]:F3}, head={head[i]:F3}, turned={turned[i]:F3}");
                        Assert.That(calm[i], Is.GreaterThan(0f), label);
                        Assert.That(restored[i], Is.EqualTo(calm[i]).Within(0.02f), label);
                        Assert.That(head[i], Is.LessThan(calm[i]), label);
                        Assert.That(tail[i], Is.GreaterThan(calm[i]), label);
                        Assert.That(cross[i], Is.EqualTo(calm[i]).Within(0.02f), label);
                        Assert.That(diagonal[i] - calm[i], Is.EqualTo((tail[i] - calm[i]) / Mathf.Sqrt(2f)).Within(0.02f), label);
                        Assert.That(turned[i], Is.EqualTo(tail[i]).Within(0.02f), label);
                    }

                    foreach (var i in new[] { 1, 3, 4 })
                    {
                        Assert.That(tail[i] / calm[i], Is.EqualTo(tail[0] / calm[0]).Within(0.01f), subjects[i]);
                        Assert.That(head[i] / calm[i], Is.EqualTo(head[0] / calm[0]).Within(0.01f), subjects[i]);
                    }

                    Assert.That(tail[2] / calm[2], Is.GreaterThan(tail[1] / calm[1]));
                    Assert.That(head[2] / calm[2], Is.LessThan(head[1] / calm[1]));
                    Bootstrap.Enemies.Clear();
                    Bootstrap.Views.Exit();
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator LongFrameCannotSkipWarning_GustExpires_AndDisposalRemovesPropsAndFilter()
        {
            using (var room = Build(RoomTestSupport.SampleTemplateId))
            {
                Enter(room);
                var wind = new PastoralWind(Bootstrap, room, Seed);
                var initial = wind.Direction;
                var next = wind.Forecast;
                var indicators = room.PropRoot.Find("Pastoral Wind");
                var flagMesh = indicators.Find("Wind Flag").GetComponent<MeshFilter>().sharedMesh;
                var grassMesh = indicators.Find("Wind Grass").GetComponent<MeshFilter>().sharedMesh;
                var normal = Measure(room, initial);
                var warnings = 0;
                wind.Warning += () => warnings++;
                wind.Gust();
                wind.Tick(0f);
                Assert.That(Measure(room, initial)[0], Is.GreaterThan(normal[0]));
                wind.Tick(20f);
                Assert.That(warnings, Is.EqualTo(1));
                Assert.That(wind.WarningSeconds, Is.GreaterThanOrEqualTo(2f));
                Assert.That(wind.Direction, Is.EqualTo(initial));
                Assert.That(Measure(room, initial), Is.EqualTo(normal).Within(0.02f));
                wind.Tick(wind.WarningSeconds);
                Assert.That(wind.Direction, Is.EqualTo(next));
                wind.Dispose();
                wind.Dispose();
                Assert.That(indicators.gameObject.activeSelf, Is.False);
                Assert.That(Measure(room, next)[0], Is.LessThan(normal[0]));
                Bootstrap.Enemies.Clear();
                yield return null;
                Assert.That(flagMesh == null && grassMesh == null && indicators == null, Is.True);
                using (var replay = new PastoralWind(Bootstrap, room, Seed))
                {
                    Assert.That(replay.Direction, Is.EqualTo(initial));
                    Assert.That(replay.Forecast, Is.EqualTo(next));
                }
            }
        }

        private Room Build(string id) => Bootstrap.RoomTemplates.Find(id).Build(new RoomBuildContext
        {
            Config = Bootstrap.Tuning.Rooms,
            Origin = new Vector3(12f, 0f, 18f),
        });

        private void Enter(Room room)
        {
            if (_player == null)
            {
                _player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = Bootstrap.Tuning.Player, Input = GameInput, Displacement = Bootstrap.Displacement,
                    Combat = Bootstrap.Combat, Interactions = Bootstrap.Interactions, View = Bootstrap.Views,
                }, room.PlayerSpawn, room.PlayerSpawnYaw);
            }

            _player.Teleport(room.PlayerSpawn);
            Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(_player));
            _chaser = Bootstrap.Enemies.Spawn("enemy.chaser", room.PlayerSpawn + Vector3.left * 2f);
            _fluff = Bootstrap.Enemies.Spawn("enemy.fluff", room.PlayerSpawn + Vector3.right * 2f);
            _shooter = Bootstrap.Enemies.Spawn("enemy.shooter", room.PlayerSpawn + Vector3.forward * 2f);
        }

        // 在同一帧内从同一平坦开阔起点逐项步进,避免 AI、帧率和不同碰撞路径干扰对照。
        private float[] Measure(Room room, Vector3 direction)
        {
            _player.Teleport(room.PlayerSpawn);
            _player.Motor.SetPlanarVelocity(direction * 5f);
            _player.Motor.Simulate(direction * 5f, Step);
            var playerSpeed = Vector3.Dot(_player.Position - room.PlayerSpawn, direction) / Step;
            var chaserSpeed = Walk(_chaser, direction);
            var fluffSpeed = Walk(_fluff, direction);
            var shots = Bootstrap.Projectiles;
            var spec = new ProjectileSpec { Speed = 12f, Range = 30f, Radius = 0.05f, Motion = ProjectileMotion.Straight };
            var playerShot = shots.Launch(new ProjectileState(_player.Unit, Bootstrap.Combat.Context.NextAttackId()),
                spec, _player.AimOrigin, direction);
            var enemyShot = shots.Launch(new ProjectileState(_shooter.Unit, Bootstrap.Combat.Context.NextAttackId()),
                spec, _shooter.AimOrigin, direction);
            var fromPlayer = playerShot.Position;
            var fromEnemy = enemyShot.Position;
            ((ICombatTickable)shots).CombatTick(Step);
            Assert.That(playerShot.IsFlying && enemyShot.IsFlying, Is.True);
            var playerBullet = Vector3.Dot(playerShot.Position - fromPlayer, direction) / Step;
            var enemyBullet = Vector3.Dot(enemyShot.Position - fromEnemy, direction) / Step;
            if (room.ViewMode == ViewModeId.TopDown2D)
            {
                Assert.That(playerShot.Position.y, Is.EqualTo(room.FloorHeight + Bootstrap.Tuning.Projectiles.PlaneFlightHeight).Within(0.001f));
                Assert.That(_player.Position.y, Is.EqualTo(room.FloorHeight).Within(0.001f));
            }

            shots.ClearAll();
            return new[] { playerSpeed, chaserSpeed, fluffSpeed, playerBullet, enemyBullet };
        }

        private static float Walk(EnemyActor enemy, Vector3 direction)
        {
            var start = enemy.Position;
            enemy.Navigator.MoveInDirection(direction, Step);
            var speed = Vector3.Dot(enemy.Position - start, direction) / Step;
            enemy.Navigator.Teleport(start);
            return speed;
        }

        private void AssertIndicators(Room room, Vector3 expected)
        {
            var root = room.PropRoot.Find("Pastoral Wind");
            Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
            var flags = 0;
            var grass = 0;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var flag = filter.name == "Wind Flag";
                if (!flag && filter.name != "Wind Grass")
                {
                    continue;
                }

                var slot = flag ? StyleSlot.Cloth : StyleSlot.Grass;
                var renderer = filter.GetComponent<MeshRenderer>();
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.sharedMaterial, Is.SameAs(Bootstrap.Rendering.Style.GetMaterial(slot)));
                var vertices = filter.sharedMesh.vertices;
                // 检查真正的旗尖和草叶从根到尖的平均朝向,而不只检查父节点的旋转。
                var lean = Vector3.zero;
                if (flag)
                {
                    flags++;
                    lean = vertices[vertices.Length - 1] - (vertices[0] + vertices[1]) * 0.5f;
                }
                else
                {
                    grass++;
                    for (var i = 0; i < vertices.Length; i += 3)
                    {
                        lean += vertices[i + 2] - (vertices[i] + vertices[i + 1]) * 0.5f;
                    }
                }

                var world = filter.transform.TransformVector(lean);
                world.y = 0f;
                Assert.That(Vector3.Dot(world.normalized, expected), Is.GreaterThan(0.99f), filter.name);
            }

            Assert.That(flags, Is.EqualTo(room.WindFlags.Count).And.GreaterThan(0));
            Assert.That(grass, Is.EqualTo(room.GrassPatches.Count).And.GreaterThan(0));
        }
    }
}
