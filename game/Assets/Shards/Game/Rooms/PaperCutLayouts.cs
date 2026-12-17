using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>剪纸世界的一块纸面区域:Layer 是层号(0 为最底层),Min/Max 是区域在房间本地 XZ 平面上的角点。</summary>
    public readonly struct PaperCutRegion
    {
        public PaperCutRegion(int layer, Vector2 min, Vector2 max)
        {
            Layer = layer;
            Min = min;
            Max = max;
        }

        public int Layer { get; }

        public Vector2 Min { get; }

        public Vector2 Max { get; }

        public bool Contains(Vector2 local)
        {
            return local.x >= Min.x && local.x <= Max.x && local.y >= Min.y && local.y <= Max.y;
        }
    }

    /// <summary>折线上的一处镂空纸门(层间通道):Position 是通道中心,Yaw 是穿越方向(0 朝 +Z,90 朝 +X),Width 是通道宽。</summary>
    public readonly struct PaperCutPassage
    {
        public PaperCutPassage(float x, float z, float yaw, float width)
        {
            Position = new Vector2(x, z);
            Yaw = yaw;
            Width = width;
        }

        public Vector2 Position { get; }

        public float Yaw { get; }

        public float Width { get; }
    }

    /// <summary>一个剪纸房间模板的层划分:区域按从低到高的层排列,查找时后写的(高层)优先。</summary>
    public sealed class PaperCutLayerPlan
    {
        public PaperCutLayerPlan(IReadOnlyList<PaperCutRegion> regions, IReadOnlyList<PaperCutPassage> passages)
        {
            Regions = regions;
            Passages = passages;
        }

        public IReadOnlyList<PaperCutRegion> Regions { get; }

        public IReadOnlyList<PaperCutPassage> Passages { get; }

        /// <summary>房间本地坐标里的层号;不在任何区域里时是最底层。</summary>
        public int LayerAtLocal(Vector2 local)
        {
            for (var i = Regions.Count - 1; i >= 0; i--)
            {
                if (Regions[i].Contains(local))
                {
                    return Regions[i].Layer;
                }
            }

            return 0;
        }

        /// <summary>世界坐标里的层号。</summary>
        public int LayerAt(Vector3 world, Vector3 origin)
        {
            return LayerAtLocal(new Vector2(world.x - origin.x, world.z - origin.z));
        }
    }

    /// <summary>
    /// 剪纸世界的层划分数据(shard-worlds"剪纸世界":房间分为前、中、后数层)。
    /// 布局 JSON 的 props 只认田园的旗帜与草丛,所以层区域放在代码里按模板 id 登记;
    /// 区域必须和房间 JSON 里的折线墙、纸门缺口对齐(墙即折线,缺口即纸门)。
    /// </summary>
    public static class PaperCutLayouts
    {
        /// <summary>每层的纸色(从低到高):松花黄、豆青、藕荷。避开敌方的红橙与己方的白蓝,保证预警色可辨。</summary>
        public static readonly Color[] LayerColors =
        {
            new Color32(247, 234, 202, 255),
            new Color32(214, 232, 205, 255),
            new Color32(240, 219, 232, 255),
        };

        /// <summary>每层的浮标色:深墨色剪纸,与浅色纸面形成高对比,压在单位头顶 indicate 当前层。</summary>
        public static readonly Color[] LayerTagColors =
        {
            new Color32(110, 64, 10, 255),
            new Color32(18, 74, 44, 255),
            new Color32(86, 16, 62, 255),
        };

        private static readonly Dictionary<string, PaperCutLayerPlan> Plans = new Dictionary<string, PaperCutLayerPlan>(System.StringComparer.Ordinal)
        {
            // 三层折纸屏(越肩):南黄、中绿、北紫三条横纸,折线在 z=-4 与 z=5。
            ["papercut.ots.combat.foldgate"] = new PaperCutLayerPlan(
                new[]
                {
                    Region(0, -18f, -15f, 18f, -4f),
                    Region(1, -18f, -4f, 18f, 5f),
                    Region(2, -18f, 5f, 18f, 15f),
                },
                new[]
                {
                    new PaperCutPassage(-8f, -4f, 0f, 2.6f),
                    new PaperCutPassage(8f, -4f, 0f, 2.6f),
                    new PaperCutPassage(-2f, 5f, 0f, 2.6f),
                    new PaperCutPassage(12f, 5f, 0f, 2.6f),
                }),

            // 纸鸢泽(越肩):底层大纸面,东北与西南各一块 island 纸,折线墙留纸门。
            ["papercut.ots.combat.kitemarsh"] = new PaperCutLayerPlan(
                new[]
                {
                    Region(0, -19f, -16f, 19f, 16f),
                    Region(1, 4f, 3f, 19f, 16f),
                    Region(2, -19f, -16f, -6f, -5f),
                },
                new[]
                {
                    new PaperCutPassage(10.3f, 3f, 0f, 2.6f),
                    new PaperCutPassage(4f, 9.3f, 90f, 2.6f),
                    new PaperCutPassage(-11.7f, -5f, 0f, 2.6f),
                    new PaperCutPassage(-6f, -8.7f, 90f, 2.6f),
                }),

            // 三道剪刀裁(2D 俯视):西中东三条竖纸,折线在 x=-6 与 x=6,纸门上下错开。
            ["papercut.td2d.combat.scissors"] = new PaperCutLayerPlan(
                new[]
                {
                    Region(0, -16f, -10f, -6f, 10f),
                    Region(1, -6f, -10f, 6f, 10f),
                    Region(2, 6f, -10f, 16f, 10f),
                },
                new[]
                {
                    new PaperCutPassage(-6f, -6.2f, 90f, 2.6f),
                    new PaperCutPassage(-6f, 4.8f, 90f, 2.6f),
                    new PaperCutPassage(6f, -5.2f, 90f, 2.6f),
                    new PaperCutPassage(6f, 5.8f, 90f, 2.6f),
                }),

            // 纸鸢畑(2D 俯视):南场大纸,北场被纸门走廊分成西北、东北两张纸。
            ["papercut.td2d.combat.kitefield"] = new PaperCutLayerPlan(
                new[]
                {
                    Region(0, -21f, -14f, 21f, 14f),
                    Region(1, -21f, 2f, -2f, 14f),
                    Region(2, 2f, 2f, 21f, 14f),
                },
                new[]
                {
                    new PaperCutPassage(-11.7f, 2f, 0f, 2.6f),
                    new PaperCutPassage(11.7f, 2f, 0f, 2.6f),
                    new PaperCutPassage(-2f, 7.3f, 90f, 2.6f),
                    new PaperCutPassage(2f, 5.3f, 90f, 2.6f),
                }),
        };

        /// <summary>没有登记层划分的模板退化为单层:分层规则不拦截,场景照常摆放。</summary>
        private static readonly PaperCutLayerPlan SingleLayer = new PaperCutLayerPlan(
            new[] { Region(0, -60f, -60f, 60f, 60f) },
            new PaperCutPassage[0]);

        public static PaperCutLayerPlan For(string templateId)
        {
            return templateId != null && Plans.TryGetValue(templateId, out var plan) ? plan : SingleLayer;
        }

        /// <summary>
        /// 按房间水平比例换算层划分：区域角点与纸门位置/通道宽度全部 ×roomScale，
        /// 使分层判定与纸门布景在放大后的房间仍和折线墙缺口对齐。roomScale 为 1 时返回登记的原计划。
        /// </summary>
        public static PaperCutLayerPlan For(string templateId, float roomScale)
        {
            var factor = roomScale > 0f ? roomScale : 1f;
            if (Mathf.Approximately(factor, 1f))
            {
                return For(templateId);
            }

            var source = templateId != null && Plans.TryGetValue(templateId, out var plan) ? plan : SingleLayer;
            var regions = new PaperCutRegion[source.Regions.Count];
            for (var i = 0; i < regions.Length; i++)
            {
                var region = source.Regions[i];
                regions[i] = new PaperCutRegion(region.Layer, region.Min * factor, region.Max * factor);
            }

            var passages = new PaperCutPassage[source.Passages.Count];
            for (var i = 0; i < passages.Length; i++)
            {
                var passage = source.Passages[i];
                passages[i] = new PaperCutPassage(passage.Position.x * factor, passage.Position.y * factor,
                    passage.Yaw, passage.Width * factor);
            }

            return new PaperCutLayerPlan(regions, passages);
        }

        public static bool IsKnown(string templateId)
        {
            return templateId != null && Plans.ContainsKey(templateId);
        }

        /// <summary>字符串的稳定 64 位哈希(FNV-1a):装饰随机数用它做种子,不消费对局随机流。</summary>
        public static ulong SeedOf(string text)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                if (text == null)
                {
                    return hash;
                }

                for (var i = 0; i < text.Length; i++)
                {
                    hash ^= text[i];
                    hash *= 1099511628211UL;
                }

                return hash;
            }
        }

        private static PaperCutRegion Region(int layer, float minX, float minZ, float maxX, float maxZ)
        {
            return new PaperCutRegion(layer, new Vector2(minX, minZ), new Vector2(maxX, maxZ));
        }
    }
}
