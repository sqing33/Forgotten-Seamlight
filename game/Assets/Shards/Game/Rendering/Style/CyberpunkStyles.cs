using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 赛博朋克世界的风格档案:雨夜霓虹。湿沥青与混凝土、冷月光、紫色雨雾远景,
    /// 角色保持可读性(冷色阴影、近黑描边),霓虹感交给场景装饰的自发光材质。
    /// 独立文件,不改共享的 WorldStyles;整合时由房间流程按世界 id 调用 SetProfile。
    /// </summary>
    public static class CyberpunkStyles
    {
        /// <summary>地面世界空间噪声每多少米重复一次;固定以米计,不随房间 ×5 拉粗。</summary>
        public const float GroundWashMetres = 9f;

        private static WorldStyleProfile _profile;

        /// <summary>缓存的档案实例(材质按档案缓存,反复 Create 会浪费材质)。</summary>
        public static WorldStyleProfile Profile => _profile ?? (_profile = Create());

        public static WorldStyleProfile Create()
        {
            var environment = new WorldStyleEnvironment
            {
                SkyZenith = new Color(0.015f, 0.02f, 0.05f),
                SkyHorizon = new Color(0.10f, 0.05f, 0.17f),
                SkyBelowHorizon = new Color(0.02f, 0.02f, 0.045f),
                CloudColor = new Color(0.10f, 0.085f, 0.16f),
                CloudShade = new Color(0.05f, 0.04f, 0.09f),
                CloudCoverage = 0.72f,
                CloudScale = 1.4f,
                BackgroundColor = new Color(0.02f, 0.02f, 0.05f),
                AmbientSky = new Color(0.10f, 0.10f, 0.18f),
                AmbientEquator = new Color(0.13f, 0.10f, 0.17f),
                AmbientGround = new Color(0.05f, 0.05f, 0.08f),
                SunColor = new Color(0.55f, 0.63f, 0.88f),
                SunIntensity = 0.55f,
                SunEuler = new Vector3(56f, -142f, 0f),
                SunShadowStrength = 0.55f,
                DistanceWashColor = new Color(0.05f, 0.045f, 0.10f),
                DistanceWashAmount = 0.85f,
                // ×5 房间对角线约 240 米（原 38×30 房间约 48 米）：洗色距离同步放大，入口望向北墙仍有层次，不整片糊掉。
                DistanceWashStart = 45f,
                DistanceWashEnd = 320f,
            };

            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                [StyleSlot.Ground] = Surface(new Color(0.085f, 0.095f, 0.12f), new Color(0.10f, 0.085f, 0.16f), 0.30f),
                [StyleSlot.Wall] = Surface(new Color(0.13f, 0.135f, 0.16f), new Color(0.12f, 0.10f, 0.18f), 0.24f),
                [StyleSlot.Platform] = Surface(new Color(0.15f, 0.16f, 0.19f), new Color(0.12f, 0.13f, 0.20f), 0.22f),
                [StyleSlot.Prop] = Surface(new Color(0.14f, 0.14f, 0.17f), new Color(0.13f, 0.11f, 0.19f), 0.24f),
                [StyleSlot.Rock] = Surface(new Color(0.11f, 0.115f, 0.13f), new Color(0.10f, 0.09f, 0.15f), 0.20f),
                [StyleSlot.Wood] = Surface(new Color(0.17f, 0.16f, 0.15f), new Color(0.14f, 0.12f, 0.18f), 0.22f),
                [StyleSlot.Foliage] = Surface(new Color(0.07f, 0.13f, 0.11f), new Color(0.06f, 0.14f, 0.14f), 0.26f),
                [StyleSlot.Grass] = Surface(new Color(0.08f, 0.14f, 0.11f), new Color(0.07f, 0.15f, 0.14f), 0.26f),
                [StyleSlot.Cloth] = Surface(new Color(0.14f, 0.12f, 0.18f), new Color(0.16f, 0.10f, 0.20f), 0.24f),
                [StyleSlot.Distant] = Surface(new Color(0.06f, 0.06f, 0.10f), new Color(0.08f, 0.06f, 0.13f), 0.30f),
                [StyleSlot.CharacterBody] = Cel(new Color(0.86f, 0.87f, 0.92f), Color.black),
                [StyleSlot.Weapon] = Cel(new Color(0.5f, 0.52f, 0.58f), new Color(0.02f, 0.05f, 0.07f)),
                [StyleSlot.EnemyBody] = Cel(new Color(0.82f, 0.80f, 0.84f), Color.black),
                [StyleSlot.EnemyAccent] = Cel(new Color(0.85f, 0.82f, 0.86f), new Color(0.04f, 0.08f, 0.10f)),
                [StyleSlot.EliteMarker] = Cel(new Color(0.9f, 0.85f, 0.7f), new Color(0.10f, 0.07f, 0.02f)),
                [StyleSlot.BossBody] = Cel(new Color(0.8f, 0.78f, 0.85f), new Color(0.03f, 0.02f, 0.06f)),
            };

            return new WorldStyleProfile("cyberpunk", slots, environment);
        }

        private static WatercolorRecipe Surface(Color baseColor, Color wash, float bloom) => new WatercolorRecipe
        {
            BaseColor = baseColor,
            WashColor = wash,
            WashScale = GroundWashMetres,
            ColorVariation = 0.3f,
            WashStrength = 0.22f,
            BloomStrength = bloom,
            PaperShow = 0.02f,
            PaperGrain = 0.06f,
            ShadowTint = new Color(0.32f, 0.28f, 0.52f),
            ShadeThreshold = 0.45f,
            PatchColor = new Color(0.06f, 0.065f, 0.08f),
            PatchCoverage = 0.25f,
            FleckDensity = 0f,
            DistanceWash = 1f,
            TopColor = Color.white,
            TopBlend = 0f,
        };

        private static CelRecipe Cel(Color baseColor, Color emission) => new CelRecipe
        {
            BaseColor = baseColor,
            VertexColorAmount = 1f,
            ShadowTint = new Color(0.45f, 0.42f, 0.70f),
            ToneSteps = 3,
            Emission = emission,
            OutlineColor = new Color(0.05f, 0.05f, 0.08f),
            OutlineWidth = 2.0f,
            PaperGrain = 0.03f,
        };
    }
}
