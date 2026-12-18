using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>视角档位的调节数值。默认值是调优起点。</summary>
    public sealed class ViewModeConfig
    {
        /// <summary>房间长宽缩放比例统一从这里进入各档位；无效值按 1 处理。</summary>
        public static float ScaleOrOne(float roomScale) => roomScale > 0f ? roomScale : 1f;

        public LookConfig Look { get; set; } = new LookConfig();

        public AimConfig Aim { get; set; } = new AimConfig();

        public OverShoulderConfig OverShoulder { get; set; } = new OverShoulderConfig();

        public FirstPersonConfig FirstPerson { get; set; } = new FirstPersonConfig();

        public TopDown2DConfig TopDown2D { get; set; } = new TopDown2DConfig();

        public TopDown3DConfig TopDown3D { get; set; } = new TopDown3DConfig();

        public SideScroll25DConfig SideScroll25D { get; set; } = new SideScroll25DConfig();

        public SideScroll2DConfig SideScroll2D { get; set; } = new SideScroll2DConfig();

        public ViewTransitionConfig Transition { get; set; } = new ViewTransitionConfig();
    }

    /// <summary>
    /// 换房间时的视角过渡(design.md D7):裂隙遮罩盖住画面 → 切换房间与镜头装置 → 画面揭开,
    /// 同时镜头在新档位自己的投影方式内推近落位。
    /// </summary>
    public sealed class ViewTransitionConfig
    {
        /// <summary>裂隙遮罩合拢、把画面盖住用多久(秒)。</summary>
        public float CoverSeconds = 0.3f;

        /// <summary>画面完全盖住之后停多久(秒):房间与镜头装置在这段时间里切换。</summary>
        public float HoldSeconds = 0.1f;

        /// <summary>画面揭开、镜头推近落位用多久(秒)。</summary>
        public float SettleSeconds = 0.6f;

        /// <summary>
        /// 整段过渡的时长上限(秒),view-modes 规格"换房间时的视角过渡"要求不超过 1.5 秒。
        /// 上面三段加起来超过它时按比例压缩。
        /// </summary>
        public float MaxTotalSeconds = 1.5f;

        /// <summary>
        /// 落位开始时镜头比就位时"远"多少(比例):透视装置把视野或镜头距离放大这么多,正交装置把画面范围放大这么多,
        /// 然后收回到 0。
        /// </summary>
        public float SettleZoom = 0.14f;

        /// <summary>裂隙遮罩的底色。</summary>
        public Color CoverColor = new Color(0.07f, 0.04f, 0.13f, 1f);

        /// <summary>裂隙边缘的亮色。</summary>
        public Color CoverEdgeColor = new Color(0.72f, 0.56f, 1f, 1f);

        /// <summary>裂隙边缘亮线的宽度,占画面宽度的比例。</summary>
        public float CoverEdgeWidth = 0.006f;

        /// <summary>三段时长,已经按上限压缩过。</summary>
        public void GetPhaseDurations(out float cover, out float hold, out float settle)
        {
            cover = Mathf.Max(0f, CoverSeconds);
            hold = Mathf.Max(0f, HoldSeconds);
            settle = Mathf.Max(0f, SettleSeconds);
            var total = cover + hold + settle;
            if (total > MaxTotalSeconds && total > 0f)
            {
                var scale = MaxTotalSeconds / total;
                cover *= scale;
                hold *= scale;
                settle *= scale;
            }
        }
    }

    /// <summary>鼠标转动视线的换算。</summary>
    public sealed class LookConfig
    {
        /// <summary>灵敏度为 1 时,鼠标每移动一个像素视线转过的角度(度)。</summary>
        public float DegreesPerPixel = 0.12f;
    }

    /// <summary>瞄准解算的参数。</summary>
    public sealed class AimConfig
    {
        /// <summary>准星射线没有打到任何东西时,目标点取这么远(米)；房间缩放时乘以同一比例。</summary>
        public float MaxDistance = 100f;

        public float MaxDistanceFor(float roomScale) => MaxDistance * ViewModeConfig.ScaleOrOne(roomScale);

        /// <summary>准星射线检测哪些层。</summary>
        public LayerMask Layers = Physics.DefaultRaycastLayers;
    }

    /// <summary>越肩第三人称的镜头参数。</summary>
    public sealed class OverShoulderConfig
    {
        /// <summary>镜头绕着转的支点离角色脚底的高度(米)。</summary>
        public float PivotHeight = 1.5f;

        /// <summary>肩部相对支点的偏移(支点的本地坐标):镜头偏到角色的右肩后方。</summary>
        public Vector3 ShoulderOffset = new Vector3(0.6f, 0f, 0f);

        public float VerticalArmLength = 0.1f;

        /// <summary>镜头在哪一侧的肩后:1 是右肩,0 是左肩。</summary>
        public float CameraSide = 1f;

        /// <summary>镜头离肩部的距离(米)。</summary>
        public float CameraDistance = 3.2f;

        /// <summary>镜头跟随的阻尼(秒,镜头本地的 x、y、z)。</summary>
        public Vector3 Damping = new Vector3(0.05f, 0.1f, 0.1f);

        public float FieldOfView = 60f;

        public float NearClip = 0.1f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 300f;

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);

        /// <summary>进入房间时镜头的俯角(度,正值向下看)。</summary>
        public float DefaultPitch = 10f;

        /// <summary>俯仰角范围(度):负值向上看,正值向下看。</summary>
        public float PitchMin = -60f;

        public float PitchMax = 70f;

        /// <summary>镜头避让哪些层的遮挡物。</summary>
        public LayerMask ObstacleLayers = 1;

        /// <summary>镜头与遮挡物保持的距离(米)。</summary>
        public float CameraRadius = 0.2f;

        /// <summary>镜头被遮挡物推近时的阻尼(秒);0 表示立刻让开,角色不会被挡住。</summary>
        public float DampingIntoCollision;

        /// <summary>遮挡消失后镜头回到原位的阻尼(秒)。</summary>
        public float DampingFromCollision = 0.4f;
    }

    /// <summary>第一人称的镜头与表现参数。</summary>
    public sealed class FirstPersonConfig
    {
        public float FieldOfView = 75f;

        public float NearClip = 0.05f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 300f;

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);

        public float PitchMin = -85f;

        public float PitchMax = 85f;

        /// <summary>视图锚点相对镜头的位置:手持武器挂在这里(design.md D9)。</summary>
        public Vector3 WeaponViewOffset = new Vector3(0.3f, -0.28f, 0.5f);

        /// <summary>视图锚点相对镜头的朝向(欧拉角,度):剑尖略微朝上、朝画面中间,但不挡住屏幕中心的准星。</summary>
        public Vector3 WeaponViewEuler = new Vector3(-8f, -5f, 0f);
    }

    /// <summary>2D 俯视的镜头参数。</summary>
    public sealed class TopDown2DConfig
    {
        /// <summary>正交镜头的半高(米):画面上下各能看到这么远。</summary>
        public float OrthographicSize = 9f;

        /// <summary>镜头在活动平面上方的高度(米)。正交镜头下只影响裁剪,不影响画面大小。</summary>
        public float CameraHeight = 30f;

        public float NearClip = 0.3f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 100f;

        /// <summary>
        /// 俯视正交视野不随房间水平比例拉远：正交大小直接决定屏幕像素/米，全量 ×5 会把角色尺度的子弹、箭纹、
        /// 贴地预警缩到原来的 1/5，违反轮廓分明的可读性要求。画面范围保持基线，镜头高度与远裁剪仍可随比例放大。
        /// </summary>
        public float OrthographicSizeFor(float roomScale) => OrthographicSize;

        public float CameraHeightFor(float roomScale) => CameraHeight * ViewModeConfig.ScaleOrOne(roomScale);

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);
    }

    /// <summary>俯视 3D 的固定高位透视镜头参数。</summary>
    public sealed class TopDown3DConfig
    {
        public float FieldOfView = 55f;

        /// <summary>镜头俯角(度,正值向下看):固定角度,不随鼠标转动。</summary>
        public float Pitch = 55f;

        /// <summary>镜头离角色的距离(米)。与角色尺度绑定,不随房间水平放大,保证轮廓可读。</summary>
        public float Distance = 22f;

        /// <summary>镜头注视点离角色脚底的高度(米)。</summary>
        public float FocusHeight = 1.1f;

        public float NearClip = 0.3f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 300f;

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);
    }

    /// <summary>2.5D 横版的侧向透视镜头参数。</summary>
    public sealed class SideScroll25DConfig
    {
        public float FieldOfView = 55f;

        /// <summary>镜头离角色所在平面的距离(米)。与角色尺度绑定,不随房间水平放大。</summary>
        public float Distance = 16f;

        /// <summary>镜头注视点离脚底/地面的高度(米)。</summary>
        public float FocusHeight = 1.1f;

        public float NearClip = 0.1f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 300f;

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);
    }

    /// <summary>2D 横版的侧向正交镜头参数。</summary>
    public sealed class SideScroll2DConfig
    {
        /// <summary>正交镜头的半高(米):与 2D 俯视一样保持固定,不随房间水平放大。</summary>
        public float OrthographicSize = 6f;

        /// <summary>镜头中心离地面的高度(米)。</summary>
        public float CameraHeight = 3f;

        /// <summary>镜头在活动平面前方的距离(米)。正交镜头下只影响裁剪与排序。</summary>
        public float CameraDistance = 30f;

        public float NearClip = 0.3f;

        /// <summary>远景裁剪面(米)；房间缩放时乘以同一比例。</summary>
        public float FarClip = 100f;

        public float OrthographicSizeFor(float roomScale) => OrthographicSize;

        public float FarClipFor(float roomScale) => FarClip * ViewModeConfig.ScaleOrOne(roomScale);
    }
}
