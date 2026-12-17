using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Audio;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 13.1:音频服务(design.md D20)。音乐与音效各自乘以总音量、音效用对象池里的音源、
    /// 预警音效不会被其他音效挤掉、音量跟着设置变。
    /// </summary>
    /// <remarks>
    /// 测试用的声音是代码生成的一小段正弦波,不是素材;真正的音效与音乐是任务 13.2 的事。
    /// 批处理模式没有音频设备,听不到声音;这里能确认的是播放请求落到了哪个音源、音量是多少、是否还在播。
    /// </remarks>
    public sealed class AudioServiceTests : SimulatedInputTestBase
    {
        /// <summary>
        /// platform-support"音频"/场景"音量独立调节":玩家把音乐音量调为零,背景音乐静音,音效照常播放。
        /// </summary>
        [UnityTest]
        public IEnumerator MusicVolumeSetToZero_MusicIsMuted_AndSfxStillPlays()
        {
            var audio = Bootstrap.Audio;
            var settings = Bootstrap.Settings;
            audio.PlayMusic(CreateTone("music", 2f));
            var sfx = audio.PlaySfx(CreateTone("sfx", 2f));
            yield return WaitFrames(2);

            Assert.That(audio.IsMusicPlaying, Is.True, "前提:背景音乐在播。");
            Assert.That(audio.MusicSource.volume, Is.EqualTo(settings.MasterVolume * settings.MusicVolume).Within(1e-4f));
            Assert.That(sfx.IsPlaying, Is.True, "前提:音效在播。");
            Assert.That(sfx.CurrentVolume, Is.EqualTo(settings.MasterVolume * settings.SfxVolume).Within(1e-4f));

            // 玩家在设置界面里把音乐音量拖到零。
            var screen = Bootstrap.Ui.PushModal(new SettingsScreen(settings, Bootstrap.SettingsService));
            screen.Root.Q<Slider>("music-volume").value = 0f;

            Assert.That(settings.MusicVolume, Is.Zero);
            Assert.That(audio.MusicSource.volume, Is.Zero, "音乐音量调为零:背景音乐静音。");
            Assert.That(sfx.IsPlaying, Is.True, "音效照常播放。");
            Assert.That(sfx.CurrentVolume, Is.EqualTo(settings.MasterVolume * settings.SfxVolume).Within(1e-4f));
            Assert.That(sfx.CurrentVolume, Is.GreaterThan(0f));

            // 调零之后新触发的音效同样照常播放。
            var later = audio.PlaySfx(CreateTone("sfx-later", 2f));
            yield return null;
            Assert.That(later.IsPlaying, Is.True);
            Assert.That(later.CurrentVolume, Is.EqualTo(settings.MasterVolume * settings.SfxVolume).Within(1e-4f));

            // 音乐音量调回来,音乐接着播。
            settings.MusicVolume = 0.8f;
            Assert.That(audio.MusicSource.volume, Is.EqualTo(0.8f * settings.MasterVolume).Within(1e-4f));
            Assert.That(audio.IsMusicPlaying, Is.True);
        }

        /// <summary>任务 13.1:总音量同时乘在音乐和音效上;设置一改,正在播的声音立刻跟着变。</summary>
        [Test]
        public void MasterVolume_MultipliesBothCategories_AndChangesReachSoundsAlreadyPlaying()
        {
            var audio = Bootstrap.Audio;
            var settings = Bootstrap.Settings;
            audio.PlayMusic(CreateTone("music", 2f));
            var sfx = audio.PlaySfx(CreateTone("sfx", 2f), volume: 0.5f);
            var warning = audio.PlayWarning(CreateTone("warning", 2f));

            settings.MusicVolume = 0.5f;
            settings.SfxVolume = 0.4f;
            settings.MasterVolume = 0.5f;

            Assert.That(audio.MusicSource.volume, Is.EqualTo(0.25f).Within(1e-4f), "音乐:音乐音量 0.5 × 总音量 0.5。");
            Assert.That(sfx.CurrentVolume, Is.EqualTo(0.1f).Within(1e-4f), "音效:自己的 0.5 × 音效音量 0.4 × 总音量 0.5。");
            Assert.That(warning.CurrentVolume, Is.EqualTo(0.2f).Within(1e-4f), "预警音效跟音效音量。");

            settings.MasterVolume = 0f;
            Assert.That(audio.MusicSource.volume, Is.Zero);
            Assert.That(sfx.CurrentVolume, Is.Zero);
            Assert.That(warning.CurrentVolume, Is.Zero, "总音量调零:全部静音。");

            settings.MasterVolume = 1f;
            settings.SfxVolume = 0f;
            Assert.That(audio.MusicSource.volume, Is.EqualTo(0.5f).Within(1e-4f), "音效音量不影响音乐。");
            Assert.That(sfx.CurrentVolume, Is.Zero);
            Assert.That(warning.CurrentVolume, Is.Zero);
        }

        /// <summary>任务 13.1:音效用的是对象池里的音源,播放次数再多也不新建;池子满了顶掉最早开始的。</summary>
        [UnityTest]
        public IEnumerator SfxSources_ComeFromAFixedPool_AndAreReused()
        {
            var audio = Bootstrap.Audio;
            var sources = audio.GetComponentsInChildren<AudioSource>(true);
            Assert.That(sources.Length, Is.EqualTo(1 + 1 + AudioService.DefaultSfxVoices + AudioService.DefaultWarningVoices),
                "音乐一个、环境声一个、音效池、预警预留。");
            Assert.That(audio.SfxVoiceCount, Is.EqualTo(AudioService.DefaultSfxVoices));
            Assert.That(audio.WarningVoiceCount, Is.EqualTo(AudioService.DefaultWarningVoices));

            var clip = CreateTone("sfx", 2f);
            var played = new List<AudioVoice>();
            for (var i = 0; i < AudioService.DefaultSfxVoices + 3; i++)
            {
                played.Add(audio.PlaySfx(clip));
                yield return null;
            }

            Assert.That(audio.GetComponentsInChildren<AudioSource>(true).Length, Is.EqualTo(sources.Length), "播放不会新建音源。");
            Assert.That(played.Take(AudioService.DefaultSfxVoices).Distinct().Count(), Is.EqualTo(AudioService.DefaultSfxVoices),
                "池子没满时每个音效占一个不同的音源。");
            Assert.That(played[AudioService.DefaultSfxVoices], Is.SameAs(played[0]), "池子满了:顶掉最早开始的那个。");
            Assert.That(played[AudioService.DefaultSfxVoices + 1], Is.SameAs(played[1]));
            Assert.That(played[AudioService.DefaultSfxVoices + 2], Is.SameAs(played[2]));
        }

        /// <summary>
        /// 任务 13.1:预警音效不会被其他音效挤掉。音效音源全部占着、再来一串音效时,预警照样在播;
        /// 预警只占用预留的音源,也不会反过来占用音效的音源。
        /// </summary>
        [UnityTest]
        public IEnumerator WarningSound_IsNotCrowdedOut_WhenEverySfxSourceIsBusy()
        {
            var settings = Bootstrap.Settings;
            var audio = AudioService.Create(Bootstrap.transform, settings, sfxVoices: 2, warningVoices: 2);
            var loop = CreateTone("loop", 0.2f);

            var first = audio.PlaySfx(loop, loop: true);
            var second = audio.PlaySfx(loop, loop: true);
            var warning = audio.PlayWarning(CreateTone("warning", 2f));
            yield return null;
            Assert.That(first.IsPlaying && second.IsPlaying && warning.IsPlaying, Is.True, "前提:两个音效音源和一个预警音源都在播。");

            // 再来一串音效:池子只有两个,后来的顶掉最早的。
            for (var i = 0; i < 5; i++)
            {
                var later = audio.PlaySfx(loop, loop: true);
                Assert.That(later, Is.SameAs(i % 2 == 0 ? first : second), "音效之间互相顶。");
                Assert.That(warning.IsPlaying, Is.True, "预警没有被挤掉。");
            }

            Assert.That(warning.CurrentVolume, Is.EqualTo(settings.MasterVolume * settings.SfxVolume).Within(1e-4f));

            // 预警自己的预留音源都占着时,后来的预警顶掉最早的预警。
            var secondWarning = audio.PlayWarning(CreateTone("warning-2", 2f));
            var thirdWarning = audio.PlayWarning(CreateTone("warning-3", 2f));
            Assert.That(secondWarning.IsPlaying, Is.True);
            Assert.That(thirdWarning, Is.SameAs(warning), "预警只顶预警。");
            Assert.That(first.IsPlaying && second.IsPlaying, Is.True, "音效音源没有被预警占用。");

            audio.StopAllSfx();
            Assert.That(warning.IsPlaying || secondWarning.IsPlaying || thirdWarning.IsPlaying, Is.False, "全部停下。");
            Assert.That(first.IsPlaying || second.IsPlaying, Is.False);

            Object.Destroy(audio.gameObject);
        }

        /// <summary>
        /// WP-20:环境声走独立的循环音源,音量跟音乐通道(总音量 × 音乐音量),不受音效音量影响;
        /// 所有音源绕开混响区且混响送出为零,离房/换世界不会拖出残响。
        /// </summary>
        [Test]
        public void Ambience_FollowsMusicVolume_AndAllSourcesBypassReverb()
        {
            var audio = Bootstrap.Audio;
            var settings = Bootstrap.Settings;
            audio.PlayMusic(CreateTone("music", 2f));
            audio.PlayAmbience(CreateTone("ambience", 2f), volume: 0.5f);

            Assert.That(audio.AmbienceSource, Is.Not.Null);
            Assert.That(audio.AmbienceSource, Is.Not.SameAs(audio.MusicSource), "同一世界音乐与环境声同时播放,不能共用一个音源。");
            Assert.That(audio.IsAmbiencePlaying, Is.True);

            settings.MusicVolume = 0.5f;
            settings.SfxVolume = 0.25f;
            settings.MasterVolume = 0.8f;

            Assert.That(audio.AmbienceSource.volume, Is.EqualTo(0.5f * 0.5f * 0.8f).Within(1e-4f), "环境声:自己的 0.5 × 音乐音量 0.5 × 总音量 0.8。");
            Assert.That(audio.MusicSource.volume, Is.EqualTo(0.5f * 0.8f).Within(1e-4f));
            var sfx = audio.PlaySfx(CreateTone("sfx", 2f));
            Assert.That(sfx.CurrentVolume, Is.EqualTo(0.25f * 0.8f).Within(1e-4f), "音效音量只影响音效,不影响环境声。");

            settings.SfxVolume = 0f;
            Assert.That(audio.AmbienceSource.volume, Is.EqualTo(0.2f).Within(1e-4f), "音效音量归零时环境声照常。");
            settings.MasterVolume = 0f;
            Assert.That(audio.AmbienceSource.volume, Is.Zero, "总音量归零时环境声静音。");

            foreach (var source in audio.GetComponentsInChildren<AudioSource>(true))
            {
                Assert.That(source.bypassReverbZones, Is.True, source.name + " 必须绕开混响区。");
                Assert.That(source.reverbZoneMix, Is.Zero, source.name + " 混响送出必须为零。");
            }

            audio.StopAmbience();
            Assert.That(audio.IsAmbiencePlaying, Is.False, "停止环境声后立即停播。");
        }

        /// <summary>WP-20:暂停探针为真时音乐与环境声挂起,暂停解除后接着播;音效声道不受影响。</summary>
        [UnityTest]
        public IEnumerator PausePredicate_SuspendsMusicAndAmbience_AndResumes()
        {
            var audio = Bootstrap.Audio;
            var paused = false;
            audio.PausePredicate = () => paused;
            audio.PlayMusic(CreateTone("music", 2f));
            audio.PlayAmbience(CreateTone("ambience", 2f));
            yield return null;
            Assert.That(audio.IsSuspended, Is.False);

            paused = true;
            yield return null;
            Assert.That(audio.IsSuspended, Is.True, "暂停探针为真时挂起。");
            Assert.That(audio.IsMusicPlaying, Is.False, "暂停时背景音乐停住。");
            Assert.That(audio.IsAmbiencePlaying, Is.False, "暂停时环境声停住。");

            paused = false;
            yield return null;
            Assert.That(audio.IsSuspended, Is.False);
            Assert.That(audio.IsMusicPlaying, Is.True, "解除暂停后音乐接着播。");
            Assert.That(audio.IsAmbiencePlaying, Is.True, "解除暂停后环境声接着播。");

            audio.PausePredicate = null;
            yield return null;
            Assert.That(audio.IsSuspended, Is.False);
        }

        /// <summary>生成一小段正弦波,只给测试用。</summary>
        private static AudioClip CreateTone(string name, float seconds, float frequency = 440f)
        {
            const int sampleRate = 22050;
            var samples = Mathf.CeilToInt(seconds * sampleRate);
            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            var data = new float[samples];
            for (var i = 0; i < samples; i++)
            {
                data[i] = 0.2f * Mathf.Sin(2f * Mathf.PI * frequency * i / sampleRate);
            }

            clip.SetData(data, 0);
            return clip;
        }
    }
}
