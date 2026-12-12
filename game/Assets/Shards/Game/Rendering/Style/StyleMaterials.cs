using UnityEngine;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 材质槽(design.md D16):场景里的东西不直接指定材质,而是说"我是哪一类东西",
    /// 由当前世界的风格档案给出这一类在该画风下的材质。换世界时同一个敌人、同一面墙自动换肤。
    /// 可读性元素(预警、投射物、轨迹、拾取高亮)不在这里:它们的颜色来自全局色表,不随画风变化。
    /// </summary>
    public enum StyleSlot
    {
        /// <summary>玩家角色的身体。各部位的颜色来自模型的顶点色。</summary>
        CharacterBody,

        /// <summary>武器模型。</summary>
        Weapon,

        /// <summary>通用敌人的身体。</summary>
        EnemyBody,

        /// <summary>敌人身上的点缀(眼睛、弱点标识)。</summary>
        EnemyAccent,

        /// <summary>精英敌人的固定标记。</summary>
        EliteMarker,

        /// <summary>Boss 的身体。</summary>
        BossBody,

        /// <summary>地面。</summary>
        Ground,

        /// <summary>墙与掩体。</summary>
        Wall,

        /// <summary>平台与台阶的顶面等人造地面。</summary>
        Platform,

        /// <summary>一般道具。</summary>
        Prop,

        /// <summary>石头。</summary>
        Rock,

        /// <summary>木头(树干、木桩、旗杆)。</summary>
        Wood,

        /// <summary>树冠与灌木。</summary>
        Foliage,

        /// <summary>草丛。</summary>
        Grass,

        /// <summary>布(旗帜)。</summary>
        Cloth,

        /// <summary>远景(远山)。</summary>
        Distant,
    }

    /// <summary>一个材质槽在某个画风下的做法:用哪个着色器、填哪些参数。纯数据,不持有 Unity 对象。</summary>
    public abstract class StyleMaterialRecipe
    {
        /// <summary>这个做法是否带反向外壳描边(带的话,绑定的网格需要平滑法线,见 <see cref="OutlineMeshes"/>)。</summary>
        public abstract bool HasOutline { get; }

        internal abstract Material CreateMaterial(Texture paperNoise);

        protected static readonly int PaperNoiseId = Shader.PropertyToID("_PaperNoise");
    }

    /// <summary>赛璐璐着色器(<c>Shards/Cel</c>)的参数:角色与敌人。</summary>
    public sealed class CelRecipe : StyleMaterialRecipe
    {
        /// <summary>底色;与顶点色、底图相乘。</summary>
        public Color BaseColor = Color.white;

        /// <summary>可选的底图。</summary>
        public Texture BaseMap;

        /// <summary>顶点色参与的程度(0 = 只用底色)。</summary>
        public float VertexColorAmount = 1f;

        /// <summary>阴影色:阴影处的颜色 = 底色 × 这个颜色。田园是偏蓝紫。</summary>
        public Color ShadowTint = new Color(0.58f, 0.55f, 0.82f);

        /// <summary>色阶数:2 或 3。</summary>
        public int ToneSteps = 3;

        public float ShadowThreshold = 0.42f;
        public float MidThreshold = 0.6f;
        public float MidBlend = 0.55f;
        public float StepSoftness = 0.012f;
        public bool ReceiveShadows = true;

        /// <summary>自发光(眼睛、标记)。</summary>
        public Color Emission = Color.black;

        /// <summary>描边色。田园是深棕。</summary>
        public Color OutlineColor = new Color(0.24f, 0.14f, 0.08f);

        /// <summary>描边宽度,以 1080p 下的像素计;0 = 不描边。</summary>
        public float OutlineWidth = 2.2f;

        /// <summary>描边在世界空间的宽度上限(米)。</summary>
        public float OutlineMaxWorld = 0.04f;

        public float PaperGrain = 0.05f;

        public override bool HasOutline => OutlineWidth > 0f;

        internal override Material CreateMaterial(Texture paperNoise)
        {
            var material = new Material(ShardsShaders.Cel);
            material.SetColor("_BaseColor", BaseColor);
            if (BaseMap != null)
            {
                material.SetTexture("_BaseMap", BaseMap);
            }

            material.SetFloat("_VertexColorAmount", VertexColorAmount);
            material.SetColor("_ShadowTint", ShadowTint);
            material.SetFloat("_ToneSteps", Mathf.Clamp(ToneSteps, 2, 3));
            material.SetFloat("_ShadowThreshold", ShadowThreshold);
            material.SetFloat("_MidThreshold", MidThreshold);
            material.SetFloat("_MidBlend", MidBlend);
            material.SetFloat("_StepSoftness", StepSoftness);
            material.SetFloat("_ReceiveShadows", ReceiveShadows ? 1f : 0f);
            material.SetColor("_EmissionColor", Emission);
            material.SetColor("_OutlineColor", OutlineColor);
            material.SetFloat("_OutlineWidth", OutlineWidth);
            material.SetFloat("_OutlineMaxWorld", OutlineMaxWorld);
            material.SetFloat("_PaperGrain", PaperGrain);
            material.SetTexture(PaperNoiseId, paperNoise);
            return material;
        }
    }

    /// <summary>水彩感场景着色器(<c>Shards/Watercolor</c>)的参数:地面、墙、道具、植被。</summary>
    public sealed class WatercolorRecipe : StyleMaterialRecipe
    {
        /// <summary>主颜料色。</summary>
        public Color BaseColor = new Color(0.6f, 0.72f, 0.42f);

        /// <summary>第二种颜料色;低频噪声让颜色在两者之间摆动。</summary>
        public Color WashColor = new Color(0.5f, 0.66f, 0.4f);

        public float ColorVariation = 0.7f;

        /// <summary>洗色噪声的尺度:每多少米重复一次。</summary>
        public float WashScale = 9f;

        public float WashStrength = 0.18f;

        /// <summary>沿物体高度渐变到的顶部色及其程度。</summary>
        public Color TopColor = Color.white;

        public float TopBlend;
        public float TopScale = 1f;

        /// <summary>阴影色:阴影处的颜色 = 颜料色 × 这个颜色。</summary>
        public Color ShadowTint = new Color(0.6f, 0.64f, 0.86f);

        public float ShadeThreshold = 0.5f;
        public float ShadeSoftness = 0.22f;
        public float EdgeWobble = 0.12f;
        public float ShadowWobble = 0.07f;
        public float EdgeDarken = 0.2f;
        public float BloomStrength = 0.16f;
        public float RimDarken = 0.18f;
        public Color PaperColor = new Color(0.98f, 0.96f, 0.9f);
        public float PaperShow = 0.14f;
        public float PaperGrain = 0.1f;

        /// <summary>斑块(泥地、苔):噪声高处换成这种颜料;覆盖率 0 = 没有。</summary>
        public Color PatchColor = new Color(0.62f, 0.5f, 0.34f);

        public float PatchCoverage;

        /// <summary>地面上的小色点(野花):三种颜色与密度;密度 0 = 没有。只画在朝上的面上。</summary>
        public Color FleckColorA = Color.white;

        public Color FleckColorB = new Color(0.98f, 0.82f, 0.25f);
        public Color FleckColorC = new Color(0.9f, 0.3f, 0.25f);
        public float FleckDensity;
        public float FleckSize = 0.07f;

        /// <summary>远景洗色的程度(1 = 按环境设置,0 = 不洗)。</summary>
        public float DistanceWash = 1f;

        public override bool HasOutline => false;

        internal override Material CreateMaterial(Texture paperNoise)
        {
            var material = new Material(ShardsShaders.Watercolor);
            material.SetColor("_BaseColor", BaseColor);
            material.SetColor("_WashColor", WashColor);
            material.SetFloat("_ColorVariation", ColorVariation);
            material.SetFloat("_WashScale", WashScale);
            material.SetFloat("_WashStrength", WashStrength);
            material.SetColor("_TopColor", TopColor);
            material.SetFloat("_TopBlend", TopBlend);
            material.SetFloat("_TopScale", TopScale);
            material.SetColor("_ShadowTint", ShadowTint);
            material.SetFloat("_ShadeThreshold", ShadeThreshold);
            material.SetFloat("_ShadeSoftness", ShadeSoftness);
            material.SetFloat("_EdgeWobble", EdgeWobble);
            material.SetFloat("_ShadowWobble", ShadowWobble);
            material.SetFloat("_EdgeDarken", EdgeDarken);
            material.SetFloat("_BloomStrength", BloomStrength);
            material.SetFloat("_RimDarken", RimDarken);
            material.SetColor("_PaperColor", PaperColor);
            material.SetFloat("_PaperShow", PaperShow);
            material.SetFloat("_PaperGrain", PaperGrain);
            material.SetColor("_PatchColor", PatchColor);
            material.SetFloat("_PatchCoverage", PatchCoverage);
            material.SetColor("_FleckColorA", FleckColorA);
            material.SetColor("_FleckColorB", FleckColorB);
            material.SetColor("_FleckColorC", FleckColorC);
            material.SetFloat("_FleckDensity", FleckDensity);
            material.SetFloat("_FleckSize", FleckSize);
            material.SetFloat("_DistanceWash", DistanceWash);
            material.SetTexture(PaperNoiseId, paperNoise);
            return material;
        }
    }
}
