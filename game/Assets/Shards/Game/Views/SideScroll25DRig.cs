using Shards.Game.Movement;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 2.5D 横版的镜头装置(design.md D6):侧向透视镜头,看向 +Z;角色在画面右侧 = +X,上方 = +Y,
    /// 画面深处 = +Z("前进 = 远离镜头")。镜头横向跟随角色并夹在房间内,不随鼠标转动。
    /// </summary>
    public sealed class SideScroll25DRig : ICameraRig
    {
        private const float MaxFieldOfView = 170f;
        private const float WallMargin = 0.25f;

        private CameraRigContext _context;
        private SideScroll25DConfig _config;

        public SubjectPresentation Presentation => SubjectPresentation.FullBody;

        public Transform ViewAnchor => null;

        public MoveBasis MoveBasis => MoveBasis.FromCamera(_context.Camera.transform);

        public float Yaw => 0f;

        public float Pitch => 0f;

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            _config = context.Config.SideScroll25D;
            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = _config.FieldOfView;
            camera.nearClipPlane = _config.NearClip;
            camera.farClipPlane = _config.FarClipFor(context.RoomScale);
            PlaceCamera();
        }

        public void Deactivate()
        {
            _context = null;
        }

        public void ApplyLook(Vector2 pointerDelta)
        {
            // 侧向镜头不随鼠标转动;鼠标在这里指画面上的瞄准方向。
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
        }

        public void LateTick(float deltaTime) => PlaceCamera();

        public void SetEntrySettle(float amount)
        {
            var zoom = 1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom;
            _context.Camera.fieldOfView = Mathf.Min(_config.FieldOfView * zoom, MaxFieldOfView);
            PlaceCamera();
        }

        private void PlaceCamera()
        {
            var camera = _context.Camera;
            var bounds = _context.RoomBounds;
            var focus = _context.Subject.Position;
            var halfHeight = _config.Distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var halfWidth = halfHeight * camera.aspect;
            var x = ClampToRoom(focus.x, bounds.min.x, bounds.max.x, halfWidth);
            var y = _context.FloorHeight + _config.FocusHeight;
            // 镜头深度在场地中央平面后方,但不越过南侧围墙内侧:角色在纵深带内前后移动时,
            // 靠透视近大远小读出位置。
            var z = Mathf.Max(bounds.min.z + WallMargin, bounds.center.z - _config.Distance);
            camera.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.identity);
        }

        private static float ClampToRoom(float focus, float min, float max, float halfExtent)
        {
            if (max - min <= halfExtent * 2f)
            {
                return (min + max) * 0.5f;
            }

            return Mathf.Clamp(focus, min + halfExtent, max - halfExtent);
        }
    }

    /// <summary>
    /// 纵深带活动空间(design.md D6):左右、跳跃自由,前后(z)被限制在有限宽度的带内,到边界就停下。
    /// 2.5D 横版用它。
    /// </summary>
    public sealed class DepthBandMovementSpace : IMovementSpace
    {
        /// <summary>纵深带半宽(米,未放大):横向活动空间有限,不做成整间房的深度。</summary>
        public const float DefaultHalfDepth = 4f;

        public DepthBandMovementSpace(float minZ, float maxZ)
        {
            MinZ = Mathf.Min(minZ, maxZ);
            MaxZ = Mathf.Max(minZ, maxZ);
        }

        /// <summary>以房间中央平面为中心、当前角色位置为基准建立纵深带;带宽不超过场地深度。</summary>
        public static DepthBandMovementSpace ForContext(ViewModeContext context)
        {
            var bounds = context.RoomBounds;
            var scale = ViewModeConfig.ScaleOrOne(context.RoomScale);
            var half = Mathf.Min(DefaultHalfDepth * scale, bounds.extents.z);
            var center = bounds.center.z;
            if (context.Subject != null && bounds.extents.z > half)
            {
                center = Mathf.Clamp(context.Subject.Position.z, bounds.min.z + half, bounds.max.z - half);
            }

            return new DepthBandMovementSpace(center - half, center + half);
        }

        public float MinZ { get; }

        public float MaxZ { get; }

        public bool AllowsVerticalMotion => true;

        public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement)
        {
            var nextZ = position.z + displacement.z;
            if (nextZ < MinZ)
            {
                displacement.z = MinZ - position.z;
            }
            else if (nextZ > MaxZ)
            {
                displacement.z = MaxZ - position.z;
            }

            return displacement;
        }

        public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane)
        {
            position.z = Mathf.Clamp(position.z, MinZ, MaxZ);
            return position;
        }
    }
}
