using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黑板粉笔世界的程序化贴图:墨绿板面(粉笔灰 + 板擦拖痕)、板面墙、粉笔画框掩体与板擦擦痕贴片。
    /// 格点坐标回绕,四边无缝可平铺;贴图归创建方所有,用完显式销毁,不进资产库。
    /// </summary>
    internal static class ChalkboardTextures
    {
        /// <summary>墨绿板面基色。</summary>
        public static readonly Color BoardBase = new Color(0.105f, 0.215f, 0.180f, 1f);

        /// <summary>板擦擦淡后的灰绿。</summary>
        public static readonly Color BoardSmudge = new Color(0.300f, 0.425f, 0.368f, 1f);

        /// <summary>粉笔灰的白。</summary>
        public static readonly Color ChalkDust = new Color(0.860f, 0.900f, 0.870f, 1f);

        /// <summary>地面板面:墨绿底 + 粉笔灰噪点 + 横向板擦拖痕。512 见方,四边无缝。</summary>
        public static Texture2D Board(int seed, int size = 512)
        {
            var noise = ValueNoise(size, seed, 4);
            var streakNoise = ValueNoise(size, seed + 17, 3);
            var texture = NewTexture(size, $"Chalkboard Board {seed}", TextureWrapMode.Repeat);
            var pixels = new Color[size * size];
            var random = new System.Random(seed * 131 + 3);

            // 板擦拖痕:4 条横向宽带,沿 x 的正弦抖动;频率取整保证左右接缝连续,中心行按模回绕保证上下连续。
            var streaks = new float[4, 5];
            for (var s = 0; s < 4; s++)
            {
                streaks[s, 0] = (float)random.NextDouble() * size;
                streaks[s, 1] = size * (0.07f + 0.07f * (float)random.NextDouble());
                streaks[s, 2] = 0.40f + 0.40f * (float)random.NextDouble();
                streaks[s, 3] = (float)(random.NextDouble() * System.Math.PI * 2.0);
                streaks[s, 4] = 1f + random.Next(2);
            }

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var idx = y * size + x;
                    var n = noise[idx];
                    var c = BoardBase * (0.86f + 0.28f * n);
                    var smudge = 0f;
                    for (var s = 0; s < 4; s++)
                    {
                        var dy = Mathf.Abs(y - streaks[s, 0]);
                        if (dy > size * 0.5f) dy = size - dy;
                        var wobble = Mathf.Abs(Mathf.Sin(x * (Mathf.PI * 2f * streaks[s, 4] / size) + streaks[s, 3])) * size * 0.022f;
                        var edge = 1f - Mathf.SmoothStep(streaks[s, 1] * 0.45f, streaks[s, 1], dy + wobble);
                        var weight = edge * streaks[s, 2];
                        if (weight > smudge) smudge = weight;
                    }

                    smudge *= 0.45f + 0.55f * streakNoise[idx];
                    c = Color.Lerp(c, BoardSmudge * (0.80f + 0.40f * n), Mathf.Clamp01(smudge) * 0.62f);
                    if (random.NextDouble() < 0.0014)
                    {
                        c = Color.Lerp(c, ChalkDust, 0.14f + 0.30f * (float)random.NextDouble());
                    }

                    c.a = 1f;
                    pixels[idx] = c;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>板面墙:比地面更深一点的墨绿板面,拖痕更少,给围墙与内部墙用。</summary>
        public static Texture2D Wall(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var streakNoise = ValueNoise(size, seed + 29, 3);
            var texture = NewTexture(size, $"Chalkboard Wall {seed}", TextureWrapMode.Repeat);
            var pixels = new Color[size * size];
            var random = new System.Random(seed * 173 + 11);
            var baseColor = BoardBase * 0.84f;
            var streaks = new float[3, 5];
            for (var s = 0; s < 3; s++)
            {
                streaks[s, 0] = (float)random.NextDouble() * size;
                streaks[s, 1] = size * (0.05f + 0.05f * (float)random.NextDouble());
                streaks[s, 2] = 0.30f + 0.35f * (float)random.NextDouble();
                streaks[s, 3] = (float)(random.NextDouble() * System.Math.PI * 2.0);
                streaks[s, 4] = 1f + random.Next(2);
            }

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var idx = y * size + x;
                    var n = noise[idx];
                    var c = baseColor * (0.84f + 0.30f * n);
                    var smudge = 0f;
                    for (var s = 0; s < 3; s++)
                    {
                        var dy = Mathf.Abs(y - streaks[s, 0]);
                        if (dy > size * 0.5f) dy = size - dy;
                        var wobble = Mathf.Abs(Mathf.Sin(x * (Mathf.PI * 2f * streaks[s, 4] / size) + streaks[s, 3])) * size * 0.02f;
                        var edge = 1f - Mathf.SmoothStep(streaks[s, 1] * 0.4f, streaks[s, 1], dy + wobble);
                        var weight = edge * streaks[s, 2];
                        if (weight > smudge) smudge = weight;
                    }

                    smudge *= 0.4f + 0.6f * streakNoise[idx];
                    c = Color.Lerp(c, BoardSmudge * 0.82f * (0.80f + 0.40f * n), Mathf.Clamp01(smudge) * 0.5f);
                    if (random.NextDouble() < 0.001)
                    {
                        c = Color.Lerp(c, ChalkDust, 0.12f + 0.26f * (float)random.NextDouble());
                    }

                    c.a = 1f;
                    pixels[idx] = c;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>粉笔画框掩体:板面底 + 内缩的粉笔方框(线条带磨损断点),给课桌、储物柜、平台这类盒体用。</summary>
        public static Texture2D Cover(int seed, int size = 256)
        {
            var noise = ValueNoise(size, seed, 4);
            var lineNoise = ValueNoise(size, seed + 41, 2);
            var texture = NewTexture(size, $"Chalkboard Cover {seed}", TextureWrapMode.Repeat);
            var pixels = new Color[size * size];
            const int inset = 22;
            var hi = size - 1 - inset;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var idx = y * size + x;
                    var n = noise[idx];
                    var c = BoardBase * (0.82f + 0.30f * n);
                    var haze = Mathf.Clamp01((lineNoise[idx] - 0.50f) * 3f);
                    c = Color.Lerp(c, BoardSmudge * (0.80f + 0.40f * n), haze * 0.22f);
                    var inside = x >= inset && x <= hi && y >= inset && y <= hi;
                    if (inside)
                    {
                        var edge = Mathf.Min(Mathf.Min(x - inset, hi - x), Mathf.Min(y - inset, hi - y));
                        if (edge <= 5f && lineNoise[idx] > 0.24f)
                        {
                            var strength = Mathf.Clamp01((6f - edge) / 3f) * (0.55f + 0.45f * lineNoise[idx]);
                            c = Color.Lerp(c, ChalkDust, 0.72f * strength);
                        }
                    }

                    c.a = 1f;
                    pixels[idx] = c;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>板擦擦痕贴片:浅灰绿的软边拖擦纹,带 alpha,给半透明地面贴片用。</summary>
        public static Texture2D Smudge(int seed, int size = 128)
        {
            var noise = ValueNoise(size, seed, 3);
            var texture = NewTexture(size, $"Chalkboard Smudge {seed}", TextureWrapMode.Clamp);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var idx = y * size + x;
                    var u = (x + 0.5f) / size * 2f - 1f;
                    var v = (y + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(u * u + v * v * 1.35f);
                    var edge = 1f - Mathf.SmoothStep(0.35f, 0.92f, r);
                    var streak = 0.55f + 0.45f * Mathf.Sin(v * Mathf.PI * 2f * 5f + noise[idx] * 3f);
                    var alpha = Mathf.Clamp01(edge * (0.30f + 0.45f * streak) * (0.55f + 0.45f * noise[idx])) * 0.34f;
                    pixels[idx] = new Color(0.82f, 0.88f, 0.84f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static Texture2D NewTexture(int size, string name, TextureWrapMode wrap)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Bilinear,
            };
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
                    var ty = fy - y0;
                    var y1 = (y0 + 1) % cells;
                    ty = ty * ty * (3f - 2f * ty);
                    for (var x = 0; x < size; x++)
                    {
                        var fx = x * cells / (float)size;
                        var x0 = Mathf.FloorToInt(fx);
                        var tx = fx - x0;
                        var x1 = (x0 + 1) % cells;
                        tx = tx * tx * (3f - 2f * tx);
                        var a = lattice[(y0 % cells) * cells + (x0 % cells)];
                        var b = lattice[(y0 % cells) * cells + x1];
                        var c = lattice[y1 * cells + (x0 % cells)];
                        var d = lattice[y1 * cells + x1];
                        result[y * size + x] += Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty) * amplitude;
                    }
                }
            }

            for (var i = 0; i < result.Length; i++)
            {
                result[i] /= amplitudeTotal;
            }

            return result;
        }
    }
}
