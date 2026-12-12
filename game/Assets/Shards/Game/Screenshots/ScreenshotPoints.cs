using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Screenshots
{
    /// <summary>
    /// 一个可以截图的场景点(design.md D21):负责把画面摆成要验收的样子。
    /// 之后的任务为每个房间类别、预警、界面各注册一个。
    /// </summary>
    public interface IScreenshotPoint
    {
        /// <summary>命令行里用的 id:只含字母、数字、点、下划线和连字符。</summary>
        string Id { get; }

        /// <summary>给开发者看的一句话说明。</summary>
        string Description { get; }

        /// <summary>搭好场景并摆好镜头;可以跨多帧。返回后截图流程再等几帧才截取。</summary>
        IEnumerator Setup(ScreenshotContext context);
    }

    public sealed class ScreenshotContext
    {
        public ScreenshotContext(GameBootstrap bootstrap, int seed)
        {
            Bootstrap = bootstrap;
            Seed = seed;
        }

        public GameBootstrap Bootstrap { get; }

        /// <summary>命令行指定的种子;同一个场景点在同一个种子下必须摆出相同的画面。</summary>
        public int Seed { get; }

        /// <summary>用来截图的镜头。</summary>
        public Camera Camera => Bootstrap.MainCamera;
    }

    /// <summary>
    /// 场景点的登记表。别的模块在 <c>[RuntimeInitializeOnLoadMethod]</c> 里调用 <see cref="Register"/> 加入自己的场景点。
    /// </summary>
    public static class ScreenshotPoints
    {
        private static readonly Dictionary<string, IScreenshotPoint> Points =
            new Dictionary<string, IScreenshotPoint>(StringComparer.OrdinalIgnoreCase);

        static ScreenshotPoints()
        {
            Register(new CalibrationScreenshotPoint());
        }

        public static IEnumerable<IScreenshotPoint> All => Points.Values;

        /// <summary>登记一个场景点;同 id 的旧登记会被替换。</summary>
        public static void Register(IScreenshotPoint point)
        {
            if (point == null)
            {
                throw new ArgumentNullException(nameof(point));
            }

            if (string.IsNullOrEmpty(point.Id))
            {
                throw new ArgumentException("场景点必须有 id。", nameof(point));
            }

            Points[point.Id] = point;
        }

        public static IScreenshotPoint Find(string id)
        {
            return id != null && Points.TryGetValue(id, out var point) ? point : null;
        }
    }
}
