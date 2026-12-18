using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using UnityEngine;

namespace Shards.Game.Projectiles
{
    /// <summary>
    /// 投射物与范围效果的外观绑定(任务 8.8):按规则核心请求里的表现标识 <see cref="ProjectileSpec.Visual"/> 挑选形状与颜色。
    /// 剑气是一道横着的斩击、飞刃是细长的刃、蓄能弹是粗弹、冲击波是一圈扩散的环——
    /// 用的是同一套几何体加材质,没有额外的美术资源(design.md D1、D4)。
    /// 没有登记的标识用占位表现,只在第一次遇到时打一行日志。
    /// </summary>
    public sealed class ProjectileVisualPreset
    {
        public ProjectileVisualPreset(Color color, Vector3 scale, float spinDegreesPerSecond = 0f)
        {
            Color = color;
            Scale = scale;
            SpinDegreesPerSecond = spinDegreesPerSecond;
        }

        /// <summary>这个标识的颜色。</summary>
        public Color Color { get; }

        /// <summary>外观相对判定半径的缩放(判定半径 × 这里的倍数)。剑气横着、飞刃细长,所以不是等比。</summary>
        public Vector3 Scale { get; }

        /// <summary>每秒绕竖直轴自转的角度(度);0 表示不转。</summary>
        public float SpinDegreesPerSecond { get; }
    }

    /// <summary>表现标识到外观的对照表。</summary>
    public static class ProjectileVisuals
    {
        private static readonly Dictionary<string, ProjectileVisualPreset> Presets = new Dictionary<string, ProjectileVisualPreset>
        {
            // 剑气:一道扁而宽的斩击,沿飞行方向拉长;终点飞出的那道比分裂模组的小斩击更大更长。
            [EffectVisuals.SwordWave] = new ProjectileVisualPreset(new Color(0.55f, 0.95f, 1f), new Vector3(2.6f, 0.35f, 0.55f), 540f),
            [EffectVisuals.SmallSlash] = new ProjectileVisualPreset(new Color(0.70f, 0.95f, 1f), new Vector3(1.8f, 0.3f, 0.4f), 420f),

            // 飞刃:细长的刃,飞行时自转。
            [EffectVisuals.FlyingBlade] = new ProjectileVisualPreset(new Color(0.85f, 0.95f, 1f), new Vector3(0.45f, 0.18f, 2.2f), 720f),

            // 枪的普攻与蓄能弹:小弹、粗弹。
            ["bullet"] = new ProjectileVisualPreset(new Color(0.55f, 0.9f, 1f), new Vector3(1f, 1f, 1.6f)),
            ["bullet_heavy"] = new ProjectileVisualPreset(new Color(1f, 0.72f, 0.35f), new Vector3(1.2f, 1.2f, 1.5f)),
            ["charged"] = new ProjectileVisualPreset(new Color(0.85f, 0.75f, 1f), new Vector3(1.4f, 1.4f, 3.2f), 0f),
            ["charged_heavy"] = new ProjectileVisualPreset(new Color(1f, 0.62f, 0.85f), new Vector3(1.6f, 1.6f, 2.6f), 0f),

            // 分裂出的小弹/碎片。
            [EffectVisuals.Shard] = new ProjectileVisualPreset(new Color(0.8f, 0.9f, 1f), new Vector3(0.9f, 0.9f, 1.4f)),

            // WP-07 法杖元素弹:轻追踪的发光法球,余烬偏橙、霜纹偏青。
            ["arcane_bolt"] = new ProjectileVisualPreset(new Color(1f, 0.62f, 0.35f), new Vector3(1.5f, 1.5f, 1.8f), 180f),
            ["arcane_bolt_frost"] = new ProjectileVisualPreset(new Color(0.55f, 0.85f, 1f), new Vector3(1.3f, 1.3f, 1.7f), 180f),
        };

        /// <summary>范围效果的表现:冲击波、火焰与冰霜的爆开。</summary>
        private static readonly Dictionary<string, ProjectileVisualPreset> AreaPresets = new Dictionary<string, ProjectileVisualPreset>
        {
            [EffectVisuals.Shockwave] = new ProjectileVisualPreset(new Color(1f, 0.88f, 0.5f), Vector3.one),
            [EffectVisuals.FireBurst] = new ProjectileVisualPreset(new Color(1f, 0.5f, 0.18f), Vector3.one),
            [EffectVisuals.FrostBurst] = new ProjectileVisualPreset(new Color(0.55f, 0.85f, 1f), Vector3.one),

            // WP-07 棍棒砸地与法杖落点爆发、持续法阵。
            ["club_slam"] = new ProjectileVisualPreset(new Color(0.95f, 0.82f, 0.55f), Vector3.one),
            ["club_slam_heavy"] = new ProjectileVisualPreset(new Color(1f, 0.72f, 0.4f), Vector3.one),
            ["arcane_burst"] = new ProjectileVisualPreset(new Color(1f, 0.58f, 0.3f), Vector3.one),
            ["arcane_burst_frost"] = new ProjectileVisualPreset(new Color(0.55f, 0.82f, 1f), Vector3.one),
            ["rune_ember"] = new ProjectileVisualPreset(new Color(1f, 0.55f, 0.28f), Vector3.one),
            ["rune_frost"] = new ProjectileVisualPreset(new Color(0.5f, 0.78f, 1f), Vector3.one),
        };

        /// <summary>按表现标识取这份外观;没有登记时返回空。</summary>
        public static ProjectileVisualPreset Find(string visual)
        {
            if (string.IsNullOrEmpty(visual))
            {
                return null;
            }

            return Presets.TryGetValue(visual, out var preset) ? preset : null;
        }

        /// <summary>按范围效果的表现标识取外观;没有登记时返回空。</summary>
        public static ProjectileVisualPreset FindArea(string visual)
        {
            if (string.IsNullOrEmpty(visual))
            {
                return null;
            }

            return AreaPresets.TryGetValue(visual, out var preset) ? preset : null;
        }

        /// <summary>
        /// 附魔把玩家打出的攻击染成元素的颜色(任务 8.8"火焰与冰霜的轨迹外观")。
        /// 火焰优先于冰霜——同时有两种附魔时先是火。
        /// </summary>
        public static Color Tint(Color baseColor, CombatUnit owner)
        {
            if (owner == null || owner.Enchants == null)
            {
                return baseColor;
            }

            if (owner.Enchants.HasElement(Elements.Fire))
            {
                return Color.Lerp(baseColor, new Color(1f, 0.52f, 0.16f), 0.7f);
            }

            if (owner.Enchants.HasElement(Elements.Frost))
            {
                return Color.Lerp(baseColor, new Color(0.6f, 0.88f, 1f), 0.7f);
            }

            return baseColor;
        }
    }
}
