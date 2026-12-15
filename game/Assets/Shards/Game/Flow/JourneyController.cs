using System;
using System.Linq;
using Shards.Core.Combat;
using Shards.Core.Run;
using Shards.Game.Audio;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using Function = Shards.Core.Difficulty.RoomFunction;
using Object = UnityEngine.Object;

namespace Shards.Game.Flow
{
    /// <summary>只执行 Core 交出的计划。局、房间和清场的生命周期互不替代。</summary>
    public sealed class JourneyController : IDisposable
    {
        readonly GameBootstrap _boot;
        readonly JourneyMenus _menus;
        JourneyAudio _audio;
        IDisposable _menuAudio;
        FieldHud _hud;
        LootPanels _loot;
        RiftSites _sites;
        PastoralWind _wind;
        bool _loading, _finished, _disposed, _started;
        int _lastModalFrame = -1;
        double _doorTime;
        float _geometryCheck;
        readonly Collider[] _overlaps = new Collider[12];
        public RunState Run { get; private set; }
        public JourneyTiming Timing { get; private set; }
        public Room Room { get; private set; }
        public PlayerCharacter Player { get; private set; }
        public EncounterWaves Waves { get; private set; }
        public bool InControl => Live && !_loading && !_boot.Ui.IsModalOpen;
        bool Live => !_disposed && !_finished && Run != null && !Run.IsEnded;
        public event Action<RoomPlan> RuleShown;
        public event Action<RoomPlan> ControlGranted;
        public event Action<RunResult> ResultShown;

        public JourneyController(GameBootstrap boot)
        {
            _boot = boot;
            _menus = new JourneyMenus(boot);
            _menuAudio = JourneyAudio.BindMenus(boot);
            boot.Transitions.ControlHintRequested += OnHint;
            boot.Ui.ModalsChanged += OnModals;
            _menus.ShowMain(Start);
        }

        void OnModals()
        {
            _lastModalFrame = Time.frameCount;
            if (Player && _boot.Ui.IsModalOpen) Player.Weapons.SetPrimaryHeld(false);
        }

