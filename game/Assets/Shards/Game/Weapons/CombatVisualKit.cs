using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Weapons
{
    /// <summary>
    /// 战斗表现用的小工具(任务 8.6–8.8):刀光、命中特效、受击提示这些不是基础几何体的地方,
    /// 需要自己建材质。做法与 <see cref="Shards.Game.Presentation.PrimitiveKit"/> 一致——不按名字猜工程用的是哪套管线:
    /// 先从工程里已经在用的材质复制一份,再把颜色换成表现需要的颜色。
    /// </summary>
    public static class CombatVisualKit
    {
        /// <summary>刀光、剑气、特效共用的亮色。饱和度高、与田园色表差得远,截图里数像素时容易认出来。</summary>
        public static readonly Color TrailColor = new Color(0.45f, 0.92f, 1f);

        /// <summary>火焰附魔的轨迹颜色。</summary>
        public static readonly Color FireColor = new Color(1f, 0.55f, 0.18f);

        /// <summary>冰霜附魔的轨迹颜色。</summary>
        public static readonly Color FrostColor = new Color(0.55f, 0.85f, 1f);

        /// <summary>命中特效的颜色。</summary>
        public static readonly Color HitColor = new Color(1f, 0.93f, 0.55f);

        /// <summary>击杀特效的颜色。</summary>
        public static readonly Color KillColor = new Color(1f, 0.68f, 0.28f);

        /// <summary>玩家受击时屏幕边缘的颜色。</summary>
        public static readonly Color HurtColor = new Color(0.85f, 0.12f, 0.12f);

        /// <summary>一份带颜色的材质,给不是基础几何体的渲染器(刀光、屏幕边缘提示)用。用完由调用方销毁。</summary>
        public static Material CreateMaterial(Color color)
        {
            return new Material(Shader.Find(UnlitShader) ?? Shader.Find(FallbackShader))
            {
                name = "Combat Visual " + ColorUtility.ToHtmlStringRGB(color),
                color = color,
            };
        }

        /// <summary>
        /// 一份透明材质:刀的轨迹、受击时的屏幕边缘提示要能盖在别的画面上。
        /// 先按 URP 的 Unlit 配好透明混合;找不到时退回到工程里的默认材质(不透明),表现还在,只是不做混合。
        /// </summary>
        public static Material CreateTransparentMaterial(Color color)
        {
            var shader = Shader.Find(UnlitShader);
            if (shader == null)
            {
                var fallback = Shards.Game.Presentation.PrimitiveKit.CreateMaterial(color);
                fallback.name = "Combat Visual (fallback) " + ColorUtility.ToHtmlStringRGB(color);
                return fallback;
            }

            var material = new Material(shader)
            {
                name = "Combat Visual Transparent " + ColorUtility.ToHtmlStringRGB(color),
                color = color,
            };

            // URP 的 Unlit:切到透明表面并关掉深度写入,才能叠在画面之上。
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            return material;
        }

        /// <summary>挑一份"看得见的亮色":同一个材质既可能是 Lit 也可能是 Unlit,颜色直接写进 _BaseColor 与 _Color。</summary>
        public static void SetColor(Material material, Color color)
        {
            if (material == null)
            {
                return;
            }

            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
        }

        private const string UnlitShader = "Universal Render Pipeline/Unlit";
        private const string FallbackShader = "Sprites/Default";
    }
}
