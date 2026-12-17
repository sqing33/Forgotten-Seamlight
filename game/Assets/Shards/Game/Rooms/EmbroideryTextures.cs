using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 刺绣织锦世界专属的程序化贴图：经纬织纹、针脚走线、锦缎花纹。
    /// 全部是近白灰度，由材质颜色染色；图案周期整除贴图边长，四边无缝可平铺。
    /// 贴图归创建方所有，用完显式销毁，不进资产库。
    /// </summary>
    internal static class EmbroideryTextures
    {
        /// <summary>平纹织布：横竖丝线交叠压线，每 16 像素一个线格；给地面与围墙用。</summary>
        public static Texture2D Weave(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var texture = NewTexture(size, $"Embroidery Weave {seed}");
            var pixels = new Color[size * size];
            const int cell = 16;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var px = x % cell;
                    var py = y % cell;
                    var warpOnTop = ((x / cell) + (y / cell)) % 2 == 0;
                    var ridge = warpOnTop
                        ? 1f - Mathf.Abs(px - (cell - 1) * 0.5f) / ((cell - 1) * 0.5f)
                        : 1f - Mathf.Abs(py - (cell - 1) * 0.5f) / ((cell - 1) * 0.5f);
                    var shade = 0.80f + 0.15f * ridge + 0.07f * (noise[y * size + x] - 0.5f);
                    pixels[y * size + x] = new Color(shade, shade, shade, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>针脚走线：每 16 像素一行短针，相邻行错开半针；给布幅、掩体顶面用。</summary>
        public static Texture2D Stitch(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var texture = NewTexture(size, $"Embroidery Stitch {seed}");
            var pixels = new Color[size * size];
            const int row = 16;
            const int dash = 24;
            const int run = 16;
            for (var y = 0; y < size; y++)
            {
                var r = y / row;
                var inRow = y % row;
                var offset = (r % 2) * (dash / 2);
                for (var x = 0; x < size; x++)
                {
                    var d = (x + offset) % dash;
                    float shade;
                    if (d < run)
                    {
                        var head = Mathf.Abs(d - (run - 1) * 0.5f) / ((run - 1) * 0.5f);
                        shade = 0.94f - 0.08f * head;
                    }
                    else
                    {
                        shade = 0.78f;
                    }
                    if (inRow < 6) shade -= 0.05f;
                    shade += 0.05f * (noise[y * size + x] - 0.5f);
                    pixels[y * size + x] = new Color(shade, shade, shade, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>锦缎花纹：菱形格描线；给平台顶面与布幅中心用。</summary>
        public static Texture2D Brocade(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var texture = NewTexture(size, $"Embroidery Brocade {seed}");
            var pixels = new Color[size * size];
            const int period = 64;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (x + y) % period;
                    var v = (x - y + period * 2) % period;
                    var du = Mathf.Abs(u - (period - 1) * 0.5f) / ((period - 1) * 0.5f);
                    var dv = Mathf.Abs(v - (period - 1) * 0.5f) / ((period - 1) * 0.5f);
                    var diamond = Mathf.Max(du, dv);
                    var ring = 1f - Mathf.Abs(diamond - 0.62f) * 3.2f;
                    var shade = 0.84f + 0.12f * Mathf.Clamp01(ring) + 0.06f * (noise[y * size + x] - 0.5f);
                    pixels[y * size + x] = new Color(shade, shade, shade, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static Texture2D NewTexture(int size, string name) =>
            new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 8,
            };

        private static float[] ValueNoise(int size, int seed, int octaves)
        {
            var result = new float[size * size];
            var random = new System.Random(seed);
            var amplitude = 0.5f;
            var total = 0f;
            for (var o = 0; o < octaves; o++)
            {
                var cells = 4 << o;
                var grid = new float[cells * cells];
                for (var i = 0; i < grid.Length; i++) grid[i] = (float)random.NextDouble();
                for (var y = 0; y < size; y++)
                {
                    var gy = y * cells / (float)size;
                    var y0 = (int)gy;
                    var fy = gy - y0;
                    fy = fy * fy * (3f - 2f * fy);
                    var y1 = (y0 + 1) % cells;
                    for (var x = 0; x < size; x++)
                    {
                        var gx = x * cells / (float)size;
                        var x0 = (int)gx;
                        var fx = gx - x0;
                        fx = fx * fx * (3f - 2f * fx);
                        var x1 = (x0 + 1) % cells;
                        var a = Mathf.Lerp(grid[y0 * cells + x0], grid[y0 * cells + x1], fx);
                        var b = Mathf.Lerp(grid[y1 * cells + x0], grid[y1 * cells + x1], fx);
                        result[y * size + x] += Mathf.Lerp(a, b, fy) * amplitude;
                    }
                }
                total += amplitude;
                amplitude *= 0.5f;
            }
            for (var i = 0; i < result.Length; i++) result[i] /= total;
            return result;
        }
    }
}
