using System;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 青花瓷世界的房间挂接:没有额外战斗规则,只负责接管相机清屏与釉面布景
    /// (<see cref="PorcelainScenery"/>)。房间创建后挂接,离房时由持有者释放并还原相机与场景状态。
    /// </summary>
    public sealed class PorcelainWorld : IDisposable
    {
        /// <summary>青花瓷世界的 id。</summary>
        public const string WorldId = "world.porcelain";

        /// <summary>地面釉面贴图每块对应的世界尺寸(米);供定向用例核对放大后贴图密度不变。</summary>
        public const float GroundTileMeters = PorcelainScenery.GroundTileMeters;

        private readonly PorcelainScenery _scenery;
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private bool _disposed;

        public PorcelainWorld(GameBootstrap boot, Room room)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));

            // 核心层已按面积在放大后的战斗房生成中场掩体簇;把同一批簇中心交给瓷景,复用簇旁空位摆釉缸/坯垛/瓷墩。
            var template = boot.RoomTemplates != null ? boot.RoomTemplates.Find(room.TemplateId) as LayoutRoomTemplate : null;
            _scenery = new PorcelainScenery(room, template != null ? template.Layout.MidfieldClusters : null);

            // 透视相机出厂是 SolidColor 清屏,不切 Skybox 时青花天空不会入画;离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        /// <summary>布景生成的四边形总数(供定向用例核对按面积/周长生成)。</summary>
        public int DecorationQuads => _scenery != null ? _scenery.QuadCount : 0;

        /// <summary>地面团花的目标朵数(按面积,不设上限)与实际落下的朵数。</summary>
        public int MedallionTarget => _scenery != null ? _scenery.MedallionTarget : 0;

        public int MedallionCount => _scenery != null ? _scenery.MedallionCount : 0;

        /// <summary>按面积生成的中场布景件数与四边形数。</summary>
        public int PropCount => _scenery != null ? _scenery.PropCount : 0;

        public int PropQuads => _scenery != null ? _scenery.PropQuads : 0;

        /// <summary>复用核心层中场簇落下的瓷景件数与用到的簇数,以及出生点前方近景件数。</summary>
        public int MidfieldClusterProps => _scenery != null ? _scenery.MidfieldClusterProps : 0;

        public int MidfieldClustersUsed => _scenery != null ? _scenery.MidfieldClustersUsed : 0;

        public int NearPropCount => _scenery != null ? _scenery.NearPropCount : 0;

        /// <summary>布景尺寸倍率与实测尺寸(供定向用例核对装饰随房间比例放大)。</summary>
        public float VisualScale => _scenery != null ? _scenery.VisualScale : 1f;

        public float PropHeightScale => _scenery != null ? _scenery.PropHeightScale : 1f;

        public float CoverDecoScale => _scenery != null ? _scenery.CoverDecoScale : 0f;

        public float PlatformDecoScale => _scenery != null ? _scenery.PlatformDecoScale : 0f;

        public float WallDecoScale => _scenery != null ? _scenery.WallDecoScale : 0f;

        public float MedallionRadius => _scenery != null ? _scenery.MedallionRadius : 0f;

        public float PropMaxHeight => _scenery != null ? _scenery.PropMaxHeight : 0f;

        public float PropMaxWidth => _scenery != null ? _scenery.PropMaxWidth : 0f;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }
            _scenery?.Dispose();
        }
    }
}
