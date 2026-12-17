using Shards.Game.Movement;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 2D 俯视的镜头装置(design.md D6):正上方的正交镜头,跟随角色,并限制在房间范围内。
    /// 镜头方向不随鼠标转动;画面上方就是"前进"。
    /// </summary>
    public sealed class TopDown2DRig : ICameraRig
    {
        /// <summary>正对地面、画面上方朝 +Z。</summary>
        private static readonly Quaternion LookDown = Quaternion.Euler(90f, 0f, 0f);

        private CameraRigContext _context;

        public SubjectPresentation Presentation => SubjectPresentation.FullBody;

        public Transform ViewAnchor => null;

        public MoveBasis MoveBasis => MoveBasis.FromCamera(_context.Camera.transform);

        public float Yaw => 0f;

        public float Pitch => 90f;

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            var config = context.Config.TopDown2D;
            var camera = context.Camera;
            camera.orthographic = true;
            camera.orthographicSize = config.OrthographicSizeFor(context.RoomScale);
            camera.nearClipPlane = config.NearClip;
            camera.farClipPlane = config.FarClipFor(context.RoomScale);
            PlaceCamera();
        }

        public void Deactivate()
        {
            _context = null;
        }

        public void ApplyLook(Vector2 pointerDelta)
        {
            // 俯视镜头不随鼠标转动;鼠标在这里用来指瞄准点。
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
        }

        public void LateTick(float deltaTime) => PlaceCamera();

        public void SetEntrySettle(float amount)
        {
            // 正交镜头没有"距离":从略大的画面范围收回到设定值,就是它自己的推近。
            var zoom = 1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom;
            _context.Camera.orthographicSize = _context.Config.TopDown2D.OrthographicSizeFor(_context.RoomScale) * zoom;
            PlaceCamera();
        }

        private void PlaceCamera()
        {
            var config = _context.Config.TopDown2D;
            var camera = _context.Camera;
            var bounds = _context.RoomBounds;
            var focus = _context.Subject.Position;

            var halfHeight = camera.orthographicSize;
            var halfWidth = halfHeight * camera.aspect;
            var x = ClampToRoom(focus.x, bounds.min.x, bounds.max.x, halfWidth);
            var z = ClampToRoom(focus.z, bounds.min.z, bounds.max.z, halfHeight);
            camera.transform.SetPositionAndRotation(
                new Vector3(x, _context.FloorHeight + config.CameraHeightFor(_context.RoomScale), z),
                LookDown);
        }

        /// <summary>跟随 <paramref name="focus"/>,但画面不越过房间的边;房间比画面还窄时居中。</summary>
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
    /// 水平面的活动空间约束(design.md D6):所有实体和投射物的高度锁在同一个水平面上,没有重力和跳跃。
    /// 2D 俯视用它。
    /// </summary>
    public sealed class PlanarMovementSpace : IMovementSpace
    {
        public PlanarMovementSpace(float planeHeight)
        {
            PlaneHeight = planeHeight;
        }

        /// <summary>活动平面的高度(世界坐标)。</summary>
        public float PlaneHeight { get; }

        public bool AllowsVerticalMotion => false;

        public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement)
        {
            displacement.y = 0f;
            return displacement;
        }

        public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane)
        {
            position.y = PlaneHeight + heightAbovePlane;
            return position;
        }
    }
}
