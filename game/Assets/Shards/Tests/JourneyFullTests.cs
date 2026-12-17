using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Progress;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>WP-02 游戏层定向验证:五层完整旅程入口、五层断点写入、保存退出与新会话再入。</summary>
    public sealed class JourneyFullTests : SimulatedInputTestBase
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private string _userData;
        private GameBootstrap _game;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-journey-full-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void DeleteUserData()
        {
            _game = null;
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private string SubDir(string name)
        {
            string dir = Path.Combine(_userData, name);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string ProgressPath(string dir) => Path.Combine(dir, CrossingProgress.FileName);

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (journey full tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            yield return null;
        }

        private static JObject ReadPayload(string dir)
        {
            string path = ProgressPath(dir);
            Assert.That(File.Exists(path), Is.True, "缺少进度文件: " + path);
            JObject envelope = JObject.Parse(File.ReadAllText(path));
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2));
            Assert.That(envelope["payload"]?.Type, Is.EqualTo(JTokenType.String));
            return JObject.Parse((string)envelope["payload"]);
        }

        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null);
            Assert.That(element.enabledInHierarchy, Is.True);
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
            yield return null;
        }

        private IEnumerator WaitUntil(Func<bool> condition, int frames, string message)
        {
            for (int i = 0; i < frames && !condition(); i++) yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private void BindTestDevices()
        {
            _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };
        }

        private IEnumerator EnterFirstDoor()
        {
            var player = _game.Journey.Player;
            var site = _game.Interactions.Items.OfType<Shards.Game.Rooms.RiftSites.Site>()
                .First(s => s.PromptKey == "interact.rift.enter" && s.Plan != null);
            Vector3 stand = _game.Journey.Room.NearestValidPosition(_game.Journey.Room.Exits[0].StandPosition);
            player.Teleport(stand);
            Vector3 toward = site.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => ReferenceEquals(player.Interactor.Current, site), 240, "未选中出口裂隙。");
            yield return Tap(Keyboard.fKey);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator FullJourney_Start_WritesFiveLayerCheckpoint_SaveExit_NewSessionResumeReturnsSameRoom()
        {
            string dir = SubDir("full-resume");
            yield return StartSession(dir);
            var hud = _game.Ui.GetLayer(UiLayer.Hud);
            Assert.That(hud.Q<Button>("main-start"), Is.Not.Null, "主菜单应已显示。");

            _game.Journey.StartFullJourney();
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层完整旅程未进入起始房间。");
            var run = _game.Journey.Run;
            Assert.That(run.IsFullJourney, Is.True, "应进入数据驱动的五层完整旅程");
            Assert.That(run.IsCrossing, Is.False, "五层完整旅程不是两层样局");
            Assert.That(run.TotalLayers, Is.EqualTo(5));
            Assert.That(run.CurrentRoom.Layer, Is.EqualTo(1));
            Assert.That(run.CurrentRoom.RoomIndex, Is.Zero);
            Assert.That(run.CurrentRoom.Function, Is.EqualTo(RoomFunction.Start));

            JObject payload = ReadPayload(dir);
            JObject checkpoint = payload["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null, "开局应写入五层断点。");
            Assert.That((bool)checkpoint["IsFullJourney"], Is.True);
            Assert.That((bool)checkpoint["IsCrossing"], Is.False);
            Assert.That((string)checkpoint["RunId"], Does.StartWith("fj-"));
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(0));
            Assert.That((int)checkpoint["Phase"], Is.EqualTo((int)RunPhase.RoomCleared));
            Assert.That(CrossingProgress.ValidateDocument(payload.ToString()), Is.EqualTo(ProgressCheck.Valid), "五层断点应通过业务结构校验");

            string startTemplate = run.Doors[0].TemplateId;
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 3600, "未能进入首战房间。");
            Assert.That(_game.Journey.Run.Phase, Is.EqualTo(RunPhase.InRoom));
            JObject inRoom = ReadPayload(dir);
            Assert.That((int)inRoom["checkpoint"]["RoomIndex"], Is.EqualTo(1));
            Assert.That((int)inRoom["checkpoint"]["Phase"], Is.EqualTo((int)RunPhase.InRoom));
            Assert.That((bool)inRoom["checkpoint"]["IsFullJourney"], Is.True);
            string roomPlan = _game.Journey.Run.CurrentRoom.ToString();

            // 暂停保存退出:战斗中未清回到房初快照,写盘后回主菜单显示继续。
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "保存退出后应回到主菜单。");
            var continueButton = _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue");
            Assert.That(continueButton, Is.Not.Null);
            Assert.That(continueButton.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "存在五层断点时应显示继续。");
            JObject saved = ReadPayload(dir);
            Assert.That((string)saved["checkpoint"]["RunId"], Is.EqualTo((string)checkpoint["RunId"]), "仍是同一局");
            Assert.That((int)saved["checkpoint"]["RoomIndex"], Is.EqualTo(1));
            Assert.That((int)saved["checkpoint"]["Phase"], Is.EqualTo((int)RunPhase.InRoom));

            // 新会话继续:回到同层同房入口,仍是五层模式。
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;
            yield return StartSession(dir);
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl
                && _game.Journey.Run.CurrentRoom.RoomIndex == 1, 6000, "继续后应回到保存的房间。");
            var resumed = _game.Journey.Run;
            Assert.That(resumed.IsFullJourney, Is.True);
            Assert.That(resumed.TotalLayers, Is.EqualTo(5));
            Assert.That(resumed.CurrentRoom.Layer, Is.EqualTo(1));
            Assert.That(resumed.CurrentRoom.RoomIndex, Is.EqualTo(1));
            Assert.That(resumed.Phase, Is.EqualTo(RunPhase.InRoom));
            Assert.That(resumed.CurrentRoom.ToString(), Is.EqualTo(roomPlan), "恢复后同一房间计划不重抽");
            Assert.That(resumed.Doors.Count, Is.EqualTo(0), "战斗未清回到房初,门仍关闭");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator FullJourney_LockedWorld_IsFrozenAndPersistedThroughResume()
        {
            string dir = SubDir("locked-world");
            yield return StartSession(dir);
            _game.Journey.StartFullJourney(false, new[] { "world.ukiyo" });
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "锁定世界的五层旅程未进入起始房间。");
            var run = _game.Journey.Run;
            Assert.That(run.IsFullJourney, Is.True);
            Assert.That(run.IsWorldEligible("world.ukiyo"), Is.False, "传入锁定集合后浮世绘不可用");
            Assert.That(run.IsWorldEligible("world.pastoral"), Is.True, "未锁世界仍可用");
            JObject payload = ReadPayload(dir);
            var locked = payload["checkpoint"]["LockedWorlds"] as JArray;
            Assert.That(locked, Is.Not.Null, "断点应保存冻结的被锁世界集合");
            Assert.That(locked.Select(t => (string)t), Does.Contain("world.ukiyo"));

            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "保存退出后应回到主菜单。");
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;
            yield return StartSession(dir);
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "继续后应恢复五层旅程。");
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.False, "恢复后被锁世界仍冻结");
            Assert.That(_game.Journey.Run.LockedWorlds, Does.Contain("world.ukiyo"));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator FullJourney_FixedDifficulty_IsRecordedInRunAndCheckpoint()
        {
            string dir = SubDir("fixed");
            yield return StartSession(dir);
            _game.Journey.StartFullJourney(true);
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "固定难度完整旅程未进入起始房间。");
            Assert.That(_game.Journey.Run.IsFullJourney, Is.True);
            Assert.That(_game.Journey.Run.FixedDifficulty, Is.True);
            Assert.That(_game.Journey.Run.TotalLayers, Is.EqualTo(5));
            JObject payload = ReadPayload(dir);
            Assert.That((bool)payload["checkpoint"]["IsFullJourney"], Is.True);
            Assert.That((bool)payload["checkpoint"]["FixedDifficulty"], Is.True, "固定难度模式随断点保存");
            foreach (var door in _game.Journey.Run.Doors)
                Assert.That(door.Function, Is.Not.EqualTo(RoomFunction.Hard), "固定难度起始门不应是高难门");
        }
    }
}
