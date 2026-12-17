using System;
using System.IO;
using System.Linq;
using Shards.Core.Run;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace Shards.Game.Boot
{
    /// <summary>D21。仅观察正式流程；在本帧结束后由 Input System 把整份键鼠状态交给下一帧。</summary>
    [DefaultExecutionOrder(10000)]
    public sealed partial class JourneyPilot : MonoBehaviour
    {
        private const string GodSource = "shardsPilot";
        private GameBootstrap _boot;
        private JourneyPilotOptions _options;
        internal string Mode => _options.Mode;
        internal bool God => _options.God;
        private RunState _run;
        private JourneyController Journey => _boot.Journey;
        private PlayerCharacter Player => Journey.Player;
        private int Step => _run?.RoomsReached ?? -1;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private KeyboardState _keys;
        private MouseState _pointer;
        private int _clickStage;
        private string _clickName;
        private float _nextClick, _nextInteraction;
        private bool _pausedOnce, _cancelled, _returning, _twoComplete;
        private int _stopCountdown = -1;
        private bool _restarting, _restarted;
        private double _start;
        private bool _previousBackground;
        private InputSettings.BackgroundBehavior _previousBackgroundBehavior;
        private float _previousStep;
        private bool _unfocused, _godReleased, _focusProbeDone;
        private float _deathRestartAt = -1f;

        public static void Install(GameBootstrap boot)
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, "-shardsPilot")) return;
            try
            {
                var options = JourneyPilotOptions.Parse(args);
                Directory.CreateDirectory(options.Directory);
                boot.gameObject.AddComponent<JourneyPilot>().Begin(boot, options);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                AppExit.Quit(4);
            }
        }

        private bool _fixture;
#if UNITY_EDITOR
        public bool Finished => _done;
        public bool Passed => _success;
        public string Diagnostic { get; private set; }
        internal void BeginTest(GameBootstrap boot, JourneyPilotOptions options)
        {
            _fixture = true;
            Begin(boot, options);
        }
