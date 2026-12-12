using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 各碎片世界的风格档案。第一阶段只有田园(规格 shard-worlds"田园世界"):
    /// 水彩感背景加赛璐璐平涂角色,两到三阶色阶、偏蓝紫的阴影、深棕色细描边。
    /// 每次调用都新建一份档案(纯数据),调色就改这里的数值。
    /// </summary>
    public static class WorldStyles
    {
        public const string PastoralId = "pastoral";

        // 田园的两种阴影色:角色的偏蓝紫更重,场景的更淡更偏蓝。
        private static readonly Color CelShadow = Rgb(150, 140, 212);
        private static readonly Color SceneryShadow = Rgb(138, 156, 214);
        private static readonly Color OutlineBrown = Rgb(62, 36, 20);
        private static readonly Color Paper = Rgb(250, 245, 230);

        public static WorldStyleProfile CreatePastoral()
        {
            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                // 角色与敌人:赛璐璐。
                [StyleSlot.CharacterBody] = new CelRecipe
                {
                    BaseColor = Color.white,
                    ShadowTint = CelShadow,
                    OutlineColor = OutlineBrown,
                    ToneSteps = 3,
                },
                [StyleSlot.Weapon] = new CelRecipe
                {
                    BaseColor = Rgb(214, 216, 222),
                    ShadowTint = CelShadow,
                    OutlineColor = OutlineBrown,
                    ToneSteps = 2,
                },
                [StyleSlot.EnemyBody] = new CelRecipe
                {
                    BaseColor = Rgb(64, 48, 74),
                    ShadowTint = Rgb(140, 128, 215),
                    OutlineColor = Rgb(34, 20, 16),
                    ToneSteps = 3,
                    OutlineWidth = 2.6f,
                    OutlineMaxWorld = 0.05f,
                },
                [StyleSlot.EnemyAccent] = new CelRecipe
                {
                    BaseColor = Rgb(255, 214, 64),
                    Emission = Rgb(120, 92, 10),
                    ShadowTint = Color.white,
                    ToneSteps = 2,
                    OutlineWidth = 0f,
                    ReceiveShadows = false,
                },
                [StyleSlot.EliteMarker] = new CelRecipe
                {
                    BaseColor = Rgb(232, 62, 196),
                    Emission = Rgb(70, 10, 56),
                    ShadowTint = Rgb(190, 150, 235),
                    OutlineColor = Rgb(52, 12, 46),
                    ToneSteps = 2,
                    ReceiveShadows = false,
                },
                [StyleSlot.BossBody] = new CelRecipe
                {
                    BaseColor = Rgb(92, 62, 46),
                    ShadowTint = CelShadow,
                    OutlineColor = Rgb(34, 20, 16),
                    ToneSteps = 3,
                    OutlineWidth = 3f,
                    OutlineMaxWorld = 0.07f,
                },

                // 场景:水彩。
                [StyleSlot.Ground] = new WatercolorRecipe
                {
                    BaseColor = Rgb(182, 208, 116),
                    WashColor = Rgb(134, 178, 98),
                    ColorVariation = 0.9f,
                    WashScale = 12f,
                    WashStrength = 0.14f,
                    ShadowTint = SceneryShadow,
                    ShadowWobble = 0.09f,
                    EdgeDarken = 0.2f,
                    BloomStrength = 0.1f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                    PaperShow = 0.2f,
                    PaperGrain = 0.14f,
                    PatchColor = Rgb(206, 178, 124),
                    PatchCoverage = 0.2f,
                    FleckColorA = Rgb(252, 250, 240),
                    FleckColorB = Rgb(250, 206, 70),
                    FleckColorC = Rgb(226, 84, 64),
                    FleckDensity = 0.16f,
                    FleckSize = 0.09f,
                },
                [StyleSlot.Wall] = new WatercolorRecipe
                {
                    BaseColor = Rgb(205, 196, 172),
                    WashColor = Rgb(176, 172, 160),
                    ColorVariation = 0.8f,
                    WashScale = 4.5f,
                    WashStrength = 0.2f,
                    TopColor = Rgb(226, 220, 196),
                    TopBlend = 0.35f,
                    ShadowTint = SceneryShadow,
                    EdgeDarken = 0.24f,
                    BloomStrength = 0.2f,
                    RimDarken = 0.2f,
                    PaperColor = Paper,
                    PatchColor = Rgb(150, 168, 110),
                    PatchCoverage = 0.14f,
                },
                [StyleSlot.Platform] = new WatercolorRecipe
                {
                    BaseColor = Rgb(196, 182, 150),
                    WashColor = Rgb(172, 164, 140),
                    WashScale = 5f,
                    ShadowTint = SceneryShadow,
                    PaperColor = Paper,
                    PatchColor = Rgb(150, 172, 108),
                    PatchCoverage = 0.18f,
                },
                [StyleSlot.Prop] = new WatercolorRecipe
                {
                    BaseColor = Rgb(196, 150, 104),
                    WashColor = Rgb(172, 124, 90),
                    WashScale = 3f,
                    ShadowTint = SceneryShadow,
                    PaperColor = Paper,
                },
                [StyleSlot.Rock] = new WatercolorRecipe
                {
                    BaseColor = Rgb(190, 186, 176),
                    WashColor = Rgb(158, 160, 164),
                    ColorVariation = 0.9f,
                    WashScale = 3.2f,
                    WashStrength = 0.22f,
                    TopColor = Rgb(222, 218, 204),
                    TopBlend = 0.4f,
                    ShadowTint = SceneryShadow,
                    ShadeSoftness = 0.16f,
                    EdgeDarken = 0.28f,
                    BloomStrength = 0.22f,
                    RimDarken = 0.3f,
                    PaperColor = Paper,
                },
                [StyleSlot.Wood] = new WatercolorRecipe
                {
                    BaseColor = Rgb(176, 132, 92),
                    WashColor = Rgb(150, 110, 82),
                    ColorVariation = 0.6f,
                    WashScale = 5f,
                    WashStrength = 0.12f,
                    ShadowTint = Rgb(150, 150, 206),
                    ShadeSoftness = 0.16f,
                    EdgeWobble = 0.08f,
                    ShadowWobble = 0.04f,
                    BloomStrength = 0.06f,
                    RimDarken = 0.26f,
                    PaperColor = Paper,
                },
                [StyleSlot.Foliage] = new WatercolorRecipe
                {
                    BaseColor = Rgb(124, 174, 74),
                    WashColor = Rgb(92, 150, 84),
                    ColorVariation = 0.7f,
                    WashScale = 6f,
                    WashStrength = 0.12f,
                    TopColor = Rgb(190, 206, 96),
                    TopBlend = 0.38f,
                    ShadowTint = Rgb(120, 150, 196),
                    ShadeSoftness = 0.1f,
                    EdgeWobble = 0.3f,
                    ShadowWobble = 0.05f,
                    EdgeDarken = 0.26f,
                    BloomStrength = 0.08f,
                    RimDarken = 0.26f,
                    PaperColor = Paper,
                    PaperShow = 0.1f,
                },
                [StyleSlot.Grass] = new WatercolorRecipe
                {
                    BaseColor = Rgb(120, 172, 78),
                    WashColor = Rgb(150, 190, 86),
                    WashScale = 2f,
                    TopColor = Rgb(190, 212, 104),
                    TopBlend = 0.6f,
                    ShadowTint = SceneryShadow,
                    BloomStrength = 0.06f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                },
                [StyleSlot.Cloth] = new WatercolorRecipe
                {
                    BaseColor = Rgb(206, 84, 62),
                    WashColor = Rgb(184, 66, 60),
                    WashScale = 1.6f,
                    ShadowTint = SceneryShadow,
                    PaperColor = Paper,
                },
                [StyleSlot.Distant] = new WatercolorRecipe
                {
                    BaseColor = Rgb(120, 160, 120),
                    WashColor = Rgb(96, 140, 150),
                    ColorVariation = 0.9f,
                    WashScale = 90f,
                    WashStrength = 0.14f,
                    ShadowTint = SceneryShadow,
                    ShadeSoftness = 0.3f,
                    BloomStrength = 0.1f,
                    RimDarken = 0f,
                    PaperColor = Paper,
                },
            };

            var environment = new WorldStyleEnvironment
            {
                SkyZenith = Rgb(58, 122, 222),
                SkyHorizon = Rgb(164, 208, 242),
                SkyBelowHorizon = Rgb(150, 186, 150),
                CloudColor = Rgb(255, 253, 246),
                CloudShade = Rgb(176, 194, 232),
                CloudCoverage = 0.5f,
                BackgroundColor = Rgb(150, 186, 122),
                AmbientSky = Rgb(160, 184, 224),
                AmbientEquator = Rgb(158, 164, 156),
                AmbientGround = Rgb(112, 124, 92),
                SunColor = Rgb(255, 248, 232),
                SunIntensity = 1.05f,
                SunEuler = new Vector3(50f, -40f, 0f),
                DistanceWashColor = Rgb(170, 204, 236),
                DistanceWashAmount = 0.82f,
                DistanceWashStart = 35f,
                DistanceWashEnd = 300f,
            };

            return new WorldStyleProfile(PastoralId, slots, environment);
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
