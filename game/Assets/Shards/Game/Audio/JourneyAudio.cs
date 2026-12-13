using System;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Enemies.Warnings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.Audio
{
    /// <summary>每局只接一次。敌人换房后仍由同一个调度器发出预警。</summary>
    public sealed class JourneyAudio : IDisposable
    {
        private readonly AudioService _audio;
        private readonly CombatEventBus _bus;
        private readonly EnemyWarningSystem _warnings;
        private readonly IDisposable _menus;
        private readonly AudioClip _music = Load("determined_pursuit_loop");
        private readonly AudioClip _hit = Load("chop");
        private readonly AudioClip _hurt = Load("impactMetal_004");
        private readonly AudioClip _skill = Load("knifeSlice2");
        private readonly AudioClip _warning = Load("error_002");
        private readonly AudioClip _unparryable = Load("error_003");
        private readonly AudioClip _clear = Load("confirmation_002");
        private readonly AudioClip _wind = Load("cloth1");
        private bool _disposed;

        public JourneyAudio(GameBootstrap boot)
        {
            _audio = boot.Audio;
            _bus = boot.Combat.Bus;
            _warnings = boot.Enemies.Warnings;
            _menus = BindMenus(boot);
            _bus.Subscribe<AfterHitEvent>(OnHit, this);
            _bus.Subscribe<ActiveSkillUsedEvent>(_ => _audio.PlaySfx(_skill, 0.65f), this);
            _bus.Subscribe<WeaponSkillUsedEvent>(_ => _audio.PlaySfx(_skill, 0.65f), this);
            _bus.Subscribe<RoomClearedEvent>(_ => _audio.PlaySfx(_clear, 0.55f), this);
            _warnings.AudioCueRaised += OnWarning;
            _audio.PlayMusic(_music, volume: 0.25f);
        }

        /// <summary>风场在变向预告开始时调用。旗帜声放慢,不占用敌方攻击的预留声道。</summary>
        public void WindWarning()
        {
            if (!_disposed) _audio.PlaySfx(_wind, pitch: 0.65f);
        }

        private void OnHit(AfterHitEvent evt)
        {
            // 无敌穿过、弹反和取消也会发 AfterHitEvent,不能误报受击。
            if (evt.Result.Outcome != HitOutcome.Damaged) return;
            if (evt.Hit.Target.Faction == Faction.Player)
            {
                _audio.PlaySfx(_hurt, 0.85f);
            }
            else if (evt.Hit.ResolveAttackFaction() == Faction.Player)
            {
                _audio.PlaySfx(_hit, evt.Result.Killed ? 0.7f : 0.4f);
            }
        }

        private void OnWarning(EnemyWarningAudioCue cue)
        {
            // 屏外攻击同样会收到 AudioCueRaised,不再因方向提示重复播放。
            _audio.PlayWarning(cue.ClipId == EnemyWarningCues.Unparryable ? _unparryable : _warning, 0.85f);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bus.UnsubscribeSource(this);
            _warnings.AudioCueRaised -= OnWarning;
            _menus.Dispose();
            // 清房和致命一击可能与结算同帧,让短音效自然播完。
            if (_audio != null && _audio.MusicSource != null && _audio.MusicSource.clip == _music)
            {
                _audio.StopMusic();
            }
        }

        private static AudioClip Load(string name) => Resources.Load<AudioClip>("JourneyAudio/" + name)
            ?? throw new InvalidOperationException($"找不到音频片段 Resources/JourneyAudio/{name}。");

        /// <summary>仅在局外菜单单独使用;开局前释放,局内由 JourneyAudio 自己接管。</summary>
        public static IDisposable BindMenus(GameBootstrap boot) => new MenuSounds(boot.Ui, boot.Audio);

        private sealed class MenuSounds : IDisposable
        {
            private readonly UiRoot _ui;
            private readonly AudioService _audio;
            private readonly AudioClip _click = Load("click_004");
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
