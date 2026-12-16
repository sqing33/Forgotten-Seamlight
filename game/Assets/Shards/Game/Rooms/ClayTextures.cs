using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黏土世界专属的程序化贴图:盘泥层纹、指纹抹痕与砂粒斑点。
    /// 全部是近白灰度,由材质颜色染色;格点坐标回绕,四边无缝可平铺。
    /// 贴图归创建方所有,用完显式销毁,不进资产库。
    /// </summary>
    internal static class ClayTextures
    {
        /// <summary>盘泥层纹 + 指纹抹痕:给围墙、掩体和泥团用,横向层线被噪声扭出手作的感觉。</summary>
        public static Texture2D Coil(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var texture = NewTexture(size, $"Clay Coil {seed}");
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                // 层线:沿 v 的正弦带,相位被大尺度噪声扰动,像一圈圈手盘的泥条。
                var drift = noise[y * size + (size >> 1)] * 3.2f;
                var band = 0.5f + 0.5f * Mathf.Sin(y * (Mathf.PI * 2f * 7f / size) + drift);
                for (var x = 0; x < size; x++)
                {
                    var n = noise[y * size + x];
                    var shade = 0.90f + 0.09f * n - 0.085f * band * (0.35f + 0.65f * n);
                    shade -= Smudge(x, y, size, seed) * 0.05f;
                    pixels[y * size + x] = new Color(shade, shade * 0.985f, shade * 0.96f, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>砂粒斑点 + 浅坑:给夯土地面用,比层纹更碎。</summary>
        public static Texture2D Speckle(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 5);
            var texture = NewTexture(size, $"Clay Speckle {seed}");
            var pixels = new Color[size * size];
            var random = new System.Random(seed * 31 + 7);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var n = noise[y * size + x];
                    var shade = 0.92f + 0.07f * n;
                    // 稀疏的深色砂粒与浅色云斑。
                    if (random.NextDouble() < 0.012) shade -= 0.10f;
                    else if (random.NextDouble() < 0.010) shade += 0.06f;
                    shade -= Smudge(x, y, size, seed + 991) * 0.04f;
                    pixels[y * size + x] = new Color(shade, shade * 0.99f, shade * 0.97f, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>多倍频格点值噪声;格点坐标回绕,贴图四边无缝。</summary>
        private static float[] ValueNoise(int size, int seed, int octaves)
        {
            var result = new float[size * size];
            var random = new System.Random(seed);
            var amplitudeTotal = 0f;
            for (var octave = 0; octave < octaves; octave++)
            {
                var cells = 4 << octave;
                var amplitude = 1f / (1 << octave);
                amplitudeTotal += amplitude;
                var lattice = new float[cells * cells];
                for (var i = 0; i < lattice.Length; i++)
                {
                    lattice[i] = (float)random.NextDouble();
                }
                for (var y = 0; y < size; y++)
                {
                    var fy = y * cells / (float)size;
                    var y0 = Mathf.FloorToInt(fy);
                    var y1 = (y0 + 1) % cells;
                    var ty = Smooth(fy - y0);
                    for (var x = 0; x < size; x++)
                    {
                        var fx = x * cells / (float)size;
                        var x0 = Mathf.FloorToInt(fx);
                        var x1 = (x0 + 1) % cells;
                        var tx = Smooth(fx - x0);
                        var lower = Mathf.Lerp(lattice[y0 * cells + (x0 % cells)], lattice[y0 * cells + (x1 % cells)], tx);
                        var upper = Mathf.Lerp(lattice[y1 * cells + (x0 % cells)], lattice[y1 * cells + (x1 % cells)], tx);
                        result[y * size + x] += Mathf.Lerp(lower, upper, ty) * amplitude;
                    }
                }
            }
            for (var i = 0; i < result.Length; i++)
            {
                result[i] /= amplitudeTotal;
            }
            return result;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        /// <summary>几处固定的椭圆浅坑(指纹抹痕),位置由种子决定;距离按贴图尺寸回绕。</summary>
        private static float Smudge(int x, int y, int size, int seed)
        {
            var random = new System.Random(seed * 131 + 17);
            var total = 0f;
            for (var i = 0; i < 5; i++)
            {
                var cx = random.NextDouble() * size;
                var cy = random.NextDouble() * size;
                var rx = size * (0.05 + 0.05 * random.NextDouble());
                var ry = rx * (0.5 + random.NextDouble());
                var dx = x - cx;
                var dy = y - cy;
                if (dx > size * 0.5) dx -= size;
                if (dx < -size * 0.5) dx += size;
                if (dy > size * 0.5) dy -= size;
                if (dy < -size * 0.5) dy += size;
                dx /= rx;
                dy /= ry;
                var d = (float)(dx * dx + dy * dy);
                if (d < 2.25f) total += Mathf.Exp(-d);
            }
            return Mathf.Min(1f, total);
        }

        private static Texture2D NewTexture(int size, string name)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
        }
    }
}
