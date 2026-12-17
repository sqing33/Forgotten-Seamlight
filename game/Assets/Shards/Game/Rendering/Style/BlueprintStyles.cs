using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 蓝图制图世界(world.blueprint)的风格档案:蓝底白线的工程图。地面由 <see cref="CreateGroundMaterial"/> 单独换成
    /// 世界空间网格着色器(细网格、粗网格与 45° 剖面线);墙、平台与道具沿用蓝底水彩配方并把顶边提亮成白线;
    /// 角色与敌人保持可读的浅色赛璐璐描边。不新增 StyleMaterialRecipe 子类,不改共享着色器。
    /// </summary>
    public static class BlueprintStyles
    {
        public const string ProfileId = "blueprint";
        public const string GridResourceFile = "BlueprintShaders/BlueprintGrid";
        public const string GridShaderName = "Shards/BlueprintGrid";

        private static WorldStyleProfile _profile;

        /// <summary>缓存的档案实例(材质按档案缓存,反复 Create 会浪费材质)。</summary>
        public static WorldStyleProfile Profile => _profile ?? (_profile = Create());

        public static WorldStyleProfile Create()
        {
            var environment = new WorldStyleEnvironment
            {
                SkyZenith = new Color(0.05f, 0.14f, 0.33f),
                SkyHorizon = new Color(0.13f, 0.30f, 0.58f),
                SkyBelowHorizon = new Color(0.06f, 0.16f, 0.34f),
                CloudColor = new Color(0.42f, 0.56f, 0.82f),
                CloudShade = new Color(0.20f, 0.33f, 0.58f),
                CloudCoverage = 0.30f,
                CloudScale = 1.2f,
                BackgroundColor = new Color(0.07f, 0.20f, 0.42f),
                AmbientSky = new Color(0.36f, 0.52f, 0.82f),
                AmbientEquator = new Color(0.30f, 0.44f, 0.72f),
                AmbientGround = new Color(0.14f, 0.24f, 0.46f),
                SunColor = new Color(0.94f, 0.97f, 1.0f),
                SunIntensity = 1.1f,
                SunEuler = new Vector3(52f, -35f, 0f),
                SunShadowStrength = 0.75f,
                DistanceWashColor = new Color(0.12f, 0.28f, 0.54f),
                DistanceWashAmount = 0.75f,
                DistanceWashStart = 45f,
                DistanceWashEnd = 340f,
            };

            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                // 地面槽只是兜底(未挂蓝图世界时仍是蓝底);进蓝图房间后由 BlueprintWorld 换成网格着色器材质。
                [StyleSlot.Ground] = Surface(new Color(0.065f, 0.20f, 0.44f), new Color(0.10f, 0.27f, 0.54f), 0.0f),
                [StyleSlot.Wall] = Surface(new Color(0.10f, 0.26f, 0.50f), new Color(0.15f, 0.34f, 0.62f), 0.20f),
                [StyleSlot.Platform] = Surface(new Color(0.15f, 0.35f, 0.64f), new Color(0.21f, 0.43f, 0.74f), 0.36f),
                [StyleSlot.Prop] = Surface(new Color(0.78f, 0.88f, 1.0f), new Color(0.60f, 0.76f, 0.96f), 0.08f),
                [StyleSlot.Rock] = Surface(new Color(0.12f, 0.29f, 0.55f), new Color(0.16f, 0.36f, 0.64f), 0.18f),
                [StyleSlot.Wood] = Surface(new Color(0.20f, 0.40f, 0.68f), new Color(0.26f, 0.48f, 0.78f), 0.14f),
                [StyleSlot.Foliage] = Surface(new Color(0.16f, 0.38f, 0.62f), new Color(0.20f, 0.44f, 0.70f), 0.10f),
                [StyleSlot.Grass] = Surface(new Color(0.18f, 0.40f, 0.66f), new Color(0.22f, 0.46f, 0.72f), 0.10f),
                [StyleSlot.Cloth] = Surface(new Color(0.55f, 0.72f, 0.95f), new Color(0.42f, 0.62f, 0.90f), 0.14f),
                [StyleSlot.Distant] = Surface(new Color(0.10f, 0.24f, 0.46f), new Color(0.14f, 0.30f, 0.54f), 0.0f),
                [StyleSlot.CharacterBody] = Cel(new Color(0.95f, 0.97f, 1.0f), Color.black),
                [StyleSlot.Weapon] = Cel(new Color(0.72f, 0.80f, 0.92f), new Color(0.02f, 0.05f, 0.12f)),
                [StyleSlot.EnemyBody] = Cel(new Color(0.88f, 0.90f, 0.94f), Color.black),
                [StyleSlot.EnemyAccent] = Cel(new Color(0.86f, 0.84f, 0.80f), new Color(0.04f, 0.08f, 0.16f)),
                [StyleSlot.EliteMarker] = Cel(new Color(0.95f, 0.78f, 0.30f), new Color(0.14f, 0.08f, 0.01f)),
                [StyleSlot.BossBody] = Cel(new Color(0.82f, 0.86f, 0.94f), new Color(0.03f, 0.04f, 0.09f)),
            };

            return new WorldStyleProfile(ProfileId, slots, environment);
        }

        /// <summary>
        /// 创建蓝图网格地面材质(Shards/BlueprintGrid):1 m 细网格、5 m 粗网格与 45° 剖面线都按世界坐标绘制,
        /// 线宽以米为单位,房间放大后网格密度随之增加而线条不变粗。调用方负责销毁返回的材质。
        /// </summary>
        public static Material CreateGroundMaterial()
        {
            var shader = Resources.Load<Shader>(GridResourceFile);
            if (shader == null)
            {
                throw new InvalidOperationException($"找不到着色器资源 Resources/{GridResourceFile}(应为 {GridShaderName})。");
            }

            if (shader.name != GridShaderName)
            {
                throw new InvalidOperationException($"着色器资源 {GridResourceFile} 的名称是 {shader.name},应为 {GridShaderName}。");
            }

            var material = new Material(shader) { name = "Blueprint Grid Ground" };
            material.SetColor("_BaseColor", new Color(0.065f, 0.20f, 0.44f));
            material.SetColor("_LineColor", new Color(0.72f, 0.85f, 1.0f));
            material.SetColor("_MajorColor", new Color(0.96f, 0.98f, 1.0f));
            material.SetColor("_HatchColor", new Color(0.42f, 0.62f, 0.90f));
            material.SetFloat("_MinorStep", 1f);
            material.SetFloat("_MajorEvery", 5f);
            material.SetFloat("_LineWidth", 0.045f);
            material.SetFloat("_MajorWidth", 0.11f);
            material.SetFloat("_HatchStep", 2.6f);
            material.SetFloat("_HatchWidth", 0.04f);
            material.SetFloat("_HatchStrength", 0.14f);
            return material;
        }

        private static WatercolorRecipe Surface(Color baseColor, Color wash, float topBlend) => new WatercolorRecipe
        {
            BaseColor = baseColor,
            WashColor = wash,
            ColorVariation = 0.25f,
            WashStrength = 0.14f,
            BloomStrength = 0.10f,
            PaperShow = 0f,
            PaperGrain = 0.02f,
            ShadowTint = new Color(0.30f, 0.42f, 0.72f),
            ShadeThreshold = 0.45f,
            PatchColor = new Color(0.05f, 0.14f, 0.32f),
            PatchCoverage = 0.10f,
            FleckDensity = 0f,
            DistanceWash = 1f,
            TopColor = new Color(0.93f, 0.97f, 1.0f),
            TopBlend = topBlend,
            TopScale = 1f,
            EdgeWobble = 0.02f,
            ShadowWobble = 0.02f,
            RimDarken = 0.15f,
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
