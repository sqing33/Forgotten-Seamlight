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
        public AimContext(Camera camera, Vector2 pointerPosition, Vector3 origin, Vector3 fallbackDirection, Transform ignore, AimConfig config, float roomScale = 1f)
        {
            Camera = camera;
            PointerPosition = pointerPosition;
            Origin = origin;
            FallbackDirection = fallbackDirection;
            Ignore = ignore;
            Config = config;
            RoomScale = roomScale;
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
}
