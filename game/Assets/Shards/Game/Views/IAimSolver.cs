using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>瞄准解算需要鼠标处于什么状态。鼠标的锁定与瞄准指示据此切换(design.md D18)。</summary>
    public enum AimPointerMode
    {
        /// <summary>用屏幕中心瞄准:鼠标锁定,显示屏幕中心准星。</summary>
        ScreenCenter = 0,

        /// <summary>用鼠标在画面上的位置瞄准:鼠标不锁定,显示跟随鼠标的瞄准光标。</summary>
        FreePointer = 1,
    }

    /// <summary>一次瞄准解算的输入。</summary>
    public readonly struct AimContext
    {
        public AimContext(Camera camera, Vector2 pointerPosition, Vector3 origin, Vector3 fallbackDirection, Transform ignore, AimConfig config, float roomScale = 1f, float floorHeight = 0f)
        {
            Camera = camera;
            PointerPosition = pointerPosition;
            Origin = origin;
            FallbackDirection = fallbackDirection;
            Ignore = ignore;
            Config = config;
            RoomScale = roomScale;
            FloorHeight = floorHeight;
        }

        public Camera Camera { get; }

        /// <summary>鼠标在屏幕上的位置(像素)。</summary>
        public Vector2 PointerPosition { get; }

        /// <summary>瞄准的起点(角色的出手位置)。</summary>
        public Vector3 Origin { get; }

        /// <summary>解不出方向时(例如鼠标正好落在角色脚下)沿用的方向。</summary>
        public Vector3 FallbackDirection { get; }

        /// <summary>瞄准者自己:它身上的碰撞体不算命中。</summary>
        public Transform Ignore { get; }

        public AimConfig Config { get; }

        /// <summary>当前房间的长宽缩放比例；瞄准最远距离按它放大。</summary>
        public float RoomScale { get; }

        /// <summary>房间地面高度:俯视 3D 的鼠标落点落在这一高度上。</summary>
        public float FloorHeight { get; }
    }

    /// <summary>
    /// 瞄准解算(design.md D6):视角档位的三个部件之一。输出统一的 <see cref="AimState"/>。
    /// </summary>
    public interface IAimSolver
    {
        AimPointerMode PointerMode { get; }

        AimState Solve(in AimContext context);
    }

    /// <summary>
    /// 屏幕中心瞄准:取屏幕中心射线与场景的交点作为目标点,方向从出手位置指向它。越肩和第一人称用它。
    /// </summary>
    public sealed class ScreenCenterAimSolver : IAimSolver
    {
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        public AimPointerMode PointerMode => AimPointerMode.ScreenCenter;

        public AimState Solve(in AimContext context)
        {
            var ray = context.Camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

            // 从与出手位置齐平的地方开始找:镜头与角色之间的东西(越肩时角色身后的墙)不是瞄准目标。
            var skip = Mathf.Max(0f, Vector3.Dot(context.Origin - ray.origin, ray.direction));
            var start = ray.origin + ray.direction * skip;
            var maxDistance = context.Config.MaxDistanceFor(context.RoomScale);
            var target = start + ray.direction * maxDistance;

            var count = Physics.RaycastNonAlloc(start, ray.direction, _hits, maxDistance, context.Config.Layers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (hit.distance >= nearest)
                {
                    continue;
                }

                if (context.Ignore != null && hit.collider.transform.IsChildOf(context.Ignore))
                {
                    continue;
                }

                nearest = hit.distance;
                target = hit.point;
            }

            var direction = target - context.Origin;
            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : ray.direction;
            return new AimState(context.Origin, direction, target);
        }
    }

    /// <summary>
    /// 鼠标落点瞄准:取鼠标在活动平面(与出手位置等高的水平面)上的落点,方向是它相对角色的水平方向。
    /// 2D 俯视用它,可以朝任意角度瞄准。
    /// </summary>
    public sealed class PointerPlaneAimSolver : IAimSolver
    {
        public AimPointerMode PointerMode => AimPointerMode.FreePointer;

        public AimState Solve(in AimContext context)
        {
            var origin = context.Origin;
            var direction = context.FallbackDirection;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            var target = origin + direction;

            var ray = context.Camera.ScreenPointToRay(context.PointerPosition);
            var plane = new Plane(Vector3.up, origin);
            if (plane.Raycast(ray, out var distance))
            {
                var point = ray.GetPoint(distance);
                var offset = point - origin;
                offset.y = 0f;
                if (offset.sqrMagnitude > 1e-6f)
                {
                    direction = offset.normalized;
                    target = point;
                }
            }

            return new AimState(origin, direction, target);
        }
    }

    /// <summary>
    /// 鼠标在地面落点瞄准(俯视 3D):从镜头过鼠标位置射出一条射线,
    /// 先取射线碰到的场景或单位表面,没碰到时取它与地面(地板高度)的交点,方向从出手位置指向该落点。
    /// 可以沿高低差瞄准高台与地面上的目标。
    /// </summary>
    public sealed class PointerOnGroundAimSolver : IAimSolver
    {
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        public AimPointerMode PointerMode => AimPointerMode.FreePointer;

        public AimState Solve(in AimContext context)
        {
            var origin = context.Origin;
            var fallback = context.FallbackDirection;
            fallback.y = 0f;
            fallback = fallback.sqrMagnitude > 1e-6f ? fallback.normalized : Vector3.forward;
            var target = origin + fallback * 4f;

            if (context.Camera != null)
            {
                var ray = context.Camera.ScreenPointToRay(context.PointerPosition);
                var maxDistance = context.Config.MaxDistanceFor(context.RoomScale);
                var found = false;
                var count = Physics.RaycastNonAlloc(ray.origin, ray.direction, _hits, maxDistance, context.Config.Layers, QueryTriggerInteraction.Ignore);
                var nearest = float.PositiveInfinity;
                for (var i = 0; i < count; i++)
                {
                    var hit = _hits[i];
                    if (hit.distance >= nearest)
                    {
                        continue;
                    }

                    if (context.Ignore != null && hit.collider.transform.IsChildOf(context.Ignore))
                    {
                        continue;
                    }

                    nearest = hit.distance;
                    // 鼠标指在敌我单位上时瞄准其身体中心,而不是俯视斜线先碰到的表面边缘:
                    // 这样准星落在目标轮廓内时子弹会真正打向目标,不会被俯视视差带偏。
                    var actor = hit.collider.GetComponentInParent<CombatActor>();
                    target = actor != null ? actor.Center : hit.point;
                    found = true;
                }

                if (!found)
                {
                    var ground = new Plane(Vector3.up, new Vector3(0f, context.FloorHeight, 0f));
                    if (ground.Raycast(ray, out var distance) && distance > 0f && distance <= maxDistance)
                    {
                        target = ray.GetPoint(distance);
                    }
                }
            }

            var direction = target - origin;
            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : fallback;
            return new AimState(origin, direction, target);
        }
    }

    /// <summary>
    /// 鼠标在画面上的位置决定瞄准方向(2.5D 与 2D 横版):从镜头过鼠标位置射出一条射线,
    /// 与过出手位置、垂直于镜头朝向的平面相交;方向是落点相对出手位置在该平面内的方向。
    /// 侧向档位里这个平面就是竖直平面,所以可以朝画面上下左右任意方向瞄准。
    /// </summary>
    public sealed class PointerOnScreenAimSolver : IAimSolver
    {
        public AimPointerMode PointerMode => AimPointerMode.FreePointer;

        public AimState Solve(in AimContext context)
        {
            var origin = context.Origin;
            var forward = context.Camera != null ? context.Camera.transform.forward : Vector3.forward;
            var fallback = Vector3.ProjectOnPlane(context.FallbackDirection, forward);
            if (fallback.sqrMagnitude < 1e-6f)
            {
                fallback = context.Camera != null ? context.Camera.transform.right : Vector3.right;
            }

            fallback.Normalize();
            var target = origin + fallback;

            if (context.Camera != null)
            {
                var ray = context.Camera.ScreenPointToRay(context.PointerPosition);
                var plane = new Plane(forward, origin);
                if (plane.Raycast(ray, out var distance) && distance > 0f)
                {
                    var point = ray.GetPoint(distance);
                    var offset = Vector3.ProjectOnPlane(point - origin, forward);
                    if (offset.sqrMagnitude > 1e-6f)
                    {
                        return new AimState(origin, offset.normalized, point);
                    }
                }
            }

            return new AimState(origin, fallback, target);
        }
    }
}
