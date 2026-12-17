using System;
using System.Collections.Generic;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 水彩世界(world.watercolor):透明水色晕染、湿边、纸纹与留白的画风。
    /// 画风本身由 <see cref="Rendering.Style.WatercolorStyles"/> 的风格档案交给渲染服务切换(与霓虹世界同一做法),
    /// 这里持有并推进按房间面积/周长生成的水彩装饰布景;离房时由持有者释放,布景不残留。
    /// </summary>
    public sealed class WatercolorWorld : IDisposable
    {
        private readonly WatercolorScenery _scenery;
        private bool _disposed;

        /// <summary>本房间按面积/周长生成的装饰实例总数(定向用例与交付核对用)。</summary>
        public int DecorationCount => _scenery != null ? _scenery.DecorationCount : 0;

        /// <summary>装饰合并后的渲染批次数。</summary>
        public int BatchCount => _scenery != null ? _scenery.BatchCount : 0;

        /// <summary>每件装饰在世界里的落点(定向用例核对玩家周围有没有布景)。</summary>
        public IReadOnlyList<Vector3> Decorations => _scenery != null ? _scenery.Decorations : Array.Empty<Vector3>();

        public WatercolorWorld(GameBootstrap boot, Room room, RoomLayout layout = null, ulong seed = 0UL)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _scenery = new WatercolorScenery(room, boot.Rendering.Style, seed, layout);
        }

        /// <summary>每帧推进(当前装饰是静态的,保留入口给后续水面微动与雨丝)。</summary>
        public void Tick(float dt)
        {
            if (_disposed || !(dt > 0f)) return;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scenery?.Dispose();
        }
    }
}
