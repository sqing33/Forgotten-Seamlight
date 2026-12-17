using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的调色板与材质工厂(W06 粗线半调)。
    /// 材质都来自本世界专属的 <see cref="Halftone"/> 着色器(Resources/ComicShaders),
    /// 不改动共享渲染资源;每个材质归创建方所有,销毁由持有者负责。
    /// </summary>
    public static class ComicStyles
    {
        // 印刷色:新闻纸白、墨黑、红、黄、蓝、青,阴影是偏紫的灰。
        public static readonly Color Paper = Rgb(246, 240, 224);
        public static readonly Color Ink = Rgb(20, 20, 26);
        public static readonly Color Red = Rgb(214, 52, 40);
        public static readonly Color Yellow = Rgb(250, 202, 52);
        public static readonly Color Blue = Rgb(38, 74, 168);
        public static readonly Color Cyan = Rgb(88, 190, 214);
        public static readonly Color Shadow = Rgb(128, 122, 148);

        // 拟声字的用色:高饱和、互相区分,保证在亮暗背景上都跳得出来。
        // 首字恒为索引 0:把场景里不存在的绿/橙放最前,像素断言不会与黄画格板、平台亮部撞色。
        public static readonly Color[] LetterPalette =
        {
            Rgb(120, 220, 90), Rgb(255, 150, 40), Yellow, Red, Cyan, Rgb(240, 120, 190),
        };

        private static Shader _halftone;
        private static Shader _inkFlat;

        /// <summary>平涂墨色着色器:字/描边/画格板用,双面、不打光;取不到时退回半调。</summary>
        public static Shader InkFlat
        {
            get
            {
                if (_inkFlat == null)
                {
                    _inkFlat = Resources.Load<Shader>("ComicShaders/InkFlat") ?? Halftone;
                }

                return _inkFlat;
            }
        }
        private static readonly Dictionary<Color, Material> _flatCache = new Dictionary<Color, Material>();

        /// <summary>半调着色器;从本世界的 Resources 目录取,找不到就报错(构建一定带得上)。</summary>
        public static Shader Halftone
        {
            get
            {
                if (_halftone == null)
                {
                    _halftone = Resources.Load<Shader>("ComicShaders/Halftone");
                    if (_halftone == null || _halftone.name != "Shards/Comic/Halftone")
                    {
                        throw new InvalidOperationException("找不到美漫半调着色器 Resources/ComicShaders/Halftone(应为 Shards/Comic/Halftone)。");
                    }
                }

                return _halftone;
            }
        }

        /// <summary>场景材质:两阶色 + 暗部网点。dotStrength 为 0 时是干净平涂。</summary>
        public static Material CreateScene(string name, Color lit, Color shade, float dotStrength, float dotScale = 0.55f, float topLift = 0.22f)
        {
            var material = new Material(Halftone) { name = name };
            material.SetColor("_BaseColor", lit);
            material.SetColor("_ShadowColor", shade);
            material.SetColor("_DotColor", Ink);
            material.SetFloat("_DotStrength", dotStrength);
            material.SetFloat("_DotScale", dotScale);
            material.SetFloat("_TopLift", topLift);
            material.SetFloat("_PaperGrain", 0.07f);
            material.SetFloat("_Flat", 0f);
            return material;
        }

        /// <summary>拟声字与描边的平涂材质:不打光、不铺网点,颜色即所见。按颜色缓存共享。</summary>
        public static Material Flat(string name, Color color)
        {
            var material = new Material(InkFlat) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Flat", 1f);
            material.SetFloat("_DotStrength", 0f);
            // 平涂字与画格板不参与远景洗色:否则远处的画格被洗成同一片灰紫,版式读不出。
            material.SetFloat("_DistanceWash", 0f);
            material.SetFloat("_PaperGrain", 0f);
            material.SetFloat("_TopLift", 0f);
            return material;
        }

        private static Color Rgb(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);
    }
}
