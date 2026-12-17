using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 拟声字词库与笔画字工厂。词全部是英文拟声字(美漫画面的招牌),配高饱和色。
    /// 字形用内置笔画表画成粗线色块,不依赖系统动态字体——批处理模式下字体图集可能为空,
    /// TextMesh 会整词糊成色块;笔画字在批处理与真机上都读得出词形。
    /// </summary>
    public static class ComicGlyphs
    {
        /// <summary>命中时飘的小字。</summary>
        public static readonly string[] HitWords =
        {
            "POW!", "BAM!", "WHAM!", "ZOK!", "CRACK!", "KRAK!", "BOOM!", "DOBON!", "ZAP!", "THWK!", "KIAH!",
        };

        /// <summary>实字落地(暴击/重击造字)时用的更重的词。</summary>
        public static readonly string[] ForgeWords =
        {
            "DOZ!", "GAK!", "ZOK!", "BAMF!", "KRAKOOM!", "THOOM!",
        };

        /// <summary>实字被击飞时的词。</summary>
        public static readonly string[] FlyWords = { "ZOK!", "SHEW!", "KRAK!", "WHOOSH!" };

        private const float GlyphWidth = 0.45f;
        private const float GlyphGap = 0.16f;
        private const float StrokeThickness = 0.16f;
        private const float StrokeDepth = 0.16f;

        /// <summary>笔画表:01 单位框内的线段(起点x,起点y,终点x,终点y),大写与感叹号。</summary>
        private static readonly Dictionary<char, float[][]> Strokes = new Dictionary<char, float[][]>
        {
            ['A'] = new[] { new[] {0f, 0f, 0.31f, 1f}, new[] {0.31f, 1f, 0.62f, 0f}, new[] {0.14f, 0.42f, 0.48f, 0.42f} },
            ['B'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0.45f, 1f, 0.45f, 0.55f}, new[] {0f, 0.55f, 0.45f, 0.55f}, new[] {0.45f, 0.55f, 0.45f, 0f}, new[] {0f, 0f, 0.45f, 0f} },
            ['C'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 0f, 0.45f, 0f} },
            ['D'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0.45f, 1f, 0.45f, 0f}, new[] {0f, 0f, 0.45f, 0f} },
            ['E'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 0.5f, 0.4f, 0.5f}, new[] {0f, 0f, 0.45f, 0f} },
            ['G'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 0f, 0.45f, 0f}, new[] {0.45f, 0f, 0.45f, 0.5f}, new[] {0.25f, 0.5f, 0.45f, 0.5f} },
            ['H'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0.45f, 0f, 0.45f, 1f}, new[] {0f, 0.5f, 0.45f, 0.5f} },
            ['I'] = new[] { new[] {0.22f, 0f, 0.22f, 1f}, new[] {0.05f, 1f, 0.4f, 1f}, new[] {0.05f, 0f, 0.4f, 0f} },
            ['K'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 0.45f, 0.45f, 1f}, new[] {0.14f, 0.58f, 0.45f, 0f} },
            ['M'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0.45f, 0f, 0.45f, 1f}, new[] {0f, 1f, 0.22f, 0.45f}, new[] {0.22f, 0.45f, 0.45f, 1f} },
            ['N'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0.45f, 0f, 0.45f, 1f}, new[] {0f, 1f, 0.45f, 0f} },
            ['O'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0.45f, 0f, 0.45f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 0f, 0.45f, 0f} },
            ['P'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0.45f, 1f, 0.45f, 0.5f}, new[] {0f, 0.5f, 0.45f, 0.5f} },
            ['R'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0.45f, 1f, 0.45f, 0.5f}, new[] {0f, 0.5f, 0.45f, 0.5f}, new[] {0.2f, 0.5f, 0.45f, 0f} },
            ['S'] = new[] { new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 1f, 0f, 0.55f}, new[] {0f, 0.5f, 0.45f, 0.5f}, new[] {0.45f, 0.45f, 0.45f, 0f}, new[] {0f, 0f, 0.45f, 0f} },
            ['T'] = new[] { new[] {0f, 1f, 0.45f, 1f}, new[] {0.22f, 0f, 0.22f, 1f} },
            ['W'] = new[] { new[] {0f, 1f, 0.12f, 0f}, new[] {0.12f, 0f, 0.22f, 0.5f}, new[] {0.22f, 0.5f, 0.33f, 0f}, new[] {0.33f, 0f, 0.45f, 1f} },
            ['F'] = new[] { new[] {0f, 0f, 0f, 1f}, new[] {0f, 1f, 0.45f, 1f}, new[] {0f, 0.5f, 0.4f, 0.5f} },
            ['Z'] = new[] { new[] {0f, 1f, 0.45f, 1f}, new[] {0.45f, 1f, 0f, 0f}, new[] {0f, 0f, 0.45f, 0f} },
            ['!'] = new[] { new[] {0.22f, 0.3f, 0.22f, 1f}, new[] {0.22f, 0f, 0.22f, 0.12f} },
        };

        /// <summary>该字符有没有笔画:词库完整性用例靠它断言整词不丢字。</summary>
        public static bool HasStroke(char ch) => ch == ' ' || Strokes.ContainsKey(ch);

        /// <summary>按词与字号估一个宽度(米),用于碰撞盒与排布;宁大勿小。</summary>
        public static float WidthOf(string word, float characterSize) => word.Length * (GlyphWidth + GlyphGap) * characterSize;

        /// <summary>建一个笔画字词根:子物体是每段笔画的色块,材质决定颜色。</summary>
        public static GameObject CreateWord(string name, string word, Material material, float characterSize, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var step = (GlyphWidth + GlyphGap) * characterSize;
            var cursor = -word.Length * step * 0.5f;
            foreach (var ch in word)
            {
                if (ch != ' ' && Strokes.TryGetValue(ch, out var segments))
                {
                    foreach (var seg in segments)
                    {
                        var x0 = cursor + seg[0] * characterSize;
                        var y0 = seg[1] * characterSize;
                        var x1 = cursor + seg[2] * characterSize;
                        var y1 = seg[3] * characterSize;
                        var dx = x1 - x0;
                        var dy = y1 - y0;
                        var stroke = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        stroke.transform.SetParent(go.transform, false);
                        stroke.transform.localPosition = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f);
                        stroke.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                        stroke.transform.localScale = new Vector3(
                            Mathf.Sqrt(dx * dx + dy * dy) + StrokeThickness * characterSize,
                            StrokeThickness * characterSize,
                            StrokeDepth * characterSize);
                        stroke.GetComponent<MeshRenderer>().sharedMaterial = material;
                        // 笔画块只要渲染不要碰撞:延迟销毁会让同帧的字心落在自家色块里,飞行拦停误判。
                        Object.DestroyImmediate(stroke.GetComponent<Collider>());
                    }
                }

                cursor += step;
            }

            return go;
        }
    }
}
