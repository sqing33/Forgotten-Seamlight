using System.Collections;
using NUnit.Framework;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Movement;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-06 横版两档:2.5D 横版(侧向透视 + 有限纵深带)与 2D 横版(侧向正交 + 单一竖直平面)的
    /// 镜头、移动边界、跳跃、鼠标瞄准、近战/投射、敌人可达与预警平面。对应 view-modes 规格两个横版档位与 W02。
    /// </summary>
    public sealed class SideScrollViewTests : EnemyTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        private static Vector3 Center(float floor) => new Vector3(0f, floor, 0f);

        /// <summary>2.5D 横版:侧向透视镜头、纵深带边界、左右/跳跃与镜头跟随。</summary>
        [UnityTest]
        public IEnumerator SideScroll25D_CameraIsSidePerspective_AndDepthBandStopsAtItsEdges()
        {
            // 测试场地 30 米宽,默认距离下画面几乎铺满整个场地、镜头不会被边界推动;把镜头拉近到 8 米再验跟随。
            Bootstrap.Tuning.Views.SideScroll25D.Distance = 8f;
            yield return SpawnPlayerInView(ViewModeId.SideScroll25D, Center(Arena.FloorHeight));

            Assert.That(Views.Rig, Is.InstanceOf<SideScroll25DRig>());
            Assert.That(Camera.orthographic, Is.False, "2.5D 横版用侧向透视镜头。");
            Assert.That(Camera.fieldOfView, Is.EqualTo(Bootstrap.Tuning.Views.SideScroll25D.FieldOfView).Within(1e-3f));
            Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.forward), Is.LessThan(0.1f), "侧向镜头看向 +Z。");
            var basis = Views.MoveBasis;
            Assert.That(Vector3.Angle(basis.Forward, Vector3.forward), Is.LessThan(0.1f), "前进 = 画面深处 +Z。");
            Assert.That(Vector3.Angle(basis.Right, Vector3.right), Is.LessThan(0.1f), "向右 = +X。");

            var band = Bootstrap.Displacement.Space as DepthBandMovementSpace;
            Assert.That(band, Is.Not.Null, "2.5D 横版的活动空间是有限宽度的纵深带。");
            Assert.That(band.MaxZ - band.MinZ, Is.GreaterThan(1f).And.LessThanOrEqualTo(Arena.Bounds.size.z));
            Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.forward), Is.LessThan(0.1f));

            // 鼠标位移不转动侧向镜头。
            var rotation = Camera.transform.rotation;
            Set(Mouse.delta, new Vector2(300f, 200f));
            yield return WaitFrames(5);
            Assert.That(Quaternion.Angle(rotation, Camera.transform.rotation), Is.LessThan(0.01f), "侧向镜头不随鼠标转动。");

            // 按住"远离镜头"(W)向画面深处移动,到纵深带边界后停止。
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(2f);
            Assert.That(Player.Position.z, Is.GreaterThan(1f), "W 把角色推向画面深处。");
            Assert.That(Player.Position.z, Is.EqualTo(band.MaxZ).Within(0.05f), "到达纵深带远侧边界后停止。");
            yield return WaitGameSeconds(0.4f);
            Assert.That(Player.Position.z, Is.EqualTo(band.MaxZ).Within(0.05f), "继续按住不会越过纵深带边界。");
            Release(Keyboard.wKey);

            // 按住 S 退回近侧边界。
            Press(Keyboard.sKey);
            yield return WaitGameSeconds(2f);
            Release(Keyboard.sKey);
            yield return WaitFrames(10);
            Assert.That(Player.Position.z, Is.EqualTo(band.MinZ).Within(0.05f), "S 走到纵深带近侧边界后停止。");

            // 跳跃可用。
            var ground = Player.Position.y;
            Press(Keyboard.spaceKey);
            var peak = 0f;
            for (var i = 0; i < 25; i++)
            {
                yield return null;
                peak = Mathf.Max(peak, Player.Position.y - ground);
            }

            Release(Keyboard.spaceKey);
            Assert.That(peak, Is.GreaterThan(0.5f), "2.5D 横版可以跳跃。");
            yield return WaitUntilGrounded();

            // 左右移动与镜头横向跟随。
            Player.Teleport(Center(Arena.FloorHeight));
            yield return WaitFrames(3);
            var cameraBefore = Camera.transform.position.x;
            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.5f);
            Release(Keyboard.dKey);
            yield return WaitFrames(10);
            Assert.That(Player.Position.x, Is.GreaterThan(1f), "D 向屏幕右方 +X 移动。");
            Assert.That(Camera.transform.position.x - cameraBefore, Is.EqualTo(Player.Position.x).Within(0.5f), "镜头横向跟随角色。");
        }

        /// <summary>2D 横版:侧向正交镜头、单一竖直平面、没有纵深移动、左右移动和跳跃可用、弹道在平面内。</summary>
        [UnityTest]
        public IEnumerator SideScroll2D_OrthographicPlane_NoDepth_LeftRightAndJumpWork_AndSpaceLocksZ()
        {
            yield return SpawnPlayerInView(ViewModeId.SideScroll2D, Center(Arena.FloorHeight));

            Assert.That(Views.Rig, Is.InstanceOf<SideScroll2DRig>());
            Assert.That(Camera.orthographic, Is.True, "2D 横版用侧向正交镜头。");
            Assert.That(Camera.orthographicSize, Is.EqualTo(Bootstrap.Tuning.Views.SideScroll2D.OrthographicSize).Within(1e-4f));
            Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.forward), Is.LessThan(0.1f), "侧向镜头看向 +Z。");

            var plane = Bootstrap.Displacement.Space as VerticalPlaneMovementSpace;
            Assert.That(plane, Is.Not.Null, "2D 横版的活动空间是单一竖直平面。");
            Assert.That(plane.PlaneZ, Is.EqualTo(Arena.Bounds.center.z).Within(1e-4f));
            Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.02f), "角色位于竖直平面上。");
            Assert.That(Views.MoveBasis.Forward.z, Is.GreaterThan(0.99f));
            Assert.That(Views.MoveBasis.Right.x, Is.GreaterThan(0.99f));

            // 活动空间对单位与投射物都把纵深位移收成 0,位置锁回平面。
            var allowed = Bootstrap.Displacement.Resolve(new DisplacementRequest(
                DisplacementKind.Projectile, new Vector3(1f, 2f, plane.PlaneZ), new Vector3(0.3f, 0.5f, 0.8f), FrameSeconds));
            Assert.That(allowed, Is.EqualTo(new Vector3(0.3f, 0.5f, 0f)), "投射物的纵深分量被去掉,水平与竖直保留。");
            var unitAllowed = Bootstrap.Displacement.Resolve(new DisplacementRequest(
                DisplacementKind.Unit, new Vector3(0f, 0f, plane.PlaneZ), new Vector3(0f, 0f, 1f), FrameSeconds));
            Assert.That(unitAllowed, Is.EqualTo(Vector3.zero), "单位不能沿纵深移动。");
            Assert.That(Bootstrap.Displacement.ResolvePosition(new Vector3(1f, 5f, plane.PlaneZ + 9f), 0.5f),
                Is.EqualTo(new Vector3(1f, 5f, plane.PlaneZ)), "位置拉回平面,高度不受影响。");

            // 2D 俯视的"没有纵深"场景对应在这里:按 W/S(远离/朝镜头)不产生纵深位移。
            var before = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.4f);
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            Assert.That(Vector3.Distance(Player.Position, before), Is.LessThan(1e-3f), "2D 横版按前进键不产生纵深位移。");
            Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(1e-4f));

            Press(Keyboard.sKey);
            yield return WaitGameSeconds(0.4f);
            Release(Keyboard.sKey);
            yield return WaitFrames(10);
            Assert.That(Vector3.Distance(Player.Position, before), Is.LessThan(1e-3f), "2D 横版按后退键不产生纵深位移。");

            // 左右移动与屏幕方向一致。
            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.4f);
            Release(Keyboard.dKey);
            yield return WaitFrames(10);
            Assert.That(Player.Position.x, Is.GreaterThan(1f), "D 向屏幕右方 +X 移动。");
            Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(1e-4f));

            // 能跳跃,起跳后仍留在平面上。
            var ground = Player.Position.y;
            Press(Keyboard.spaceKey);
            var peak = 0f;
            for (var i = 0; i < 25; i++)
            {
                yield return null;
                peak = Mathf.Max(peak, Player.Position.y - ground);
                Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(1e-4f));
            }

            Release(Keyboard.spaceKey);
            Assert.That(peak, Is.GreaterThan(0.5f), "2D 横版可以跳跃。");
            yield return WaitUntilGrounded();

            // 鼠标位移不转动正交镜头。
            var rotation = Camera.transform.rotation;
            Set(Mouse.delta, new Vector2(250f, 180f));
            yield return WaitFrames(5);
            Assert.That(Quaternion.Angle(rotation, Camera.transform.rotation), Is.LessThan(0.01f));
        }

        /// <summary>
        /// view-modes W02"纵深带与竖直平面":依次在 2.5D 与 2D 横版里用鼠标朝右上方瞄准、近战命中、远程攻击命中高处合法目标,
        /// 投射物留在档位自己的活动平面/纵深位置上。
        /// </summary>
        [UnityTest]
        public IEnumerator SideScroll25D_PointerAim_MeleeAndRangedHitTargetsIncludingElevated()
        {
            yield return AssertSideScrollCombat(ViewModeId.SideScroll25D);
        }

        [UnityTest]
        public IEnumerator SideScroll2D_PointerAim_MeleeAndRangedHitTargetsIncludingElevated()
        {
            yield return AssertSideScrollCombat(ViewModeId.SideScroll2D);
        }

        private IEnumerator AssertSideScrollCombat(ViewModeId mode)
        {
            yield return SpawnPlayerInView(mode, Center(Arena.FloorHeight));
            DisablePlayerCrits();
            var blade = Player.Weapons.Give("weapon.iron_blade");
            var rifle = Player.Weapons.Give("weapon.rifle");
            Assert.That(Player.Weapons.Held, Is.SameAs(blade));

            // 近战:右侧地面上的靶子。
            var meleeTarget = TestDummy.Create(Combat, Player.Position + Vector3.right * 1.6f, "melee-" + mode);
            Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(meleeTarget.Actor.Center));
            yield return WaitFrames(20);
            Assert.That(Views.Aim.Direction.z, Is.EqualTo(0f).Within(1e-3f), $"{mode}:瞄准方向在侧向画面平面内。");
            Assert.That(Vector3.Angle(Player.Facing, Vector3.right), Is.LessThan(3f), $"{mode}:角色转向右侧靶子。");

            yield return Tap(Mouse.leftButton);
            Assert.That(Player.Weapons.CurrentAttack, Is.Not.Null, $"{mode}:普攻键打出剑的第一段。");
            for (var i = 0; i < 600 && Player.Weapons.CurrentAttack != null; i++)
            {
                yield return null;
            }

            Assert.That(Player.Weapons.CurrentAttack, Is.Null, $"{mode}:攻击结束。");
            Assert.That(meleeTarget.DamagingHits, Is.EqualTo(1), $"{mode}:近战命中右侧靶子一次。");
            Object.Destroy(meleeTarget.gameObject);

            // 远程:朝右上方的高处靶子开枪。
            yield return Tap(Keyboard.digit2Key);
            yield return WaitGameSeconds(Player.Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Player.Weapons.Held, Is.SameAs(rifle), $"{mode}:换到步枪。");
            var highTarget = TestDummy.Create(Combat, Player.Position + new Vector3(4f, 1.5f, 0f), "high-" + mode);
            Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(highTarget.Actor.Center));
            yield return WaitFrames(20);

            var aim = Views.Aim;
            Assert.That(aim.Direction.z, Is.EqualTo(0f).Within(1e-3f), $"{mode}:高处目标的瞄准方向仍在侧向平面内。");
            Assert.That(aim.Direction.y, Is.GreaterThan(0.15f), $"{mode}:瞄准方向朝上,能瞄到高处目标。");
            var expected = Vector3.ProjectOnPlane(highTarget.Actor.Center - aim.Origin, Camera.transform.forward).normalized;
            Assert.That(Vector3.Angle(aim.Direction, expected), Is.LessThan(1f), $"{mode}:瞄准方向指向鼠标所在的高处目标。");

            Press(Mouse.leftButton);
            yield return WaitFrames(2);
            Release(Mouse.leftButton);
            for (var i = 0; i < 180 && highTarget.DamagingHits == 0; i++)
            {
                yield return null;
            }

            Assert.That(highTarget.DamagingHits, Is.GreaterThanOrEqualTo(1), $"{mode}:远程攻击命中高处合法目标。");
            var planeZ = Player.Position.z;
            foreach (var projectile in Bootstrap.Projectiles.Active)
            {
                Assert.That(projectile.transform.position.z, Is.EqualTo(planeZ).Within(0.05f), $"{mode}:投射物留在档位平面/纵深位置。");
            }

            Object.Destroy(highTarget.gameObject);
        }

        /// <summary>view-modes"2.5D 横版档位"/场景"敌人可以前后夹击":近侧与远侧的两个敌人都能接近并攻击角色。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator SideScroll25D_EnemiesOnNearAndFarSides_ApproachAndAttack()
        {
            yield return SpawnPlayerInView(ViewModeId.SideScroll25D, Center(Arena.FloorHeight));
            MakePlayerInvincible();
            var band = (DepthBandMovementSpace)Bootstrap.Displacement.Space;

            var far = Enemies.Spawn("enemy.chaser", Player.Position + new Vector3(2f, 0f, 2.5f));
            var near = Enemies.Spawn("enemy.chaser", Player.Position + new Vector3(-2f, 0f, -2.5f));
            var farAttacks = 0;
            var nearAttacks = 0;
            far.AttackBegan += (enemy, attack) => { if (ReferenceEquals(enemy, far)) farAttacks++; };
            near.AttackBegan += (enemy, attack) => { if (ReferenceEquals(enemy, near)) nearAttacks++; };

            var farStart = far.Position;
            var nearStart = near.Position;
            // 事件驱动:等到两侧敌人都实际发起攻击(AttackBegan 回调把计数加一),不按固定秒数截止。
            while (farAttacks == 0 || nearAttacks == 0)
            {
                Assert.That(far.Position.z, Is.InRange(band.MinZ - 0.01f, band.MaxZ + 0.01f), "远侧敌人留在纵深带内。");
                Assert.That(near.Position.z, Is.InRange(band.MinZ - 0.01f, band.MaxZ + 0.01f), "近侧敌人留在纵深带内。");
                yield return null;
            }

            Assert.That(farAttacks, Is.GreaterThanOrEqualTo(1), "远侧敌人接近后出手。");
            Assert.That(nearAttacks, Is.GreaterThanOrEqualTo(1), "近侧敌人接近后出手。");
            Assert.That(Vector3.Distance(far.Position, farStart), Is.GreaterThan(0.5f), "远侧敌人确实移动了。");
            Assert.That(Vector3.Distance(near.Position, nearStart), Is.GreaterThan(0.5f), "近侧敌人确实移动了。");
            Assert.That(Vector3.Distance(far.Position, Player.Position), Is.LessThan(Vector3.Distance(farStart, Player.Position)), "远侧敌人从深处接近玩家。");
            Assert.That(Vector3.Distance(near.Position, Player.Position), Is.LessThan(Vector3.Distance(nearStart, Player.Position)), "近侧敌人从近处接近玩家。");
        }

        /// <summary>2D 横版:敌人生成与移动都锁在竖直平面上,能接近并伤害玩家;受击后玩家仍留在平面内。</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator SideScroll2D_EnemyReachesAndHitsPlayer_OnTheSinglePlane()
        {
            yield return SpawnPlayerInView(ViewModeId.SideScroll2D, Center(Arena.FloorHeight));
            var plane = (VerticalPlaneMovementSpace)Bootstrap.Displacement.Space;
            var enemy = Enemies.Spawn("enemy.chaser", Player.Position + Vector3.right * 4f);
            var start = enemy.Position;
            Assert.That(enemy.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.02f), "敌人被放到同一竖直平面。");

            var fullHealth = Player.Health;
            var attacked = 0;
            enemy.AttackBegan += (actor, attack) => attacked++;
            // 事件驱动:等到敌人实际命中、玩家生命发生变化,不按固定秒数截止。
            while (Player.Health >= fullHealth)
            {
                Assert.That(enemy.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.05f), "敌人不会离开竖直平面。");
                Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.05f), "受击与击退都不会把玩家推出平面。");
                yield return null;
            }

            Assert.That(attacked, Is.GreaterThanOrEqualTo(1), "敌人接近后发起攻击。");
            Assert.That(Player.Health, Is.LessThan(fullHealth), "玩家在 2D 横版下会被敌人命中。");
            Assert.That(Vector3.Distance(enemy.Position, start), Is.GreaterThan(1f), "敌人从生成点接近了玩家。");
            Assert.That(Player.Position.z, Is.EqualTo(plane.PlaneZ).Within(0.05f));
        }

        /// <summary>view-modes"跨档位的攻击预警":两档横版的预警贴在竖直平面上、面朝侧向镜头,且在画面内可见。</summary>
        [UnityTest]
        public IEnumerator SideScrollWarnings_LieOnTheVerticalPlane_FacingTheCamera_AndStayVisible()
        {
            yield return SpawnPlayerInView(ViewModeId.SideScroll25D, Center(Arena.FloorHeight));
            yield return AssertWarningOnSidePlane("2.5D");

            Views.Enter(ViewModeId.SideScroll2D, ArenaContext());
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
            yield return AssertWarningOnSidePlane("2D");
        }

        private IEnumerator AssertWarningOnSidePlane(string label)
        {
            Warnings.ClearAll();
            var planeZ = Player.Position.z;
            var center = new Vector3(Player.Position.x + 2f, Arena.FloorHeight, planeZ);
            Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Circle,
                Position = center,
                Direction = Vector3.right,
                Radius = 2f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Melee,
            });
            Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line,
                Position = center,
                Direction = Vector3.right,
                Length = 4f,
                Width = 0.5f,
                Duration = 1f,
                Parryable = false,
                Delivery = EnemyWarningDelivery.Ranged,
            });
            yield return WaitFrames(2);

            Assert.That(Warnings.Active.Count, Is.EqualTo(2), $"{label}:两条预警都在显示。");
            var cameraForward = Camera.transform.forward;
            foreach (var warning in Warnings.Active)
            {
                var mark = warning.Mark;
                Assert.That(mark, Is.Not.Null);
                var transform = mark.transform;
                Assert.That(Mathf.Abs(transform.forward.z), Is.LessThan(1e-3f), $"{label}/{warning.Shape}:预警铺在竖直平面内。");
                Assert.That(Vector3.Dot(transform.up, -cameraForward), Is.GreaterThan(0.99f), $"{label}/{warning.Shape}:预警法线朝向侧向镜头。");
                Assert.That(transform.position.z, Is.EqualTo(planeZ).Within(0.05f), $"{label}/{warning.Shape}:预警在档位的竖直平面上。");
                Assert.That(transform.position.z, Is.LessThan(planeZ + 1e-4f), $"{label}/{warning.Shape}:预警略微偏向镜头一侧避免重叠。");
                Assert.That(warning.Direction.z, Is.EqualTo(0f).Within(1e-3f), $"{label}/{warning.Shape}:预警朝向在平面内。");

                var viewport = Camera.WorldToViewportPoint(transform.position);
                Assert.That(viewport.z, Is.GreaterThan(0f), $"{label}/{warning.Shape}:预警在镜头前方。");
                Assert.That(viewport.x, Is.InRange(0f, 1f), $"{label}/{warning.Shape}:预警中心在画面内。");
                Assert.That(viewport.y, Is.InRange(0f, 1f), $"{label}/{warning.Shape}:预警中心在画面内。");

                if (warning.Shape == EnemyWarningShape.Circle)
                {
                    const float radius = 2f;
                    foreach (var offset in new[] { transform.right, -transform.right, transform.forward, -transform.forward })
                    {
                        var vp = Camera.WorldToViewportPoint(transform.position + offset * radius);
                        Assert.That(vp.x, Is.InRange(0f, 1f), $"{label}:圆形预警不超出画面水平范围。");
                        Assert.That(vp.y, Is.InRange(0f, 1f), $"{label}:圆形预警不超出画面竖直范围。");
                    }
                }
            }

            Warnings.ClearAll();
        }

    }
}
