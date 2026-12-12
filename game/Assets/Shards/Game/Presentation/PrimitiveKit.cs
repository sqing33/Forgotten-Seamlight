using UnityEngine;

namespace Shards.Game.Presentation
{
    /// <summary>
    /// 用基础几何体拼占位表现的小工具(design.md D2:场景物体由代码创建,不用预制体)。
    /// </summary>
    public static class PrimitiveKit
    {
        /// <summary>
        /// 创建一个上了色的基础几何体。<paramref name="solid"/> 为假时去掉碰撞体,只留外观。
        /// </summary>
        public static GameObject Create(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Color color,
            bool solid)
        {
            var item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = localPosition;
            item.transform.localScale = localScale;
            if (!solid)
            {
                var collider = item.GetComponent<Collider>();
                if (collider != null)
                {
                    // 立即移除:同一帧里的物理查询不应该再碰到它。
                    Object.DestroyImmediate(collider);
                }
            }

            Tint(item.GetComponent<Renderer>(), color);
            return item;
        }

        /// <summary>
        /// 一份上了色的默认材质,给不是基础几何体的渲染器(线条等)用。做法同 <see cref="Tint"/>:
        /// 临时建一个基础几何体,复制它自带的默认材质,不依赖按名字查找着色器。用完由调用方销毁。
        /// </summary>
        public static Material CreateMaterial(Color color)
        {
            var template = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var material = new Material(template.GetComponent<Renderer>().sharedMaterial) { name = $"Placeholder {ColorUtility.ToHtmlStringRGB(color)}" };
            material.color = color;
            Object.DestroyImmediate(template);
            return material;
        }

        /// <summary>复制几何体自带的默认材质再改色,不依赖按名字查找着色器。</summary>
        public static void Tint(Renderer renderer, Color color)
        {
            var material = new Material(renderer.sharedMaterial) { name = $"Placeholder {ColorUtility.ToHtmlStringRGB(color)}" };
            material.color = color;
            renderer.sharedMaterial = material;
        }
    }
}
