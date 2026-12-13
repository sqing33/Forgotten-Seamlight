using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>命中与受击只用局部网格,由玩家的反馈组件持有并释放。</summary>
    internal static class CombatPulseMeshes
    {
        public static Mesh Burst(int rays)
        {
            var vertices = new Vector3[rays * 4];
            var colors = new Color32[vertices.Length];
            var triangles = new int[rays * 6];
            for (var i = 0; i < rays; i++)
            {
                var axis = Quaternion.Euler(0f, 0f, 45f + 360f * i / rays) * Vector3.right;
                var side = new Vector3(-axis.y, axis.x, 0f) * 0.105f;
                var v = i * 4;
                // 中心留空。击杀增加四根短芒,不生成第二层闪光。
                vertices[v] = axis * 0.22f;
                vertices[v + 1] = axis * 0.48f + side;
                vertices[v + 2] = axis * (rays == 8 && i % 2 != 0 ? 0.74f : 1f);
                vertices[v + 3] = axis * 0.48f - side;
                for (var j = 0; j < 4; j++) colors[v + j] = Color.white;
                Quad(triangles, i * 6, v, v + 1, v + 2, v + 3);
            }

            return new Mesh { name = "Impact rays", vertices = vertices, colors32 = colors, triangles = triangles };
        }

        public static Mesh HurtFrame()
        {
            // 投影宽高归一化为 1。四角共顶点,不反复混合;从外向内 4.5% 高、2.5% 宽渐隐。
            var vertices = new Vector3[12];
            var colors = new Color32[12];
            var triangles = new int[48];
            for (var corner = 0; corner < 4; corner++)
            {
                var x = corner == 0 || corner == 3 ? -1f : 1f;
                var y = corner < 2 ? -1f : 1f;
                vertices[corner] = new Vector3(x * 0.5f, y * 0.5f);
                vertices[corner + 4] = new Vector3(x * 0.494f, y * 0.489f);
                vertices[corner + 8] = new Vector3(x * 0.475f, y * 0.455f);
                colors[corner] = Color.white;
                colors[corner + 4] = new Color32(255, 255, 255, 200);
                colors[corner + 8] = new Color32(255, 255, 255, 0);
                var next = (corner + 1) % 4;
                Quad(triangles, corner * 12, corner, next, next + 4, corner + 4);
                Quad(triangles, corner * 12 + 6, corner + 4, next + 4, next + 8, corner + 8);
            }

            return new Mesh { name = "Hurt rim", vertices = vertices, colors32 = colors, triangles = triangles };
        }

        private static void Quad(int[] indices, int index, int a, int b, int c, int d)
        {
            indices[index] = a;
            indices[index + 1] = b;
            indices[index + 2] = c;
            indices[index + 3] = a;
            indices[index + 4] = c;
            indices[index + 5] = d;
        }
    }
}
