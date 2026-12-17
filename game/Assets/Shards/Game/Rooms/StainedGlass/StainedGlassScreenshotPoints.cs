using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】为彩色玻璃专享池的六张战斗布局登记布局总览截图点
    /// (<c>room-glass.*</c>),与共享池的 <see cref="RoomScreenshotPoint"/> 同一套俯视取景与标记。
    /// 模板在 Setup 时通过 <see cref="StainedGlassLayouts.Source"/> 解析,并遵循当前房间比例配置
    /// (<c>-shardsRoomScale 1</c> 出放大前基准对照)。
    /// </summary>
    public static class StainedGlassScreenshotPoints
    {
        public static readonly string[] Templates =
        {
            "glass.ots.combat.rose-nave",
            "glass.ots.combat.triforium",
            "glass.fp.combat.choir",
            "glass.fp.combat.lantern",
            "glass.td2d.combat.lattice",
            "glass.td2d.combat.fountain",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            foreach (var id in Templates)
            {
                ScreenshotPoints.Register(new RoomScreenshotPoint(id));
            }
        }
    }
}
