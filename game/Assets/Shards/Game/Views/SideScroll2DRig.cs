using Shards.Game.Movement;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 2D 横版的镜头装置(design.md D6):侧向正交镜头,看向 +Z;角色在画面右侧 = +X,上方 = +Y。
    /// 镜头横向跟随角色并夹在房间内,纵向固定在地面上方,不随鼠标转动。
    /// </summary>
    public sealed class SideScroll2DRig : ICameraRig
    {
        private CameraRigContext _context;
        private SideScroll2DConfig _config;

        public SubjectPresentation Presentation => SubjectPresentation.FullBody;

        public Transform ViewAnchor => null;

        public MoveBasis MoveBasis => MoveBasis.FromCamera(_context.Camera.transform);

        public float Yaw => 0f;

        public float Pitch => 0f;

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            _config = context.Config.SideScroll2D;
            var camera = context.Camera;
            camera.orthographic = true;
            camera.orthographicSize = _config.OrthographicSizeFor(context.RoomScale);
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
            // 侧向正交镜头不随鼠标转动;鼠标在这里指画面上的瞄准点。
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
        }

        public void LateTick(float deltaTime) => PlaceCamera();

        public void SetEntrySettle(float amount)
        {
            var zoom = 1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom;
            _context.Camera.orthographicSize = _config.OrthographicSizeFor(_context.RoomScale) * zoom;
            PlaceCamera();
        }

        private void PlaceCamera()
        {
            var camera = _context.Camera;
            var bounds = _context.RoomBounds;
            var focusX = _context.Subject.Position.x;
            var halfHeight = camera.orthographicSize;
            var halfWidth = halfHeight * camera.aspect;
            var x = ClampToRoom(focusX, bounds.min.x, bounds.max.x, halfWidth);
            var y = _context.FloorHeight + _config.CameraHeight;
            // 正交镜头不越过南侧围墙内侧(否则围墙会整面挡住房间);远处的裁剪面仍覆盖整个活动平面。
            var z = Mathf.Max(bounds.min.z + 0.25f, bounds.center.z - _config.CameraDistance);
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
    /// 单一竖直平面的活动空间(design.md D6):左右与跳跃自由,所有物体和投射物都被锁在同一个 z 平面内。
    /// 2D 横版用它。
    /// </summary>
    public sealed class VerticalPlaneMovementSpace : IMovementSpace
    {
        public VerticalPlaneMovementSpace(float planeZ)
        {
            PlaneZ = planeZ;
        }

        public static VerticalPlaneMovementSpace ForContext(ViewModeContext context) =>
            new VerticalPlaneMovementSpace(context.RoomBounds.center.z);

        /// <summary>活动平面的 z 坐标(世界坐标)。</summary>
        public float PlaneZ { get; }

        public bool AllowsVerticalMotion => true;

        public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement)
        {
            displacement.z = 0f;
            return displacement;
        }

        public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane)
        {
            position.z = PlaneZ;
            return position;
        }
    }
}
