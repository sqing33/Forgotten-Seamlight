using Shards.Game.Boot;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 黏土世界的共享内容入口:世界、敌人与本地化键已并入共享 Data 表,
    /// 启动装配会一并载入;保留幂等入口供独立试玩、截图与测试调用。
    /// </summary>
    public static class ClayContent
    {
        public static void Apply(GameBootstrap boot)
        {
            // 共享数据已在启动时加载,这里不再注入或改写任何表。
        }
    }
}
