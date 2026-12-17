using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 彩色玻璃世界(W05 铅条透光)的风格档案:深夜 cathedral 的暗石与强明暗对照。
    /// 角色与敌人保持赛璐璐但阴影偏深靛、描边偏铅黑;场景是暗色水彩石面;
    /// 天空是暮色靛紫,主光是低强度的暖橙(斜照的晚霞),让彩窗光路成为画面里最亮的东西。
    /// 放在本世界专属目录里,不改共享的 WorldStyles。
    /// </summary>
    public static class StainedGlassStyle
    {
        public const string Id = "stainedglass";

        private static readonly Color LeadInk = Rgb(24, 20, 30);
        private static readonly Color IndigoShadow = Rgb(74, 62, 128);
        private static readonly Color StoneShadow = Rgb(46, 44, 76);

        public static WorldStyleProfile CreateStainedGlass()
        {
            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                // 角色与敌人:赛璐璐,阴影偏靛,描边偏铅黑。
                [StyleSlot.CharacterBody] = new CelRecipe
                {
                    BaseColor = Color.white,
                    ShadowTint = IndigoShadow,
                    OutlineColor = LeadInk,
                    ToneSteps = 3,
                },
                [StyleSlot.Weapon] = new CelRecipe
                {
                    BaseColor = Rgb(196, 202, 216),
                    ShadowTint = IndigoShadow,
                    OutlineColor = LeadInk,
                    ToneSteps = 2,
                },
                [StyleSlot.EnemyBody] = new CelRecipe
                {
                    BaseColor = Rgb(58, 44, 84),
                    ShadowTint = Rgb(122, 92, 190),
                    OutlineColor = Rgb(20, 14, 26),
                    ToneSteps = 3,
                    OutlineWidth = 2.6f,
                    OutlineMaxWorld = 0.05f,
                },
                [StyleSlot.EnemyAccent] = new CelRecipe
                {
                    BaseColor = Rgb(255, 196, 84),
                    Emission = Rgb(120, 80, 20),
                    ShadowTint = Color.white,
                    ToneSteps = 2,
                    OutlineWidth = 0f,
                    ReceiveShadows = false,
                },
                [StyleSlot.EliteMarker] = new CelRecipe
                {
                    BaseColor = Rgb(96, 220, 255),
                    Emission = Rgb(20, 70, 90),
                    ShadowTint = Rgb(170, 220, 240),
                    OutlineColor = Rgb(12, 40, 56),
                    ToneSteps = 2,
                    ReceiveShadows = false,
                },
                [StyleSlot.BossBody] = new CelRecipe
                {
                    BaseColor = Rgb(70, 50, 96),
                    ShadowTint = IndigoShadow,
                    OutlineColor = Rgb(22, 16, 28),
                    ToneSteps = 3,
                    OutlineWidth = 3f,
                    OutlineMaxWorld = 0.07f,
                },

                // 场景:暗色石面水彩。
                [StyleSlot.Ground] = new WatercolorRecipe
                {
                    BaseColor = Rgb(52, 50, 64),
                    WashColor = Rgb(40, 38, 52),
                    ColorVariation = 0.5f,
                    WashScale = 8f,
                    WashStrength = 0.12f,
                    ShadowTint = StoneShadow,
                    EdgeDarken = 0.3f,
                    BloomStrength = 0.12f,
                    PaperColor = Rgb(30, 28, 40),
                    PaperShow = 0.08f,
                    PatchColor = Rgb(62, 58, 80),
                    PatchCoverage = 0.12f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Wall] = new WatercolorRecipe
                {
                    BaseColor = Rgb(46, 48, 68),
                    WashColor = Rgb(36, 38, 56),
                    ColorVariation = 0.5f,
                    WashScale = 4.5f,
                    WashStrength = 0.14f,
                    TopColor = Rgb(60, 62, 86),
                    TopBlend = 0.35f,
                    ShadowTint = Rgb(42, 44, 74),
                    EdgeDarken = 0.3f,
                    BloomStrength = 0.16f,
                    RimDarken = 0.24f,
                    PaperColor = Rgb(28, 28, 42),
                    PaperShow = 0.06f,
                    PatchColor = Rgb(56, 58, 82),
                    PatchCoverage = 0.1f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Platform] = new WatercolorRecipe
                {
                    BaseColor = Rgb(66, 60, 80),
                    WashColor = Rgb(52, 48, 66),
                    WashScale = 5f,
                    ShadowTint = StoneShadow,
                    PaperColor = Rgb(34, 32, 46),
                    PaperShow = 0.08f,
                    PatchColor = Rgb(76, 70, 92),
                    PatchCoverage = 0.14f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Prop] = new WatercolorRecipe
                {
                    BaseColor = Rgb(58, 54, 72),
                    WashColor = Rgb(46, 42, 60),
                    WashScale = 3f,
                    ShadowTint = StoneShadow,
                    PaperColor = Rgb(32, 30, 44),
                    PaperShow = 0.07f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Rock] = new WatercolorRecipe
                {
                    BaseColor = Rgb(58, 58, 70),
                    WashColor = Rgb(46, 46, 58),
                    TopColor = Rgb(70, 70, 84),
                    TopBlend = 0.4f,
                    ShadowTint = StoneShadow,
                    EdgeDarken = 0.28f,
                    PaperColor = Rgb(32, 32, 44),
                    PaperShow = 0.07f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Wood] = new WatercolorRecipe
                {
                    BaseColor = Rgb(50, 44, 58),
                    WashColor = Rgb(40, 36, 48),
                    ShadowTint = Rgb(44, 42, 70),
                    EdgeWobble = 0.08f,
                    PaperColor = Rgb(30, 28, 40),
                    PaperShow = 0.06f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Foliage] = new WatercolorRecipe
                {
                    BaseColor = Rgb(44, 62, 52),
                    WashColor = Rgb(36, 52, 44),
                    ShadowTint = Rgb(44, 56, 84),
                    PaperColor = Rgb(28, 30, 40),
                    PaperShow = 0.06f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Grass] = new WatercolorRecipe
                {
                    BaseColor = Rgb(48, 66, 54),
                    WashColor = Rgb(56, 74, 58),
                    ShadowTint = Rgb(46, 58, 86),
                    PaperColor = Rgb(30, 32, 42),
                    PaperShow = 0.06f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Cloth] = new WatercolorRecipe
                {
                    BaseColor = Rgb(96, 36, 58),
                    WashColor = Rgb(78, 30, 50),
                    ShadowTint = StoneShadow,
                    PaperColor = Rgb(34, 28, 40),
                    PaperShow = 0.07f,
                    DistanceWash = 0.5f,
                },
                [StyleSlot.Distant] = new WatercolorRecipe
                {
                    BaseColor = Rgb(24, 22, 44),
                    WashColor = Rgb(18, 16, 36),
                    ColorVariation = 0.9f,
                    WashScale = 90f,
                    WashStrength = 0.14f,
                    ShadowTint = Rgb(30, 28, 52),
                    BloomStrength = 0.1f,
                    DistanceWash = 0f,
                },
            };

            var environment = new WorldStyleEnvironment
            {
                SkyZenith = Rgb(16, 14, 34),
                SkyHorizon = Rgb(66, 46, 92),
                SkyBelowHorizon = Rgb(24, 20, 40),
                CloudColor = Rgb(72, 62, 104),
                CloudShade = Rgb(42, 36, 68),
                CloudCoverage = 0.35f,
                BackgroundColor = Rgb(14, 12, 26),
                AmbientSky = Rgb(82, 78, 132),
                AmbientEquator = Rgb(72, 68, 98),
                AmbientGround = Rgb(50, 46, 64),
                SunColor = Rgb(255, 214, 150),
                SunIntensity = 0.78f,
                SunEuler = new Vector3(58f, -125f, 0f),
                DistanceWashColor = Rgb(26, 22, 48),
                DistanceWashAmount = 0.55f,
                DistanceWashStart = 30f,
                DistanceWashEnd = 160f,
            };

            return new WorldStyleProfile(Id, slots, environment);
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
