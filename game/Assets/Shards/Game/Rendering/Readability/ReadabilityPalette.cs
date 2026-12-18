using System;
using System.Collections.Generic;
using Shards.Game.Settings;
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

        /// <summary>精英标记(WP-21 色觉覆盖):精英敌人的辨识色。</summary>
        EliteMarker = 6,

        /// <summary>首领标记(WP-21 色觉覆盖):首领的辨识色。</summary>
        BossMarker = 7,

        /// <summary>出口标记(WP-21 色觉覆盖):出口门的辨识色。</summary>
        ExitMarker = 8,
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
        public const int Capacity = 16;

        private static readonly int FillArrayId = Shader.PropertyToID("_ShardsReadabilityFill");
        private static readonly int EdgeArrayId = Shader.PropertyToID("_ShardsReadabilityEdge");
        private static readonly int CoreArrayId = Shader.PropertyToID("_ShardsReadabilityCore");

        private static readonly ReadabilityRole[] AllRoles = (ReadabilityRole[])Enum.GetValues(typeof(ReadabilityRole));

        // 默认配色(色觉辅助关闭):敌方红橙、己方白蓝、拾取金;精英/首领/出口是 WP-21 新增的语义色。
        private static readonly ReadabilityColors[] Table =
        {
            new ReadabilityColors(Hex("E5261F"), Hex("2B0507"), Hex("FFE3C4")), // HostileDanger
            new ReadabilityColors(Hex("FF7A1A"), Hex("3A1203"), Hex("FFF0C9")), // HostileWarning
            new ReadabilityColors(Hex("FF5A1F"), Hex("3A0A05"), Hex("FFE9C8")), // HostileProjectile
            new ReadabilityColors(Hex("8FD3FF"), Hex("0E2A5C"), Hex("FFFFFF")), // FriendlyAttack
            new ReadabilityColors(Hex("3FA9FF"), Hex("0B2350"), Hex("FFFFFF")), // FriendlyProjectile
            new ReadabilityColors(Hex("FFD23F"), Hex("4A3205"), Hex("FFF8DC")), // Pickup
            new ReadabilityColors(Hex("C77DFF"), Hex("2A0A3A"), Hex("F7E9FF")), // EliteMarker
            new ReadabilityColors(Hex("FF3FA4"), Hex("3A0620"), Hex("FFE6F2")), // BossMarker
            new ReadabilityColors(Hex("33E0C8"), Hex("053A32"), Hex("E8FFF9")), // ExitMarker
        };

        // 色觉替代 3 套(WP-21):每个角色的替换颜色。形状语言不变,只换颜色。
        private static readonly ReadabilityColors[] ProtanopiaTable =
        {
            new ReadabilityColors(Hex("FFE100"), Hex("332C00"), Hex("FFF9CC")), // HostileDanger
            new ReadabilityColors(Hex("FFB000"), Hex("332000"), Hex("FFF1CC")), // HostileWarning
            new ReadabilityColors(Hex("FF7F00"), Hex("331800"), Hex("FFE8CC")), // HostileProjectile
            new ReadabilityColors(Hex("4FC3F7"), Hex("0A2A3C"), Hex("FFFFFF")), // FriendlyAttack
            new ReadabilityColors(Hex("1E88E5"), Hex("071F36"), Hex("FFFFFF")), // FriendlyProjectile
            new ReadabilityColors(Hex("F06292"), Hex("3A0E1E"), Hex("FFE6EE")), // Pickup
            new ReadabilityColors(Hex("B388FF"), Hex("1F1240"), Hex("F0E8FF")), // EliteMarker
            new ReadabilityColors(Hex("D500F9"), Hex("32003A"), Hex("FFE6FF")), // BossMarker
            new ReadabilityColors(Hex("00C8D7"), Hex("063A3E"), Hex("E6FCFF")), // ExitMarker
        };

        private static readonly ReadabilityColors[] DeuteranopiaTable =
        {
            new ReadabilityColors(Hex("FFD000"), Hex("332800"), Hex("FFF8D0")), // HostileDanger
            new ReadabilityColors(Hex("FFA000"), Hex("332000"), Hex("FFF0CC")), // HostileWarning
            new ReadabilityColors(Hex("E85D04"), Hex("331400"), Hex("FFE8CC")), // HostileProjectile
            new ReadabilityColors(Hex("00A6FF"), Hex("062A40"), Hex("FFFFFF")), // FriendlyAttack
            new ReadabilityColors(Hex("0077CC"), Hex("031F33"), Hex("FFFFFF")), // FriendlyProjectile
            new ReadabilityColors(Hex("E85D9E"), Hex("3A0E22"), Hex("FFE6F0")), // Pickup
            new ReadabilityColors(Hex("8E7CFF"), Hex("1E1840"), Hex("F0ECFF")), // EliteMarker
            new ReadabilityColors(Hex("FF3D7F"), Hex("3A0A1C"), Hex("FFE6EF")), // BossMarker
            new ReadabilityColors(Hex("24D6B0"), Hex("06382D"), Hex("E6FFF8")), // ExitMarker
        };

        private static readonly ReadabilityColors[] TritanopiaTable =
        {
            new ReadabilityColors(Hex("E3242B"), Hex("3A0507"), Hex("FFE3E3")), // HostileDanger
            new ReadabilityColors(Hex("FF6B35"), Hex("3A1405"), Hex("FFE9DC")), // HostileWarning
            new ReadabilityColors(Hex("C0392B"), Hex("3A0A07"), Hex("FFE4E0")), // HostileProjectile
            new ReadabilityColors(Hex("00C2A8"), Hex("063A32"), Hex("E6FFF8")), // FriendlyAttack
            new ReadabilityColors(Hex("00A796"), Hex("062F29"), Hex("E6FFF8")), // FriendlyProjectile
            new ReadabilityColors(Hex("F6A6FF"), Hex("3A1A3E"), Hex("FFE6FF")), // Pickup
            new ReadabilityColors(Hex("FF8C42"), Hex("3A1C00"), Hex("FFE9D6")), // EliteMarker
            new ReadabilityColors(Hex("FF4D6A"), Hex("3A0812"), Hex("FFE6EA")), // BossMarker
            new ReadabilityColors(Hex("00E5FF"), Hex("06353A"), Hex("E6FCFF")), // ExitMarker
        };

        public static IReadOnlyList<ReadabilityRole> Roles => AllRoles;

        /// <summary>当前生效的色觉辅助方案;默认关闭(默认配色)。</summary>
        public static ColorVisionMode ActiveMode { get; private set; } = ColorVisionMode.Off;

        /// <summary>默认配色(色觉辅助关闭时)的角色颜色。</summary>
        public static ReadabilityColors Get(ReadabilityRole role) => Table[(int)role];

        /// <summary>指定色觉方案下的角色颜色(色觉对照与测试用)。</summary>
        public static ReadabilityColors Get(ReadabilityRole role, ColorVisionMode mode) => TableFor(mode)[(int)role];

        /// <summary>当前生效色觉方案下这个角色的颜色:运行期直接取色的地方用这个。</summary>
        public static ReadabilityColors GetActive(ReadabilityRole role) => TableFor(ActiveMode)[(int)role];

        public static ReadabilityColors[] TableFor(ColorVisionMode mode)
        {
            switch (mode)
            {
                case ColorVisionMode.Protanopia: return ProtanopiaTable;
                case ColorVisionMode.Deuteranopia: return DeuteranopiaTable;
                case ColorVisionMode.Tritanopia: return TritanopiaTable;
                default: return Table;
            }
        }

        /// <summary>设置色觉辅助方案并立刻把新色表写进着色器全局数组。</summary>
        public static void SetColorVision(ColorVisionMode mode)
        {
            ActiveMode = Enum.IsDefined(typeof(ColorVisionMode), mode) ? mode : ColorVisionMode.Off;
            ApplyGlobals();
        }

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
            var table = TableFor(ActiveMode);
            for (var i = 0; i < table.Length; i++)
            {
                fill[i] = ToShaderSpace(table[i].Fill);
                edge[i] = ToShaderSpace(table[i].Edge);
                core[i] = ToShaderSpace(table[i].Core);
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
