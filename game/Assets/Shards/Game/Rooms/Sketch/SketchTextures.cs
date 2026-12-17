using System;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 铅笔素描世界用的小纹理与网格:炭笔擦痕、排线阴影片、涂鸦圈、圆环与实线,全部运行时生成,不依赖美术资产。
    /// 纹理只提供 alpha 遮罩,颜色由材质 _Color 给出;地面四边形按米平铺 UV,放大后笔触密度不变。
    /// </summary>
    internal static class SketchTextures
    {
        /// <summary>实心遮罩:分道线、走廊引导线这类纯色细线用。</summary>
        public static Texture2D Solid()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                name = "Sketch Solid", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>炭笔擦痕:一团擦抹加十几道短促的划痕。</summary>
        public static Texture2D Smudge(int seed, int size = 64)
        {
            var alpha = new float[size * size];
            var random = new System.Random(seed);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var px = (x + 0.5f) / size - 0.5f;
                var py = (y + 0.5f) / size - 0.5f;
                var r = Mathf.Sqrt(px * px + py * py);
                alpha[y * size + x] = Mathf.Clamp01(0.95f - r * 2.4f) * 0.42f;
            }

            for (var i = 0; i < 16; i++)
            {
                var angle = (float)(random.NextDouble() * Math.PI * 2.0);
                var length = 0.12f + (float)random.NextDouble() * 0.26f;
                var cx = ((float)random.NextDouble() - 0.5f) * 0.34f;
                var cy = ((float)random.NextDouble() - 0.5f) * 0.34f;
                var dx = Mathf.Cos(angle) * length * 0.5f;
                var dy = Mathf.Sin(angle) * length * 0.5f;
                DrawSegment(alpha, size, new Vector2(cx - dx, cy - dy), new Vector2(cx + dx, cy + dy), 0.028f, 0.72f);
            }

            return Finish("Sketch Smudge " + seed, size, alpha, TextureWrapMode.Clamp);
        }

        /// <summary>排线阴影片:一组 45° 平行斜线,中间随机断开,可重复平铺。</summary>
        public static Texture2D Hatch(int seed, int size = 64)
        {
            var alpha = new float[size * size];
            var random = new System.Random(seed);
            const int count = 9;
            for (var i = 0; i < count; i++)
            {
                var offset = -0.5f + (i + 0.5f) / count;
                var t = -0.5f;
                while (t < 0.5f)
                {
                    var span = 0.14f + (float)random.NextDouble() * 0.3f;
                    var end = Mathf.Min(0.5f, t + span);
                    DrawSegment(alpha, size, new Vector2(t, t + offset), new Vector2(end, end + offset),
                        0.024f, 0.62f + (float)random.NextDouble() * 0.26f);
                    t = end + 0.05f + (float)random.NextDouble() * 0.08f;
                }
            }

            // 四边淡出,重复铺的时候接缝不显眼。
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var px = Mathf.Abs((x + 0.5f) / size - 0.5f) * 2f;
                var py = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                var edge = Mathf.Clamp01(Mathf.Max(px, py));
                alpha[y * size + x] *= 1f - edge * edge * 0.55f;
            }

            return Finish("Sketch Hatch " + seed, size, alpha, TextureWrapMode.Repeat);
        }

        /// <summary>地面涂鸦:一两圈不规则的椭圆圈,像铅笔随手画的。</summary>
        public static Texture2D Scribble(int seed, int size = 64)
        {
            var alpha = new float[size * size];
            var random = new System.Random(seed);
            var loops = 1 + random.Next(2);
            for (var loop = 0; loop < loops; loop++)
            {
                const int points = 22;
                var radiusX = 0.24f + (float)random.NextDouble() * 0.12f;
                var radiusY = 0.2f + (float)random.NextDouble() * 0.14f;
                var phase = (float)(random.NextDouble() * Math.PI * 2.0);
                var previous = Vector2.zero;
                for (var i = 0; i <= points; i++)
                {
                    var t = (float)i / points * Mathf.PI * 2f + phase;
                    var wobble = 0.9f + 0.2f * Mathf.Sin(t * 3f + loop);
                    var point = new Vector2(Mathf.Cos(t) * radiusX * wobble, Mathf.Sin(t) * radiusY * wobble);
                    if (i > 0) DrawSegment(alpha, size, previous, point, 0.02f, 0.7f);
                    previous = point;
                }
            }

            return Finish("Sketch Scribble " + seed, size, alpha, TextureWrapMode.Clamp);
        }

        /// <summary>圆环:天台停机坪标记这类圈线。</summary>
        public static Texture2D Ring(int seed, int size = 64)
        {
            var alpha = new float[size * size];
            const int points = 40;
            var previous = Vector2.zero;
            for (var i = 0; i <= points; i++)
            {
                var t = (float)i / points * Mathf.PI * 2f;
                var wobble = 1f + 0.035f * Mathf.Sin(t * 5f);
                var point = new Vector2(Mathf.Cos(t) * 0.4f * wobble, Mathf.Sin(t) * 0.4f * wobble);
                if (i > 0) DrawSegment(alpha, size, previous, point, 0.022f, 0.75f);
                previous = point;
            }

            return Finish("Sketch Ring " + seed, size, alpha, TextureWrapMode.Clamp);
        }

        /// <summary>平铺在地面的四边形网格(法线朝上)。<paramref name="tileMeters"/> 大于 0 时每 tileMeters 米重复一次 UV。</summary>
        public static Mesh Quad(float sizeX, float sizeZ, float tileMeters)
        {
            var hx = sizeX * 0.5f;
            var hz = sizeZ * 0.5f;
            var mesh = new Mesh { name = "Sketch Quad" };
            mesh.SetVertices(new[]
            {
                new Vector3(-hx, 0f, -hz), new Vector3(-hx, 0f, hz), new Vector3(hx, 0f, hz), new Vector3(hx, 0f, -hz),
            });
            if (tileMeters > 0f)
            {
                var ux = sizeX / tileMeters;
                var uz = sizeZ / tileMeters;
                mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, uz), new Vector2(ux, uz), new Vector2(ux, 0f) });
            }
            else
            {
                mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            }

            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void DrawSegment(float[] alpha, int size, Vector2 a, Vector2 b, float width, float strength)
        {
            var abx = b.x - a.x;
            var aby = b.y - a.y;
            var lengthSq = abx * abx + aby * aby;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var px = (x + 0.5f) / size - 0.5f;
                var py = (y + 0.5f) / size - 0.5f;
                var t = lengthSq > 1e-8f ? Mathf.Clamp01(((px - a.x) * abx + (py - a.y) * aby) / lengthSq) : 0f;
                var dx = px - (a.x + abx * t);
                var dy = py - (a.y + aby * t);
                var value = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / width) * strength;
                var index = y * size + x;
                if (value > alpha[index]) alpha[index] = value;
            }
        }

        private static Texture2D Finish(string name, int size, float[] alpha, TextureWrapMode wrap)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name, wrapMode = wrap, filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (var i = 0; i < pixels.Length; i++)
            {
                var a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[i]) * 255f);
                pixels[i] = new Color32(255, 255, 255, a);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