        void Start()
        {
            if (_disposed || !_boot.Flow.CanTransition(FlowStateId.RunIntro)) return;
            _boot.Flow.TransitionTo(FlowStateId.RunIntro);
            _finished = false;
            try
            {
                _boot.Ui.CloseAllModals();
                _boot.TimeControl.ResetRun();
                if (_started) _boot.RenewCombat();
                var seed = !_started && _boot.Options.Seed.HasValue ? unchecked((ulong)_boot.Options.Seed.Value)
                    : unchecked((ulong)(Guid.NewGuid().GetHashCode() & int.MaxValue));
                _started = true;
                _boot.Transitions.BeginRun();
                _boot.Rendering.Style.ApplyEnvironment(_boot.MainCamera);
                Player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                    Input = _boot.Input, Interactions = _boot.Interactions, View = _boot.Views,
                }, Vector3.zero, 0f);
                Run = RunState.Start(_boot.Combat.Content, seed, Player.Build);
                Timing = new JourneyTiming(Run, _boot.GetComponent<JourneyPilot>());
                Debug.Log($"[Shards] Run seed={seed}");
                _menuAudio?.Dispose();
                _menuAudio = null;
                _audio = new JourneyAudio(_boot);
                _hud = new FieldHud(_boot);
                _loot = new LootPanels(_boot, Run);
                _loot.RewardClosed += OnRewardClosed;
                _menus.Intro();
                _doorTime = Time.realtimeSinceStartupAsDouble;
                Enter(_boot.Layouts.Resolve(Run.CurrentRoom));
            }
            catch (Exception error) { Fail(error); }
        }

        void Enter(IRoomTemplate template)
        {
            _loading = true;
            _boot.Flow.TransitionTo(FlowStateId.RoomEnter);
            _boot.Input.SetMode(InputMode.Ui);
            Player.Interactor.enabled = false;
            Player.Controller.enabled = false;
            Player.Weapons.SetPrimaryHeld(false);
            Player.Weapons.EndSpecial();
            _boot.Flow.TransitionTo(FlowStateId.RoomTransition);
            var plan = Run.CurrentRoom;
            var context = new ViewModeContext { Subject = Player };
            // 在盖满屏幕的回调中才替换导航数据；即使同档也使用新的房间边界和落点。
            _boot.Transitions.Begin(template.ViewMode, context, () =>
            {
                try
                {
                    ReleaseRoom();
                    Room = template.Build(new RoomBuildContext
                    {
                        Config = _boot.Tuning.Rooms, Parent = _boot.transform, Style = ResolveStyle,
                    });
                    var issues = RoomValidator.Validate(Room, _boot.Tuning.Rooms);
                    if (issues.Count != 0) throw new Shards.Core.Data.ContentValidationException(issues);
                    var next = Room.CreateViewContext(Player);
                    context.RoomBounds = next.RoomBounds;
                    context.FloorHeight = next.FloorHeight;
                    Player.Teleport(Room.PlayerSpawn);
                    Player.SnapFacing(Quaternion.Euler(0, Room.PlayerSpawnYaw, 0) * Vector3.forward);
                    _sites = new RiftSites(_boot, Room);
                    _wind = new PastoralWind(_boot, Room, plan.Seed);
                    _wind.Warning += _audio.WindWarning;
                    _boot.Enemies.BindRoom(Room);
                    _boot.Enemies.WindDirection = () => _wind.Direction;
                    _boot.Enemies.GustRequested += _wind.Gust;
                    Debug.Log($"[Shards] Enter {plan} layout={Room.TemplateId}");
                }
                catch (Exception error) { Fail(error); }
            });
            _boot.Transitions.WhenFinished(() =>
            {
                if (!Live || plan != Run.CurrentRoom) return;
                try { GrantControl(plan); }
                catch (Exception error) { Fail(error); }
            });
        }

        Material ResolveStyle(string slot) => _boot.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        void OnHint(ViewModeEntry entry)
        {
            if (Live) _menus.Hint(entry.Profile.Id, entry.FirstTimeThisRun);
        }

        void GrantControl(RoomPlan plan)
        {
            _boot.Flow.TransitionTo(FlowStateId.RoomRulePrompt);
            _menus.Banner(_boot.Localizer.Get("journey.field.rule"), 3.5f);
            RuleShown?.Invoke(plan);
            _boot.Flow.TransitionTo(FlowStateId.RoomSealEntrance);
            _sites.SealEntrance();
            Player.Controller.enabled = true;
            Player.Interactor.enabled = true;
            _boot.Input.SetMode(InputMode.Gameplay);
            _loading = false;
            if (plan.HasEnemies)
            {
                _boot.Flow.TransitionTo(plan.Function == Function.Boss ? FlowStateId.Boss : FlowStateId.RoomWaves);
                Waves = new EncounterWaves(_boot, Room, plan);
            }
            else
            {
                if (plan.Function == Function.Rest)
                {
                    _boot.Flow.TransitionTo(FlowStateId.Rest);
                    _sites.AddRest(() =>
                    {
                        if (!InControl || Run.CurrentRoom != plan || !Run.CanUseRestPoint) return;
                        var healed = Run.UseRestPoint();
                        _sites.RemoveRest();
                        _menus.Banner(_boot.Localizer.Get("journey.field.rest") + $" +{healed:0.#}", 2f);
                        Debug.Log($"[Shards] Rest healed={healed} hp={Player.Health}");
                    });
                }
                else _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
                OpenDoors();
            }
            Debug.Log($"[Shards] Control room={plan.RoomIndex} mode={Room.ViewMode} hp={Player.Health} door_ms={(Time.realtimeSinceStartupAsDouble - _doorTime) * 1000:0.0}");
            ControlGranted?.Invoke(plan);
        }

        void OpenDoors()
        {
            var current = Run.CurrentRoom;
            for (var i = 0; i < Run.Doors.Count; i++)
            {
                var index = i;
                var plan = Run.Doors[i];
                _boot.Layouts.Resolve(plan);
                var position = _sites.AddDoor(i, plan, () =>
                {
                    if (!InControl || Run.CurrentRoom != current) return;
                    if (Run.Reward?.HasUnclaimed == true) _menus.ConfirmLeave(() => CommitDoor(index, plan));
                    else CommitDoor(index, plan);
                });
                _hud.TrackDoor(position, plan);
                Debug.Log($"[Shards] Door {i}: {plan}");
            }
        }

        void CommitDoor(int index, RoomPlan plan)
        {
            if (!Live || _loading || index >= Run.Doors.Count || Run.Doors[index] != plan) return;
            try
            {
                var template = _boot.Layouts.Resolve(plan);
                _doorTime = Time.realtimeSinceStartupAsDouble;
                _loading = true;
                Run.EnterDoor(index);
                Timing.Enter(plan);
                _sites.Dispose();
                _sites = null;
                _hud.ClearDoors();
                WeaponPickup.ClearRoom();
                _boot.Projectiles.ClearAll();
                Enter(template);
            }
            catch (Exception error) { Fail(error); }
        }

        void OnRewardClosed()
        {
            if (Live && Run.Reward?.IsResolved == true) _sites?.RemoveReward();
        }

        void ClearFight()
        {
            Waves.Dispose();
            Waves = null;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            Run.Build.EnemiesAlive = false;
            Run.CompleteRoom();
            _boot.Combat.Bus.Publish(new RoomClearedEvent());
            if (Run.IsEnded) { Finish(); return; }
            _boot.Flow.TransitionTo(FlowStateId.RoomCleared);
            _menus.Banner(_boot.Localizer.Get("journey.field.clear"), 3f);
            _boot.Flow.TransitionTo(FlowStateId.RoomReward);
            var offer = Run.Reward;
            if (offer != null && offer.HasUnclaimed)
            {
                _sites.AddReward(() => { if (InControl && Run.Reward == offer) _loot.OpenReward(); });
                Debug.Log($"[Shards] Reward {offer.Category} picks={offer.PicksAllowed} candidates=" +
                    string.Join(",", offer.Candidates.Select(c => c.Def.Id + ":" + c.Rarity)));
            }
            _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
            OpenDoors();
        }

        internal void ReadInput()
        {
            if (!Live || _boot.Ui.IsModalOpen || Time.frameCount == _lastModalFrame) return;
            if (_boot.Input.Pause.WasPressedThisFrame() || (_loading && _boot.Input.UiMap.FindAction(InputNames.Ui.Cancel).WasPressedThisFrame())) Pause();
            else if (!_loading && _boot.Input.BuildPanel.WasPressedThisFrame()) _loot.OpenBuild();
        }

        internal void FocusLost()
        {
            if (Live && !_boot.TimeControl.IsPaused) Pause();
        }

        void Pause()
        {
            var run = Run;
            _menus.Pause(_loot.OpenBuild, () => { if (Live && run == Run) run.Abandon(); });
        }

        // 在战斗和所有死亡订阅完成后才检查全灭。末击同帧归零优先判负，延迟爆裂由波次等待。
        internal void Tick(float dt)
        {
            if (_disposed || _finished || Run == null) return;
            try
            {
                if (!Run.IsEnded && Player.IsDead) Run.PlayerDied();
                if (Run.IsEnded) { Finish(); return; }
                Timing.Sample(Run, _loading, _loot.ChoosingReward, _boot.TimeControl.IsPaused);
                if (_boot.TimeControl.IsPaused || dt <= 0f) return;
                Run.Tick(dt);
                if (_loading) return;
                CheckBoundary(dt);
                _wind.Tick(dt);
                Waves?.Tick(dt);
                if (Waves?.Complete == true && Live) ClearFight();
                if (Live) _hud.Refresh(Run, _wind.Direction, _wind.Forecast, _wind.WarningSeconds);
            }
            catch (Exception error) { Fail(error); }
        }

        void CheckBoundary(float dt)
        {
            var point = Player.Position;
            if (!Room.IsOutOfBounds(point))
            {
                _geometryCheck -= dt;
                if (_geometryCheck > 0) return;
                _geometryCheck = 0.25f;
                int n = Physics.OverlapSphereNonAlloc(Player.Center, 0.1f, _overlaps, ~0, QueryTriggerInteraction.Ignore);
                bool stuck = false;
                for (int i = 0; i < n; i++) stuck |= Room.Owns(_overlaps[i]);
                if (!stuck) return;
            }
            Player.Teleport(Room.NearestValidPosition(point));
            Player.Unit.SetHealth(Mathf.Max(Mathf.Min(1f, Player.Health), Player.Health - _boot.Tuning.Rooms.RecoveryDamage));
        }

        void ReleaseRoom()
        {
            Waves?.Dispose();
            Waves = null;
            _sites?.Dispose();
            _sites = null;
            if (_wind != null)
            {
                _boot.Enemies.WindDirection = null;
                _boot.Enemies.GustRequested -= _wind.Gust;
                _wind.Warning -= _audio.WindWarning;
                _wind.Dispose();
                _wind = null;
            }
            if (Room == null) return;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            Room.Dispose();
            Room = null;
        }

        void Retire()
        {
            _finished = true;
            _loading = false;
            _boot.Transitions.Abort();
            _boot.Ui.CloseAllModals();
            _boot.Input.SetMode(InputMode.Ui);
            if (_loot != null)
            {
                _loot.RewardClosed -= OnRewardClosed;
                _loot.Dispose();
                _loot = null;
            }
            ReleaseRoom();
            WeaponPickup.ClearRoom();
            Run?.Build.LeaveRoom();
            _hud?.Dispose();
            _hud = null;
            _audio?.Dispose();
            _audio = null;
            if (!_disposed) _menuAudio ??= JourneyAudio.BindMenus(_boot);
            _boot.Views.Exit();
            if (Player)
            {
                Player.gameObject.SetActive(false);
                Object.Destroy(Player.gameObject);
                Player = null;
            }
            _boot.Combat.enabled = false;
            _boot.TimeControl.ResetRun();
        }

        void Finish()
        {
            Timing.Finish(Run);
            var result = Run.Result;
            Debug.Log($"[Shards] Result {Run.Outcome} seed={Run.Seed} rooms={Run.RoomsReached} kills={Run.Kills} elapsed={Run.ElapsedSeconds:0.0}");
            Retire();
            _boot.Flow.TransitionTo(FlowStateId.Results);
            _menus.ShowResult(result, Start, Menu);
            ResultShown?.Invoke(result);
        }

        void Menu()
        {
            if (_boot.Flow.Current != FlowStateId.Results) return;
            Run = null;
            _boot.Flow.TransitionTo(FlowStateId.MainMenu);
            _menus.ShowMain(Start);
        }

        void Fail(Exception error)
        {
            Debug.LogError($"[Shards] {Run?.CurrentRoom}: {error}");
            if (!_finished) Retire();
            if (_boot.Flow.CanTransition(FlowStateId.Results)) _boot.Flow.TransitionTo(FlowStateId.Results);
            _menus.Fatal(_boot.Localizer.Get("journey.field.failed") + "\n" + Run?.CurrentRoom?.TemplateId, Menu);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _boot.Ui.ModalsChanged -= OnModals;
            _boot.Transitions.ControlHintRequested -= OnHint;
            if (!_finished && Run != null) Retire();
            _menuAudio?.Dispose();
            _menus.Dispose();
        }
    }
}
