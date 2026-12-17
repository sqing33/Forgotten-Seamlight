using System;
using UnityEngine;

namespace Shards.Game.Rendering
{
    /// <summary>
    /// 手写着色器的统一取用处(design.md D16)。着色器放在 <c>Resources/ShardsShaders/</c> 下,
    /// 所以不需要任何材质或设置资产引用它们,独立构建里也一定带得上(design.md D2)。
    /// </summary>
    public static class ShardsShaders
    {
        public const string CelName = "Shards/Cel";
        public const string WatercolorName = "Shards/Watercolor";
        public const string WoodcutName = "Shards/Woodcut";
        public const string WatercolorSkyName = "Shards/WatercolorSky";
        public const string ReadabilityGroundName = "Shards/Readability/Ground";
        public const string ReadabilitySolidName = "Shards/Readability/Solid";
        public const string ReadabilityTrailName = "Shards/Readability/Trail";
        public const string ReadabilityChevronsName = "Shards/Readability/Chevrons";

        /// <summary>可读性着色器族的名称前缀。</summary>
        public const string ReadabilityPrefix = "Shards/Readability/";

        private const string ResourceFolder = "ShardsShaders";

        public static Shader Cel => Load("Cel", CelName);

        public static Shader Watercolor => Load("Watercolor", WatercolorName);

        public static Shader Woodcut => Load("Woodcut", WoodcutName);

        public static Shader WatercolorSky => Load("WatercolorSky", WatercolorSkyName);

        public static Shader ReadabilityGround => Load("ReadabilityGround", ReadabilityGroundName);

        public static Shader ReadabilitySolid => Load("ReadabilitySolid", ReadabilitySolidName);

        public static Shader ReadabilityTrail => Load("ReadabilityTrail", ReadabilityTrailName);

        public static Shader ReadabilityChevrons => Load("ReadabilityChevrons", ReadabilityChevronsName);

        /// <summary>全部着色器,用于测试与构建后的自检。</summary>
        public static Shader[] All => new[]
        {
            Cel, Watercolor, WatercolorSky, ReadabilityGround, ReadabilitySolid, ReadabilityTrail, ReadabilityChevrons,
        };

        private static Shader Load(string file, string expectedName)
        {
            var shader = Resources.Load<Shader>($"{ResourceFolder}/{file}");
            if (shader == null)
            {
                throw new InvalidOperationException($"找不到着色器资源 Resources/{ResourceFolder}/{file}(应为 {expectedName})。");
            }

            if (shader.name != expectedName)
            {
                throw new InvalidOperationException($"着色器资源 {file} 的名称是 {shader.name},应为 {expectedName}。");
            }

            if (!shader.isSupported)
            {
                throw new InvalidOperationException($"着色器 {expectedName} 在当前图形设备上不可用(编译失败或被裁剪)。");
            }

            return shader;
        }
    }
}