#endif
        private void Begin(GameBootstrap boot, JourneyPilotOptions options)
        {
            _boot = boot;
            _options = options;
            _start = Time.realtimeSinceStartupAsDouble;
            _previousBackground = Application.runInBackground;
            _previousStep = Time.captureDeltaTime;
            // 仅在显式回放对照中统一每次输入的游戏时步。真人和压力测量使用真实时钟。
            if (options.FixedStep) Time.captureDeltaTime = 1f / 60f;
            Application.runInBackground = true;
            if (!_fixture)
            {
                // 仅回放进程：窗口失焦时虚拟键鼠仍继续驱动游戏，供驱动点“继续”走出产品自身的失焦暂停。
                _previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            }
            StartRecording();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _boot.Input.Asset.devices = new InputDevice[] { _keyboard, _mouse };
            if (!_fixture) StartCoroutine(CaptureFrames());
        }

        private void LateUpdate()
        {
            if (_done || _boot == null) return;
            try
            {
                if (_error != null) throw new InvalidOperationException(_error);
                if (Elapsed > _options.Timeout) throw new TimeoutException(Status());
                _keys = default;
                _pointer = new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f };
                Observe();
                if (_stopCountdown >= 0)
                {
                    if (_stopCountdown-- == 0)
                    {
                        Complete(true, $"crossing-stop room={_run.CurrentRoom.RoomIndex} picks={_run.Reward.PicksTaken}/{_run.Reward.PicksAllowed} " +
                            $"taken={string.Join(",", _run.Reward.Candidates.Select((c, i) => c.IsTaken ? i : -1).Where(i => i >= 0))} {Loadout()}");
                        return;
                    }
                }
                Drive();
                InputSystem.QueueStateEvent(_keyboard, _keys);
                InputSystem.QueueStateEvent(_mouse, _pointer);
            }
            catch (Exception error)
            {
                Complete(false, error.ToString());
            }
        }

        private void Drive()
        {
            if (_clickStage > 0)
            {
                if (_clickStage == 3)
                {
                    _clickStage = 0;
                    var button = _clickButton;
                    _clickButton = null;
                    if (button != null && button.panel != null)
                    {
                        using (var submit = NavigationSubmitEvent.GetPooled())
                        {
                            submit.target = button;
                            button.SendEvent(submit);
                        }
                    }
                    return;
                }
                _pointer.position = _clickPoint;
                if (_clickStage == 2) _pointer = _pointer.WithButton(MouseButton.Left);
                _clickStage--;
                return;
            }
            if (!_fixture && _options.FocusProbeAt > 0f && !_focusProbeDone && Elapsed >= _options.FocusProbeAt)
            {
                _focusProbeDone = true;
                Log($"focus probe: OnApplicationFocus(false) at={Elapsed:F3}");
                _boot.SendMessage("OnApplicationFocus", false);
            }
            if (!_fixture)
            {
                // 产品行为不变：失焦仍由游戏自动暂停并停在暂停页；驱动继续运行并点“继续”恢复回放。
                if (!Application.isFocused)
                {
                    if (!_unfocused) { _unfocused = true; Log("focus lost: driver keeps running and resumes from pause"); }
                }
                else if (_unfocused)
                {
                    _unfocused = false;
                    Log("focus regained");
                }
            }
            if (_boot.Flow.Current == FlowStateId.MainMenu)
            {
                if (_options.Mode == "exit") Click("main-exit");
                else if (_options.IsJourneyMode)
                {
                    if (!_returning) Journey.StartFullJourney();
                    else if (Ready("main-start") != null) Complete(true, _run.Outcome.ToString());
                    return;
                }
                else if (!_returning) Click(MainButton());
                else if (Ready(MainButton()) != null
                    || (_options.Mode == "resume" && Ready("main-start") != null)) Complete(true, _run.Outcome.ToString());
                return;
            }
            if (_boot.Flow.Current == FlowStateId.Results)
            {
                if (_returning || Ready("results-menu") == null) return;
                var expected = _options.Mode switch
                {
                    "death" or "crossing-death" => RunOutcome.Death,
                    "two" or "abandon" or "again" => RunOutcome.Abandoned,
                    _ => RunOutcome.Victory,
                };
                if (_run?.Result?.Outcome != expected || (_options.Mode == "two" && !_twoComplete)
                    || ((_options.Mode == "death" || _options.Mode == "crossing-death") && !_hurt)
                    || ((_options.Mode == "abandon" || _options.Mode == "again") && !_cancelled))
                    throw new InvalidOperationException($"Unexpected result: {_run?.Outcome}, expected {expected}");
                if ((_options.Mode == "crossing" || _options.Mode == "resume")
                    && (!_run.IsCrossing || _run.History.Count != 18 || _run.CurrentRoom.Layer != 2))
                    throw new InvalidOperationException($"Crossing result incomplete: rooms={_run.History.Count} layer={_run.CurrentRoom.Layer}");
                if (_options.Mode == "crossing-death"
                    && (!_run.IsCrossing || _run.CurrentRoom.Layer != 2 || _run.History.Count < 10))
                    throw new InvalidOperationException($"Crossing death incomplete: crossing={_run.IsCrossing} rooms={_run.History.Count} layer={_run.CurrentRoom.Layer}");
                if (_options.IsJourneyMode
                    && (!_run.IsFullJourney || _run.Outcome != RunOutcome.Victory || _run.CurrentRoom.Layer != _run.TotalLayers || _run.CurrentRoom.Function != Shards.Core.Difficulty.RoomFunction.Boss))
                    throw new InvalidOperationException($"Journey incomplete: full={_run.IsFullJourney} outcome={_run.Outcome} rooms={_run.History.Count} layer={_run.CurrentRoom.Layer}/{_run.TotalLayers}");
                if (!_resultsShot)
                {
                    _resultsShot = true;
                    Picture("results");
                    return;
                }
                if (_options.Mode == "crossing-death" && !_restarted)
                {
                    if (!_restarting && Click("results-again"))
                    {
                        Log($"results-again after death seed={_run.Seed} room={_run.CurrentRoom.RoomIndex} layer={_run.CurrentRoom.Layer} {Loadout()}");
                        _restarting = true;
                        DetachRun();
                    }
                    return;
                }
                if (_options.Mode == "again" && !_restarted)
                {
                    if (!_restarting && Click("results-again"))
                    {
                        _restarting = true;
                        DetachRun();
                    }
                    return;
                }
                if (Click("results-menu")) _returning = true;
                return;
            }
            if (_run == null || _run.IsEnded) return;
            if (_options.Mode == "crossing-death" && _restarted)
            {
                if (_deathRestartAt < 0f && Journey.InControl && _run.CurrentRoom.Layer == 1 && _run.CurrentRoom.RoomIndex == 0)
                {
                    _deathRestartAt = Time.unscaledTime;
                    Log($"restart entered layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex} seed={_run.Seed} {Loadout()}");
                }
                if (_deathRestartAt >= 0f && Time.unscaledTime - _deathRestartAt >= 0.6f)
                    Complete(true, $"crossing-death restarted seed={_run.Seed} layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex} {Loadout()}");
                return;
            }
            if (_options.Mode == "leave" && Step == 2 && Journey.InControl)
            {
                Complete(_cancelled, "unclaimed: cancel then confirm");
                return;
            }
            var abandon = _twoComplete || ((_options.Mode == "abandon" || _options.Mode == "again")
                && Step == 1 && _boot.Enemies.AliveCount > 0);
            if (_boot.Ui.IsModalOpen)
            {
                if (Ready("leave-yes") != null)
                {
                    if (!_cancelled) _cancelled = Click("leave-cancel");
                    else Click("leave-yes");
                }
                else if (Ready("abandon-yes") != null)
                {
                    if (abandon && !_cancelled) _cancelled = Click("abandon-cancel");
                    else if (abandon) Click("abandon-yes");
                }
                else if (Ready("pause-resume") != null)
                {
                    if (abandon) Click("pause-abandon");
                    else if (Click("pause-resume")) _pausedOnce = true;
                }
                else if (_run.Reward?.HasUnclaimed == true) Loot();
                return;
            }
            if (_options.Mode == "first-reenter" && _run.CurrentRoom.RoomIndex == 1
                && _run.Phase == RunPhase.RoomCleared && _run.Reward != null && _run.Reward.PicksTaken >= 1)
            {
                Complete(true, $"first-reenter layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex} seed={_run.Seed} {Loadout()}");
                return;
            }
            if (_boot.Input.Mode != InputMode.Gameplay || !Player || !Player.Controller.enabled
                || Journey.Room == null || _boot.Transitions.IsRunning) return;
            if (abandon || (_options.Mode == "two" && Step == 1 && !_pausedOnce && _boot.Enemies.AliveCount > 0))
            {
                if (Time.unscaledTime >= _nextInteraction)
                {
                    _keys.Press(Key.Escape);
                    _nextInteraction = Time.unscaledTime + 0.45f;
                }
                return;
            }
            if (_run.Phase == RunPhase.InRoom) Fight();
            else if (_run.Phase == RunPhase.RoomCleared) Travel();
        }

        private string MainButton() => _options.Mode == "resume" ? "main-continue"
            : (_options.Mode == "crossing" || _options.Mode == "crossing-stop"
                || _options.Mode == "crossing-death" || _options.Mode == "first-reenter" ? "main-crossing" : "main-start");

        private void Loot()
        {
            var pending = _run.Reward.Pending;
            if (pending != null)
            {
                if (pending.EmptySlots.Count > 0) Click("loot-place-0");
                else Click("loot-replace-0"); // 首栏是铁刃，保留第二栏步枪。
            }
            else if (_options.Mode == "low") Click("loot-skip");
            else Click("loot-pick-" + _options.Pick(_run));
        }

        private Button Ready(string name)
        {
            var button = (_boot.Ui.TopModal?.Root ?? _boot.Ui.Root).Q<Button>(name);
            if (button?.panel == null || !button.enabledInHierarchy || !(button.worldBound.width > 0f)
                || !(button.worldBound.height > 0f)) return null;
            return button;
        }

        private Vector2 _clickPoint;
        private Button _clickButton;
        private bool _resultsShot;
        private bool Click(string name)
        {
            if (Time.unscaledTime < _nextClick) return false;
            var button = Ready(name);
            if (button == null) return false;
            var center = button.worldBound.center;
            var hit = button.panel.Pick(center);
            if (hit != button && (hit == null || !button.Contains(hit)))
            {
                var scroll = button.GetFirstAncestorOfType<ScrollView>();
                if (scroll == null) return false;
                _pointer.position = ToScreen(scroll.contentViewport.worldBound.center);
                _pointer.scroll = new Vector2(0f, center.y > scroll.contentViewport.worldBound.center.y ? -120f : 120f);
                return false;
            }
            _clickName = name;
            if (name.StartsWith("loot-", StringComparison.Ordinal)) _clickDetail = ChoiceDetail(name);
            if (!_fixture && !Application.isFocused)
            {
                // 窗口失焦时 UI Toolkit 会忽略指针输入；回放驱动先留一帧截图，再向同一按钮发送提交事件。
                // 按钮与处理逻辑仍是产品界面，失焦自动暂停与“聚焦仍暂停”不变。
                Log($"click {name} unfocused at={center}");
                Picture(name);
                _clickButton = button;
                _clickStage = 3; // 下一帧提交，保证本帧末拍到的仍是点击前的界面（如暂停页）。
                _nextClick = Time.unscaledTime + 0.28f;
                return true;
            }
            _pointer.position = _clickPoint = ToScreen(center);
            _clickStage = 2; // 移入、按下、松开分三帧，禁止直接调用按钮委托。
            _nextClick = Time.unscaledTime + 0.28f;
            Log($"click {name} at={_clickPoint}");
            Picture(name);
            return true;
        }

        private Vector2 ToScreen(Vector2 point)
        {
            var scale = Screen.height / _boot.Ui.PanelSize.y;
            return new Vector2(point.x * scale, Screen.height - point.y * scale);
        }

        private void Travel()
        {
            var room = Journey.Room;
            var reward = _run.Reward;
            var spot = _run.CanUseRestPoint || (reward?.HasUnclaimed == true && _options.Mode != "leave");
            var index = spot ? -1 : _options.Door(_run);
            if (index >= _run.Doors.Count) throw new InvalidOperationException($"No door {index} at {Step}");
            var goal = spot ? room.RewardSpot : room.Exits[index].StandPosition;
            var plan = spot ? null : _run.Doors[index];
            LookAt(spot ? goal + Vector3.up : room.Exits[index].Position + Vector3.up * 1.5f);
            if (Player.Interactor.Current is RiftSites.Site site && site.IsAvailable && site.Plan == plan)
            {
                if (Time.unscaledTime < _nextInteraction) return;
                if (!spot && Step == 1 && _options.Mode == "two") CheckFirstRoom();
                _nextInteraction = Time.unscaledTime + 0.45f;
                _keys.Press(Key.F);
                Log($"F {site.PromptKey} door={index} hp={Player.Health} {Loadout()}");
                Picture(spot ? "spot" : "door-" + index);
                return;
            }
            WalkTo(goal);
        }

        private void OnDestroy()
        {
            if (_options == null) return;
            StopRecording();
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse);
            if (_options.FixedStep) Time.captureDeltaTime = _previousStep;
            if (!_fixture) InputSystem.settings.backgroundBehavior = _previousBackgroundBehavior;
            Application.runInBackground = _previousBackground;
        }
    }
}
