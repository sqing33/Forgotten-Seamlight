using UnityEngine;

namespace Shards.Game.Rendering.Readability
{
    /// <summary>可读性元素用到的程序化网格。返回的网格归调用方所有,不用时要销毁。</summary>
    public static class ReadabilityMeshes
    {
        /// <summary>贴地标记的方片:物体空间 XZ 平面、边长 1、中心在原点、法线朝上。</summary>
        public static Mesh CreateGroundQuad()
        {
            var mesh = new Mesh { name = "Readability Ground Quad" };
            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, -0.5f),
            });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            // 形状顶到方片边上,包围盒留一点余量给着色器里的深度偏移。
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 0.1f, 1f));
            return mesh;
        }

        /// <summary>
        /// 一段弧形的带子(刀光、斩击弧):在物体空间 XZ 平面上绕原点从 <paramref name="startDegrees"/> 扫到
        /// <paramref name="endDegrees"/>(0 度是 +Z,正方向朝 +X)。uv.x 沿扫动方向:扫动的终点(最新的位置)是 0,
        /// 起点(最旧的位置)是 1;uv.y 从内半径到外半径。配合 ReadabilityTrail 着色器使用。
        /// </summary>
        public static Mesh CreateArcRibbon(float innerRadius, float outerRadius, float startDegrees, float endDegrees, int segments = 24)
        {
            segments = Mathf.Max(2, segments);
            var vertices = new Vector3[(segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];

            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var angle = Mathf.Lerp(startDegrees, endDegrees, t) * Mathf.Deg2Rad;
                var direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                vertices[i * 2] = direction * innerRadius;
                vertices[i * 2 + 1] = direction * outerRadius;
                normals[i * 2] = Vector3.up;
                normals[i * 2 + 1] = Vector3.up;
                uvs[i * 2] = new Vector2(1f - t, 0f);
                uvs[i * 2 + 1] = new Vector2(1f - t, 1f);
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 2;
                triangles[i * 6] = a;
                triangles[i * 6 + 1] = a + 1;
                triangles[i * 6 + 2] = a + 3;
                triangles[i * 6 + 3] = a;
                triangles[i * 6 + 4] = a + 3;
                triangles[i * 6 + 5] = a + 2;
            }

            var mesh = new Mesh { name = "Readability Arc Ribbon" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
