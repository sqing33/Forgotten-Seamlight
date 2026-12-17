using Unity.Cinemachine;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 越肩第三人称的镜头装置(design.md D6):Cinemachine 的第三人称跟随,镜头在角色肩后,
    /// 鼠标位移转动视线,被场景遮挡时自动避让,保证角色始终可见。
    /// </summary>
    /// <remarks>
    /// 做法:一个由代码创建的支点跟着角色、按视线角度旋转;一台 <see cref="CinemachineCamera"/> 跟随这个支点,
    /// 由 <see cref="CinemachineThirdPersonFollow"/> 算出肩后的位置并做遮挡避让;主镜头上的
    /// <see cref="CinemachineBrain"/> 只在这个装置启用期间工作,别的装置直接摆镜头。
    /// </remarks>
    public sealed class OverShoulderRig : ICameraRig
    {
        private const string UntaggedTag = "Untagged";

        private readonly OrbitLook _look = new OrbitLook();
        private CameraRigContext _context;
        private OverShoulderConfig _config;
        private Transform _pivot;
        private GameObject _virtualCameraObject;
        private CinemachineBrain _brain;

        public SubjectPresentation Presentation => SubjectPresentation.FullBody;

        public Transform ViewAnchor => null;

        public MoveBasis MoveBasis => MoveBasis.FromYaw(_look.Yaw);

        public float Yaw => _look.Yaw;

        public float Pitch => _look.Pitch;

        /// <summary>Cinemachine 的第三人称跟随部件;测试和调试用。</summary>
        public CinemachineThirdPersonFollow Follow { get; private set; }

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            _config = context.Config.OverShoulder;
            _look.SetLimits(_config.PitchMin, _config.PitchMax);
            _look.Set(yawDegrees, _config.DefaultPitch);

            var camera = context.Camera;
            var farClip = _config.FarClipFor(context.RoomScale);
            camera.orthographic = false;
            camera.fieldOfView = _config.FieldOfView;
            camera.nearClipPlane = _config.NearClip;
            camera.farClipPlane = farClip;

            _pivot = new GameObject("Over Shoulder Pivot").transform;
            _pivot.SetParent(context.RigRoot, false);
            PlacePivot();

            // 先在未激活的物体上配好再激活,Cinemachine 的各部件一次性完成初始化。
            _virtualCameraObject = new GameObject("Over Shoulder Camera");
            _virtualCameraObject.SetActive(false);
            _virtualCameraObject.transform.SetParent(context.RigRoot, false);

            var virtualCamera = _virtualCameraObject.AddComponent<CinemachineCamera>();
            virtualCamera.Follow = _pivot;
            var lens = LensSettings.Default;
            lens.FieldOfView = _config.FieldOfView;
            lens.NearClipPlane = _config.NearClip;
            lens.FarClipPlane = farClip;
            lens.ModeOverride = LensSettings.OverrideModes.Perspective;
            virtualCamera.Lens = lens;

            Follow = _virtualCameraObject.AddComponent<CinemachineThirdPersonFollow>();
            Follow.ShoulderOffset = _config.ShoulderOffset;
            Follow.VerticalArmLength = _config.VerticalArmLength;
            Follow.CameraSide = _config.CameraSide;
            Follow.CameraDistance = _config.CameraDistance;
            Follow.Damping = _config.Damping;

            // 避让时不把角色自己的碰撞体当作遮挡物。
            var subjectTag = context.Subject.Root.tag;
            Follow.AvoidObstacles = new CinemachineThirdPersonFollow.ObstacleSettings
            {
                Enabled = true,
                CollisionFilter = _config.ObstacleLayers,
                IgnoreTag = subjectTag == UntaggedTag ? string.Empty : subjectTag,
                CameraRadius = _config.CameraRadius,
                DampingIntoCollision = _config.DampingIntoCollision,
                DampingFromCollision = _config.DampingFromCollision,
            };

            _brain = camera.GetComponent<CinemachineBrain>();
            if (_brain == null)
            {
                _brain = camera.gameObject.AddComponent<CinemachineBrain>();
            }

            // 换档过渡不做镜头混合(design.md D7),所以直接切。
            _brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            _brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
            _brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
            _brain.LensModeOverride = new CinemachineBrain.LensModeOverrideSettings
            {
                Enabled = true,
                DefaultMode = LensSettings.OverrideModes.Perspective,
            };
            _brain.enabled = true;

            // 启用的这一帧就把镜头放到肩后的理想位置;之后每帧由 Cinemachine 接管并处理遮挡。
            camera.transform.SetPositionAndRotation(IdealCameraPosition(), _look.Rotation);
            _virtualCameraObject.SetActive(true);
        }

        public void Deactivate()
        {
            if (_brain != null)
            {
                _brain.enabled = false;
            }

            if (_virtualCameraObject != null)
            {
                _virtualCameraObject.SetActive(false);
                Object.Destroy(_virtualCameraObject);
            }

            if (_pivot != null)
            {
                Object.Destroy(_pivot.gameObject);
            }

            _virtualCameraObject = null;
            _pivot = null;
            Follow = null;
            _context = null;
        }

        public void ApplyLook(Vector2 pointerDelta)
        {
            _look.Apply(pointerDelta, _context.Config.Look, _context.Settings);
        }

        public void SetLook(float yawDegrees, float pitchDegrees) => _look.Set(yawDegrees, pitchDegrees);

        public void LateTick(float deltaTime) => PlacePivot();

        public void SetEntrySettle(float amount)
        {
            // 肩后的镜头从略远处推近到设定的距离;遮挡避让照常工作。
            if (Follow != null)
            {
                Follow.CameraDistance = _config.CameraDistance * (1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom);
            }
        }

        /// <summary>没有任何遮挡时镜头应该在的位置(肩后)。</summary>
        public Vector3 IdealCameraPosition()
        {
            var rotation = _look.Rotation;
            var heading = Quaternion.Euler(0f, _look.Yaw, 0f);
            var shoulder = _config.ShoulderOffset;
            shoulder.x = Mathf.Lerp(-shoulder.x, shoulder.x, _config.CameraSide);
            var hand = PivotPosition() + heading * shoulder + rotation * new Vector3(0f, _config.VerticalArmLength, 0f);
            return hand - rotation * Vector3.forward * _config.CameraDistance;
        }

        private Vector3 PivotPosition() => _context.Subject.Position + Vector3.up * _config.PivotHeight;

        private void PlacePivot()
        {
            if (_pivot != null)
            {
                _pivot.SetPositionAndRotation(PivotPosition(), _look.Rotation);
            }
        }
    }
}
