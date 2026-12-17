using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 水彩世界的风格档案:透明水色晕染、湿边积色、纸纹与留白。
    /// 场景槽全部用工程自带的世界空间水彩着色器(Shards/Watercolor):纹理按世界空间三向投影取样,
    /// 不随房间尺寸拉伸,所以面积 ×25 放大后地面湿边与纸纹的密度不变、不会变粗变糊。
    /// 与田园档案分开一份,调色与留白只改这里,不碰共享的着色器与数值。
    /// </summary>
    public static class WatercolorStyles
    {
        public const string WatercolorId = "watercolor";

        // 纸色:比田园更白更冷,留白更明显。
        private static readonly Color Paper = Rgb(250, 248, 242);

        // 湿边与阴影:水彩叠色处的冷蓝紫,不是棕灰。
        private static readonly Color WetShadow = Rgb(128, 148, 198);
        private static readonly Color SceneryShadow = Rgb(126, 152, 200);
        private static readonly Color CelShadow = Rgb(150, 154, 210);
        private static readonly Color OutlineInk = Rgb(54, 68, 92);

        private static WorldStyleProfile _profile;

        /// <summary>共享的一份档案(纯数据,材质由 WorldStyleService 按档案缓存)。</summary>
        public static WorldStyleProfile Profile => _profile ??= Create();

        public static WorldStyleProfile Create()
        {
            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                // 角色与敌人:细墨线 + 水色阴影,和场景的透明水色区分开可读性仍在。
                [StyleSlot.CharacterBody] = new CelRecipe
                {
                    BaseColor = Color.white,
                    ShadowTint = CelShadow,
                    OutlineColor = OutlineInk,
                    ToneSteps = 3,
                },
                [StyleSlot.Weapon] = new CelRecipe
                {
                    BaseColor = Rgb(214, 220, 230),
                    ShadowTint = CelShadow,
                    OutlineColor = OutlineInk,
                    ToneSteps = 2,
                },
                [StyleSlot.EnemyBody] = new CelRecipe
                {
                    BaseColor = Rgb(78, 70, 96),
                    ShadowTint = Rgb(146, 140, 208),
                    OutlineColor = Rgb(40, 36, 52),
                    ToneSteps = 3,
                    OutlineWidth = 2.6f,
                    OutlineMaxWorld = 0.05f,
                },
                [StyleSlot.EnemyAccent] = new CelRecipe
                {
                    BaseColor = Rgb(236, 128, 118),
                    Emission = Rgb(96, 48, 44),
                    ShadowTint = Color.white,
                    ToneSteps = 2,
                    OutlineWidth = 0f,
                    ReceiveShadows = false,
                },
                [StyleSlot.EliteMarker] = new CelRecipe
                {
                    BaseColor = Rgb(198, 98, 176),
                    Emission = Rgb(64, 24, 56),
                    ShadowTint = Rgb(190, 156, 226),
                    OutlineColor = Rgb(52, 22, 56),
                    ToneSteps = 2,
                    ReceiveShadows = false,
                },
                [StyleSlot.BossBody] = new CelRecipe
                {
                    BaseColor = Rgb(96, 86, 104),
                    ShadowTint = CelShadow,
                    OutlineColor = Rgb(40, 36, 52),
                    ToneSteps = 3,
                    OutlineWidth = 3f,
                    OutlineMaxWorld = 0.07f,
                },

                // 场景:透明水色。湿边(EdgeDarken/RimDarken)与留白(PaperShow)都比田园更重。
                [StyleSlot.Ground] = new WatercolorRecipe
                {
                    BaseColor = Rgb(178, 206, 190),
                    WashColor = Rgb(140, 180, 178),
                    ColorVariation = 0.95f,
                    WashScale = 14f,
                    WashStrength = 0.2f,
                    ShadowTint = SceneryShadow,
                    ShadowWobble = 0.1f,
                    EdgeDarken = 0.28f,
                    BloomStrength = 0.1f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                    PaperShow = 0.3f,
                    PaperGrain = 0.16f,
                    PatchColor = Rgb(216, 228, 218),
                    PatchCoverage = 0.18f,
                    FleckColorA = Rgb(252, 250, 244),
                    FleckColorB = Rgb(240, 190, 178),
                    FleckColorC = Rgb(168, 196, 226),
                    FleckDensity = 0.18f,
                    FleckSize = 0.08f,
                },
                [StyleSlot.Wall] = new WatercolorRecipe
                {
                    BaseColor = Rgb(214, 210, 200),
                    WashColor = Rgb(152, 176, 200),
                    ColorVariation = 0.85f,
                    WashScale = 5f,
                    WashStrength = 0.22f,
                    TopColor = Rgb(234, 236, 230),
                    TopBlend = 0.32f,
                    ShadowTint = SceneryShadow,
                    EdgeDarken = 0.3f,
                    BloomStrength = 0.22f,
                    RimDarken = 0.24f,
                    PaperColor = Paper,
                    PaperShow = 0.22f,
                    PatchColor = Rgb(172, 202, 184),
                    PatchCoverage = 0.14f,
                },
                [StyleSlot.Platform] = new WatercolorRecipe
                {
                    BaseColor = Rgb(196, 208, 202),
                    WashColor = Rgb(162, 186, 192),
                    ColorVariation = 0.8f,
                    WashScale = 5.5f,
                    WashStrength = 0.2f,
                    TopColor = Rgb(228, 236, 230),
                    TopBlend = 0.3f,
                    ShadowTint = SceneryShadow,
                    EdgeDarken = 0.26f,
                    BloomStrength = 0.18f,
                    RimDarken = 0.2f,
                    PaperColor = Paper,
                    PaperShow = 0.18f,
                    PatchColor = Rgb(168, 198, 178),
                    PatchCoverage = 0.14f,
                },
                [StyleSlot.Prop] = new WatercolorRecipe
                {
                    BaseColor = Rgb(226, 190, 172),
                    WashColor = Rgb(200, 152, 152),
                    ColorVariation = 0.8f,
                    WashScale = 3f,
                    WashStrength = 0.18f,
                    ShadowTint = SceneryShadow,
                    EdgeDarken = 0.24f,
                    RimDarken = 0.2f,
                    PaperColor = Paper,
                    PaperShow = 0.2f,
                },
                [StyleSlot.Rock] = new WatercolorRecipe
                {
                    BaseColor = Rgb(186, 196, 204),
                    WashColor = Rgb(144, 164, 186),
                    ColorVariation = 0.95f,
                    WashScale = 3.4f,
                    WashStrength = 0.24f,
                    TopColor = Rgb(226, 232, 234),
                    TopBlend = 0.34f,
                    ShadowTint = SceneryShadow,
                    ShadeSoftness = 0.16f,
                    EdgeDarken = 0.3f,
                    BloomStrength = 0.24f,
                    RimDarken = 0.3f,
                    PaperColor = Paper,
                    PaperShow = 0.2f,
                },
                [StyleSlot.Wood] = new WatercolorRecipe
                {
                    BaseColor = Rgb(192, 162, 130),
                    WashColor = Rgb(162, 132, 112),
                    ColorVariation = 0.6f,
                    WashScale = 5f,
                    WashStrength = 0.14f,
                    ShadowTint = Rgb(146, 158, 208),
                    ShadeSoftness = 0.16f,
                    EdgeWobble = 0.08f,
                    ShadowWobble = 0.04f,
                    BloomStrength = 0.08f,
                    RimDarken = 0.28f,
                    PaperColor = Paper,
                    PaperShow = 0.18f,
                },
                [StyleSlot.Foliage] = new WatercolorRecipe
                {
                    BaseColor = Rgb(128, 180, 142),
                    WashColor = Rgb(88, 158, 152),
                    ColorVariation = 0.75f,
                    WashScale = 6f,
                    WashStrength = 0.14f,
                    TopColor = Rgb(190, 218, 176),
                    TopBlend = 0.4f,
                    ShadowTint = Rgb(118, 152, 200),
                    ShadeSoftness = 0.1f,
                    EdgeWobble = 0.32f,
                    ShadowWobble = 0.05f,
                    EdgeDarken = 0.3f,
                    BloomStrength = 0.1f,
                    RimDarken = 0.3f,
                    PaperColor = Paper,
                    PaperShow = 0.16f,
                },
                [StyleSlot.Grass] = new WatercolorRecipe
                {
                    BaseColor = Rgb(132, 186, 148),
                    WashColor = Rgb(168, 204, 170),
                    WashScale = 2f,
                    TopColor = Rgb(198, 224, 190),
                    TopBlend = 0.6f,
                    ShadowTint = SceneryShadow,
                    BloomStrength = 0.08f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                    PaperShow = 0.14f,
                },
                [StyleSlot.Cloth] = new WatercolorRecipe
                {
                    BaseColor = Rgb(224, 150, 144),
                    WashColor = Rgb(198, 124, 134),
                    WashScale = 1.6f,
                    ShadowTint = SceneryShadow,
                    EdgeDarken = 0.24f,
                    PaperColor = Paper,
                    PaperShow = 0.2f,
                },
                [StyleSlot.Distant] = new WatercolorRecipe
                {
                    BaseColor = Rgb(150, 180, 192),
                    WashColor = Rgb(118, 156, 182),
                    ColorVariation = 0.95f,
                    WashScale = 90f,
                    WashStrength = 0.16f,
                    ShadowTint = SceneryShadow,
                    ShadeSoftness = 0.3f,
                    BloomStrength = 0.1f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                    PaperShow = 0.24f,
                },
            };

            // 雨后的淡色天空:低饱和的天青到纸白,云影偏藕灰,远处洗成纸色。
            var environment = new WorldStyleEnvironment
            {
                SkyZenith = Rgb(164, 194, 224),
                SkyHorizon = Rgb(232, 238, 236),
                SkyBelowHorizon = Rgb(196, 212, 200),
                CloudColor = Rgb(252, 250, 244),
                CloudShade = Rgb(198, 210, 228),
                CloudCoverage = 0.62f,
                CloudScale = 1.2f,
                BackgroundColor = Rgb(206, 222, 210),
                AmbientSky = Rgb(170, 190, 220),
                AmbientEquator = Rgb(170, 176, 172),
                AmbientGround = Rgb(126, 140, 120),
                SunColor = Rgb(255, 250, 240),
                SunIntensity = 1.02f,
                SunEuler = new Vector3(52f, -34f, 0f),
                DistanceWashColor = Rgb(206, 222, 232),
                DistanceWashAmount = 0.86f,
                DistanceWashStart = 40f,
                DistanceWashEnd = 340f,
            };

            return new WorldStyleProfile(WatercolorId, slots, environment);
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
