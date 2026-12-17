using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 第一人称的镜头装置(design.md D6、D9):镜头在角色眼睛的位置,鼠标位移转动视线。
    /// 它要求角色不渲染身体(只保留投影),并把手持武器——同一个武器模型——挂到镜头下的视图锚点上。
    /// </summary>
    public sealed class FirstPersonRig : ICameraRig
    {
        /// <summary>透视镜头视野的上限(度)。</summary>
        private const float MaxFieldOfView = 170f;

        private readonly OrbitLook _look = new OrbitLook();
        private CameraRigContext _context;
        private Transform _viewAnchor;

        public SubjectPresentation Presentation => SubjectPresentation.ViewModelOnly;

        public Transform ViewAnchor => _viewAnchor;

        public MoveBasis MoveBasis => MoveBasis.FromYaw(_look.Yaw);

        public float Yaw => _look.Yaw;

        public float Pitch => _look.Pitch;

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            var config = context.Config.FirstPerson;
            _look.SetLimits(config.PitchMin, config.PitchMax);
            _look.Set(yawDegrees, 0f);

            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = config.FieldOfView;
            camera.nearClipPlane = config.NearClip;
            camera.farClipPlane = config.FarClipFor(context.RoomScale);

            _viewAnchor = new GameObject("First Person View Anchor").transform;
            _viewAnchor.SetParent(camera.transform, false);
            _viewAnchor.localPosition = config.WeaponViewOffset;
            _viewAnchor.localRotation = Quaternion.Euler(config.WeaponViewEuler);

            PlaceCamera();
        }

        public void Deactivate()
        {
            if (_viewAnchor != null)
            {
                Object.Destroy(_viewAnchor.gameObject);
            }

            _viewAnchor = null;
            _context = null;
        }

        public void ApplyLook(Vector2 pointerDelta)
        {
            _look.Apply(pointerDelta, _context.Config.Look, _context.Settings);
            // 视线立刻跟上;位置等角色这一帧的位移结算之后再对齐到眼睛。
            _context.Camera.transform.rotation = _look.Rotation;
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
            _look.Set(yawDegrees, pitchDegrees);
            PlaceCamera();
        }

        public void LateTick(float deltaTime) => PlaceCamera();

        public void SetEntrySettle(float amount)
        {
            // 眼位不能挪,所以用视野来推近:从略宽的视野收回到设定值。
            var zoom = 1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom;
            _context.Camera.fieldOfView = Mathf.Min(_context.Config.FirstPerson.FieldOfView * zoom, MaxFieldOfView);
        }

        private void PlaceCamera()
        {
            _context.Camera.transform.SetPositionAndRotation(_context.Subject.EyePosition, _look.Rotation);
        }
    }
}
