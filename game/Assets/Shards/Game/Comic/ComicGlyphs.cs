using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 拟声字词库与文字网格工厂。词全部是英文拟声字(美漫画面的招牌),
    /// 配高饱和色;字体用系统黑体系动态字体,拿不到时调用方退回方块字。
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
        public static readonly string[] FlyWords = { "ZOK!", "SHEW!", "KRAK!", "WHOosh!".ToUpperInvariant() };

        private static Font _font;
        private static bool _fontTried;

        /// <summary>动态系统字体;拿不到时返回 null,调用方用方块字退回。</summary>
        public static Font Font
        {
            get
            {
                if (!_fontTried)
                {
                    _fontTried = true;
                    try
                    {
                        _font = Font.CreateDynamicFontFromOSFont(new[] { "Arial Black", "Impact", "Arial" }, 64);
                    }
                    catch (System.Exception)
                    {
                        _font = null;
                    }
                }

                return _font;
            }
        }

        /// <summary>按词与字号估一个宽度(米),用于碰撞盒与排布;宁大勿小。</summary>
        public static float WidthOf(string word, float characterSize) => word.Length * 0.66f * characterSize;

        /// <summary>建一个文字网格。material 决定颜色;调用方负责销毁。</summary>
        public static TextMesh CreateWord(string name, string word, Material material, float characterSize, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var font = Font;
            if (font != null)
            {
                var text = go.AddComponent<TextMesh>();
                text.text = word;
                text.font = font;
                text.characterSize = characterSize;
                text.alignment = TextAlignment.Center;
                text.anchor = TextAnchor.MiddleCenter;
                text.color = Color.white;
                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer == null)
                {
                    renderer = go.AddComponent<MeshRenderer>();
                }

                renderer.sharedMaterial = material;
                return text;
            }

            // 退回:一块厚板当"字",颜色仍在,辨识度靠形状与配色。
            var width = WidthOf(word, characterSize);
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.transform.SetParent(go.transform, false);
            slab.transform.localPosition = Vector3.zero;
            slab.transform.localScale = new Vector3(width, characterSize * 1.35f, 0.22f);
            slab.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(slab.GetComponent<Collider>());
            return null;
        }
    }
}
