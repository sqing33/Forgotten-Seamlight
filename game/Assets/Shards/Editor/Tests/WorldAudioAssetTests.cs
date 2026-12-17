using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Audio;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// WP-20 听觉资产核对:直接读取 WAV 的 PCM 数据(不依赖音频设备或产品常量),
    /// 检查六首发世界各有可区分的音乐与环境声循环、无缝且不过载,以及世界预告有独立可听的片段。
    /// </summary>
    public sealed class WorldAudioAssetTests
    {
        private const string MusicThreshold = "0.18";
        private const string AmbienceThreshold = "0.22";

        [Test]
        public void Catalog_LaunchWorlds_HaveDistinctThemes_AndSevenEventKinds()
        {
            Assert.That(WorldAudioCatalog.LaunchWorlds.Length, Is.EqualTo(6), "首发六世界。");
            Assert.That(WorldAudioCatalog.LaunchWorlds.Distinct().Count(), Is.EqualTo(6));
            var music = new HashSet<string>();
            var ambience = new HashSet<string>();
            foreach (var world in WorldAudioCatalog.LaunchWorlds)
            {
                Assert.That(WorldAudioCatalog.TryGet(world, out var theme), Is.True, world + " 应有独立主题。");
                Assert.That(theme.WorldId, Is.EqualTo(world));
                Assert.That(theme.HasAmbience, Is.True, world + " 应有环境声。");
                Assert.That(music.Add(theme.MusicClip), Is.True, world + " 音乐片段不得与其他世界复用。");
                Assert.That(ambience.Add(theme.AmbienceClip), Is.True, world + " 环境声片段不得与其他世界复用。");
            }

            Assert.That(music.Overlaps(ambience), Is.False, "音乐与环境声不复用片段。");

            // 非首发储备世界回退旧版音乐,不带环境声,不影响既有游玩。
            var fallback = WorldAudioCatalog.Resolve("world.cyberpunk");
            Assert.That(fallback.MusicClip, Is.EqualTo(WorldAudioCatalog.LegacyMusicClip));
            Assert.That(fallback.HasAmbience, Is.False);

            var kinds = Enum.GetValues(typeof(JourneyEventKind)).Cast<JourneyEventKind>().ToList();
            Assert.That(kinds.Count, Is.EqualTo(7), "七类事件。");
            var clips = kinds.Select(WorldAudioCatalog.EventClipName).ToList();
            Assert.That(clips.Distinct().Count(), Is.EqualTo(7), "七类事件各自使用不同片段。");
            Assert.That(WorldAudioCatalog.UsesWarningPool(JourneyEventKind.Warning), Is.True);
            foreach (var kind in kinds.Where(k => k != JourneyEventKind.Warning))
            {
                Assert.That(WorldAudioCatalog.UsesWarningPool(kind), Is.False, kind + " 不占预留预警声道。");
            }

            Assert.That(WorldAudioCatalog.UnparryableWarningClip,
                Is.Not.EqualTo(WorldAudioCatalog.EventClipName(JourneyEventKind.Warning)), "不可弹反预警有不同的独立音色。");
            Assert.That(WorldAudioCatalog.EventClipName(JourneyEventKind.WorldPreview), Is.Not.EqualTo("cloth1"), "世界预告使用专用音色,不复用旧布料声。");
        }

        [Test]
        public void LaunchWorlds_HaveValidSeamlessLoopingWavFiles()
        {
            foreach (var world in WorldAudioCatalog.LaunchWorlds)
            {
                var theme = WorldAudioCatalog.Resolve(world);
                foreach (var (clip, kind) in new[] { (theme.MusicClip, "music"), (theme.AmbienceClip, "ambience") })
                {
                    var wave = ReadWav(clip);
                    Assert.That(wave.Channels, Is.EqualTo(1), clip + " 单声道。");
                    Assert.That(wave.Bits, Is.EqualTo(16), clip + " 16 位 PCM。");
                    Assert.That(wave.SampleRate, Is.EqualTo(22050), clip + " 采样率。");
                    var seconds = wave.Seconds;
                    if (kind == "music") Assert.That(seconds, Is.InRange(12.0, 28.0), clip + " 循环音乐时长。");
                    else Assert.That(seconds, Is.InRange(14.0, 17.0), clip + " 循环环境声时长。");

                    var stats = AnalyzeLoop(wave.Samples);
                    Assert.That(stats.Peak, Is.InRange(0.5, 0.95), clip + " 归一化后不得削波或过轻。");
                    Assert.That(stats.Rms, Is.InRange(0.04, 0.5), clip + " 有效响度。");
                    Assert.That(Math.Abs(stats.Mean), Is.LessThan(0.005), clip + " 无直流偏移。");
                    Assert.That(stats.SeamStep, Is.LessThanOrEqualTo(6.0 * stats.MeanStep + 0.005),
                        clip + " 循环接缝不得出现可闻爆音(接缝跳变 " + stats.SeamStep.ToString("F4") + ", 平均步进 " + stats.MeanStep.ToString("F4") + ")。");
                }
            }

            var preview = ReadWav(WorldAudioCatalog.EventClipName(JourneyEventKind.WorldPreview));
            Assert.That(preview.SampleRate, Is.EqualTo(44100));
            Assert.That(preview.Seconds, Is.InRange(1.0, 1.5), "世界预告时长。");
            var previewFeatures = FeaturesOf(preview);
            Assert.That(previewFeatures.Rms, Is.GreaterThan(0.1), "世界预告应清晰可闻。");
            Assert.That(previewFeatures.Centroid, Is.GreaterThan(300), "世界预告不能只有低频。");
        }

        [Test]
        public void LaunchWorlds_MusicAndAmbience_AreMeasurablyDistinct()
        {
            var worlds = WorldAudioCatalog.LaunchWorlds;
            var musicFeatures = worlds.Select(w => FeaturesOf(ReadWav(WorldAudioCatalog.Resolve(w).MusicClip))).ToList();
            var ambienceFeatures = worlds.Select(w => FeaturesOf(ReadWav(WorldAudioCatalog.Resolve(w).AmbienceClip))).ToList();
            var musicMin = MinNormalizedDistance(musicFeatures);
            var ambienceMin = MinNormalizedDistance(ambienceFeatures);
            TestContext.WriteLine("六世界音乐最小归一化特征距离=" + musicMin.ToString("F3") + ",环境声=" + ambienceMin.ToString("F3"));
            Assert.That(musicMin, Is.GreaterThan(double.Parse(MusicThreshold)), "六世界音乐在响度/过零率/频谱重心/高低频占比/起音密度/峰值因数上必须可区分。");
            Assert.That(ambienceMin, Is.GreaterThan(double.Parse(AmbienceThreshold)), "六世界环境声在响度/过零率/频谱重心/高低频占比/起音密度/峰值因数上必须可区分。");

            // 每首音乐与每条环境声的时长、频谱重心均为有限正值,不是静音或恒定单音。
            foreach (var f in musicFeatures.Concat(ambienceFeatures))
            {
                Assert.That(f.Rms, Is.GreaterThan(0.04));
                Assert.That(f.Centroid, Is.InRange(100.0, 12000.0));
                Assert.That(f.Zcr, Is.GreaterThan(100.0));
            }
        }

        private static double MinNormalizedDistance(IReadOnlyList<Features> features)
        {
            var dims = features.Count;
            var keys = new[] { "rms", "zcr", "centroid", "lowRatio", "highRatio", "onsetRate", "crest" };
            var values = features.Select(f => new[] { f.Rms, f.Zcr, f.Centroid, f.LowRatio, f.HighRatio, f.OnsetRate, f.Crest }).ToList();
            var mins = keys.Select((_, j) => values.Min(v => v[j])).ToArray();
            var maxs = keys.Select((_, j) => values.Max(v => v[j])).ToArray();
            var normalized = values.Select(v => v.Select((x, j) => maxs[j] - mins[j] > 1e-9 ? (x - mins[j]) / (maxs[j] - mins[j]) : 0.0).ToArray()).ToList();
            var min = double.PositiveInfinity;
            for (var a = 0; a < dims; a++)
            {
                for (var b = a + 1; b < dims; b++)
                {
                    var sum = 0.0;
                    for (var j = 0; j < keys.Length; j++)
                    {
                        var d = normalized[a][j] - normalized[b][j];
                        sum += d * d;
                    }

                    min = Math.Min(min, Math.Sqrt(sum / keys.Length));
                }
            }

            return min;
        }

        private sealed class Wave
        {
            public int Channels;
            public int Bits;
            public int SampleRate;
            public float[] Samples;

            public double Seconds => Samples.Length / (double)SampleRate;
        }

        private sealed class LoopStats
        {
            public double Peak;
            public double Rms;
            public double Mean;
            public double SeamStep;
            public double MeanStep;
        }

        private sealed class Features
        {
            public double Rms;
            public double Zcr;
            public double Centroid;
            public double LowRatio;
            public double HighRatio;
            public double OnsetRate;
            public double Crest;
        }

        private static string AudioDirectory => Path.Combine(Application.dataPath, "Authored", "Resources", "JourneyAudio");

        private static Wave ReadWav(string clipName)
        {
            var file = Path.Combine(AudioDirectory, clipName + ".wav");
            Assert.That(File.Exists(file), Is.True, "缺少音频文件:" + file);
            var bytes = File.ReadAllBytes(file);
            Assert.That(System.Text.Encoding.ASCII.GetString(bytes, 0, 4), Is.EqualTo("RIFF"), clipName + " RIFF 头。");
            Assert.That(System.Text.Encoding.ASCII.GetString(bytes, 8, 4), Is.EqualTo("WAVE"), clipName + " WAVE 头。");
            var position = 12;
            int format = 0, channels = 0, sampleRate = 0, bits = 0;
            var dataStart = -1;
            var dataLength = 0;
            while (position + 8 <= bytes.Length)
            {
                var id = System.Text.Encoding.ASCII.GetString(bytes, position, 4);
                var size = (int)BitConverter.ToUInt32(bytes, position + 4);
                if (id == "fmt ")
                {
                    format = BitConverter.ToUInt16(bytes, position + 8);
                    channels = BitConverter.ToUInt16(bytes, position + 10);
                    sampleRate = (int)BitConverter.ToUInt32(bytes, position + 12);
                    bits = BitConverter.ToUInt16(bytes, position + 22);
                }
                else if (id == "data")
                {
                    dataStart = position + 8;
                    dataLength = size;
                    break;
                }

                position += 8 + size + (size & 1);
            }

            Assert.That(format, Is.EqualTo(1), clipName + " 为 PCM。");
            Assert.That(dataStart, Is.GreaterThanOrEqualTo(0), clipName + " 含 data 块。");
            Assert.That(bits, Is.EqualTo(16), clipName + " 16 位。");
            var frameSize = channels * 2;
            var frames = dataLength / frameSize;
            var samples = new float[frames];
            for (var i = 0; i < frames; i++)
            {
                var sum = 0;
                for (var c = 0; c < channels; c++)
                {
                    sum += BitConverter.ToInt16(bytes, dataStart + (i * channels + c) * 2);
                }

                samples[i] = sum / (float)channels / 32768f;
            }

            return new Wave { Channels = channels, Bits = bits, SampleRate = sampleRate, Samples = samples };
        }

        private static LoopStats AnalyzeLoop(float[] samples)
        {
            var n = samples.Length;
            double sum = 0, peak = 0, stepSum = 0;
            for (var i = 0; i < n; i++)
            {
                var v = samples[i];
                sum += v;
                peak = Math.Max(peak, Math.Abs(v));
                if (i > 0) stepSum += Math.Abs(v - samples[i - 1]);
            }

            var mean = sum / n;
            double sq = 0;
            for (var i = 0; i < n; i++)
            {
                var v = samples[i] - mean;
                sq += v * v;
            }

            return new LoopStats
            {
                Peak = peak,
                Rms = Math.Sqrt(sq / n),
                Mean = mean,
                SeamStep = Math.Abs(samples[0] - samples[n - 1]),
                MeanStep = stepSum / Math.Max(1, n - 1),
            };
        }

        private static Features FeaturesOf(Wave wave)
        {
            var samples = wave.Samples;
            var n = samples.Length;
            var sr = wave.SampleRate;
            var seconds = n / (double)sr;
            double sum = 0, peak = 0, zcr = 0, stepSum = 0;
            var prev = 0f;
            for (var i = 0; i < n; i++)
            {
                var v = samples[i];
                sum += v * v;
                peak = Math.Max(peak, Math.Abs(v));
                if (i > 0 && (v >= 0) != (prev >= 0)) zcr++;
                if (i > 0) stepSum += Math.Abs(v - prev);
                prev = v;
            }

            var rms = Math.Sqrt(sum / n);
            const int F = 1024;
            const int frames = 48;
            var mag = new double[F / 2];
            var win = new double[F];
            for (var i = 0; i < F; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (F - 1));
            for (var k = 0; k < frames; k++)
            {
                var start = (int)Math.Floor((n - F) * (k / (double)(frames - 1)));
                var re = new double[F];
                var im = new double[F];
                for (var i = 0; i < F; i++) re[i] = samples[(start + i) % n] * win[i];
                Fft(re, im);
                for (var b = 1; b < F / 2; b++) mag[b] += Math.Sqrt(re[b] * re[b] + im[b] * im[b]);
            }

            double msum = 0, csum = 0, low = 0, high = 0, e2 = 0;
            for (var b = 1; b < F / 2; b++)
            {
                var f = b * sr / (double)F;
                var m = mag[b];
                msum += m;
                csum += f * m;
                e2 += m * m;
                if (f < 300) low += m * m;
                if (f > 1500) high += m * m;
            }

            const int W = 256, H = 128;
            var energies = new List<double>();
            for (var s = 0; s + W <= n; s += H)
            {
                double e = 0;
                for (var i = 0; i < W; i++) e += samples[s + i] * samples[s + i];
                energies.Add(Math.Sqrt(e / W));
            }

            var maxE = energies.Count > 0 ? energies.Max() : 0;
            var onsets = 0;
            for (var i = 1; i < energies.Count; i++)
            {
                if (energies[i] > 1.8 * energies[i - 1] && energies[i] > 0.12 * maxE) onsets++;
            }

            return new Features
            {
                Rms = rms,
                Zcr = zcr / seconds,
                Centroid = csum / msum,
                LowRatio = low / e2,
                HighRatio = high / e2,
                OnsetRate = onsets / seconds,
                Crest = peak / rms,
            };
        }

        private static void Fft(double[] re, double[] im)
        {
            var n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    var tr = re[i]; re[i] = re[j]; re[j] = tr;
                    var ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }

            for (var len = 2; len <= n; len <<= 1)
            {
                var ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (var i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (var k = 0; k < len / 2; k++)
                    {
                        var ur = re[i + k]; var ui = im[i + k];
                        var vr = re[i + k + len / 2] * cr - im[i + k + len / 2] * ci;
                        var vi = re[i + k + len / 2] * ci + im[i + k + len / 2] * cr;
                        re[i + k] = ur + vr; im[i + k] = ui + vi;
                        re[i + k + len / 2] = ur - vr; im[i + k + len / 2] = ui - vi;
                        var nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }
    }
}
