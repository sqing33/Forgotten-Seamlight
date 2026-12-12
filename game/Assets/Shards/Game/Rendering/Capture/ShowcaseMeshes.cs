using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering.Capture
{
    /// <summary>验收场景里替身敌人与草丛用的程序化网格。只是替身,不是游戏内容。</summary>
    internal static class ShowcaseMeshes
    {
        /// <summary>
        /// 把导入的测试角色转到"朝物体 +Z"所需的修正。模型在 Blender 里面朝 -Y,按"-Z 向前、Y 向上"导出,
        /// 进 Unity 之后面朝 -Z,所以要绕 Y 转半圈。
        /// </summary>
        public static readonly Quaternion CharacterModelFacing = Quaternion.Euler(0f, 180f, 0f);

        /// <summary>
        /// 毛团:半径约为 1 的球,表面细密地交错拉出毛尖,轮廓是参差的。
        /// 法线用球面的方向而不是毛尖的面法线,这样明暗仍是一个干净的球,只有轮廓带毛刺。
        /// </summary>
        public static Mesh CreateFuzzBall(int seed)
        {
            const int rings = 22;
            const int segments = 44;
            var random = new System.Random(seed * 7919 + 13);

            var vertices = new List<Vector3> { new Vector3(0f, 1.1f, 0f) };
            var normals = new List<Vector3> { Vector3.up };
            for (var ring = 1; ring < rings; ring++)
            {
                var polar = Mathf.PI * ring / rings;
                for (var segment = 0; segment < segments; segment++)
                {
                    var azimuth = Mathf.PI * 2f * (segment + (ring % 2) * 0.5f) / segments;
                    var direction = new Vector3(Mathf.Sin(polar) * Mathf.Cos(azimuth), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(azimuth));
                    var spike = segment % 2 == 0;
                    var length = spike
                        ? 1.1f + 0.2f * (float)random.NextDouble()
                        : 0.93f + 0.05f * (float)random.NextDouble();
                    // 下半部分收一点,坐在地上。
                    var squash = direction.y < 0f ? Mathf.Lerp(1f, 0.84f, -direction.y) : 1f;
                    vertices.Add(new Vector3(direction.x * length, direction.y * length * squash, direction.z * length));
                    normals.Add(direction);
                }
            }

            vertices.Add(new Vector3(0f, -0.84f, 0f));
            normals.Add(Vector3.down);
            var bottom = vertices.Count - 1;

            var triangles = new List<int>();
            for (var segment = 0; segment < segments; segment++)
            {
                var next = (segment + 1) % segments;
                triangles.Add(0);
                triangles.Add(1 + next);
                triangles.Add(1 + segment);

                var lastRing = 1 + (rings - 2) * segments;
                triangles.Add(bottom);
                triangles.Add(lastRing + segment);
                triangles.Add(lastRing + next);
            }

            for (var ring = 0; ring < rings - 2; ring++)
            {
                var upper = 1 + ring * segments;
                var lower = upper + segments;
                for (var segment = 0; segment < segments; segment++)
                {
                    var next = (segment + 1) % segments;
                    triangles.Add(upper + segment);
                    triangles.Add(upper + next);
                    triangles.Add(lower + segment);
                    triangles.Add(upper + next);
                    triangles.Add(lower + next);
                    triangles.Add(lower + segment);
                }
            }

            var mesh = new Mesh { name = "Showcase Fuzz Ball" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>一丛草:几片从同一点向外弯的尖叶,双面,高约 1。</summary>
        public static Mesh CreateGrassTuft(int seed)
        {
            const int blades = 6;
            const int steps = 3;
            var random = new System.Random(seed * 104729 + 7);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();

            for (var blade = 0; blade < blades; blade++)
            {
                var yaw = (blade + (float)random.NextDouble() * 0.7f) / blades * Mathf.PI * 2f;
                var outward = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var side = new Vector3(-outward.z, 0f, outward.x);
                var height = 0.65f + 0.45f * (float)random.NextDouble();
                var lean = 0.25f + 0.35f * (float)random.NextDouble();
                var width = 0.09f + 0.05f * (float)random.NextDouble();

                for (var face = 0; face < 2; face++)
                {
                    var start = vertices.Count;
                    for (var step = 0; step <= steps; step++)
                    {
                        var t = step / (float)steps;
                        var center = outward * (0.05f + lean * t * t) + Vector3.up * (height * t);
                        var halfWidth = width * (1f - t);
                        vertices.Add(center - side * halfWidth);
                        vertices.Add(center + side * halfWidth);
                        // 法线朝上偏外:草的明暗跟着地面走,不会一片亮一片暗。
                        var normal = (Vector3.up * 0.85f + outward * (face == 0 ? 0.35f : -0.35f)).normalized;
                        normals.Add(normal);
                        normals.Add(normal);
                    }

                    for (var step = 0; step < steps; step++)
                    {
                        var a = start + step * 2;
                        if (face == 0)
                        {
                            triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                        }
                        else
                        {
                            triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                        }
                    }
                }
            }

            var mesh = new Mesh { name = "Showcase Grass Tuft" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>菱形尖刺(八面体):硬边网格,宽 1、高 2,中心在原点。</summary>
        public static Mesh CreateDiamond()
        {
            var top = new Vector3(0f, 1f, 0f);
            var bottom = new Vector3(0f, -1f, 0f);
            var ring = new[]
            {
                new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, -0.5f),
            };

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (var i = 0; i < 4; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % 4];
                AddTriangle(vertices, triangles, top, b, a);
                AddTriangle(vertices, triangles, bottom, a, b);
            }

            var mesh = new Mesh { name = "Showcase Diamond" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddTriangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            var start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
        }
    }
}
