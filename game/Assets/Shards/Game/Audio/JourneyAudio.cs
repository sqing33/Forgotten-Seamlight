using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Flow;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.Audio
{
    /// <summary>
    /// 每局只接一次。敌人换房后仍由同一个调度器发出预警。完整版 WP-20:
    /// 六首发世界各自切入一首循环音乐 + 一条循环环境声;同世界连续推进不断音,换世界立即切换、
    /// 旧曲目与旧环境声当场停下且不留 reverberation(所有音源绕开混响区);暂停时随
    /// <see cref="AudioService.PausePredicate"/> 挂起,复活/继续后接着播;进入结算或主菜单停止。
    /// 七类事件音由 <see cref="JourneyEventKind"/> 映射到互不相同的片段,预警单独使用预留声道。
    /// </summary>
    public sealed class JourneyAudio : IDisposable
    {
        private readonly AudioService _audio;
        private readonly CombatEventBus _bus;
        private readonly EnemyWarningSystem _warnings;
        private readonly GameBootstrap _boot;
        private readonly IDisposable _menus;
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly AudioClip _defaultMusic;
        private readonly AudioClip _unparryable;
        private Func<bool> _pauseProbe;
        private string _currentWorldId;
        private bool _worldThemeActive;
        private bool _disposed;

        public JourneyAudio(GameBootstrap boot)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _audio = boot.Audio;
            _bus = boot.Combat.Bus;
            _warnings = boot.Enemies.Warnings;
            _menus = BindMenus(boot);

            _defaultMusic = Load(WorldAudioCatalog.LegacyMusicClip);
            _unparryable = Load(WorldAudioCatalog.UnparryableWarningClip);
            foreach (JourneyEventKind kind in Enum.GetValues(typeof(JourneyEventKind)))
            {
                Clip(WorldAudioCatalog.EventClipName(kind));
            }

            _bus.Subscribe<AfterHitEvent>(OnHit, this);
            _bus.Subscribe<ActiveSkillUsedEvent>(_ => PlayEvent(JourneyEventKind.Skill, 0.65f), this);
            _bus.Subscribe<WeaponSkillUsedEvent>(_ => PlayEvent(JourneyEventKind.Skill, 0.65f), this);
            _bus.Subscribe<AttackStartedEvent>(OnWeaponAttackStarted, this);
            _bus.Subscribe<ShotFiredEvent>(OnWeaponShot, this);
            _bus.Subscribe<WeaponSpecialChargeReleasedEvent>(OnWeaponSpecialReleased, this);
            _bus.Subscribe<RoomClearedEvent>(_ => PlayEvent(JourneyEventKind.Clear, 0.55f), this);
            _warnings.AudioCueRaised += OnWarning;

            // 接线点(不改 JourneyController):每次房间规则提示出现(RuleShown)、恢复进局时的当前房间
            // 都据此切换世界听觉;流程进入结算/主菜单时停止音乐与环境声,避免带进下一局或菜单。
            if (_boot.Journey != null) _boot.Journey.RuleShown += OnRoomRuleShown;
            if (_boot.Flow != null) _boot.Flow.StateChanged += OnFlowStateChanged;
            if (_boot.TimeControl != null)
            {
                _pauseProbe = () => _boot.TimeControl != null && _boot.TimeControl.IsPaused;
                _audio.PausePredicate = _pauseProbe;
            }

            _audio.PlayMusic(_defaultMusic, volume: WorldAudioCatalog.DefaultMusicVolume);
            var roomWorld = _boot.Journey?.Run?.CurrentRoom?.WorldId;
            if (!string.IsNullOrEmpty(roomWorld)) EnterWorld(roomWorld);
        }

        /// <summary>当前正在使用的世界 id;尚未切入世界主题时为 null(沿用旧的默认音乐)。</summary>
        public string CurrentWorldId => _currentWorldId;

        /// <summary>当前世界的音乐片段名;局外/未知世界为旧版默认音乐名。</summary>
        public string CurrentMusicClip => _audio.MusicSource.clip != null ? _audio.MusicSource.clip.name : null;

        /// <summary>当前世界的环境声片段名;没有环境声时为 null。</summary>
        public string CurrentAmbienceClip => _audio.AmbienceSource.clip != null ? _audio.AmbienceSource.clip.name : null;

        /// <summary>世界是否已切入独立主题(音乐+环境声);回退到旧版默认音乐时为 false。</summary>
        public bool HasWorldTheme => _worldThemeActive;

        /// <summary>
        /// 切入一个世界的听觉主题。同一世界再次调用不重启(连续推进不断音);换世界立即切到新音乐与新环境声,
        /// 旧曲目与旧环境声马上停止,不拖尾、不残留。未配置主题的世界回退到旧版默认音乐。
        /// </summary>
        public void EnterWorld(string worldId)
        {
            if (_disposed) return;
            if (_worldThemeActive && string.Equals(_currentWorldId, worldId, StringComparison.Ordinal)) return;

            var theme = WorldAudioCatalog.Resolve(worldId);
            _currentWorldId = worldId;
            _worldThemeActive = true;
            _audio.PlayMusic(Clip(theme.MusicClip), volume: theme.MusicVolume);
            if (theme.HasAmbience) _audio.PlayAmbience(Clip(theme.AmbienceClip), volume: theme.AmbienceVolume);
            else _audio.StopAmbience();
        }

        /// <summary>停止当前世界的音乐与环境声(进入结算、回主菜单或离房清场时调用)。</summary>
        public void StopWorldAudio()
        {
            if (_disposed) return;
            _audio.StopMusic();
            _audio.StopAmbience();
            _worldThemeActive = false;
            _currentWorldId = null;
        }

        /// <summary>
        /// 播放七类事件音之一。<see cref="JourneyEventKind.Warning"/> 走预留的预警声道与独立音色,
        /// 其余六类走普通音效池;世界预告不占敌方攻击的预警声道。
        /// </summary>
        public AudioVoice PlayEvent(JourneyEventKind kind, float volume = 1f, float pitch = 1f)
        {
            if (_disposed) return null;
            var clip = EventClip(kind);
            return WorldAudioCatalog.UsesWarningPool(kind)
                ? _audio.PlayWarning(clip, volume, pitch)
                : _audio.PlaySfx(clip, volume, pitch);
        }

        /// <summary>取某类事件对应的音频片段(新武器/新首领/新角色的界面与提示可复用它)。</summary>
        public AudioClip EventClip(JourneyEventKind kind) => Clip(WorldAudioCatalog.EventClipName(kind));

        /// <summary>
        /// 新武器、新首领、新角色需要的自定义音效接口:从 Resources/JourneyAudio 按片段名取音效,
        /// 走统一音效池与音效音量。片段缺失时抛出异常,与既有资源缺失处理一致。
        /// </summary>
        public AudioVoice PlayClip(string clipName, float volume = 1f, float pitch = 1f)
        {
            if (_disposed) return null;
            return _audio.PlaySfx(Clip(clipName), volume, pitch);
        }

        /// <summary>世界规则预告(风场变向、巨浪、墨势等):独立于敌方预警的专用音色,只走音效池。</summary>
        public void WorldPreview(string worldId) => PlayEvent(JourneyEventKind.WorldPreview, 0.75f);

        /// <summary>风场在变向预告开始时调用。保留旧入口,改用世界预告的专用音色,不占用预留预警声道。</summary>
        public void WindWarning() => WorldPreview("world.pastoral");

        private void OnRoomRuleShown(RoomPlan plan)
        {
            if (plan != null) EnterWorld(plan.WorldId);
        }

        private void OnFlowStateChanged(FlowStateId previous, FlowStateId current)
        {
            if (current == FlowStateId.Results || current == FlowStateId.MainMenu) StopWorldAudio();
        }

        /// <summary>WP-07 新武器音效:棍棒挥砍。法杖的普攻在开枪事件里播,蓄力松开在释放事件里播。</summary>
        private void OnWeaponAttackStarted(AttackStartedEvent evt)
        {
            var build = _boot.Combat != null ? _boot.Combat.Build : _boot.Journey?.Run?.Build;
            if (build == null || !ReferenceEquals(evt.Attack.Owner, build.Player))
            {
                return;
            }

            var weapon = build.Weapons.FindByRunner(evt.Attack);
            if (weapon == null)
            {
                return;
            }

            if (weapon.Type == WeaponType.Club)
            {
                PlayClip(WorldAudioCatalog.ClubSwingClip, 0.45f, 1.05f);
            }
        }

        private void OnWeaponShot(ShotFiredEvent evt)
        {
            var build = _boot.Combat != null ? _boot.Combat.Build : _boot.Journey?.Run?.Build;
            if (build == null || !ReferenceEquals(evt.Gun.Owner, build.Player))
            {
                return;
            }

            var weapon = build.Weapons.Held;
            if (weapon != null && ReferenceEquals(weapon.Gun, evt.Gun) && weapon.Type == WeaponType.Staff)
            {
                PlayClip(WorldAudioCatalog.StaffCastClip, 0.32f, 1f);
            }
        }

        private void OnWeaponSpecialReleased(WeaponSpecialChargeReleasedEvent evt)
        {
            if (evt.Weapon == null)
            {
                return;
            }

            if (evt.Weapon.Type == WeaponType.Club)
            {
                PlayClip(WorldAudioCatalog.ClubSlamClip, 0.6f, 0.85f);
            }
            else if (evt.Weapon.Type == WeaponType.Staff)
            {
                PlayClip(WorldAudioCatalog.StaffBurstClip, 0.55f, 0.85f);
            }
        }

        private void OnHit(AfterHitEvent evt)
        {
            // 无敌穿过、弹反和取消也会发 AfterHitEvent,不能误报受击。
            if (evt.Result.Outcome != HitOutcome.Damaged) return;
            if (evt.Hit.Target.Faction == Faction.Player)
            {
                PlayEvent(JourneyEventKind.Hurt, 0.85f);
            }
            else if (evt.Hit.ResolveAttackFaction() == Faction.Player)
            {
                PlayEvent(JourneyEventKind.Hit, evt.Result.Killed ? 0.7f : 0.4f);
            }
        }

        private void OnWarning(EnemyWarningAudioCue cue)
        {
            // 屏外攻击同样会收到 AudioCueRaised,不再因方向提示重复播放。
            var clip = cue.ClipId == EnemyWarningCues.Unparryable ? _unparryable : EventClip(JourneyEventKind.Warning);
            _audio.PlayWarning(clip, 0.85f);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bus.UnsubscribeSource(this);
            _warnings.AudioCueRaised -= OnWarning;
            if (_boot.Journey != null) _boot.Journey.RuleShown -= OnRoomRuleShown;
            if (_boot.Flow != null) _boot.Flow.StateChanged -= OnFlowStateChanged;
            if (_pauseProbe != null && _audio != null && _audio.PausePredicate == _pauseProbe) _audio.PausePredicate = null;
            _menus.Dispose();
            // 清房和致命一击可能与结算同帧,让短音效自然播完;音乐与环境声立即停,不留残响。
            if (_audio != null)
            {
                _audio.StopMusic();
                _audio.StopAmbience();
            }
        }

        private AudioClip Clip(string name)
        {
            if (!_clips.TryGetValue(name, out var clip))
            {
                clip = Load(name);
                _clips[name] = clip;
            }

            return clip;
        }

        private static AudioClip Load(string name) => Resources.Load<AudioClip>("JourneyAudio/" + name)
            ?? throw new InvalidOperationException($"找不到音频片段 Resources/JourneyAudio/{name}。");

        /// <summary>仅在局外菜单单独使用;开局前释放,局内由 JourneyAudio 自己接管。</summary>
        public static IDisposable BindMenus(GameBootstrap boot) => new MenuSounds(boot.Ui, boot.Audio);

        private sealed class MenuSounds : IDisposable
        {
            private readonly UiRoot _ui;
            private readonly AudioService _audio;
            private readonly AudioClip _click = Load(WorldAudioCatalog.EventClipName(JourneyEventKind.Ui));
            private int _lastFrame = -1;

            public MenuSounds(UiRoot ui, AudioService audio)
            {
                _ui = ui;
                _audio = audio;
                _ui.ModalsChanged += Play;
                _ui.Root.RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
                _ui.Root.RegisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
            }

            private void OnPointerUp(PointerUpEvent evt)
            {
                if (evt.button == 0) OnControl(evt.target);
            }

            private void OnSubmit(NavigationSubmitEvent evt) => OnControl(evt.target);

            private void OnControl(IEventHandler target)
            {
                for (var element = target as VisualElement; element != null; element = element.parent)
                {
                    if (element is Button || element is Toggle || element is Slider)
                    {
                        if (element.enabledInHierarchy) Play();
                        return;
                    }
                }
            }

            private void Play()
            {
                // 点击会在同一帧触发关页、开页;键盘取消只改变模态栈。
                if (_lastFrame == Time.frameCount) return;
                _lastFrame = Time.frameCount;
                _audio.PlaySfx(_click, 0.45f);
            }

            public void Dispose()
            {
                _ui.ModalsChanged -= Play;
                _ui.Root.UnregisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
                _ui.Root.UnregisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
            }
        }
    }
}
