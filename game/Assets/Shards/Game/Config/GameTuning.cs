using Shards.Game.Player;
using Shards.Game.Projectiles;
using Shards.Game.Settings;
using Shards.Game.Views;
using Shards.Game.Weapons;

namespace Shards.Game.Config
{
    /// <summary>
    /// 运行时代码用到的调节数值的根。逻辑里不写数值字面量,都从这里读。
    /// </summary>
    /// <remarks>
    /// 这里只放游戏层自己的量:空间与表现(尺寸、移动、镜头、位移距离、调试显示)。
    /// 战斗规则的数值(闪避、受击保护、弹反、暴击、状态效果、敌人与武器的时间轴等)在
    /// <c>StreamingAssets/Data/</c> 的数据表里,启动时由规则核心读出并校验(见 <c>GameBootstrap.Combat</c>),
    /// 这里不再存一份。
    /// </remarks>
    public sealed class GameTuning
    {
        public PlayerConfig Player { get; set; } = new PlayerConfig();

        public ViewModeConfig Views { get; set; } = new ViewModeConfig();

        /// <summary>判定形状的重叠查询(哪些层、缺省高度)。</summary>
        public CombatQueryConfig HitQuery { get; set; } = new CombatQueryConfig();

        /// <summary>投射物在场景里的那一半:对象池、平面上的飞行高度、占位外观。速度、射程、穿透等来自规则核心。</summary>
        public ProjectileConfig Projectiles { get; set; } = new ProjectileConfig();

        /// <summary>判定调试显示(design.md D8)的外观。</summary>
        public AttackDebugConfig AttackDebug { get; set; } = new AttackDebugConfig();

        /// <summary>设置项的取值范围与默认值。</summary>
        public SettingsConfig Settings { get; set; } = new SettingsConfig();

        /// <summary>房间搭建、导航烘焙与模板校验的数值(design.md D12)。</summary>
        public Shards.Game.Rooms.RoomBuildConfig Rooms { get; set; } = new Shards.Game.Rooms.RoomBuildConfig();
    }
}
