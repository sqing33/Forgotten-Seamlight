using System;
using UnityEngine;

namespace Shards.Game.Rendering
{
    /// <summary>
    /// 在运行时用代码生成水彩与纸纹用的噪声贴图(design.md D2:不引入手工贴图资产)。
    /// 256×256、可平铺、线性空间,四个通道各是一种噪声,着色器里的用法见 ShardsPaper.hlsl:
    /// R 低频洗色,G 纸纹(高频),B 中频,A 与 R 无关的另一份低频。
    /// 同一个种子生成的内容逐字节相同。
    /// </summary>
    public static class PaperTextures
    {
        public const int Size = 256;
        public const int DefaultSeed = 20261212;

        public static Texture2D CreateNoise(int seed = DefaultSeed)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = "Shards Paper Noise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixels32(GenerateNoisePixels(seed));
            // 上传后不保留内存里的副本。
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>噪声贴图的像素(按行,<see cref="Size"/> × <see cref="Size"/>)。</summary>
        public static Color32[] GenerateNoisePixels(int seed = DefaultSeed)
        {
            var low = new float[Size * Size];
            var grain = new float[Size * Size];
            var mid = new float[Size * Size];
            var low2 = new float[Size * Size];

            var s = unchecked((uint)seed);
            for (var y = 0; y < Size; y++)
            {
                var v = y / (float)Size;
                for (var x = 0; x < Size; x++)
                {
                    var u = x / (float)Size;
                    var i = y * Size + x;
                    low[i] = Fbm(u, v, 3, 5, 0.5f, s + 11u);
                    low2[i] = Fbm(u, v, 4, 4, 0.55f, s + 23u);
                    mid[i] = Fbm(u, v, 7, 4, 0.5f, s + 37u);
                    // 纸纹:细碎的起伏加一点逐像素的白噪声,像冷压水彩纸的颗粒。
                    grain[i] = Fbm(u, v, 40, 3, 0.6f, s + 53u) + (Hash01((uint)x, (uint)y, s + 71u) - 0.5f) * 0.9f;
                }
            }

            Normalize(low);
            Normalize(grain);
            Normalize(mid);
            Normalize(low2);

            var pixels = new Color32[Size * Size];
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(ToByte(low[i]), ToByte(grain[i]), ToByte(mid[i]), ToByte(low2[i]));
            }

            return pixels;
        }

        private static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

        /// <summary>把数值搬到均值 0.5、±2.5 个标准差铺满 0..1 的范围。</summary>
        private static void Normalize(float[] values)
        {
            double sum = 0;
            for (var i = 0; i < values.Length; i++)
            {
                sum += values[i];
            }

            var mean = sum / values.Length;
            double variance = 0;
            for (var i = 0; i < values.Length; i++)
            {
                var d = values[i] - mean;
                variance += d * d;
            }

            var deviation = Math.Sqrt(variance / values.Length);
            var scale = deviation > 1e-9 ? 1.0 / (5.0 * deviation) : 0.0;
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = Mathf.Clamp01((float)(0.5 + (values[i] - mean) * scale));
            }
        }

        /// <summary>可平铺的分形噪声:每一层的周期都是整数,所以 0..1 的边界处无缝。</summary>
        private static float Fbm(float u, float v, int basePeriod, int octaves, float gain, uint seed)
        {
            var sum = 0f;
            var amplitude = 1f;
            var period = basePeriod;
            for (var octave = 0; octave < octaves; octave++)
            {
                sum += amplitude * Perlin(u * period, v * period, period, seed + (uint)octave * 101u);
                amplitude *= gain;
                period *= 2;
            }

            return sum;
        }

        private static float Perlin(float x, float y, int period, uint seed)
        {
            var x0 = Mathf.FloorToInt(x);
            var y0 = Mathf.FloorToInt(y);
            var fx = x - x0;
            var fy = y - y0;

            var a = Gradient(x0, y0, period, seed, fx, fy);
            var b = Gradient(x0 + 1, y0, period, seed, fx - 1f, fy);
            var c = Gradient(x0, y0 + 1, period, seed, fx, fy - 1f);
            var d = Gradient(x0 + 1, y0 + 1, period, seed, fx - 1f, fy - 1f);

            var sx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            var sy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
        }

        private static float Gradient(int latticeX, int latticeY, int period, uint seed, float dx, float dy)
        {
            var px = (uint)(((latticeX % period) + period) % period);
            var py = (uint)(((latticeY % period) + period) % period);
            var angle = Hash01(px, py, seed) * Mathf.PI * 2f;
            return Mathf.Cos(angle) * dx + Mathf.Sin(angle) * dy;
        }

        private static float Hash01(uint x, uint y, uint seed)
        {
            unchecked
            {
                var h = x * 0x9E3779B1u ^ (y * 0x85EBCA77u) ^ (seed * 0xC2B2AE3Du);
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h & 0xFFFFFFu) / (float)0x1000000;
            }
        }
    }
}
