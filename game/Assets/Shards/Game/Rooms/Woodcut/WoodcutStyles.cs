using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 木刻版画着色器(<c>Shards/Woodcut</c>)的材质做法:纸色、墨色、可选朱红点缀,刀痕与排线的尺度(米)。
    /// 纹理全部按世界空间米数取样,所以同一份做法在放大后的房间里保持同样的刀痕密度。
    /// </summary>
    public sealed class WoodcutRecipe : StyleMaterialRecipe
    {
        /// <summary>亮面留白纸色。</summary>
        public Color PaperColor = new Color(0.95f, 0.93f, 0.88f);

        /// <summary>暗面墨块与刻线颜色。</summary>
        public Color InkColor = new Color(0.07f, 0.065f, 0.06f);

        /// <summary>朱红点缀色(全画风只此一种点缀色)。</summary>
        public Color AccentColor = new Color(0.77f, 0.19f, 0.14f);

        /// <summary>点缀色占比:0 = 不用(墨与纸),1 = 整面朱红(印章、布条这类点缀件)。</summary>
        public float AccentAmount;

        /// <summary>刀痕与排线的平铺尺度:每多少米重复一次。</summary>
        public float CarveScale = 2.4f;

        /// <summary>留白上的刀痕浓度。</summary>
        public float LineStrength = 0.85f;

        /// <summary>暗面排线浓度。</summary>
        public float HatchStrength = 0.9f;

        /// <summary>明暗两级的分界(半兰伯特)。</summary>
        public float ShadeThreshold = 0.52f;

        /// <summary>明暗分界的软硬:越小刀口越硬。</summary>
        public float ShadeSoftness = 0.03f;

        /// <summary>纸纹颗粒。</summary>
        public float PaperGrain = 0.1f;

        /// <summary>远景洗色程度(0 = 不洗)。</summary>
        public float DistanceWash;

        public override bool HasOutline => false;

        internal override Material CreateMaterial(Texture paperNoise)
        {
            var material = new Material(ShardsShaders.Woodcut);
            material.SetColor("_PaperColor", PaperColor);
            material.SetColor("_InkColor", InkColor);
            material.SetColor("_AccentColor", AccentColor);
            material.SetFloat("_AccentAmount", AccentAmount);
            material.SetFloat("_CarveScale", CarveScale);
            material.SetFloat("_LineStrength", LineStrength);
            material.SetFloat("_HatchStrength", HatchStrength);
            material.SetFloat("_ShadeThreshold", ShadeThreshold);
            material.SetFloat("_ShadeSoftness", ShadeSoftness);
            material.SetFloat("_PaperGrain", PaperGrain);
            material.SetFloat("_DistanceWash", DistanceWash);
            material.SetTexture(PaperNoiseId, paperNoise);
            return material;
        }
    }

    /// <summary>
    /// 木刻版画世界(W06)的风格档案:黑白高反差的刀刻线条与块面,只用朱红一种点缀色。
    /// 角色与敌人是双色赛璐璐(白身黑线、黑身朱红眼);场景走木刻着色器:
    /// 亮面留白纸色加稀疏刀痕,暗面墨块与排线。天空与远景洗色都用纸色,主光更强、偏侧照,让块面明暗对立。
    /// 放在本世界专属目录里,不改共享的 WorldStyles。
    /// </summary>
    public static class WoodcutStyles
    {
        public const string Id = "woodcut";

        private static WorldStyleProfile _profile;

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color Paper = Rgb(244, 240, 230);
        private static readonly Color Ink = Rgb(18, 16, 14);
        private static readonly Color Vermilion = Rgb(196, 48, 36);
        private static readonly Color Ash = Rgb(118, 110, 100);

        /// <summary>共享的木刻风格档案(只创建一次)。</summary>
        public static WorldStyleProfile Profile => _profile ?? (_profile = Create());

        public static WorldStyleProfile Create()
        {
            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                // 角色:白身黑线的木刻纸偶;玩家是画面里最干净的留白。
                [StyleSlot.CharacterBody] = new CelRecipe
                {
                    BaseColor = Paper,
                    ShadowTint = Rgb(92, 86, 78),
                    OutlineColor = Ink,
                    ToneSteps = 2,
                    OutlineWidth = 2.4f,
                    OutlineMaxWorld = 0.045f,
                    PaperGrain = 0.04f,
                },
                [StyleSlot.Weapon] = new CelRecipe
                {
                    BaseColor = Rgb(214, 208, 196),
                    ShadowTint = Rgb(96, 90, 82),
                    OutlineColor = Ink,
                    ToneSteps = 2,
                    OutlineWidth = 2.2f,
                    OutlineMaxWorld = 0.04f,
                    PaperGrain = 0.04f,
                },
                // 敌人:墨黑剪影,朱红只点在眼睛与标记上。
                [StyleSlot.EnemyBody] = new CelRecipe
                {
                    BaseColor = Rgb(44, 40, 38),
                    ShadowTint = Rgb(76, 72, 66),
                    OutlineColor = Ink,
                    ToneSteps = 2,
                    OutlineWidth = 2.6f,
                    OutlineMaxWorld = 0.05f,
                    PaperGrain = 0.04f,
                },
                [StyleSlot.EnemyAccent] = new CelRecipe
                {
                    BaseColor = Vermilion,
                    Emission = Rgb(120, 18, 12),
                    ShadowTint = Rgb(240, 210, 200),
                    ToneSteps = 2,
                    OutlineWidth = 0f,
                    ReceiveShadows = false,
                },
                [StyleSlot.EliteMarker] = new CelRecipe
                {
                    BaseColor = Vermilion,
                    Emission = Rgb(140, 26, 16),
                    ShadowTint = Rgb(245, 220, 210),
                    ToneSteps = 2,
                    OutlineWidth = 0f,
                    ReceiveShadows = false,
                },
                [StyleSlot.BossBody] = new CelRecipe
                {
                    BaseColor = Rgb(36, 32, 30),
                    ShadowTint = Rgb(88, 84, 78),
                    OutlineColor = Ink,
                    ToneSteps = 2,
                    OutlineWidth = 3f,
                    OutlineMaxWorld = 0.06f,
                    PaperGrain = 0.04f,
                },

                // 场景:亮面留白、暗面墨块;地面刀痕最密,墙与掩体略疏。
                [StyleSlot.Ground] = new WoodcutRecipe
                {
                    PaperColor = Paper,
                    InkColor = Ink,
                    CarveScale = 2.8f,
                    LineStrength = 0.82f,
                    HatchStrength = 0.9f,
                    ShadeThreshold = 0.46f,
                    ShadeSoftness = 0.03f,
                    PaperGrain = 0.12f,
                },
                [StyleSlot.Wall] = new WoodcutRecipe
                {
                    PaperColor = Rgb(232, 227, 214),
                    InkColor = Ink,
                    CarveScale = 2.4f,
                    LineStrength = 0.8f,
                    HatchStrength = 0.85f,
                    ShadeThreshold = 0.54f,
                    ShadeSoftness = 0.025f,
                    PaperGrain = 0.1f,
                },
                [StyleSlot.Platform] = new WoodcutRecipe
                {
                    PaperColor = Rgb(236, 231, 218),
                    InkColor = Ink,
                    CarveScale = 2.2f,
                    LineStrength = 0.85f,
                    HatchStrength = 0.9f,
                    ShadeThreshold = 0.5f,
                    ShadeSoftness = 0.03f,
                    PaperGrain = 0.1f,
                },
                [StyleSlot.Prop] = new WoodcutRecipe
                {
                    PaperColor = Rgb(226, 220, 206),
                    InkColor = Ink,
                    CarveScale = 1.8f,
                    LineStrength = 0.8f,
                    HatchStrength = 0.85f,
                    ShadeThreshold = 0.5f,
                    ShadeSoftness = 0.03f,
                    PaperGrain = 0.1f,
                },
                [StyleSlot.Rock] = new WoodcutRecipe
                {
                    PaperColor = Rgb(204, 198, 186),
                    InkColor = Ink,
                    CarveScale = 1.6f,
                    LineStrength = 0.75f,
                    HatchStrength = 0.9f,
                    ShadeThreshold = 0.56f,
                    ShadeSoftness = 0.03f,
                    PaperGrain = 0.12f,
                },
                // 掩体(树桩、石块、围栏、草垛)是木刻里最重的墨块:受光面压成实墨,
                // 刀口以留白刻线显形,在白地上远远就能认出来;背光面回到留白。
                [StyleSlot.Wood] = new WoodcutRecipe
                {
                    PaperColor = Rgb(44, 40, 36),
                    InkColor = Rgb(236, 230, 216),
                    CarveScale = 1.6f,
                    LineStrength = 0.9f,
                    HatchStrength = 0.55f,
                    ShadeThreshold = 0.46f,
                    ShadeSoftness = 0.025f,
                    PaperGrain = 0.08f,
                },
                [StyleSlot.Foliage] = new WoodcutRecipe
                {
                    PaperColor = Rgb(196, 192, 178),
                    InkColor = Ink,
                    CarveScale = 1.5f,
                    LineStrength = 0.85f,
                    HatchStrength = 0.92f,
                    ShadeThreshold = 0.58f,
                    ShadeSoftness = 0.025f,
                    PaperGrain = 0.1f,
                },
                [StyleSlot.Grass] = new WoodcutRecipe
                {
                    PaperColor = Rgb(212, 208, 192),
                    InkColor = Ink,
                    CarveScale = 1.1f,
                    LineStrength = 0.9f,
                    HatchStrength = 0.8f,
                    ShadeThreshold = 0.5f,
                    ShadeSoftness = 0.03f,
                    PaperGrain = 0.1f,
                },
                // 布条是画面里少数几处朱红之一。
                [StyleSlot.Cloth] = new WoodcutRecipe
                {
                    PaperColor = Vermilion,
                    InkColor = Rgb(96, 22, 16),
                    AccentColor = Vermilion,
                    AccentAmount = 0f,
                    CarveScale = 1.2f,
                    LineStrength = 0.5f,
                    HatchStrength = 0.6f,
                    ShadeThreshold = 0.42f,
                    ShadeSoftness = 0.04f,
                    PaperGrain = 0.1f,
                },
                [StyleSlot.Distant] = new WoodcutRecipe
                {
                    PaperColor = Rgb(206, 200, 186),
                    InkColor = Ash,
                    CarveScale = 4.5f,
                    LineStrength = 0.5f,
                    HatchStrength = 0.5f,
                    ShadeThreshold = 0.5f,
                    ShadeSoftness = 0.04f,
                    PaperGrain = 0.06f,
                },
            };

            var environment = new WorldStyleEnvironment
            {
                // 纸白的天空:亮底上才能立住墨黑的块面。
                SkyZenith = Rgb(236, 231, 218),
                SkyHorizon = Rgb(248, 244, 232),
                SkyBelowHorizon = Rgb(228, 222, 208),
                CloudColor = Rgb(252, 249, 240),
                CloudShade = Rgb(206, 200, 188),
                CloudCoverage = 0.32f,
                CloudScale = 1.5f,
                BackgroundColor = Rgb(240, 235, 224),
                AmbientSky = Rgb(214, 210, 200),
                AmbientEquator = Rgb(190, 186, 176),
                AmbientGround = Rgb(150, 146, 138),
                // 强侧光,让块的明暗两极拉开。
                SunColor = Rgb(255, 252, 244),
                SunIntensity = 1.35f,
                SunEuler = new Vector3(52f, -34f, 0f),
                SunShadowStrength = 0.9f,
                DistanceWashColor = Rgb(240, 235, 224),
                DistanceWashAmount = 0.35f,
                DistanceWashStart = 45f,
                DistanceWashEnd = 320f,
            };

            return new WorldStyleProfile(Id, slots, environment);
        }
    }
}
