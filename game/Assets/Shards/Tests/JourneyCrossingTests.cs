using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Narrative;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Rooms;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.Trading;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>控制器级验证样局存档、叙事、洗字摊交易与奖励重掷的正式接线。</summary>
    public sealed class JourneyCrossingTests : SimulatedInputTestBase
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private static Dictionary<string, string> _storyTable;

        /// <summary>
        /// 共享 zh-Hans.json 的六条玻璃键由整合会话并入 main(见 README §4);本分支不携带整表副本。
        /// 测试在内存文本表里补上这六条的最终键值,让玻璃横幅/规则取值走生产路径。
        /// </summary>
        private static readonly Dictionary<string, string> GlassLocalization = new Dictionary<string, string>
        {
            ["crossing.glass"] = "彩色玻璃　·　暗处减伤，光中恢复。转动棱镜改写光路，哨兵会抢着转。",
            ["world.stainedglass.name"] = "彩色玻璃",
            ["world.stainedglass.rule.name"] = "光路",
            ["world.stainedglass.rule.desc"] = "光束照不到的暗处里,你与棱镜哨兵受到的伤害降低 45%;回到光里即恢复全额。房间里的棱镜可以被你和哨兵转动,每转一次,光路就改写一次。",
            ["world.stainedglass.mirror.prompt"] = "转动棱镜",
            ["enemy.prism_sentinel.name"] = "棱镜哨兵",
        };

        private string _userData;
        private GameBootstrap _game;
        private FileStream _gate;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-journey-crossing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void DeleteUserData()
        {
            _gate?.Dispose();
            _gate = null;
            _game = null;
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private string SubDir(string name) => Path.Combine(_userData, name);

        private static string ProgressPath(string dir) => Path.Combine(dir, CrossingProgress.FileName);

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (journey crossing tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            AddSharedLocalization();
            yield return null;
        }

        private void AddSharedLocalization()
        {
            string tablePath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "zh-Hans.json");
            var entries = new Dictionary<string, string>();
            foreach (var property in JObject.Parse(File.ReadAllText(tablePath)).Properties())
                entries[property.Name] = (string)property.Value;
            foreach (var pair in GlassLocalization)
                if (!entries.ContainsKey(pair.Key)) entries[pair.Key] = pair.Value;
            _game.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            _game.Ui.Text.Refresh();
        }

        private void BindTestDevices()
        {
            _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };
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

        private string Loc(string key) => _game.Localizer.Get(key);

        private static string Story(string key)
        {
            if (_storyTable == null)
            {
                _storyTable = new Dictionary<string, string>();
                string path = Path.Combine(Application.streamingAssetsPath, "Data", "narrative", "seamlight.zh-Hans.json");
                foreach (var property in JObject.Parse(File.ReadAllText(path)).Properties())
                    _storyTable[property.Name] = (string)property.Value;
            }
            return _storyTable[key];
        }

        private IEnumerator WaitPilot(JourneyPilot pilot, string label)
        {
            for (int i = 0; i < 150000 && !pilot.Finished; i++)
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(pilot.Finished, Is.True, label + ": " + pilot.Diagnostic);
            Assert.That(pilot.Passed, Is.True, label + ": " + pilot.Diagnostic);
        }

        private IEnumerator WaitUntil(Func<bool> condition, int frames, string message, bool pump = false)
        {
            for (int i = 0; i < frames && !condition(); i++)
            {
                yield return null;
                if (pump) UiInputPump.Pump();
            }
            Assert.That(condition(), Is.True, message);
        }

        private static JObject ReadEnvelope(string dir)
        {
            string path = ProgressPath(dir);
            Assert.That(File.Exists(path), Is.True, "缺少进度文件: " + path);
            return JObject.Parse(File.ReadAllText(path));
        }

        private static JObject ReadPayload(string dir)
        {
            JObject envelope = ReadEnvelope(dir);
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2));
            Assert.That(envelope["sha256"]?.Type, Is.EqualTo(JTokenType.String));
            Assert.That(envelope["payload"]?.Type, Is.EqualTo(JTokenType.String));
            return JObject.Parse((string)envelope["payload"]);
        }

        private static string LegacyJson(string settledRun, string outcome = "Victory") =>
            "{\"version\":1,\"profile\":{\"settledRuns\":[\"" + settledRun + "\"],\"lastOutcome\":\"" + outcome + "\"},\"checkpoint\":null}";

        private void AssertMain(bool startEnabled, bool continueVisible, bool crossingVisible, string continueText = null, string notice = null)
        {
            VisualElement hud = _game.Ui.GetLayer(UiLayer.Hud);
            var start = hud.Q<Button>("main-start");
            var cont = hud.Q<Button>("main-continue");
            var crossing = hud.Q<Button>("main-crossing");
            var noticeLabel = hud.Q<Label>("main-notice");
            Assert.That(start, Is.Not.Null, "主菜单缺少 main-start。");
            Assert.That(cont, Is.Not.Null, "主菜单缺少 main-continue。");
            Assert.That(crossing, Is.Not.Null, "主菜单缺少 main-crossing。");
            Assert.That(noticeLabel, Is.Not.Null, "主菜单缺少 main-notice。");
            Assert.That(start.enabledSelf, Is.EqualTo(startEnabled), "main-start 可用状态不符。");
            Assert.That(cont.style.display.value != DisplayStyle.None, Is.EqualTo(continueVisible), "main-continue 可见性不符。");
            Assert.That(crossing.style.display.value != DisplayStyle.None, Is.EqualTo(crossingVisible), "main-crossing 可见性不符。");
            if (continueVisible)
            {
                Assert.That(cont.enabledSelf, Is.True, "可见的 main-continue 应可点击。");
                if (continueText != null) Assert.That(cont.text, Is.EqualTo(continueText));
            }
            if (crossingVisible) Assert.That(crossing.enabledSelf, Is.EqualTo(startEnabled));
            if (notice == null) Assert.That(noticeLabel.style.display.value, Is.EqualTo(DisplayStyle.None), "不应显示 main-notice。");
            else
            {
                Assert.That(noticeLabel.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "应显示 main-notice。");
                Assert.That(noticeLabel.text, Is.EqualTo(notice));
            }
        }

        private static HashSet<string> Strings(JToken array) => new HashSet<string>(array.Select(t => (string)t));

        [UnityTest, Timeout(360000)]
        public IEnumerator FocusLost_InInkRoom_ShowsInkRuleOnPauseAndDetails()
        {
            yield return StartSession(_userData);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "crossing", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsTimeout", "3600" });
            var pilot = _game.GetComponent<JourneyPilot>();
            yield return WaitUntil(() => _game.Journey.Run?.CurrentRoom?.RoomIndex == 10 && _game.Journey.InControl,
                150000, "未进入第 10 房。", pump: true);
            Assert.That(_game.Journey.Run.CurrentRoom.WorldId, Is.EqualTo("world.ink"));
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Label>("journey-banner").text,
                Is.EqualTo(_game.Ui.Text.Localizer.Get("crossing.ink")), "生产 GrantControl 的水墨横幅保持旧文案。");
            Assert.That(_game.Ui.IsModalOpen, Is.False);
            pilot.enabled = false;
            BindTestDevices();
            _game.SendMessage("OnApplicationFocus", false);
            yield return WaitFrames(2);
            Assert.That(_game.TimeControl.IsPaused, Is.True);
            var pause = _game.Ui.TopModal.Root;
            var title = pause.Q<Label>("pause-world");
            var rule = pause.Q<Label>("pause-rule");
            Assert.That(title.worldBound.width, Is.GreaterThan(0f));
            Assert.That(rule.worldBound.height, Is.GreaterThan(0f));
            Assert.That(title.text, Does.Contain("水墨").And.Contain("墨势").And.Not.Contain("田园"));
            Assert.That(rule.text, Is.EqualTo(_game.Ui.Text.Format("world.ink.rule.desc")));
            yield return Click(pause.Q<Button>("pause-rules"));
            var details = string.Join("\n", _game.Ui.TopModal.Root.Query<Label>().ToList().Select(l => l.text));
            Assert.That(details, Does.Contain(title.text).And.Contain(rule.text).And.Not.Contain("风场").And.Not.Contain("⟦"));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("back"));
            yield return Click(pause.Q<Button>("pause-resume"));
            Assert.That(_game.TimeControl.IsPaused, Is.False);
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator Crossing_StopSaveExit_NewSessionResume_CompletesAndSettlesOnce()
        {
            yield return StartSession(_userData);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "crossing-stop", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsTimeout", "3600" });
            var pilot = _game.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null, "未创建回放驾驶器。");
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "样局未取得控制权。", pump: true);
            var overlay = _game.Ui.GetLayer(UiLayer.Overlay).Q<Label>("story-text");
            Assert.That(overlay, Is.Not.Null, "开局应显示非模态叙事字幕。");
            Assert.That(overlay.text, Is.EqualTo(Story("story.open.first")));
            Assert.That(_game.Ui.IsModalOpen, Is.False, "叙事字幕不应是模态。");

            yield return WaitPilot(pilot, "crossing-stop");
            var run = _game.Journey.Run;
            Assert.That(run.CurrentRoom.RoomIndex, Is.EqualTo(8));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.RoomCleared));
            Assert.That(run.Reward, Is.Not.Null);
            Assert.That(run.Reward.PicksAllowed, Is.EqualTo(2));
            Assert.That(run.Reward.PicksTaken, Is.EqualTo(1));
            Assert.That(run.Reward.Candidates.Count(c => c.IsTaken), Is.EqualTo(1));

            pilot.enabled = false;
            BindTestDevices();
            for (int i = 0; i < 6 && _game.Ui.IsModalOpen; i++)
            {
                yield return Tap(Keyboard.escapeKey);
                yield return WaitFrames(2);
            }
            Assert.That(_game.Ui.IsModalOpen, Is.False, "应能通过取消关闭未领满的奖励面板。");
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 240, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 600, "保存退出后应回到主菜单。");
            AssertMain(false, true, false, Loc("journey.main.continue"));

            JObject payload = ReadPayload(_userData);
            Assert.That((int)payload["schema"], Is.EqualTo(2), "WP-03 起局外资产业务 schema=2。");
            JObject checkpoint = payload["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null, "保存退出应写入断点。");
            string savedRunId = (string)checkpoint["RunId"];
            Assert.That(savedRunId, Is.Not.Null);
            Assert.That(savedRunId, Does.StartWith("cx-"));
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(8));
            Assert.That((int)checkpoint["Phase"], Is.EqualTo((int)RunPhase.RoomCleared));
            Assert.That((int)checkpoint["Reward"]["PicksAllowed"], Is.EqualTo(2));
            Assert.That(checkpoint["Reward"]["PicksTaken"], Is.Null, "奖励快照不应写入重复的已选计数。");
            Assert.That(checkpoint["Reward"]["Candidates"].Count(c => (bool)c["IsTaken"]), Is.EqualTo(1));
            string savedStory = (string)checkpoint["StoryState"];
            Assert.That(savedStory, Is.Not.Null);
            Assert.That((string)payload["profile"]["storyState"], Is.EqualTo(savedStory));
            JObject story = JObject.Parse(savedStory);
            Assert.That((int)story["run"]["mode"], Is.EqualTo((int)StoryRunMode.CrossingSample));
            Assert.That((string)story["run"]["openingKey"], Is.EqualTo("story.open.first"));
            Assert.That((bool)story["run"]["ended"], Is.False);
            var seenAtStop = Strings(story["seenKeys"]);
            foreach (var key in new[] { "story.open.first", "story.field.rice", "story.field.knock", "story.field.before", "story.clue.crack" })
                Assert.That(seenAtStop, Does.Contain(key), "保存退出时的叙事已见目录缺少 " + key);

            byte[] savedBytes = File.ReadAllBytes(ProgressPath(_userData));
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;
            yield return StartSession(_userData);
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            Assert.That(_game.Journey.Run, Is.Null);
            AssertMain(false, true, false, Loc("journey.main.continue"));
            Assert.That(File.ReadAllBytes(ProgressPath(_userData)), Is.EqualTo(savedBytes), "启动读取不应改写存档。");
            Assert.That((string)ReadPayload(_userData)["profile"]["storyState"], Is.EqualTo(savedStory));

            _game.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "resume", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsTimeout", "3600" });
            var resumePilot = _game.GetComponent<JourneyPilot>();
            Assert.That(resumePilot, Is.Not.Null, "未创建续玩驾驶器。");
            yield return WaitPilot(resumePilot, "resume");

            JObject finalPayload = ReadPayload(_userData);
            Assert.That(finalPayload["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
            var settled = finalPayload["profile"]["settledRuns"].Select(t => (string)t).ToList();
            Assert.That(settled.Count(id => id == savedRunId), Is.EqualTo(1), "同一局只能结算一次。");
            Assert.That((string)finalPayload["profile"]["lastOutcome"], Is.EqualTo("Victory"));
            JObject finalStory = JObject.Parse((string)finalPayload["profile"]["storyState"]);
            Assert.That((bool)finalStory["run"]["ended"], Is.True);
            Assert.That((int)finalStory["run"]["result"], Is.EqualTo((int)StoryRunResult.SampleReturned));
            Assert.That((bool)finalStory["run"]["campEmitted"], Is.True);
            var finalSeen = Strings(finalStory["seenKeys"]);
            foreach (var key in new[] { "story.open.first", "story.sample.return", "story.camp.sample", "story.clue.link",
                "story.ink.ferry", "story.ink.door", "story.ink.well", "story.ink.before" })
                Assert.That(finalSeen, Does.Contain(key), "通关后叙事已见目录缺少 " + key);

            VisualElement hud = _game.Ui.GetLayer(UiLayer.Hud);
            yield return Click(hud.Q<Button>("main-story"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("archive-close") != null, 120, "未打开叙事回看。");
            var labels = _game.Ui.TopModal.Root.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(labels, Does.Contain(Story("story.open.first")));
            Assert.That(labels, Does.Contain(Story("story.camp.sample")));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("archive-close"));
            yield return WaitFrames(2);
            Assert.That(_game.Ui.IsModalOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator DisposeWithOpenPause_DetachesMenuSoundsBeforeClosingModals()
        {
            yield return StartSession(_userData);
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-crossing"));
            yield return WaitUntil(() => _game.Journey.InControl, 6000, "未取得控制权。");
            var sources = _game.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith("Sfx ")).ToArray();
            void ResetSounds()
            {
                _game.Audio.StopAllSfx();
                foreach (var source in sources) source.clip = null;
            }

            ResetSounds();
            _game.SendMessage("OnApplicationFocus", false);
            Assert.That(_game.Ui.IsModalOpen, Is.True);
            Assert.That(sources.Count(source => source.clip?.name == "click_004"), Is.EqualTo(1));
            // 跨帧排除同帧点击去重。保持音源可用，确保即使没有引擎告警也能检出多余播放。
            yield return null;
            ResetSounds();
            _game.Journey.Dispose();
            Assert.That(_game.Ui.IsModalOpen, Is.False);
            Assert.That(sources.Any(source => source.clip != null), Is.False, "销毁时关页不应请求点击音。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SaveExitFailure_Unavailable_ShowsRetryAndKeepsRun_RetrySucceeds()
        {
            string dir = SubDir("save-exit");
            yield return StartSession(dir);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3" });
            yield return null;
            AssertMain(true, false, true);

            VisualElement hud = _game.Ui.GetLayer(UiLayer.Hud);
            yield return Click(hud.Q<Button>("main-crossing"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Run.CurrentRoom.RoomIndex == 0,
                6000, "样局未进入起始房间。");
            BindTestDevices();

            RiftSites.Site door = _game.Interactions.Items.OfType<RiftSites.Site>()
                .First(s => s.PromptKey == "interact.rift.enter" && s.Plan != null);
            var player = _game.Journey.Player;
            Vector3 stand = _game.Journey.Room.NearestValidPosition(_game.Journey.Room.Exits[0].StandPosition);
            player.Teleport(stand);
            Vector3 toward = door.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => player.Interactor.Current == door, 180, "未选中起始房间的出口裂隙。");
            yield return Tap(Keyboard.fKey);
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl,
                1800, "未能穿过首扇门。");
            Assert.That(_game.Journey.Run.Phase, Is.EqualTo(RunPhase.InRoom));

            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-resume") != null
                && _game.Ui.TopModal.Root.Q<Button>("pause-save-exit") != null, 240, "Esc 未打开暂停页。");

            _gate = new FileStream(ProgressPath(dir) + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            byte[] beforeBytes = File.ReadAllBytes(ProgressPath(dir));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("save-retry") != null, 240, "保存失败未显示重试对话框。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("dialog-title").text, Is.EqualTo(Loc("journey.save.failed")));
            var dialogLabels = _game.Ui.TopModal.Root.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(dialogLabels, Does.Contain(Loc("journey.save.unavailable")));
            Assert.That(_game.Journey.Run, Is.Not.Null);
            Assert.That(_game.Journey.Run.IsEnded, Is.False);
            Assert.That(File.ReadAllBytes(ProgressPath(dir)), Is.EqualTo(beforeBytes), "保存失败不应改写原存档。");

            yield return Click(_game.Ui.TopModal.Root.Q<Button>("save-cancel"));
            yield return WaitFrames(2);
            Assert.That(_game.Ui.TopModal?.Root?.Q<Button>("pause-resume"), Is.Not.Null, "取消重试应回到暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("save-retry") != null, 240, "第二次保存失败未显示重试对话框。");
            _gate.Dispose();
            _gate = null;
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("save-retry"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 600, "重试保存后应回到主菜单。");

            AssertMain(false, true, false, Loc("journey.main.continue"));
            JObject payload = ReadPayload(dir);
            JObject checkpoint = payload["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null, "保存退出应写入断点。");
            Assert.That((string)checkpoint["RunId"], Does.StartWith("cx-"));
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(1));
            Assert.That((int)checkpoint["Phase"], Is.EqualTo((int)RunPhase.InRoom));
            JObject story = JObject.Parse((string)checkpoint["StoryState"]);
            Assert.That((bool)story["run"]["ended"], Is.False);
            Assert.That((string)story["run"]["openingKey"], Is.EqualTo("story.open.first"));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Missing_EnablesNewRunOnly()
        {
            string dir = SubDir("missing");
            yield return StartSession(dir);
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "缺档启动不应创建进度文件。");
            AssertMain(true, false, true);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Backup_RequiresConfirm_RestoresOnceAndKeepsOriginals()
        {
            string dir = SubDir("backup");
            Directory.CreateDirectory(dir);
            File.WriteAllText(ProgressPath(dir), "{ broken");
            File.WriteAllText(ProgressPath(dir) + ".bak", LegacyJson("cx-backup"));
            yield return StartSession(dir);
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMain(false, true, false, Loc("journey.save.restore"), Loc("journey.save.backup"));

            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("recovery-yes") != null
                && _game.Ui.TopModal.Root.Q<Button>("recovery-cancel") != null, 240, "未打开备份恢复确认。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("dialog-title").text, Is.EqualTo(Loc("journey.save.backupTitle")));
            Assert.That(_game.Ui.TopModal.Root.Query<Label>().ToList().Select(l => l.text), Does.Contain(Loc("journey.save.backup")));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("recovery-yes"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen
                && _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-start")?.enabledSelf == true, 240, "确认恢复后未回到可用主菜单。");
            AssertMain(true, false, true, notice: Loc("journey.save.restored"));

            JObject payload = ReadPayload(dir);
            Assert.That(payload["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-backup"));
            Assert.That(payload["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
            string[] names = Directory.GetFiles(dir).Select(Path.GetFileName).ToArray();
            Assert.That(names, Does.Contain("progress.json.bak"), "备份原件应保留。");
            Assert.That(names.Any(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal)), Is.True, "应保留旧档原件。");
            Assert.That(names.Any(n => n.StartsWith("progress.json.damaged.", StringComparison.Ordinal)), Is.True, "应保留损坏原件。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator DamagedWithLegacyArchive_RestoresSelectedArchive()
        {
            string dir = SubDir("archive");
            Directory.CreateDirectory(dir);
            File.WriteAllText(ProgressPath(dir), "{ broken");
            string archiveName = "progress.json.v1.legacy-test";
            File.WriteAllText(Path.Combine(dir, archiveName), LegacyJson("cx-legacy"));
            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMain(false, true, false, Loc("journey.save.restore"), Loc("journey.save.archive"));

            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("archive-restore-0") != null, 240, "未列出可恢复旧档。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("dialog-title").text, Is.EqualTo(Loc("journey.save.archiveTitle")));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("archive-restore-0"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen
                && _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-start")?.enabledSelf == true, 240, "恢复旧档后未回到可用主菜单。");
            AssertMain(true, false, true, notice: Loc("journey.save.restored"));

            JObject payload = ReadPayload(dir);
            Assert.That(payload["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-legacy"));
            Assert.That(payload["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
            string[] names = Directory.GetFiles(dir).Select(Path.GetFileName).ToArray();
            Assert.That(names, Does.Contain(archiveName), "所恢复的旧档原件应保留。");
            Assert.That(names.Any(n => n.StartsWith("progress.json.damaged.", StringComparison.Ordinal)), Is.True, "应保留损坏原件。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Incompatible_LeavesFutureFileUntouchedAndHidesContinue()
        {
            string dir = SubDir("future");
            Directory.CreateDirectory(dir);
            string file = ProgressPath(dir);
            File.WriteAllText(file, "{\"version\":2,\"profile\":{\"settledRuns\":[\"cx-future\"],\"lastOutcome\":\"Victory\"},\"checkpoint\":null}");
            byte[] before = File.ReadAllBytes(file);
            yield return StartSession(dir);
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMain(false, false, false, notice: Loc("journey.save.future"));
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(before), "未知版本原件不得被改写。");
            string[] names = Directory.GetFiles(dir).Select(Path.GetFileName).ToArray();
            Assert.That(names.Any(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal)), Is.False);
            Assert.That(names.Any(n => n.StartsWith("progress.json.damaged.", StringComparison.Ordinal)), Is.False);
            Assert.That(names.Any(n => n.StartsWith("progress.json.incompatible.", StringComparison.Ordinal)), Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Unavailable_RetryReopensUpgradesLegacyOnce()
        {
            string dir = SubDir("retry");
            Directory.CreateDirectory(dir);
            string file = ProgressPath(dir);
            File.WriteAllText(file, LegacyJson("cx-retry"));
            _gate = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMain(false, true, false, Loc("journey.save.retry"), Loc("journey.save.unavailable"));

            _gate.Dispose();
            _gate = null;
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen
                && _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-start")?.enabledSelf == true, 240, "重试读取后未回到可用主菜单。");
            AssertMain(true, false, true);
            JObject envelope = ReadEnvelope(dir);
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2));
            JObject payload = ReadPayload(dir);
            Assert.That(payload["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-retry"));
            Assert.That(payload["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
        }

        /// <summary>
        /// 四档横幅走生产路径:进样局起始房后读真实 HUD 横幅标签(GrantControl 写入),等于
        /// WorldRuleBanner(当前房计划);再用真实 RoomPlan(pastoral/ink/papercut/stainedglass)与缺键未知世界
        /// 逐个核对这同一个生产方法。既有三档文案一字不变,新世界取规则键,玻璃追加 crossing.glass。
        /// </summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator RuleBanner_FourWorlds_ResolveToFullSentences()
        {
            yield return StartSession(SubDir("rule-banner"));
            var loc = _game.Ui.Text.Localizer;
            foreach (var key in new[] { "journey.field.rule", "crossing.ink", "crossing.line", "crossing.retrace",
                "journey.field.rule.papercut", "world.stainedglass.rule.name", "crossing.glass" })
                Assert.That(loc.HasKey(key), Is.True, "键缺失会让横幅退化为键名: " + key);

            // 生产路径:点样局入口进入起始房,GrantControl 真的把规则写到 HUD 的 journey-banner 上。
            var hud = _game.Ui.GetLayer(UiLayer.Hud);
            yield return Click(hud.Q<Button>("main-crossing"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "样局未进入起始房间。");
            var journey = _game.Journey;
            var starting = journey.Run.CurrentRoom;
            var banner = hud.Q<Label>("journey-banner");
            Assert.That(banner, Is.Not.Null, "生产 GrantControl 应写出规则横幅。");
            Assert.That(banner.text, Is.EqualTo(journey.WorldRuleBanner(starting)));
            Assert.That(banner.text, Is.EqualTo(loc.Get("journey.field.rule")), "田园起始房横幅保持旧文案。");

            // 样局库此时含田园/水墨/剪纸/彩色玻璃(EnsureInstalled 注入);直接用真实 RoomPlan 走 WorldRuleBanner。
            var content = _game.Combat.Content;
            Assert.That(content.Worlds.Contains("world.ink"), Is.True);
            Assert.That(content.Worlds.Contains("world.papercut"), Is.True);
            Assert.That(content.Worlds.Contains("world.stainedglass"), Is.True);
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("rule-banner", 100f));

            RunState.GlassRoomsEnabled = false;
            try
            {
                var inkRun = RunState.StartCrossing(content, 3UL, Fresh());
                AdvanceTo(inkRun, 10);
                Assert.That(inkRun.CurrentRoom.WorldId, Is.EqualTo("world.ink"));
                Assert.That(inkRun.CurrentRoom.Step, Is.EqualTo(1));
                Assert.That(journey.WorldRuleBanner(inkRun.CurrentRoom), Is.EqualTo(loc.Get("crossing.ink")));
                AdvanceTo(inkRun, 12);
                Assert.That(inkRun.CurrentRoom.WorldId, Is.EqualTo("world.ink"));
                Assert.That(inkRun.CurrentRoom.Step, Is.EqualTo(3));
                Assert.That(journey.WorldRuleBanner(inkRun.CurrentRoom),
                    Is.EqualTo(loc.Get("crossing.ink") + "\n" + loc.Get("crossing.line")));

                RunState.GlassRoomsEnabled = true;
                var glassRun = RunState.StartCrossing(content, 3UL, Fresh());
                AdvanceTo(glassRun, 10);
                Assert.That(glassRun.CurrentRoom.WorldId, Is.EqualTo("world.stainedglass"));
                Assert.That(journey.WorldRuleBanner(glassRun.CurrentRoom),
                    Is.EqualTo(loc.Get("world.stainedglass.rule.name") + "\n" + loc.Get("crossing.glass")));
            }
            finally
            {
                RunState.GlassRoomsEnabled = false;
            }

            RoomPlan papercutPlan = null;
            using (TestRoute.WithFirstLayerWorld(content, "world.papercut", "overShoulder"))
            for (ulong seed = 1; seed <= 200 && papercutPlan == null; seed++)
            {
                var run = RunState.Start(content, seed, Fresh());
                foreach (var door in run.Doors)
                {
                    if (door.WorldId == "world.papercut")
                    {
                        papercutPlan = door;
                        break;
                    }
                }
            }
            Assert.That(papercutPlan, Is.Not.Null, "常规局应能生成剪纸房计划。");
            Assert.That(journey.WorldRuleBanner(papercutPlan), Is.EqualTo(loc.Get("journey.field.rule.papercut")));

            var unknown = RulePlan("world.not_registered", 1);
            Assert.That(journey.WorldRuleBanner(unknown), Is.EqualTo(loc.Get("journey.field.rule")),
                "缺键的未知世界应回退旧文案,不显示键名。");
            Assert.That(journey.WorldRuleBanner(unknown), Does.Not.Contain("⟦"));
        }

        private static void AdvanceTo(RunState run, int index)
        {
            while (run.CurrentRoom.RoomIndex < index)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                run.EnterDoor(0);
            }
        }

        /// <summary>用 RoomPlan 的 JSON 构造器造一个缺键未知世界的计划,验证 WorldRuleBanner 的空键回退。</summary>
        private static RoomPlan RulePlan(string worldId, int step)
        {
            var ctor = typeof(RoomPlan).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 13);
            return (RoomPlan)ctor.Invoke(new object[]
            {
                1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, new RoomCategory(worldId, ViewMode.OverShoulder), "test." + worldId,
                RewardCategory.None, HardRewardBonus.None, 1f, 1f, null, 1UL,
            });
        }

        /// <summary>开关开启后,回放驾驶沿基线门序走到第二层第一战斗位,经 JourneyController 实际进入玻璃房并完成房间规则。</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator GlassRoute_JourneyController_EntersGlassRoomAndCompletesRoomRule()
        {
            {
                string dir = SubDir("glass-route");
                yield return StartSession(dir);
                _game.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "crossing", "-shardsPilotDir", "unused",
                    "-shardsGod", "-shardsGlassRoute", "-shardsDoors", "0,0,0,0,0,0,0,0,0,0", "-shardsTimeout", "3600" });
                var pilot = _game.GetComponent<JourneyPilot>();
                Assert.That(pilot, Is.Not.Null, "未创建回放驾驶器。");
                int frames = 0;
                while (frames++ < 150000 && !pilot.Finished
                    && !(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 10 && _game.Journey.InControl))
                {
                    yield return null;
                    UiInputPump.Pump();
                }
                Assert.That(pilot.Finished, Is.False, "Pilot 提前结束: " + pilot.Diagnostic);
                var run = _game.Journey.Run;
                Assert.That(run != null && run.CurrentRoom.RoomIndex == 10 && _game.Journey.InControl, Is.True,
                    "未到达玻璃房。 " + pilot.Diagnostic);
                Assert.That(run.CurrentRoom.WorldId, Is.EqualTo("world.stainedglass"));
                Assert.That(run.CurrentRoom.TemplateId, Is.EqualTo("glass.ots.combat.rose-nave"));
                // 房间规则完成:生产 GrantControl 写出的横幅是规则键 + crossing.glass,且玻璃布景真实挂载。
                var loc = _game.Ui.Text.Localizer;
                Assert.That(loc.HasKey("world.stainedglass.rule.name"), Is.True);
                Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Label>("journey-banner").text,
                    Is.EqualTo(loc.Get("world.stainedglass.rule.name") + "\n" + loc.Get("crossing.glass")));
                Assert.That(UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Any(t => t.name == "Stained Glass Scenery"), Is.True, "玻璃布景未挂载。");
            }
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator Crossing_CoinStallTradeWitnessAndRedraw_PersistThroughController()
        {
            string dir = SubDir("trade-redraw");
            yield return StartSession(dir);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "crossing", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsDoors", "0,0,0,0,0,0,0,0,0,0,0,1,2,1,0", "-shardsTimeout", "3600" });
            var pilot = _game.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null, "未创建回放驾驶器。");
            int frames = 0;
            while (frames++ < 150000 && !pilot.Finished
                && !(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 13 && _game.Journey.InControl))
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(pilot.Finished, Is.False, "Pilot 提前结束: " + pilot.Diagnostic);
            Assert.That(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 13 && _game.Journey.InControl,
                Is.True, "未到达洗字摊房间。 " + pilot.Diagnostic);
            var currentDevices = _game.Input.Asset.devices.Value;
            var pilotDevices = new InputDevice[currentDevices.Count];
            for (int d = 0; d < pilotDevices.Length; d++) pilotDevices[d] = currentDevices[d];
            pilot.enabled = false;
            BindTestDevices();

            JObject before = ReadPayload(dir);
            JObject checkpoint = before["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null, "到达洗字摊时应有断点。");
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(13));
            Assert.That((int)checkpoint["Trade"]["Coins"], Is.EqualTo(12));
            Assert.That(checkpoint["Trade"]["Income"].Select(t => (string)t), Does.Contain("coin:L2-r11-d0"));

            RiftSites.Site stall = _game.Interactions.Items.OfType<RiftSites.Site>().First(s => s.PromptKey == "interact.trade.browse");
            var player = _game.Journey.Player;
            Vector3 stand = _game.Journey.Room.NearestValidPosition(stall.InteractionPoint);
            player.Teleport(stand);
            Vector3 toward = stall.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => player.Interactor.Current == stall, 180, "未选中洗字摊。");
            yield return Tap(Keyboard.fKey);
            yield return WaitUntil(() => _game.Ui.TopModal is TradePanel, 240, "F 未打开交易面板。");
            var panel = (TradePanel)_game.Ui.TopModal;
            var cloth = panel.Root.Q<VisualElement>("trade-cloth");
            Assert.That(cloth, Is.Not.Null);
            Assert.That(cloth.ClassListContains("trade-unfolded"), Is.False, "购买前布条应保持折起。");
            yield return Click(panel.Root.Q<Button>("trade-buy-Reroll"));
            yield return WaitFrames(2);
            Assert.That(panel.Root.Q<VisualElement>("trade-cloth").ClassListContains("trade-unfolded"), Is.True, "购买后布条应摊开。");
            var soldButton = panel.Root.Q<Button>("trade-buy-Reroll");
            Assert.That(soldButton, Is.Not.Null);
            Assert.That(soldButton.text, Is.EqualTo(Loc("trade.sold")));
            string result = panel.Root.Q<Label>("trade-result").text;
            string message = panel.Root.Q<Label>("trade-message").text;
            Assert.That(result, Is.Not.Null.And.Not.Empty);
            Assert.That(message, Is.Not.Null.And.Not.Empty);
            Assert.That(result, Does.Not.Contain("⟦").And.Not.Contain("trade."));
            Assert.That(message, Does.Not.Contain("⟦").And.Not.Contain("trade."));

            yield return Click(panel.Root.Q<Button>("trade-leave"));
            yield return WaitUntil(() => !(_game.Ui.TopModal is TradePanel), 60, "离开后交易面板未关闭。");
            JObject afterTrade = ReadPayload(dir);
            checkpoint = afterTrade["checkpoint"] as JObject;
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(13));
            Assert.That((int)checkpoint["Trade"]["Coins"], Is.EqualTo(0));
            Assert.That((int)checkpoint["Trade"]["Rerolls"], Is.EqualTo(1));
            Assert.That(checkpoint["Trade"]["Sold"].Select(t => (string)t), Does.Contain("L2-r13-d1/InkStall/Reroll"));
            JObject story = JObject.Parse((string)checkpoint["StoryState"]);
            Assert.That(story["run"]["witnesses"].Select(v => (int)v), Does.Contain((int)StoryWitness.InkBackReflection));
            Assert.That(Strings(story["seenKeys"]), Does.Contain("story.ink.witness"));
            Assert.That(story["run"]["triggered"].Select(t => (string)t), Does.Contain("witness.InkBackReflection"));

            _game.Input.Asset.devices = pilotDevices;
            pilot.enabled = true;
            frames = 0;
            while (frames++ < 150000 && !pilot.Finished
                && !(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 15 && _game.Journey.Run.Phase == RunPhase.RoomCleared))
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(pilot.Finished, Is.False, "Pilot 提前结束: " + pilot.Diagnostic);
            Assert.That(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 15
                && _game.Journey.Run.Phase == RunPhase.RoomCleared, Is.True, "未到达 2.6 模组奖励房。 " + pilot.Diagnostic);

            pilot.enabled = false;
            BindTestDevices();
            for (int i = 0; i < 6 && _game.Ui.IsModalOpen; i++)
            {
                yield return Tap(Keyboard.escapeKey);
                yield return WaitFrames(2);
            }
            Assert.That(_game.Ui.IsModalOpen, Is.False, "应能取消尚未选择的奖励面板。");
            var offer = _game.Journey.Run.Reward;
            Assert.That(offer, Is.Not.Null);
            Assert.That(offer.PicksTaken, Is.Zero);
            Assert.That(offer.Candidates.Count(c => c.IsTaken), Is.Zero);
            string[] oldIds = offer.Candidates.Select(c => c.Def.Id).ToArray();
            Assert.That(oldIds, Has.Length.EqualTo(3));
            Assert.That(oldIds, Is.Unique);

            RiftSites.Site reward = _game.Interactions.Items.OfType<RiftSites.Site>().First(s => s.PromptKey == "interact.reward.claim");
            stand = _game.Journey.Room.NearestValidPosition(reward.InteractionPoint);
            player.Teleport(stand);
            toward = reward.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => player.Interactor.Current == reward, 180, "未选中奖励点。");
            yield return Tap(Keyboard.fKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("loot-redraw") != null, 240, "奖励面板缺少重掷按钮。");
            var redraw = _game.Ui.TopModal.Root.Q<Button>("loot-redraw");
            Assert.That(redraw.enabledInHierarchy, Is.True);
            yield return Click(redraw);
            yield return WaitFrames(3);
            var next = _game.Journey.Run.Reward;
            Assert.That(next, Is.Not.SameAs(offer));
            Assert.That(next.Candidates.Count, Is.EqualTo(3));
            string[] newIds = next.Candidates.Select(c => c.Def.Id).ToArray();
            Assert.That(newIds, Is.Unique);
            Assert.That(newIds.Intersect(oldIds), Is.Empty, "重掷后的候选不应与旧组重复。");
            Assert.That(next.Candidates.Count(c => c.IsTaken), Is.Zero);
            Assert.That(next.PicksTaken, Is.Zero);
            Assert.That(next.Pending, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Not.Null, "重掷后应重开当前奖励面板。");
            Assert.That(_game.Ui.TopModal.Root.Q<Button>("loot-redraw"), Is.Null, "重掷次数用尽后不应再有重掷按钮。");

            JObject afterRedraw = ReadPayload(dir);
            checkpoint = afterRedraw["checkpoint"] as JObject;
            Assert.That((int)checkpoint["RoomIndex"], Is.EqualTo(15));
            string[] savedIds = checkpoint["Reward"]["Candidates"].Select(c => (string)c["DefId"]).ToArray();
            Assert.That(savedIds, Is.EquivalentTo(newIds));
            Assert.That((int)checkpoint["Trade"]["Rerolls"], Is.EqualTo(0));
            Assert.That(checkpoint["Trade"]["Redraws"].Count(), Is.EqualTo(1));
            Assert.That((int)checkpoint["Trade"]["Coins"], Is.EqualTo(0));
        }
    }
}
