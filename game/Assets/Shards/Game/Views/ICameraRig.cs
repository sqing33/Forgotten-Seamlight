using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 镜头装置要求角色怎么表现自己(design.md D9)。它是装置声明的数据,角色照着做,
    /// 角色的代码里没有"是不是第一人称"的判断。
    /// </summary>
    public readonly struct SubjectPresentation
    {
        public SubjectPresentation(bool renderBody, bool weaponOnViewAnchor)
        {
            RenderBody = renderBody;
            WeaponOnViewAnchor = weaponOnViewAnchor;
        }

        /// <summary>身体模型是否渲染。为假时只保留投影。</summary>
        public bool RenderBody { get; }

        /// <summary>手持武器是否挂到镜头下的视图锚点上(否则挂在角色手上)。</summary>
        public bool WeaponOnViewAnchor { get; }

        /// <summary>看得到整个角色的装置:身体照常渲染,武器在手上。</summary>
        public static SubjectPresentation FullBody => new SubjectPresentation(true, false);

        /// <summary>从角色眼睛看出去的装置:身体不渲染,武器挂在视图锚点上。</summary>
        public static SubjectPresentation ViewModelOnly => new SubjectPresentation(false, true);
    }

    /// <summary>镜头跟随的对象(玩家角色)需要向镜头装置提供的东西。</summary>
    public interface IViewSubject
    {
        Transform Root { get; }

        /// <summary>脚底位置。</summary>
        Vector3 Position { get; }

        /// <summary>身体朝向的水平角(度)。进入房间时镜头从这个方向开始。</summary>
        float FacingYaw { get; }

        /// <summary>眼睛的位置。</summary>
        Vector3 EyePosition { get; }

        /// <summary>出手位置:瞄准的起点。</summary>
        Vector3 AimOrigin { get; }

        /// <summary>按镜头装置的要求切换表现。<paramref name="viewAnchor"/> 是装置提供的视图锚点,没有时为空。</summary>
        void ApplyPresentation(SubjectPresentation presentation, Transform viewAnchor);
    }

    /// <summary>进入一个房间时交给视角档位的信息。</summary>
    public sealed class ViewModeContext
    {
        /// <summary>镜头跟随的角色。</summary>
        public IViewSubject Subject { get; set; }

        /// <summary>房间的范围:俯视镜头不会看到范围之外。</summary>
        public Bounds RoomBounds { get; set; }

        /// <summary>房间地面的高度:有活动平面的档位把一切锁在这个高度上。</summary>
        public float FloorHeight { get; set; }

        /// <summary>房间长宽缩放比例；放大房间的视野、镜头高度、裁剪面与瞄准距离按它放大，未放大为 1。</summary>
        public float RoomScale { get; set; } = 1f;
    }

    /// <summary>镜头装置启用时拿到的全部依赖。</summary>
    public sealed class CameraRigContext
    {
        /// <summary>装置接管的主镜头。</summary>
        public Camera Camera { get; set; }

        /// <summary>装置自己创建的物体挂在这个节点下。</summary>
        public Transform RigRoot { get; set; }

        public IViewSubject Subject { get; set; }

        public Bounds RoomBounds { get; set; }

        public float FloorHeight { get; set; }

        public float RoomScale { get; set; } = 1f;

        public ViewModeConfig Config { get; set; }

        /// <summary>鼠标灵敏度与 Y 轴反转从这里读。</summary>
        public GameSettings Settings { get; set; }
    }

    /// <summary>
    /// 镜头装置(design.md D6):视角档位的三个部件之一。
    /// 它决定镜头怎么摆、鼠标位移是否转动视线,并提供"前进 = 远离镜头"的移动基。
    /// </summary>
    public interface ICameraRig
    {
        /// <summary>这个装置要求角色怎么表现自己。</summary>
        SubjectPresentation Presentation { get; }

        /// <summary>镜头下的视图锚点(第一人称把手持武器挂在这里);没有时为空。</summary>
        Transform ViewAnchor { get; }

        /// <summary>"前进 = 远离镜头"的移动基。</summary>
        MoveBasis MoveBasis { get; }

        /// <summary>当前视线的水平角与俯仰角(度);不随鼠标转动的装置返回固定值。</summary>
        float Yaw { get; }

        float Pitch { get; }

        /// <summary>接管镜头。<paramref name="yawDegrees"/> 是起始的水平朝向。</summary>
        void Activate(CameraRigContext context, float yawDegrees);

        /// <summary>交还镜头并清理自己创建的物体。</summary>
        void Deactivate();

        /// <summary>这一帧的鼠标位移(像素)。不随鼠标转动的装置忽略它。</summary>
        void ApplyLook(Vector2 pointerDelta);

        /// <summary>直接设置视线方向(进入房间时的落位、截图)。不随鼠标转动的装置忽略它。</summary>
        void SetLook(float yawDegrees, float pitchDegrees);

        /// <summary>在角色这一帧的位移结算之后摆放镜头。</summary>
        void LateTick(float deltaTime);

        /// <summary>
        /// 进入房间时的落位(design.md D7):<paramref name="amount"/> 从 1 收到 0,1 是刚揭开画面时"最远"的样子,0 是就位。
        /// 每个装置在自己的投影方式内完成这段推近——透视装置改视野或镜头距离,正交装置改画面范围,不做投影之间的插值。
        /// </summary>
        void SetEntrySettle(float amount);
    }

    /// <summary>
    /// 随鼠标转动的视线:水平角与俯仰角,按灵敏度与 Y 轴反转换算鼠标位移。越肩和第一人称共用。
    /// </summary>
    public sealed class OrbitLook
    {
        private float _pitchMin = -89f;
        private float _pitchMax = 89f;

        /// <summary>水平角(度),顺时针为正,0 朝 +Z。</summary>
        public float Yaw { get; private set; }

        /// <summary>俯仰角(度):负值向上看,正值向下看。</summary>
        public float Pitch { get; private set; }

        public Quaternion Rotation => Quaternion.Euler(Pitch, Yaw, 0f);

        public void SetLimits(float pitchMin, float pitchMax)
        {
            _pitchMin = pitchMin;
            _pitchMax = pitchMax;
            Pitch = Mathf.Clamp(Pitch, _pitchMin, _pitchMax);
        }

        public void Set(float yawDegrees, float pitchDegrees)
        {
            Yaw = Mathf.Repeat(yawDegrees, 360f);
            Pitch = Mathf.Clamp(pitchDegrees, _pitchMin, _pitchMax);
        }

        /// <summary>
        /// 按鼠标位移转动视线:向右移动向右转;向上移动向上看,开启 Y 轴反转时相反。
        /// 转过的角度 = 位移 × 每像素角度 × 灵敏度。
        /// </summary>
        public void Apply(Vector2 pointerDelta, LookConfig config, GameSettings settings)
        {
            var scale = config.DegreesPerPixel * settings.MouseSensitivity;
            var vertical = settings.InvertY ? pointerDelta.y : -pointerDelta.y;
            Set(Yaw + pointerDelta.x * scale, Pitch + vertical * scale);
        }
    }
}
