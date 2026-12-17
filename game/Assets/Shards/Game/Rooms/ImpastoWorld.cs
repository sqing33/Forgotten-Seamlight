using System;
using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Movement;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 油画厚涂世界(world.impasto)的世界规则与场景美术入口:
    /// 进房时把房间涂成厚涂油画(浓郁颜料、画布纹理、刮刀棱脊与笔触带,装饰按面积/周长生成),
    /// 接管天空盒与相机清屏;离房还原材质、天空盒与相机清屏,不残留。
    /// 规则不改战斗数值,只负责画风与布景;敌人池沿用共享敌人表。
    /// </summary>
    public sealed class ImpastoWorld : IWorldRule
    {
        public const string Id = "world.impasto";

        private readonly ImpastoScenery _scenery;
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private bool _disposed;

        /// <summary>刮刀棱脊数量(按房间周长生成)。</summary>
        public int RidgeCount => _scenery.RidgeCount;

        /// <summary>地面颜料色块数量(按房间面积生成)。</summary>
        public int DabCount => _scenery.DabCount;

        /// <summary>墙面笔触带数量(按房间周长生成)。</summary>
        public int BandCount => _scenery.BandCount;

        public int DecorationCount => _scenery.DecorationCount;

        /// <summary>装饰水平尺寸随房间放大比例(基础房 1,×5 房 5)。</summary>
        public float DecorationScale => _scenery.DecorationScale;

        /// <summary>复用的核心层中场掩体簇数量(基础房 0,×5 房为布局里 MidfieldClusters 的数量)。</summary>
        public int MidfieldClusterCount => _scenery.MidfieldClusterCount;

        /// <summary>摆在核心层中场掩体簇附近的装饰件数。</summary>
        public int ClusterDecorationCount => _scenery.ClusterDecorationCount;

        public ImpastoWorld(GameBootstrap boot, Room room)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _scenery = new ImpastoScenery(room, boot.Rendering.PaperNoise, MidfieldClusters(boot, room));

            // 透视相机出厂是 SolidColor 清屏,不切 Skybox 时厚涂天空盒不会入画;离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        // 复用核心层按面积生成的中场掩体簇(只对缩放后的战斗房有效);基础房与未缩放时不传。
        private static IReadOnlyList<Vector2> MidfieldClusters(GameBootstrap boot, Room room)
        {
            if (room.ScaleFactor <= 1.01f || boot.RoomTemplates == null) return null;
            var template = boot.RoomTemplates.Find(room.TemplateId) as LayoutRoomTemplate;
            return template != null && template.Layout != null ? template.Layout.MidfieldClusters : null;
        }

        /// <summary>本世界没有逐帧规则(纯画风与布景),保留接口生命周期。</summary>
        public void Tick(float scaledDelta)
        {
        }

        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement) => displacement;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }

            _scenery.Dispose();
        }
    }
}
