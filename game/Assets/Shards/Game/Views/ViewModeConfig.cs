using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>视角档位的调节数值。默认值是调优起点。</summary>
    public sealed class ViewModeConfig
    {
        public LookConfig Look { get; set; } = new LookConfig();

        public AimConfig Aim { get; set; } = new AimConfig();

        public OverShoulderConfig OverShoulder { get; set; } = new OverShoulderConfig();

        public FirstPersonConfig FirstPerson { get; set; } = new FirstPersonConfig();

        public TopDown2DConfig TopDown2D { get; set; } = new TopDown2DConfig();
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
        /// <summary>准星射线没有打到任何东西时,目标点取这么远(米)。</summary>
        public float MaxDistance = 100f;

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

        public float FarClip = 300f;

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

        public float FarClip = 300f;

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

        public float FarClip = 100f;
    }
}
