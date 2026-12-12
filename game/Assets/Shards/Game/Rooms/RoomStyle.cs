using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间几何体的材质槽名。风格档案(design.md D16)把每个槽映射到一种材质;
    /// <see cref="RoomBuildContext.Style"/> 就是这个映射。
    /// </summary>
    public static class RoomStyleSlots
    {
        /// <summary>地面。</summary>
        public const string Ground = "ground";

        /// <summary>四周的围墙和场地内部的墙。</summary>
        public const string Wall = "wall";

        /// <summary>掩体。</summary>
        public const string Cover = "cover";

        /// <summary>平台与坡道。</summary>
        public const string Platform = "platform";

        /// <summary>世界规则摆放的道具(旗帜、草丛)。<see cref="RoomBuilder"/> 自己不用它,留给摆道具的一方通过 <see cref="Room.ResolveStyle"/> 取。</summary>
        public const string Prop = "prop";

        public static readonly IReadOnlyList<string> All = new[] { Ground, Wall, Cover, Platform, Prop };
    }

    /// <summary>
    /// 平涂的占位风格:每个材质槽一种颜色。没有传入风格档案、或者档案缺某个槽时用它(design.md D4:缺失时用占位表现并打日志)。
    /// 它创建的材质归它所有,<see cref="Dispose"/> 时销毁。
    /// </summary>
    public sealed class FlatRoomStyle : IDisposable
    {
        private readonly RoomFlatStyleConfig _config;
        private readonly Func<Material> _template;
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>(StringComparer.Ordinal);

        /// <param name="template">给出一份可以复制的材质(基础几何体自带的默认材质),这样不用按名字查找着色器。</param>
        public FlatRoomStyle(RoomFlatStyleConfig config, Func<Material> template)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _template = template ?? throw new ArgumentNullException(nameof(template));
        }

        public Material Resolve(string slot)
        {
            if (_materials.TryGetValue(slot, out var existing))
            {
                return existing;
            }

            if (!_config.Colors.TryGetValue(slot, out var color))
            {
                color = _config.MissingSlotColor;
            }

            var material = new Material(_template()) { name = $"Room Flat ({slot})", color = color };
            _materials.Add(slot, material);
            return material;
        }

        public void Dispose()
        {
            foreach (var material in _materials.Values)
            {
                RoomObjects.Destroy(material);
            }

            _materials.Clear();
        }
    }

    internal static class RoomObjects
    {
        /// <summary>销毁一个引擎对象:播放中用延迟销毁,编辑器里没有播放时立即销毁。</summary>
        public static void Destroy(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(target);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
