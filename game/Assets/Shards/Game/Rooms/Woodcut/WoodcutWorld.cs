using System;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 木刻版画世界的运行时规则「刀痕」:只接管本房间的布景染色与装饰。
    /// 风格的材质与天空来自 <see cref="Shards.Game.Rendering.Style.WoodcutStyles"/>(由进出房流程切换);
    /// 这里按房间几何(面积、周长、布局里的掩体/墙/落点/奖励点)生成刀痕、树桩、溪流、围栏与朱红印。
    /// 离房时由持有者释放,还原被接管的共享布景。
    /// </summary>
    public sealed class WoodcutWorld : IDisposable
    {
        private readonly WoodcutScenery _scenery;
        private bool _disposed;

        public WoodcutWorld(GameBootstrap boot, Room room, RoomLayout layout = null)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _scenery = new WoodcutScenery(room, layout, boot.Rendering.PaperNoise);
        }

        /// <summary>本房间的布景(测试与试玩入口读生成结果用)。</summary>
        public WoodcutScenery Scenery => _scenery;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scenery?.Dispose();
        }
    }
}
