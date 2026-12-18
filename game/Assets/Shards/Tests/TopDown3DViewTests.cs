using System.Collections;
using NUnit.Framework;
using Shards.Game.Movement;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-06 俯视 3D 档位:固定高位透视镜头(不随鼠标转动)、鼠标地面落点瞄准、可跳可上高台、
    /// 镜头与角色之间的墙体/高物剖切、敌人可达。对应 view-modes 规格"俯视 3D 档位"与 W02"高位透视"。
    /// </summary>
    public sealed class TopDown3DViewTests : EnemyTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        private TopDown3DRig Rig => (TopDown3DRig)Views.Rig;

        private TopDown3DConfig Config => Bootstrap.Tuning.Views.TopDown3D;

        /// <summary>固定角度的高位透视镜头:不随鼠标转动,跟随角色。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_CameraIsFixedHighAnglePerspective_DoesNotTurnWithMouse_AndFollowsPlayer()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));

            Assert.That(Camera.orthographic, Is.False, "俯视 3D 用透视镜头。");
            Assert.That(Camera.fieldOfView, Is.EqualTo(Config.FieldOfView).Within(1e-3f));
            Assert.That(Views.Rig, Is.InstanceOf<TopDown3DRig>());
            Assert.That(Rig.Pitch, Is.EqualTo(Config.Pitch).Within(1e-4f));
            Assert.That(Camera.transform.forward.y, Is.LessThan(-0.5f), "镜头从高位向下看。");
            var expectedForward = Quaternion.Euler(Config.Pitch, 0f, 0f) * Vector3.forward;
            Assert.That(Vector3.Angle(Camera.transform.forward, expectedForward), Is.LessThan(0.05f), "镜头角度是配置的固定俯角。");

            // 鼠标位移不转动镜头。
            var rotation = Camera.transform.rotation;
            Set(Mouse.delta, new Vector2(400f, 250f));
            yield return WaitFrames(5);
            Assert.That(Quaternion.Angle(rotation, Camera.transform.rotation), Is.LessThan(0.01f), "俯视 3D 镜头不随鼠标转动。");
            Assert.That(Rig.Yaw, Is.EqualTo(0f));

            // 角色移动时镜头跟随;前进键朝画面上方(远离镜头)。
            var playerStart = Player.Position;
            var cameraStart = Camera.transform.position;
            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.5f);
            Release(Keyboard.dKey);
            yield return WaitFrames(10);
            var moved = Planar(Player.Position - playerStart);
            Assert.That(moved.x, Is.GreaterThan(1f), "按右方向键角色向 +X 移动。");
            Assert.That(Camera.transform.position.x - cameraStart.x, Is.EqualTo(moved.x).Within(0.5f), "镜头横向跟随角色。");
            Assert.That(Quaternion.Angle(rotation, Camera.transform.rotation), Is.LessThan(0.01f));
        }

        /// <summary>view-modes"俯视 3D 档位"/场景"鼠标落点瞄准":鼠标在角色右侧地面时,子弹朝鼠标所指的地面位置飞去。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_PointerOnGround_AimsAtGroundPoint_AndProjectileFliesThere()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));
            Assert.That(Views.PointerMode, Is.EqualTo(AimPointerMode.FreePointer));

            var groundPoint = new Vector3(-3.5f, Arena.FloorHeight, 1.5f);
            Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(groundPoint));
            yield return WaitFrames(5);

            var aim = Views.Aim;
            Assert.That(Vector3.Distance(aim.Origin, Player.AimOrigin), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(aim.TargetPoint, groundPoint), Is.LessThan(0.1f), "目标点就是鼠标在地面上的落点。");
            var expectedDirection = (groundPoint - aim.Origin).normalized;
            Assert.That(Vector3.Angle(aim.Direction, expectedDirection), Is.LessThan(0.5f), "瞄准方向从出手位置指向鼠标落点。");
            Assert.That(aim.Direction.y, Is.LessThan(0f), "从眼高瞄向地面时方向略微向下。");

            // 沿瞄准方向经位移入口飞的投射物穿过该地面落点。
            var start = aim.Origin;
            var bullet = start;
            const float step = 0.3f;
            for (var i = 0; i < 40; i++)
            {
                var allowed = Bootstrap.Displacement.Resolve(new DisplacementRequest(
                    Shards.Game.Movement.DisplacementKind.Projectile, bullet, aim.Direction * step, FrameSeconds));
                bullet += allowed;
            }

            var toPoint = groundPoint - start;
            var along = Vector3.Dot(toPoint, aim.Direction);
            Assert.That(along, Is.GreaterThan(1f));
            var closest = start + aim.Direction * along;
            Assert.That(Vector3.Distance(closest, groundPoint), Is.LessThan(0.05f), "投射物的直线轨迹穿过鼠标所指的地面位置。");
        }

        /// <summary>俯视 3D 保留完整三维活动空间:能跳跃,高差影响实际路径(跳上矮平台)。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_JumpWorks_AndHeightDifferenceAffectsThePath()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(Shards.Game.Movement.FreeMovementSpace.Instance));

            // 按空格起跳。
            var before = Player.Position;
            Press(Keyboard.spaceKey);
            var peak = 0f;
            for (var i = 0; i < 25; i++)
            {
                yield return null;
                peak = Mathf.Max(peak, Player.Position.y - before.y);
            }

            Release(Keyboard.spaceKey);
            Assert.That(peak, Is.GreaterThan(0.5f), "俯视 3D 下按跳跃键角色起跳。");
            yield return WaitUntilGrounded();

            // 跑跳上矮平台:站在平台南侧,朝 +Z(画面上方)跑并起跳,落到平台顶面。
            var layout = Arena.Layout;
            var start = new Vector3(layout.PlatformCenter.x, Arena.FloorHeight, layout.PlatformCenter.z - layout.PlatformSize.y * 0.5f - 1.3f);
            Player.Teleport(start);
            yield return WaitUntilGrounded();
            Press(Keyboard.wKey);
            Press(Keyboard.spaceKey);
            yield return WaitFrames(5);
            Release(Keyboard.spaceKey);
            var reached = false;
            for (var i = 0; i < 90 && !reached; i++)
            {
                yield return null;
                reached = Player.Motor.IsGrounded && Player.Position.y > Arena.FloorHeight + layout.PlatformHeight * 0.5f;
            }

            Release(Keyboard.wKey);
            yield return WaitFrames(10);

            Assert.That(reached, Is.True, "角色应该跑跳上 1 米高的平台。");
            Assert.That(Player.Position.y, Is.EqualTo(Arena.PlatformTop).Within(0.05f), "平台上的高度高于地面。");
            var bounds = Arena.Platform.bounds;
            Assert.That(Player.Position.x, Is.InRange(bounds.min.x, bounds.max.x));
            Assert.That(Player.Position.z, Is.InRange(bounds.min.z, bounds.max.z));
        }

        /// <summary>view-modes"俯视 3D 档位"/场景"遮挡物淡出":角色走到高物后方时,挡在镜头与角色之间的场景物被剖切,离开后恢复。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_OccluderBetweenCameraAndPlayer_IsCutAway_AndRestored()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));
            var from = Camera.transform.position;
            var to = Player.EyePosition;
            var midpoint = Vector3.Lerp(from, to, 0.5f);

            // 在镜头到角色的视线中间放一个足够大的高物,让它确实挡住角色。
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.name = "Test Occluder";
            blocker.transform.position = midpoint;
            blocker.transform.localScale = new Vector3(2f, 2f, 2f);
            Physics.SyncTransforms();
            yield return WaitFrames(4);

            Assert.That(Physics.Linecast(from, to, out var hit) && hit.collider == blocker.GetComponent<Collider>(), Is.True, "前提:高物挡在镜头与角色之间。");
            var renderer = blocker.GetComponent<Renderer>();
            Assert.That(renderer.enabled, Is.False, "挡在镜头与角色之间的高物应该被剖切(暂时不渲染)。");
            Assert.That(Rig.CutawayRenderers, Does.Contain(renderer));

            // 把高物移出视线:遮挡消失后渲染恢复。
            blocker.transform.position = midpoint + new Vector3(40f, 0f, 0f);
            Physics.SyncTransforms();
            yield return WaitFrames(4);
            Assert.That(renderer.enabled, Is.True, "遮挡消失后渲染恢复。");
            Assert.That(Rig.CutawayRenderers, Is.Empty);

            Object.Destroy(blocker);
        }

        /// <summary>W02:俯视 3D 下敌人照常沿地面接近玩家(活动空间与位移入口对敌人同样生效)。</summary>
        [UnityTest]
        public IEnumerator TopDown3D_EnemyApproachesPlayer()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown3D, new Vector3(0f, Arena.FloorHeight, 0f));
            MakePlayerInvincible();
            var enemy = Enemies.Spawn("enemy.chaser", Player.Position + Vector3.right * 6f);
            var startDistance = Planar(enemy.Position - Player.Position).magnitude;
            yield return WaitGameSeconds(2f);
            var endDistance = Planar(enemy.Position - Player.Position).magnitude;
            Assert.That(endDistance, Is.LessThan(startDistance - 1f), "追击者应该朝玩家走近。");
            Assert.That(enemy.Position.y, Is.EqualTo(Arena.FloorHeight).Within(0.15f), "地面敌人留在可行走地面上。");
        }
    }
}
