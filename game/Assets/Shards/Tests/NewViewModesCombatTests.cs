using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Movement;
using Shards.Game.Rendering.Readability;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-06:三个新档位下的换弹、受击(含击退在各活动空间里的约束)与俯视 3D 地面预警。
    /// 六档共用同一套战斗与武器代码,新档位只通过活动空间与瞄准约束参与,不另写分支。
    /// </summary>
    public sealed class NewViewModesCombatTests : EnemyTestBase
    {
        private static readonly ViewModeId[] NewModes =
        {
            ViewModeId.TopDown3D, ViewModeId.SideScroll25D, ViewModeId.SideScroll2D,
        };

        private Camera Camera => Bootstrap.MainCamera;

        /// <summary>换弹键在三个新档位下走同一条流程:打一发、按换弹键、弹匣回满。</summary>
        [UnityTest]
        public IEnumerator Reload_WorksInAllThreeNewModes()
        {
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            var rifle = Player.Weapons.Give("weapon.rifle");
            Assert.That(Player.Weapons.Held, Is.SameAs(rifle));
            var magazine = rifle.Gun.Magazine;

            foreach (var mode in NewModes)
            {
                Player.Teleport(new Vector3(0f, Arena.FloorHeight, 0f));
                Player.SnapFacing(Vector3.forward);
                Views.Enter(mode, ArenaContext());
                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);

                if (Views.PointerMode == AimPointerMode.FreePointer)
                {
                    Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(new Vector3(Player.AimOrigin.x + 3f, Arena.FloorHeight, Player.AimOrigin.z)));
                    yield return WaitFrames(5);
                }

                Assert.That(magazine.IsReloading, Is.False, $"{mode}:前提:没有在换弹。");
                Press(Mouse.leftButton);
                yield return WaitFrames(6);
                Release(Mouse.leftButton);
                yield return WaitFrames(3);
                Assert.That(magazine.Remaining, Is.LessThan(magazine.Capacity), $"{mode}:普攻消耗了一发弹药。");

                yield return Tap(Keyboard.tKey);
                yield return null;
                Assert.That(magazine.IsReloading, Is.True, $"{mode}:换弹键开始换弹。");
                Assert.That(magazine.ReloadRemaining, Is.GreaterThan(0f), $"{mode}:换弹有剩余时间。");

                for (var i = 0; i < 300 && magazine.IsReloading; i++)
                {
                    yield return null;
                }

                Assert.That(magazine.IsReloading, Is.False, $"{mode}:换弹结束。");
                Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity), $"{mode}:弹匣重新装满。");
                yield return WaitGameSeconds(0.2f);
            }
        }

        /// <summary>
        /// 受击在三个新档位下照常扣血并触发击退;击退位移仍受当前活动空间约束:
        /// 俯视 3D 与 2.5D 横版可以沿纵深被击退,2D 横版的纵深击退不产生位移、玩家留在平面内。
        /// </summary>
        [UnityTest]
        public IEnumerator HitDamageAndKnockback_RespectEachNewModesMovementSpace()
        {
            SpawnPlayer(Views);
            yield return null;
            var enemy = CreateEnemyUnit("test-attacker", 1000f);

            foreach (var mode in NewModes)
            {
                var center = mode == ViewModeId.SideScroll2D
                    ? new Vector3(0f, Arena.FloorHeight, Arena.Bounds.center.z)
                    : new Vector3(0f, Arena.FloorHeight, 0f);
                Player.Teleport(center);
                Player.SnapFacing(Vector3.forward);
                Views.Enter(mode, ArenaContext());
                yield return WaitUntilGrounded();
                yield return WaitFrames(5);

                var healthBefore = Player.Health;
                var positionBefore = Player.Position;
                var result = Combat.ResolveHit(
                    new HitRequest
                    {
                        Attacker = enemy,
                        Target = Player.Unit,
                        BaseDamage = 10f,
                        Kind = AttackKind.Melee,
                        AttackId = Combat.Context.NextAttackId(),
                        Knockback = 1.5f,
                    },
                    Player.Center,
                    Vector3.forward);
                Assert.That(result.Outcome, Is.EqualTo(HitOutcome.Damaged), $"{mode}:受击结算造成伤害。");
                Assert.That(Player.Health, Is.EqualTo(healthBefore - 10f).Within(0.01f), $"{mode}:受击扣除生命。");

                yield return WaitGameSeconds(Player.Config.Knockback.Duration + 0.25f);

                if (mode == ViewModeId.SideScroll2D)
                {
                    var plane = (VerticalPlaneMovementSpace)Bootstrap.Displacement.Space;
                    Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.05f), "2D 横版的纵深击退不产生位移,玩家留在平面内。");
                    Assert.That(Vector3.Distance(Player.Position, positionBefore), Is.LessThan(0.05f), "沿纵深方向的击退在 2D 横版下不产生位移。");
                }
                else
                {
                    Assert.That(Player.Position.z - positionBefore.z, Is.GreaterThan(0.5f), $"{mode}:沿 +Z 的击退把玩家推开。");
                }

                Assert.That(Player.Motor.IsGrounded, Is.True, $"{mode}:受击后玩家留在地面。");
            }
        }

        /// <summary>俯视 3D 的攻击预警仍贴在地面上(与横版档位的竖直平面区分),并且在画面里可见。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_Warning_StaysOnTheGround_AndIsVisible()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));
            var center = new Vector3(Player.Position.x + 2f, Arena.FloorHeight, Player.Position.z);
            var warning = Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Circle,
                Position = center,
                Direction = Vector3.right,
                Radius = 2f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Area,
            });
            yield return WaitFrames(2);

            var mark = warning.Mark;
            Assert.That(mark, Is.Not.Null);
            Assert.That(Vector3.Dot(mark.transform.up, Vector3.up), Is.GreaterThan(0.99f), "俯视 3D 的预警平铺在地面上。");
            Assert.That(mark.transform.position.y, Is.EqualTo(Arena.FloorHeight + ReadabilityKit.GroundLift).Within(0.02f));
            Assert.That(mark.transform.position.x, Is.EqualTo(center.x).Within(0.02f));
            Assert.That(mark.transform.position.z, Is.EqualTo(center.z).Within(0.02f));
            var viewport = Camera.WorldToViewportPoint(mark.transform.position);
            Assert.That(viewport.z, Is.GreaterThan(0f));
            Assert.That(viewport.x, Is.InRange(0f, 1f));
            Assert.That(viewport.y, Is.InRange(0f, 1f));
            Warnings.ClearAll();
        }
    }
}
