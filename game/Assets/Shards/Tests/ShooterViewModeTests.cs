using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 9.5:射手——保持距离、带预警的远程攻击、用几何体拼出的轮廓。
    /// 对应 enemies 规格"同一敌人三档可玩":射手分别出现在越肩第三人称、第一人称和 2D 俯视房间里,
    /// 都会移动、瞄准、带预警地开火,并可被玩家命中。
    /// </summary>
    public sealed class ShooterViewModeTests : EnemyTestBase
    {
        /// <summary>越肩第三人称:射手会移动、带线形预警开火,并且可以被命中。</summary>
        [UnityTest]
        public IEnumerator Shooter_InOverTheShoulderView_MovesTelegraphsAndCanBeHit()
        {
            yield return RunScenario(ViewModeId.OverTheShoulder);
        }

        /// <summary>第一人称:同一套行为与预警在第一人称下同样成立。</summary>
        [UnityTest]
        public IEnumerator Shooter_InFirstPersonView_MovesTelegraphsAndCanBeHit()
        {
            yield return RunScenario(ViewModeId.FirstPerson);
        }

        /// <summary>2D 俯视:射手在平面内移动、开火,不离开平面,并且可以被命中。</summary>
        [UnityTest]
        public IEnumerator Shooter_InTopDown2DView_MovesTelegraphsAndCanBeHit()
        {
            yield return RunScenario(ViewModeId.TopDown2D);
        }

        /// <summary>
        /// 任务 9.2 的线形预警朝向:射手在玩家斜 45° 方向开火时,地面线形预警的**物体朝向**必须跟着攻击方向转,
        /// 而不是恒为世界 Z。这条断言读预警物体的 transform(不是请求里的方向字段),所以漏转会被抓住。
        /// </summary>
        [UnityTest]
        public IEnumerator Shooter_WarningMarkIsRotatedTowardsTheShotOffAxis()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            DisablePlayerCrits();
            MakePlayerInvincible();

            // 把射手放在玩家的斜 45° 方向:两者的连线不沿世界 Z。
            var offAxis = Quaternion.Euler(0f, 45f, 0f) * Vector3.forward;
            var spawn = Player.Position + offAxis * 6f;
            var shooter = Enemies.Spawn("enemy.shooter", new Vector3(spawn.x, Arena.FloorHeight, spawn.z));

            // 投射物会被回收再用。只在首发回调中复制方向，后续发射不能覆盖它。
            Vector3? firstDirection = null;
            Bootstrap.Projectiles.Spawned += projectile =>
            {
                if (!firstDirection.HasValue && ReferenceEquals(projectile.State.Owner, shooter.Unit))
                {
                    firstDirection = projectile.Direction;
                }
            };

            Vector3? markForward = null;
            Vector3? arrowForward = null;
            Warnings.WarningStarted += warning =>
            {
                if (warning.Shape == EnemyWarningShape.Line && markForward == null && warning.Mark != null)
                {
                    // 读物体的实际朝向:线形的长边是物体局部 Z。
                    markForward = Planar(warning.Mark.transform.rotation * Vector3.forward).normalized;
                    var child = warning.Mark.transform.Find("Warning Chevrons");
                    if (child != null)
                    {
                        var vertices = child.GetComponent<MeshFilter>().sharedMesh.vertices;
                        arrowForward = child.TransformVector(vertices[2] - (vertices[0] + vertices[4]) * 0.5f);
                    }
                }
            };

            yield return WaitGameSeconds(6f);
            Assert.That(markForward.HasValue, Is.True, "前提:射手发出了线形预警。");
            Assert.That(firstDirection.HasValue, Is.True, "前提:预警之后开火。");

            var shotDirection = Planar(firstDirection.Value).normalized;
            Assert.That(Mathf.Abs(shotDirection.x), Is.GreaterThan(0.5f), "前提:首发偏离正负 Z 轴超过 30°");
            Assert.That(Mathf.Abs(shotDirection.z), Is.GreaterThan(0.5f), "前提:首发偏离正负 X 轴超过 30°");

            Assert.That(arrowForward.HasValue, Is.True, "前提:读到地面箭头的真实网格");
            Assert.That(arrowForward.Value.magnitude, Is.GreaterThan(0.01f));
            Assert.That(Vector3.Angle(arrowForward.Value, shotDirection), Is.LessThan(0.5f));
            var angle = Vector3.Angle(markForward.Value, shotDirection);
            Assert.That(angle, Is.LessThan(15f),
                $"线形预警的物体朝向是 {markForward.Value:F3},弹道是 {shotDirection:F3},相差 {angle:F1} 度。");
        }

        private IEnumerator RunScenario(ViewModeId mode)
        {
            yield return SpawnPlayerInView(mode);
            DisablePlayerCrits();
            MakePlayerInvincible();

            var floor = Arena.FloorHeight;
            var spawn = Player.Position + Vector3.forward * 5f;
            var shooter = Enemies.Spawn("enemy.shooter", new Vector3(spawn.x, floor, spawn.z));

            var warnings = new List<EnemyWarning>();
            (Vector3 Direction, Faction Faction)? firstShot = null;
            Warnings.WarningStarted += warnings.Add;
            Bootstrap.Projectiles.Spawned += projectile =>
            {
                if (!firstShot.HasValue && ReferenceEquals(projectile.State.Owner, shooter.Unit))
                {
                    firstShot = (projectile.Direction, projectile.Faction);
                }
            };

            var startPosition = shooter.Position;
            var moved = 0f;
            var until = Time.time + 8f;
            while (Time.time < until && (!firstShot.HasValue || moved < 0.5f))
            {
                var delta = shooter.Position - startPosition;
                delta.y = 0f;
                moved = Mathf.Max(moved, delta.magnitude);
                if (mode == ViewModeId.TopDown2D)
                {
                    Assert.That(shooter.Position.y, Is.EqualTo(floor).Within(0.02f), "2D 俯视下射手不离开平面。");
                }

                yield return null;
            }

            Assert.That(shooter.Def.Id, Is.EqualTo("enemy.shooter"));
            Assert.That(moved, Is.GreaterThan(0.5f), "射手会移动(保持自己的距离)。");
            Assert.That(warnings.Any(w => w.Shape == EnemyWarningShape.Line), Is.True, "开火之前有线形预警。");

            var warning = warnings.First(w => w.Shape == EnemyWarningShape.Line);
            var minimum = Combat.Content.Difficulty.EnemyRules.MinWarning;
            Assert.That(warning.Duration, Is.GreaterThanOrEqualTo(minimum - 1e-4f), "预警不短于下限。");

            var toPlayer = Player.Center - shooter.AimOrigin;
            toPlayer.y = 0f;
            var aimAngle = Vector3.Angle(new Vector3(warning.Direction.x, 0f, warning.Direction.z), toPlayer.normalized);
            Assert.That(aimAngle, Is.LessThan(15f), $"预警朝着玩家({aimAngle:F1} 度)。");

            Assert.That(firstShot.HasValue, Is.True, "预警之后开火。");
            var shotDirection = Planar(firstShot.Value.Direction);
            var shotAngle = Vector3.Angle(shotDirection, toPlayer.normalized);
            Assert.That(shotAngle, Is.LessThan(15f), $"子弹朝玩家飞出({shotAngle:F1} 度)。");
            Assert.That(firstShot.Value.Faction, Is.EqualTo(Faction.Enemy));

            // 可被玩家命中:玩家的判定查询找得到它,命中结算能造成伤害。
            var candidates = new List<HitCandidate>();
            var shape = new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 1.5f };
            var pose = new AttackPose(shooter.Position, shooter.Actor.Center, Vector3.forward, Vector3.forward);
            Combat.HitQuery.Collect(shape, pose, null, candidates);
            Assert.That(candidates.Any(candidate => ReferenceEquals(candidate.Actor, shooter.Actor)), Is.True,
                "玩家的判定查询能在房间里找到射手。");

            var health = shooter.Unit.Health;
            var result = Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = Player.Unit,
                    Target = shooter.Unit,
                    BaseDamage = 5f,
                    Kind = AttackKind.Melee,
                    AttackId = Combat.Context.NextAttackId(),
                },
                shooter.Actor.Center,
                -shooter.Actor.Facing);
            Assert.That(result.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(shooter.Unit.Health, Is.EqualTo(health - 5f).Within(0.01f), "玩家能对它造成伤害。");
        }
    }
}
