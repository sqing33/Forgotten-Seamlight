using System;
using Shards.Game.Boot;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 蓝图制图世界的房间规则对象:进房时把地面换成世界空间网格着色器材质、按模板与布局生成蓝图布景
    /// (尺寸标注、网格定位、按面积与周长推导的车间/装配线/货架装饰),离房时全部还原并回收。
    /// 画风档案由房间流程在搭建前通过 SetProfile 切换,这里只管地面网格与布景。
    /// </summary>
    public sealed class BlueprintWorld : IDisposable
    {
        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private BlueprintScenery _scenery;
        private MeshRenderer _groundRenderer;
        private Material _groundOriginal;
        private Material _groundMaterial;
        private bool _disposed;

        public Room Room => _room;

        /// <summary>当前布景;释放后为 null。</summary>
        public BlueprintScenery Scenery => _disposed ? null : _scenery;

        /// <summary>当前换上的网格地面材质;释放后为 null。</summary>
        public Material GroundMaterial => _disposed ? null : _groundMaterial;

        public BlueprintWorld(GameBootstrap boot, Room room, RoomLayout layout = null, ulong seed = 0)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            ApplyGroundMaterial(room);
            _scenery = new BlueprintScenery(room, layout, seed);
        }

        private void ApplyGroundMaterial(Room room)
        {
            if (room.Root == null) return;
            var ground = room.Root.Find(RoomBuilder.GroundName);
            if (ground == null) return;
            var renderer = ground.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            _groundRenderer = renderer;
            _groundOriginal = renderer.sharedMaterial;
            _groundMaterial = BlueprintStyles.CreateGroundMaterial();
            renderer.sharedMaterial = _groundMaterial;
        }

        /// <summary>本世界没有逐帧规则;保留入口与其它世界规则同形。</summary>
        public void Tick(float scaledDelta)
        {
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_groundRenderer != null)
            {
                _groundRenderer.sharedMaterial = _groundOriginal;
                _groundRenderer = null;
                _groundOriginal = null;
            }

            if (_groundMaterial != null)
            {
                UnityEngine.Object.Destroy(_groundMaterial);
                _groundMaterial = null;
            }

            _scenery?.Dispose();
            _scenery = null;
        }
    }
}
