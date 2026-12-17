using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Audio;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Flow;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>任务 13.2:检查实际音源收到的资源,不依赖批处理机器是否有音频设备。</summary>
    public sealed class JourneyAudioTests : WeaponCombatTestBase
    {
        [UnityTest]
        public IEnumerator DamageAndSkills_OnlySuccessfulActionsRequestSounds()
        {
            yield return SpawnArmed("weapon.iron_blade");
            using var audio = new JourneyAudio(Bootstrap);
            var enemy = CreateEnemyUnit();
            Assert.That(Strike(Player.Unit, enemy, 10f).Outcome, Is.EqualTo(HitOutcome.Damaged));
            AssertRequests("Sfx", "chop");
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.Damaged));
            AssertRequests("Sfx", "chop", "impactMetal_004");
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            AssertRequests("Sfx", "chop", "impactMetal_004");

            Assert.That(Combat.Content.Skills.TryGet("skill.shockwave", out var shockwave), Is.True);
            Assert.That(Player.Build.Acquire(shockwave).Status, Is.EqualTo(AcquireStatus.Acquired));
            Assert.That(Player.Build.Skills.TryUse(0), Is.True);
            Assert.That(Player.Build.Skills.TryUse(0), Is.False, "冷却中的技能不发声。");
            AssertRequests("Sfx", "chop", "impactMetal_004", "knifeSlice2");
            Assert.That(Player.Build.Weapons.TryUseSkill(), Is.True);
            AssertRequests("Sfx", "chop", "impactMetal_004", "knifeSlice2", "knifeSlice2");
        }

        [Test]
        public void Journey_MusicClearWindAndEnemyCues_UseSeparateClipsAndPools()
        {
            using var audio = new JourneyAudio(Bootstrap);
            var music = Bootstrap.Audio.MusicSource;
            Assert.That(music.clip.name, Is.EqualTo("determined_pursuit_loop"));
            Assert.That(music.clip.length, Is.EqualTo(108f).Within(0.1f));
            Assert.That(music.loop, Is.True);

            Combat.Bus.Publish(new RoomClearedEvent());
            AssertRequests("Sfx", "confirmation_002");
            using var room = Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId)
                .Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            using var wind = new PastoralWind(Bootstrap, room, 127169UL);
            wind.Warning += audio.WindWarning;
            wind.Tick(7f);
            AssertRequests("Sfx", "confirmation_002");
            wind.Tick(0.6f);
            Assert.That(wind.WarningSeconds, Is.GreaterThanOrEqualTo(2f));
            AssertRequests("Sfx", "confirmation_002", "world_preview");
            ShowWarning(true);
            AssertRequests("Warning", "error_002");
            ShowWarning(false);
            AssertRequests("Warning", "error_002", "error_003");
            AssertRequests("Sfx", "confirmation_002", "world_preview");
            for (var i = 0; i < Bootstrap.Audio.SfxVoiceCount; i++) audio.WindWarning();
            AssertRequests("Warning", "error_002", "error_003");
        }

        [UnityTest]
        public IEnumerator MenusAndDisposal_UiOperationsPlayOnceAndOldBindingsAreRemoved()
        {
            // 隔离正式菜单的局外监听，以下只验证局内订阅和销毁。
            Bootstrap.Journey.Dispose();
            using var audio = new JourneyAudio(Bootstrap);
            var ui = Bootstrap.Ui;
            var screen = ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService));
            AssertRequests("Sfx", "click_004");
            yield return null;
            ResetRequests();
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                var back = screen.Root.Q<Button>("back");
                submit.target = back;
                back.SendEvent(submit);
            }
            // 按钮提交与模态栈出栈是一次界面操作。
            Assert.That(screen.IsOpen, Is.False);
            AssertRequests("Sfx", "click_004");
            audio.Dispose();
            ResetRequests();
            yield return null;
            Combat.Bus.Publish(new RoomClearedEvent());
            ShowWarning(true);
            audio.WindWarning();
            ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService));
            AssertRequests("Sfx");
            AssertRequests("Warning");
            Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.False);
        }

        /// <summary>
        /// WP-20:六首发世界各有独立音乐与环境声;同一世界连续推进不重启,换世界立即切换且旧片段不残留;
        /// 所有音源绕开混响区,进入结算时音乐与环境声停止。
        /// </summary>
        [UnityTest]
        public IEnumerator SixLaunchWorlds_SwitchMusicAndAmbience_WithoutResidualOrRestart()
        {
            using var audio = new JourneyAudio(Bootstrap);
            var music = Bootstrap.Audio.MusicSource;
            var ambience = Bootstrap.Audio.AmbienceSource;
            Assert.That(music.clip.name, Is.EqualTo(WorldAudioCatalog.LegacyMusicClip), "局外默认沿用旧版音乐。");
            Assert.That(audio.HasWorldTheme, Is.False);

            var seenMusic = new HashSet<string>();
            var seenAmbience = new HashSet<string>();
            foreach (var world in WorldAudioCatalog.LaunchWorlds)
            {
                audio.EnterWorld(world);
                Assert.That(WorldAudioCatalog.TryGet(world, out var theme), Is.True, world + " 应有听觉主题。");
                Assert.That(audio.CurrentWorldId, Is.EqualTo(world));
                Assert.That(audio.HasWorldTheme, Is.True);
                Assert.That(audio.CurrentMusicClip, Is.EqualTo(theme.MusicClip));
                Assert.That(audio.CurrentAmbienceClip, Is.EqualTo(theme.AmbienceClip));
                Assert.That(music.clip.name, Is.EqualTo(theme.MusicClip), world + " 音乐片段。");
                Assert.That(ambience.clip.name, Is.EqualTo(theme.AmbienceClip), world + " 环境声片段。");
                Assert.That(music.loop && ambience.loop, Is.True, "音乐与环境声都应循环播放。");
                Assert.That(music.volume, Is.EqualTo(theme.MusicVolume * Bootstrap.Audio.MusicVolume).Within(1e-4f));
                Assert.That(ambience.volume, Is.EqualTo(theme.AmbienceVolume * Bootstrap.Audio.AmbienceVolume).Within(1e-4f));
                Assert.That(music.bypassReverbZones && ambience.bypassReverbZones, Is.True, "所有音源绕开混响区。");
                Assert.That(music.reverbZoneMix, Is.Zero);
                Assert.That(ambience.reverbZoneMix, Is.Zero);
                Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.True);
                Assert.That(Bootstrap.Audio.IsAmbiencePlaying, Is.True);
                seenMusic.Add(audio.CurrentMusicClip);
                seenAmbience.Add(audio.CurrentAmbienceClip);
            }

            Assert.That(seenMusic.Count, Is.EqualTo(6), "六世界音乐互不相同。");
            Assert.That(seenAmbience.Count, Is.EqualTo(6), "六世界环境声互不相同。");
            Assert.That(seenMusic.Overlaps(seenAmbience), Is.False, "音乐与环境声片段不复用。");

            // 同一世界换房:不重启,继续播放。
            audio.EnterWorld("world.ink");
            yield return null;
            yield return null;
            var musicTime = music.time;
            var ambienceTime = ambience.time;
            audio.EnterWorld("world.ink");
            Assert.That(music.clip.name, Is.EqualTo("world_music_ink"));
            Assert.That(music.time, Is.GreaterThanOrEqualTo(musicTime - 1e-4f), "同世界连续推进不重头播放。");
            Assert.That(ambience.time, Is.GreaterThanOrEqualTo(ambienceTime - 1e-4f));

            // 换世界:立即切到新曲与新环境声,新曲从头开始,旧世界片段不在任何音源上残留。
            audio.EnterWorld("world.pixel");
            Assert.That(music.clip.name, Is.EqualTo("world_music_pixel"));
            Assert.That(ambience.clip.name, Is.EqualTo("world_ambience_pixel"));
            Assert.That(music.time, Is.LessThan(0.1f), "换世界后新音乐从头播,不接旧曲进度。");
            Assert.That(ambience.time, Is.LessThan(0.1f));
            var stale = Bootstrap.Audio.GetComponentsInChildren<AudioSource>().Count(source => source.clip != null
                && (source.clip.name == "world_music_ink" || source.clip.name == "world_ambience_ink"));
            Assert.That(stale, Is.Zero, "旧世界片段不在任何音源上残留。");

            // 进入结算:音乐与环境声停止,不带进下一局。
            Bootstrap.Flow.TransitionTo(FlowStateId.RunIntro);
            Bootstrap.Flow.TransitionTo(FlowStateId.Results);
            Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.False, "进入结算停止音乐。");
            Assert.That(Bootstrap.Audio.IsAmbiencePlaying, Is.False, "进入结算停止环境声。");
            Assert.That(audio.HasWorldTheme, Is.False);

            // 结算后再次切入世界仍能恢复独立主题。
            audio.EnterWorld("world.ukiyo");
            Assert.That(audio.CurrentMusicClip, Is.EqualTo("world_music_ukiyo"));
            Assert.That(audio.CurrentAmbienceClip, Is.EqualTo("world_ambience_ukiyo"));
            Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.True);
            Assert.That(Bootstrap.Audio.IsAmbiencePlaying, Is.True);
        }

        /// <summary>WP-20:流程暂停(含复活/继续界面)挂起世界音乐与环境声,解除后恢复。</summary>
        [UnityTest]
        public IEnumerator TimeControllerPause_SuspendsWorldAudio_AndResumeRestoresIt()
        {
            using var audio = new JourneyAudio(Bootstrap);
            audio.EnterWorld("world.stainedglass");
            yield return null;
            Assert.That(Bootstrap.Audio.IsSuspended, Is.False);

            using (Bootstrap.TimeControl.RequestPause("audio-test"))
            {
                yield return null;
                Assert.That(Bootstrap.Audio.IsSuspended, Is.True, "暂停菜单挂起音乐与环境声。");
                Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.False);
                Assert.That(Bootstrap.Audio.IsAmbiencePlaying, Is.False);
            }

            yield return null;
            Assert.That(Bootstrap.Audio.IsSuspended, Is.False);
            Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.True, "暂停解除(含复活/继续)后音乐恢复。");
            Assert.That(Bootstrap.Audio.IsAmbiencePlaying, Is.True);
        }

        /// <summary>
        /// WP-20:七类事件(命中、受击、技能、预警、清房、界面、世界预告)映射到七个互不相同的片段;
        /// 预警只走预留的预警声道,世界预告不占预警声道,且与可/不可弹反预警的音色不同。
        /// </summary>
        [Test]
        public void SevenEventCategories_AreDistinctClips_AndWarningUsesReservedPool()
        {
            using var audio = new JourneyAudio(Bootstrap);
            ResetRequests();
            foreach (JourneyEventKind kind in Enum.GetValues(typeof(JourneyEventKind)))
            {
                Assert.That(audio.EventClip(kind), Is.Not.Null, kind + " 应有片段。");
                Assert.That(audio.PlayEvent(kind), Is.Not.Null, kind + " 应发出播放请求。");
            }

            var warningClips = Bootstrap.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith("Warning ") && source.clip != null)
                .Select(source => source.clip.name).ToArray();
            Assert.That(warningClips, Is.EquivalentTo(new[] { "error_002" }), "只有预警类走预留预警声道。");

            var sfxClips = Bootstrap.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith("Sfx ") && source.clip != null)
                .Select(source => source.clip.name).ToArray();
            Assert.That(sfxClips, Is.EquivalentTo(new[] { "chop", "impactMetal_004", "knifeSlice2", "confirmation_002", "click_004", "world_preview" }),
                "其余六类走普通音效池,各占一个不同片段。");
            Assert.That(sfxClips.Distinct().Count(), Is.EqualTo(6));
            Assert.That(sfxClips, Has.None.EqualTo("error_002"), "预警音色不与其他类别复用。");

            // 世界预告与敌方预警是两种不同音色,且互不占用对方声道。
            ResetRequests();
            audio.WorldPreview("world.pastoral");
            AssertRequests("Sfx", "world_preview");
            AssertRequests("Warning");
            ShowWarning(true);
            AssertRequests("Sfx", "world_preview");
            AssertRequests("Warning", "error_002");
            ShowWarning(false);
            AssertRequests("Warning", "error_002", "error_003");
        }

        /// <summary>
        /// WP-20:七类事件的真实音频片段在时长、过零率、频谱重心上两两可区分(不只看片段名)。
        /// 用 Unity 解码后的 PCM 计算,批处理无音频设备也能核对。
        /// </summary>
        [Test]
        public void SevenEventClips_HaveDistinctTimbreFeatures()
        {
            var kinds = Enum.GetValues(typeof(JourneyEventKind)).Cast<JourneyEventKind>().ToArray();
            var clips = kinds.Select(kind => Resources.Load<AudioClip>("JourneyAudio/" + WorldAudioCatalog.EventClipName(kind))).ToArray();
            Assert.That(clips, Has.None.Null, "七类事件的片段都应能从 Resources/JourneyAudio 载入。");
            var timbres = clips.Select(MeasureTimbre).ToArray();
            foreach (var (kind, timbre) in kinds.Zip(timbres, (k, t) => (k, t)))
            {
                Assert.That(timbre.Seconds, Is.GreaterThan(0.01f), kind + " 片段应有可辨时长。");
                Assert.That(timbre.Rms, Is.GreaterThan(0.02f), kind + " 片段应有可闻响度。");
                Assert.That(timbre.Centroid, Is.GreaterThan(100f), kind + " 片段不应只有直流。");
            }

            for (var a = 0; a < timbres.Length; a++)
            {
                for (var b = a + 1; b < timbres.Length; b++)
                {
                    var x = timbres[a];
                    var y = timbres[b];
                    var diff = Math.Max(Relative(x.Seconds, y.Seconds), Math.Max(Relative(x.Zcr, y.Zcr), Relative(x.Centroid, y.Centroid)));
                    Assert.That(diff, Is.GreaterThanOrEqualTo(0.35f),
                        kinds[a] + " 与 " + kinds[b] + " 的音色差异不足(时长/过零率/频谱重心至少一项应差 35% 以上)。");
                }
            }
        }

        private readonly struct Timbre
        {
            public readonly float Seconds;
            public readonly float Rms;
            public readonly float Zcr;
            public readonly float Centroid;

            public Timbre(float seconds, float rms, float zcr, float centroid)
            {
                Seconds = seconds; Rms = rms; Zcr = zcr; Centroid = centroid;
            }
        }

        private static float Relative(float a, float b) => Math.Abs(a - b) / Math.Max(Math.Max(a, b), 1e-6f);

        private static Timbre MeasureTimbre(AudioClip clip)
        {
            var raw = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(raw, 0), Is.True, clip.name + " 的 PCM 数据应可读。");
            var mono = new float[clip.samples];
            for (var i = 0; i < mono.Length; i++)
            {
                var mixed = 0f;
                for (var c = 0; c < clip.channels; c++) mixed += raw[i * clip.channels + c];
                mono[i] = mixed / clip.channels;
            }

            double sum = 0, zc = 0;
            for (var i = 0; i < mono.Length; i++)
            {
                sum += mono[i] * mono[i];
                if (i > 0 && (mono[i] >= 0) != (mono[i - 1] >= 0)) zc++;
            }

            var seconds = mono.Length / (float)clip.frequency;
            var rms = (float)Math.Sqrt(sum / Math.Max(1, mono.Length));
            var zcr = (float)(zc / Math.Max(seconds, 1e-4f));
            // 频谱重心:短片段也能分析,固定 256 点窗,均匀取最多 24 帧。
            const int F = 256;
            var frames = Math.Min(24, Math.Max(1, mono.Length / (F / 2)));
            double magSum = 0, weighted = 0;
            for (var k = 0; k < frames; k++)
            {
                var start = frames > 1 ? (int)((mono.Length - Math.Min(F, mono.Length)) * (k / (float)(frames - 1))) : 0;
                var re = new double[F];
                var im = new double[F];
                for (var i = 0; i < F && start + i < mono.Length; i++) re[i] = mono[start + i];
                Fft(re, im);
                for (var bin = 1; bin < F / 2; bin++)
                {
                    var m = Math.Sqrt(re[bin] * re[bin] + im[bin] * im[bin]);
                    magSum += m;
                    weighted += (bin * clip.frequency / (double)F) * m;
                }
            }

            var centroid = magSum > 0 ? (float)(weighted / magSum) : 0f;
            return new Timbre(seconds, rms, zcr, centroid);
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

        /// <summary>WP-20:为后续新武器/新首领/新角色保留的统一音效接口按片段名取用音效池。</summary>
        [Test]
        public void PlayClip_AllowsNewContentToRequestExistingAudioPool()
        {
            using var audio = new JourneyAudio(Bootstrap);
            ResetRequests();
            var voice = audio.PlayClip("click_004", 0.5f, 1.2f);
            Assert.That(voice, Is.Not.Null);
            AssertRequests("Sfx", "click_004");
            var source = Bootstrap.Audio.GetComponentsInChildren<AudioSource>().First(s => s.name.StartsWith("Sfx ") && s.clip != null && s.clip.name == "click_004");
            Assert.That(source.pitch, Is.EqualTo(1.2f).Within(1e-4f));
            Assert.That(() => audio.PlayClip("missing_clip_for_test"), Throws.TypeOf<InvalidOperationException>());
        }

        private void ShowWarning(bool parryable) => Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
        {
            Shape = EnemyWarningShape.Circle,
            Radius = 1f,
            Duration = 0.4f,
            Parryable = parryable,
        });

        // 点击音短于一帧,下一帧可能复用同一音源。先清掉上次的记录,再查本次请求。
        private void ResetRequests()
        {
            Bootstrap.Audio.StopAllSfx();
            foreach (var source in Bootstrap.Audio.GetComponentsInChildren<AudioSource>())
            {
                if (source != Bootstrap.Audio.MusicSource) source.clip = null;
            }
        }

        private void AssertRequests(string pool, params string[] expected)
        {
            // 同步发事件,池里的每次非循环播放会占用一个新音源,即使没有音频设备。
            var clips = Bootstrap.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith(pool + " ") && source.clip != null)
                .Select(source => source.clip.name);
            Assert.That(clips, Is.EquivalentTo(expected), pool);
        }
    }
}
