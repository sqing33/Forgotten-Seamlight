using Shards.Game.Player;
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

        /// <summary>判定调试显示(design.md D8)的外观。</summary>
        public AttackDebugConfig AttackDebug { get; set; } = new AttackDebugConfig();

        /// <summary>设置项的取值范围与默认值。</summary>
        public SettingsConfig Settings { get; set; } = new SettingsConfig();
    }
}
