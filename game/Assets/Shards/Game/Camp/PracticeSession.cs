using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.UI;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Camp
{
    /// <summary>
    /// 一次练习(J01):在无致死风险的田园房间里亲手完成移动、瞄准、连击、闪避、切换、换弹和交互。
    /// 练习用的是自己的临时局与构筑:不写断点、不结算、不记叙事、不入账,离开时全部丢弃,
    /// 所以练习里拿到的物品不会带进正式局。玩家全程带着练习保护,任何来源的伤害都不会生效。
    /// </summary>
    public sealed class PracticeSession : IDisposable
    {
        /// <summary>练习保护的无敌来源名。</summary>
        public const string WardSource = "campPractice";

        public const int StepCount = 7;

        /// <summary>完成一次连击需要的命中次数。</summary>
        public const int HitsNeeded = 3;

        private const float MoveNeeded = 3f;
        private const float TurnNeeded = 30f;

        private readonly GameBootstrap _boot;
        private readonly CampText _text;
        private readonly RunState _run;
        private readonly PlayerCharacter _player;
        private readonly Action _leave;
        private readonly List<PracticeTarget> _targets = new List<PracticeTarget>();
        private readonly bool[] _done = new bool[StepCount];
        private WeaponPickup _pickup;
        private PracticeHud _hud;
        private PracticePauseScreen _pause;
        private Vector3 _lastPosition;
        private float _lastYaw;
        private float _moved, _turned;
        private int _hits;
        private int _lastRemaining = -1;
        private bool _reloadStarted, _interacted, _granted, _disposed, _leaving;

        public PracticeSession(GameBootstrap boot, CampText text, RunState run, PlayerCharacter player, Action leave)
        {
            _boot = boot ? boot : throw new ArgumentNullException(nameof(boot));
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _run = run ?? throw new ArgumentNullException(nameof(run));
            _player = player ? player : throw new ArgumentNullException(nameof(player));
            _leave = leave ?? throw new ArgumentNullException(nameof(leave));
            _player.Unit.Invincibility.Add(WardSource);
            _lastPosition = _player.Position;
            _lastYaw = Yaw;
            var bus = _boot.Combat.Bus;
            bus.Subscribe<AfterHitEvent>(OnAfterHit, this);
            bus.Subscribe<DodgeStartedEvent>(OnDodge, this);
            bus.Subscribe<HeldWeaponChangedEvent>(OnHeld, this);
            _player.Interactor.Interacted += OnInteracted;
        }

        /// <summary>已经完成的步骤数。</summary>
        public int CompletedSteps => _done.Count(done => done);

        public bool IsComplete => CompletedSteps == StepCount;

        public bool IsStepDone(int index) => index >= 0 && index < StepCount && _done[index];

        /// <summary>当前这一步的序号;全部完成时为 -1。</summary>
        public int CurrentStep => Array.IndexOf(_done, false);

        public IReadOnlyList<PracticeTarget> Targets => _targets;

        /// <summary>练习武器:用来亲手试一次拾取与替换。</summary>
        public WeaponPickup Pickup => _pickup;

        /// <summary>对靶子造成伤害的命中次数。</summary>
        public int Hits => _hits;

        /// <summary>控制权交到玩家手里之后:摆靶子、放练习武器、开出口裂隙、挂步骤面板。</summary>
        public void GrantControl(Room room, RiftSites sites, FieldHud hud)
        {
            if (_disposed || _granted) return;
            _granted = true;
            var forward = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            _targets.Add(PracticeTarget.Create(_boot.Combat, room.NearestValidPosition(room.PlayerSpawn + forward * 4.2f - right * 1.5f), "left"));
            _targets.Add(PracticeTarget.Create(_boot.Combat, room.NearestValidPosition(room.PlayerSpawn + forward * 4.2f + right * 1.5f), "right"));

            var carried = new HashSet<string>(_run.Build.Weapons.GetCarried().Select(w => w.Def.Id), StringComparer.Ordinal);
            var def = _boot.Combat.Content.Weapons.Items.FirstOrDefault(w => !carried.Contains(w.Id));
            if (def != null)
            {
                var weapon = _run.Build.Weapons.Create(def, Rarity.Common);
                _pickup = WeaponPickup.Create(_boot.Interactions, weapon,
                    room.NearestValidPosition(room.PlayerSpawn + forward * 2.6f + right * 3f), _boot.transform);
            }

            // 出口裂隙挂一块真实门牌(世界、视角、收益、风险),让玩家在出发前先学会读它。
            if (_run.Doors.Count > 0)
            {
                var plan = _run.Doors[0];
                hud.TrackDoor(sites.AddDoor(0, plan, Leave), plan);
            }

            _hud = new PracticeHud();
            // 先放进图层(界面树在第一次显示时创建),再绑定文字。
            _boot.Ui.Show(_hud, UiLayer.Hud);
            _hud.Bind(_text);
            RefreshHud();
        }

        /// <summary>每帧推进:按玩家真实做出的操作勾掉步骤。</summary>
        public void Tick(float deltaTime)
        {
            if (_disposed || !_granted || _leaving) return;
            var position = _player.Position;
            if (_boot.Input.Mode == InputMode.Gameplay && !_boot.Ui.IsModalOpen)
            {
                var moved = position - _lastPosition;
                moved.y = 0f;
                _moved += moved.magnitude;
                _turned += Mathf.Abs(Mathf.DeltaAngle(_lastYaw, Yaw));
            }

            _lastPosition = position;
            _lastYaw = Yaw;
            if (_moved >= MoveNeeded) _done[0] = true;
            if (_turned >= TurnNeeded) _done[1] = true;
            if (_hits >= HitsNeeded) _done[2] = true;
            var magazine = _player.Build.Weapons.Held?.Gun?.Magazine;
            if (magazine != null)
            {
                if (magazine.IsReloading) _reloadStarted = true;
                if (_reloadStarted && !magazine.IsReloading && magazine.Remaining == magazine.Capacity) _done[5] = true;
                // 换弹快到一帧之内就完成时看不到"换弹中":弹匣从不满回到满同样算换弹完成。
                if (_lastRemaining >= 0 && _lastRemaining < magazine.Capacity && magazine.Remaining == magazine.Capacity) _done[5] = true;
                _lastRemaining = magazine.Remaining;
            }
            if (_interacted) _done[6] = true;
            RefreshHud();
        }

        /// <summary>打开练习暂停页;已经打开时什么都不做。</summary>
        public void OpenPause()
        {
            if (_disposed || _leaving || !_granted || (_pause != null && _pause.IsOpen)) return;
            _pause ??= new PracticePauseScreen { Skip = Leave };
            // 先压栈(界面树在第一次显示时创建),再绑定文字。
            _boot.Ui.PushModal(_pause);
            _pause.Bind(_text);
        }

        /// <summary>离开练习(跳过,或穿过出口裂隙)。</summary>
        public void Leave()
        {
            if (_disposed || _leaving) return;
            _leaving = true;
            _leave();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _boot.Combat.Bus.UnsubscribeSource(this);
            if (_player)
            {
                _player.Interactor.Interacted -= OnInteracted;
                _player.Unit.Invincibility.Remove(WardSource);
            }

            foreach (var target in _targets) target.Dispose();
            _targets.Clear();
            _hud?.Close();
            _pause?.Close();
            _hud = null;
            _pause = null;
            _pickup = null;
        }

        private float Yaw => _boot.Views.Rig?.Yaw ?? _player.FacingYaw;

        private void OnAfterHit(AfterHitEvent evt)
        {
            if (evt.Hit.Attacker != _player.Unit || !(evt.Result.HealthLost > 0f)) return;
            foreach (var target in _targets)
            {
                if (target.Unit != evt.Hit.Target) continue;
                _hits++;
                return;
            }
        }

        private void OnDodge(DodgeStartedEvent evt)
        {
            if (evt.Unit == _player.Unit) _done[3] = true;
        }

        private void OnHeld(HeldWeaponChangedEvent evt)
        {
            if (evt.Previous != null && evt.Current != null && evt.Previous != evt.Current) _done[4] = true;
        }

        private void OnInteracted(IInteractable target)
        {
            if (target is WeaponPickup) _interacted = true;
        }

        private void RefreshHud()
        {
            if (_hud == null) return;
            var input = _boot.Input;
            string Key(UnityEngine.InputSystem.InputAction action) => input.GetBindingDisplayName(action);
            var lines = new[]
            {
                _text.Format("camp.practice.step.move", new LocArgs { { "move", Key(input.Move) } }),
                _text.Format("camp.practice.step.aim"),
                _text.Format("camp.practice.step.combo", new LocArgs
                {
                    { "attack", Key(input.PrimaryAttack) }, { "count", HitsNeeded }, { "hits", Mathf.Min(_hits, HitsNeeded) },
                }),
                _text.Format("camp.practice.step.dodge", new LocArgs { { "dodge", Key(input.Dodge) } }),
                _text.Format("camp.practice.step.switch", new LocArgs { { "next", Key(input.NextWeapon) }, { "prev", Key(input.PreviousWeapon) } }),
                _text.Format("camp.practice.step.reload", new LocArgs { { "reload", Key(input.Reload) } }),
                _text.Format("camp.practice.step.interact", new LocArgs { { "interact", Key(input.Interact) } }),
            };
            string closing = IsComplete
                ? _text.Format("camp.practice.step.done", new LocArgs { { "pause", Key(input.Pause) } })
                : null;
            _hud.Present(lines, CurrentStep, CompletedSteps, Key(input.Pause), closing);
        }
    }
}
