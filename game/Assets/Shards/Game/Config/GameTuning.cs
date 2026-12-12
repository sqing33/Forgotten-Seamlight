using Shards.Game.Player;
using Shards.Game.Settings;
using Shards.Game.Views;

namespace Shards.Game.Config
{
    /// <summary>
    /// 运行时代码用到的调节数值的根。逻辑里不写数值字面量,都从这里读。
    /// </summary>
    /// <remarks>
    /// 接缝:目前各配置对象用规格给的起始默认值构造。内容数据表的加载(任务 1.5,规则核心)到位后,
    /// 由它在启动时用 JSON 覆盖这些对象的字段,届时这里的默认值只作为表缺失时的兜底。
    /// </remarks>
    public sealed class GameTuning
    {
        public PlayerConfig Player { get; set; } = new PlayerConfig();

        public ViewModeConfig Views { get; set; } = new ViewModeConfig();

        /// <summary>设置项的取值范围与默认值。</summary>
        public SettingsConfig Settings { get; set; } = new SettingsConfig();
    }
}
