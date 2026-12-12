using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Readability
{
    /// <summary>
    /// 可读性元素的"角色":决定它用色表里的哪一组颜色(规格 shard-worlds"跨画风的可读性颜色语言")。
    /// 数值就是着色器里全局色表的下标,不要改已有项的数值。
    /// </summary>
    public enum ReadabilityRole
    {
        /// <summary>敌方预警(红):范围攻击的贴地标记。</summary>
        HostileDanger = 0,

        /// <summary>敌方预警(橙):第二种警示色,供预警系统区分攻击类别时使用。</summary>
        HostileWarning = 1,

        /// <summary>敌方投射物(橙红,浅色芯)。</summary>
        HostileProjectile = 2,

        /// <summary>己方攻击轨迹(白芯、浅蓝):刀光、斩击弧、己方范围指示。</summary>
        FriendlyAttack = 3,

        /// <summary>己方投射物(白芯、蓝)。</summary>
        FriendlyProjectile = 4,

        /// <summary>拾取物高亮(金)。</summary>
        Pickup = 5,
    }

    /// <summary>一个角色的三种颜色(sRGB)。</summary>
    public readonly struct ReadabilityColors
    {
        public ReadabilityColors(Color fill, Color edge, Color core)
        {
            Fill = fill;
            Edge = edge;
            Core = core;
        }

        /// <summary>主色:敌方是警示色,己方是己方色。</summary>
        public Color Fill { get; }

        /// <summary>对比描边:与主色明度相反,保证在亮、暗背景上都有一条清楚的分界。</summary>
        public Color Edge { get; }

        /// <summary>高亮芯:投射物的中心、预警的推进前沿、刀光的中线。</summary>
        public Color Core { get; }
    }

    /// <summary>
    /// 全局色表(design.md D16):可读性元素颜色的唯一来源。
    /// 着色器从全局数组里按角色下标取色,材质上没有颜色属性,世界风格档案也没有任何入口能改写这里的颜色。
    /// 要调颜色就改这张表。
    /// </summary>
    public static class ReadabilityPalette
    {
        /// <summary>着色器里全局数组的长度(ShardsReadability.hlsl 的 SHARDS_READABILITY_ROLE_CAPACITY)。</summary>
        public const int Capacity = 8;

        private static readonly int FillArrayId = Shader.PropertyToID("_ShardsReadabilityFill");
        private static readonly int EdgeArrayId = Shader.PropertyToID("_ShardsReadabilityEdge");
        private static readonly int CoreArrayId = Shader.PropertyToID("_ShardsReadabilityCore");

        private static readonly ReadabilityRole[] AllRoles = (ReadabilityRole[])Enum.GetValues(typeof(ReadabilityRole));

        // 下标 = (int)ReadabilityRole。敌方:红、橙色系;己方:白、蓝色系;拾取物:金。
        private static readonly ReadabilityColors[] Table =
        {
            new ReadabilityColors(Hex("E5261F"), Hex("2B0507"), Hex("FFE3C4")), // HostileDanger
            new ReadabilityColors(Hex("FF7A1A"), Hex("3A1203"), Hex("FFF0C9")), // HostileWarning
            new ReadabilityColors(Hex("FF5A1F"), Hex("3A0A05"), Hex("FFE9C8")), // HostileProjectile
            new ReadabilityColors(Hex("8FD3FF"), Hex("0E2A5C"), Hex("FFFFFF")), // FriendlyAttack
            new ReadabilityColors(Hex("3FA9FF"), Hex("0B2350"), Hex("FFFFFF")), // FriendlyProjectile
            new ReadabilityColors(Hex("FFD23F"), Hex("4A3205"), Hex("FFF8DC")), // Pickup
        };

        public static IReadOnlyList<ReadabilityRole> Roles => AllRoles;

        public static ReadabilityColors Get(ReadabilityRole role) => Table[(int)role];

        /// <summary>
        /// 把色表写进着色器的全局数组。进入播放时自动执行一次;渲染服务创建时也会再写一次。
        /// 可以重复调用。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyGlobals()
        {
            var fill = new Vector4[Capacity];
            var edge = new Vector4[Capacity];
            var core = new Vector4[Capacity];
            for (var i = 0; i < Table.Length; i++)
            {
                fill[i] = ToShaderSpace(Table[i].Fill);
                edge[i] = ToShaderSpace(Table[i].Edge);
                core[i] = ToShaderSpace(Table[i].Core);
            }

            Shader.SetGlobalVectorArray(FillArrayId, fill);
            Shader.SetGlobalVectorArray(EdgeArrayId, edge);
            Shader.SetGlobalVectorArray(CoreArrayId, core);
        }

        /// <summary>相对亮度(WCAG 定义),用来检查主色与描边之间的对比度。</summary>
        public static float RelativeLuminance(Color srgb)
        {
            var linear = srgb.linear;
            return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
        }

        /// <summary>两种颜色的对比度(WCAG 定义,1 到 21)。</summary>
        public static float ContrastRatio(Color a, Color b)
        {
            var la = RelativeLuminance(a);
            var lb = RelativeLuminance(b);
            return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
        }

        private static Vector4 ToShaderSpace(Color srgb)
        {
            // 全局向量不会像材质颜色属性那样自动做色彩空间转换。
            var color = QualitySettings.activeColorSpace == ColorSpace.Linear ? srgb.linear : srgb;
            return new Vector4(color.r, color.g, color.b, 1f);
        }

        private static Color Hex(string rgb)
        {
            if (!ColorUtility.TryParseHtmlString("#" + rgb, out var color))
            {
                throw new ArgumentException($"不是合法的颜色:{rgb}", nameof(rgb));
            }

            return color;
        }
    }
}
