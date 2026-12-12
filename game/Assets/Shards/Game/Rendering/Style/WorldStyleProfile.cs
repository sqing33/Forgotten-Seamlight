using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>一个世界的天空、环境光与主光设置(design.md D16)。纯数据。</summary>
    public sealed class WorldStyleEnvironment
    {
        // 天空(Shards/WatercolorSky)
        public Color SkyZenith = new Color(0.22f, 0.47f, 0.86f);
        public Color SkyHorizon = new Color(0.74f, 0.86f, 0.95f);
        public Color SkyBelowHorizon = new Color(0.62f, 0.74f, 0.66f);
        public Color CloudColor = new Color(1f, 0.99f, 0.96f);
        public Color CloudShade = new Color(0.7f, 0.76f, 0.9f);
        public float CloudCoverage = 0.48f;
        public float CloudScale = 1f;

        /// <summary>看不到天空的镜头(正交俯视)用的清屏色。</summary>
        public Color BackgroundColor = new Color(0.62f, 0.74f, 0.66f);

        // 环境光(三色)。本工程自己的两套受光着色器不读环境光,它们的阴影色在材质做法里;
        // 这里的设置给用 URP 自带着色器的物体用。
        public Color AmbientSky = new Color(0.62f, 0.7f, 0.86f);
        public Color AmbientEquator = new Color(0.6f, 0.62f, 0.6f);
        public Color AmbientGround = new Color(0.42f, 0.46f, 0.36f);

        // 主光
        public Color SunColor = new Color(1f, 0.97f, 0.9f);
        public float SunIntensity = 1f;
        public Vector3 SunEuler = new Vector3(48f, -38f, 0f);
        public float SunShadowStrength = 1f;

        // 远景洗色:距离镜头 Start 到 End 米之间,场景逐渐洗向这个颜色,最多洗到 Amount。
        public Color DistanceWashColor = new Color(0.72f, 0.83f, 0.93f);
        public float DistanceWashAmount = 0.85f;
        public float DistanceWashStart = 30f;
        public float DistanceWashEnd = 260f;
    }

    /// <summary>
    /// 世界风格档案(design.md D16):一个碎片世界的画风 = 材质槽 → 材质做法,加上天空、环境光与主光设置。
    /// 纯数据,不持有 Unity 对象;材质由 <see cref="WorldStyleService"/> 按需创建并缓存。
    /// 档案里没有、也不可能有可读性元素的颜色:那些只来自全局色表(<c>ReadabilityPalette</c>)。
    /// </summary>
    public sealed class WorldStyleProfile
    {
        private readonly Dictionary<StyleSlot, StyleMaterialRecipe> _slots;

        public WorldStyleProfile(string id, IReadOnlyDictionary<StyleSlot, StyleMaterialRecipe> slots, WorldStyleEnvironment environment)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("风格档案必须有 id。", nameof(id));
            }

            if (slots == null)
            {
                throw new ArgumentNullException(nameof(slots));
            }

            Id = id;
            _slots = new Dictionary<StyleSlot, StyleMaterialRecipe>();
            foreach (var pair in slots)
            {
                _slots[pair.Key] = pair.Value ?? throw new ArgumentException($"材质槽 {pair.Key} 的做法是空的。", nameof(slots));
            }

            Environment = environment ?? throw new ArgumentNullException(nameof(environment));
        }

        /// <summary>世界的稳定 id(与内容数据里的世界 id 一致,例如 <c>pastoral</c>)。</summary>
        public string Id { get; }

        public WorldStyleEnvironment Environment { get; }

        public IEnumerable<StyleSlot> Slots => _slots.Keys;

        public bool TryGetRecipe(StyleSlot slot, out StyleMaterialRecipe recipe) => _slots.TryGetValue(slot, out recipe);
    }
}
