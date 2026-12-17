using System;
using System.Collections.Generic;
using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Game.Audio
{
    /// <summary>声音的类别(design.md D20)。</summary>
    public enum AudioCategory
    {
        /// <summary>背景音乐:一个专用音源,音量 = 音乐音量 × 总音量。</summary>
        Music,

        /// <summary>音效:用对象池里的音源播放,音量 = 音效音量 × 总音量。</summary>
        Sfx,

        /// <summary>预警音效:音量同音效,但只用预留的那几个音源,不会被其他音效挤掉。</summary>
        Warning,

        /// <summary>环境声:一个专用循环音源,音量 = 音乐音量 × 总音量(随音乐通道一起调节与暂停)。</summary>
        Ambience,
    }

    /// <summary>
    /// 对象池里的一个音效音源。播放时返回它,调用方用它查询是否还在播、或者中途停掉(循环音效)。
    /// </summary>
    public sealed class AudioVoice
    {
        private readonly AudioService _service;

        internal AudioSource Source;
        internal AudioCategory Category;
        internal float Level;
        internal uint Sequence;
        internal float EndsAt;
        internal bool Loop;
        internal bool Active;

        internal AudioVoice(AudioService service)
        {
            _service = service;
        }

        /// <summary>这个音源当前是否被占用(正在播放或还没播完)。</summary>
        public bool IsPlaying => _service != null && _service.IsBusy(this);

        /// <summary>音源当前的音量(已经乘上类别音量与总音量)。</summary>
        public float CurrentVolume => Source.volume;

        /// <summary>中途停掉;已经播完时什么都不做。</summary>
        public void Stop()
        {
            if (_service != null)
            {
                _service.Stop(this);
            }
        }
    }

    /// <summary>
    /// 音频服务(design.md D20):按类别(音乐、音效)乘以总音量来设置音源音量,不使用 AudioMixer 资产。
    /// 音效用对象池里的音源播放;预警音效只用预留的音源,不会被其他音效挤掉。音量读自
    /// <see cref="GameSettings"/>,设置一改,正在播的声音立刻跟着变。挂在启动对象下面。
    /// </summary>
    /// <remarks>
    /// 播放请求:<c>PlayMusic(clip)</c>、<c>PlaySfx(clip)</c>、<c>PlayWarning(clip)</c>。
    /// 预警音效要用专门的音色(与其他音效区分开),那是素材的事(任务 13.2);这里保证它有独立的声道。
    /// </remarks>
    public sealed class AudioService : MonoBehaviour
    {
        /// <summary>音效音源的个数。</summary>
        public const int DefaultSfxVoices = 16;

        /// <summary>预留给预警音效的音源个数;其他音效不会占用它们。</summary>
        public const int DefaultWarningVoices = 2;

        private readonly List<AudioVoice> _sfx = new List<AudioVoice>();
        private readonly List<AudioVoice> _warning = new List<AudioVoice>();
        private GameSettings _settings;
        private float _musicLevel = 1f;
        private float _ambienceLevel = 1f;
        private uint _sequence;
        private bool _initialized;
        private bool _suspended;

        /// <summary>背景音乐的音源。</summary>
        public AudioSource MusicSource { get; private set; }

        /// <summary>环境声的循环音源;与音乐同时播放,走音乐音量通道。</summary>
        public AudioSource AmbienceSource { get; private set; }

        /// <summary>背景音乐的实际音量:音乐音量 × 总音量。</summary>
        public float MusicVolume => _settings.MasterVolume * _settings.MusicVolume;

        /// <summary>环境声的实际音量:音乐音量 × 总音量。</summary>
        public float AmbienceVolume => _settings.MasterVolume * _settings.MusicVolume;

        /// <summary>
        /// 外部暂停探针(如 TimeController.IsPaused)。为真时背景音乐与环境声暂停,转假后接着播;
        /// 供流程暂停菜单/复活界面使用,不改时间缩放之外的任何状态。
        /// </summary>
        public Func<bool> PausePredicate { get; set; }

        /// <summary>当前是否因暂停探针而挂起(测试与诊断用)。</summary>
        public bool IsSuspended => _suspended;

        /// <summary>音效与预警音效的实际音量:音效音量 × 总音量。</summary>
        public float SfxVolume => _settings.MasterVolume * _settings.SfxVolume;

        /// <summary>背景音乐是否在播(音量调成零时仍然在播,只是听不见)。</summary>
        public bool IsMusicPlaying => MusicSource != null && MusicSource.isPlaying;

        /// <summary>环境声是否在播(音量调成零时仍然在播,只是听不见)。</summary>
        public bool IsAmbiencePlaying => AmbienceSource != null && AmbienceSource.isPlaying;

        /// <summary>对象池里音效音源的个数;不随播放次数变化。</summary>
        public int SfxVoiceCount => _sfx.Count;

        /// <summary>预留给预警音效的音源个数。</summary>
        public int WarningVoiceCount => _warning.Count;

        /// <summary>在 <paramref name="parent"/> 下创建服务。音源个数主要用于测试。</summary>
        public static AudioService Create(
            Transform parent,
            GameSettings settings,
            int sfxVoices = DefaultSfxVoices,
            int warningVoices = DefaultWarningVoices)
        {
            var host = new GameObject("Audio");
            host.transform.SetParent(parent, false);
            var service = host.AddComponent<AudioService>();
            service.Initialize(settings, sfxVoices, warningVoices);
            return service;
        }

        /// <summary>
        /// 播放背景音乐。同一段音乐已经在播时不重新开始;换曲时直接切过去。
        /// </summary>
        /// <param name="volume">这段音乐自己的音量(0 到 1),再乘上音乐音量与总音量。</param>
        public void PlayMusic(AudioClip clip, bool loop = true, float volume = 1f)
        {
            if (clip == null)
            {
                Debug.LogWarning("[Shards][Audio] 背景音乐没有音频片段,播放请求被忽略。");
                return;
            }

            _musicLevel = Mathf.Clamp01(volume);
            MusicSource.volume = _musicLevel * MusicVolume;
            if (MusicSource.clip == clip && MusicSource.isPlaying)
            {
                MusicSource.loop = loop;
                return;
            }

            MusicSource.clip = clip;
            MusicSource.loop = loop;
            MusicSource.Play();
            if (_suspended) MusicSource.Pause();
        }

        /// <summary>停止背景音乐(立即静音,不留残响)。</summary>
        public void StopMusic() => MusicSource.Stop();

        /// <summary>
        /// 播放环境声。同一段环境声已经在播时不重新开始;换世界时直接切过去,旧片段立即停止。
        /// </summary>
        /// <param name="volume">这条环境声自己的音量(0 到 1),再乘上音乐音量与总音量。</param>
        public void PlayAmbience(AudioClip clip, bool loop = true, float volume = 1f)
        {
            if (clip == null)
            {
                Debug.LogWarning("[Shards][Audio] 环境声没有音频片段,播放请求被忽略。");
                return;
            }

            _ambienceLevel = Mathf.Clamp01(volume);
            AmbienceSource.volume = _ambienceLevel * AmbienceVolume;
            if (AmbienceSource.clip == clip && AmbienceSource.isPlaying)
            {
                AmbienceSource.loop = loop;
                return;
            }

            AmbienceSource.clip = clip;
            AmbienceSource.loop = loop;
            AmbienceSource.Play();
            if (_suspended) AmbienceSource.Pause();
        }

        /// <summary>停止环境声(立即静音,不留残响)。</summary>
        public void StopAmbience() => AmbienceSource.Stop();

        /// <summary>
        /// 播放一个音效。池子里的音源都占着时,顶掉最早开始的那个。
        /// </summary>
        /// <param name="volume">这次播放自己的音量(0 到 1),再乘上音效音量与总音量。</param>
        /// <returns>占用着的音源;没有音频片段时为空。</returns>
        public AudioVoice PlaySfx(AudioClip clip, float volume = 1f, float pitch = 1f, bool loop = false) =>
            Play(_sfx, AudioCategory.Sfx, clip, volume, pitch, loop);

        /// <summary>
        /// 播放一个预警音效。它只会占用预留的音源,不会被其他音效挤掉;预留的音源都占着时顶掉最早的预警。
        /// </summary>
        /// <returns>占用着的音源;没有音频片段时为空。</returns>
        public AudioVoice PlayWarning(AudioClip clip, float volume = 1f, float pitch = 1f, bool loop = false) =>
            Play(_warning, AudioCategory.Warning, clip, volume, pitch, loop);

        /// <summary>停掉所有音效与预警音效;背景音乐不受影响。</summary>
        public void StopAllSfx()
        {
            foreach (var voice in _sfx)
            {
                Stop(voice);
            }

            foreach (var voice in _warning)
            {
                Stop(voice);
            }
        }

        internal bool IsBusy(AudioVoice voice)
        {
            if (!voice.Active)
            {
                return false;
            }

            // 没有音频设备的环境里 isPlaying 可能一直是假,所以不循环的音源按预计结束时刻判断。
            return voice.Source.isPlaying || (!voice.Loop && Time.unscaledTime < voice.EndsAt);
        }

        internal void Stop(AudioVoice voice)
        {
            if (!voice.Active)
            {
                return;
            }

            voice.Active = false;
            voice.Source.Stop();
        }

        private void Initialize(GameSettings settings, int sfxVoices, int warningVoices)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (sfxVoices < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(sfxVoices), "音效至少要有一个音源。");
            }

            if (warningVoices < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(warningVoices), "预警音效至少要有一个预留音源。");
            }

            MusicSource = CreateSource("Music");
            AmbienceSource = CreateSource("Ambience");
            for (var i = 0; i < sfxVoices; i++)
            {
                _sfx.Add(CreateVoice($"Sfx {i + 1}", AudioCategory.Sfx));
            }

            for (var i = 0; i < warningVoices; i++)
            {
                _warning.Add(CreateVoice($"Warning {i + 1}", AudioCategory.Warning));
            }

            _settings.Changed += ApplyVolumes;
            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized) return;
            var paused = PausePredicate != null && PausePredicate();
            if (paused == _suspended) return;
            _suspended = paused;
            if (paused)
            {
                if (MusicSource.clip != null) MusicSource.Pause();
                if (AmbienceSource.clip != null) AmbienceSource.Pause();
            }
            else
            {
                MusicSource.UnPause();
                AmbienceSource.UnPause();
            }
        }

        private void OnDestroy()
        {
            if (_settings != null)
            {
                _settings.Changed -= ApplyVolumes;
            }
        }

        private AudioVoice CreateVoice(string name, AudioCategory category) =>
            new AudioVoice(this) { Source = CreateSource(name), Category = category };

        private AudioSource CreateSource(string name)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            // 离房/换世界/暂停都不留混响尾巴:所有音源绕开混响区,混响送出为零。
            source.bypassReverbZones = true;
            source.reverbZoneMix = 0f;
            return source;
        }

        private AudioVoice Play(List<AudioVoice> pool, AudioCategory category, AudioClip clip, float volume, float pitch, bool loop)
        {
            if (clip == null)
            {
                Debug.LogWarning("[Shards][Audio] 没有音频片段,播放请求被忽略。");
                return null;
            }

            var voice = Acquire(pool);
            voice.Category = category;
            voice.Level = Mathf.Clamp01(volume);
            voice.Loop = loop;
            voice.Active = true;
            voice.Sequence = ++_sequence;
            voice.EndsAt = loop ? float.PositiveInfinity : Time.unscaledTime + clip.length / Mathf.Max(Mathf.Abs(pitch), 0.01f);

            var source = voice.Source;
            source.clip = clip;
            source.loop = loop;
            source.pitch = pitch;
            source.volume = voice.Level * SfxVolume;
            source.Play();
            return voice;
        }

        /// <summary>取一个空闲的音源;都占着时返回最早开始的那个(同一帧里开始的按先后次序算)。</summary>
        private AudioVoice Acquire(List<AudioVoice> pool)
        {
            AudioVoice oldest = null;
            foreach (var voice in pool)
            {
                if (!IsBusy(voice))
                {
                    return voice;
                }

                if (oldest == null || voice.Sequence < oldest.Sequence)
                {
                    oldest = voice;
                }
            }

            return oldest;
        }

        /// <summary>设置变了:正在播的声音立刻换成新的音量。</summary>
        private void ApplyVolumes()
        {
            MusicSource.volume = _musicLevel * MusicVolume;
            AmbienceSource.volume = _ambienceLevel * AmbienceVolume;
            foreach (var voice in _sfx)
            {
                voice.Source.volume = voice.Level * SfxVolume;
            }

            foreach (var voice in _warning)
            {
                voice.Source.volume = voice.Level * SfxVolume;
            }
        }
    }
}
