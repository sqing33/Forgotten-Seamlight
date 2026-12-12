using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 角色身体与手持武器的材质从这里来——全工程只有这一个出处。
    /// 现在用 URP Lit 加调色板贴图(每个面取调色板上的一块纯色);赛璐璐着色器(design.md D16,任务 10.3)到位后,
    /// 只改 <see cref="CreateBody"/> 的实现即可,角色的搭建与动画代码不用动。
    /// </summary>
    public static class CharacterMaterials
    {
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int Metallic = Shader.PropertyToID("_Metallic");

        /// <summary>创建一份身体(或手持武器)材质。</summary>
        /// <param name="shader">绑定数据里登记的着色器;为空时退回到 URP Lit。</param>
        /// <param name="palette">调色板贴图。</param>
        /// <param name="name">材质名,只用于调试。</param>
        public static Material CreateBody(Shader shader, Texture palette, string name)
        {
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            var material = new Material(shader) { name = name };
            material.SetTexture(BaseMap, palette);
            material.SetColor(BaseColor, Color.white);
            material.SetFloat(Smoothness, 0f);
            material.SetFloat(Metallic, 0f);
            return material;
        }
    }
}
