using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Rooms;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// plan-full-game 2.7 过门前后中断与错误配置保护，以及 3.7 控制器级存档异常样本。
    /// 所有样本只写临时用户目录，不接触真实进度。
    /// </summary>
    public sealed class SaveRecoveryTests : SimulatedInputTestBase
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private string _userData;
        private GameBootstrap _game;
        private FileStream _gate;
        private string _deniedDirectory;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-save-recovery-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void Cleanup()
        {
            _gate?.Dispose();
            _gate = null;
            _game = null;
            if (_deniedDirectory != null)
            {
                try { RestoreDirectoryWrite(_deniedDirectory); } catch { }
                _deniedDirectory = null;
            }
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private string SubDir(string name) => Path.Combine(_userData, name);

        private static string ProgressPath(string dir) => Path.Combine(dir, CrossingProgress.FileName);

        private IEnumerator StartSession(string dir, string dataDir = null)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (save recovery tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            if (dataDir != null) _game.DataDirectoryOverride = dataDir;
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            string tablePath = Path.Combine(dataDir ?? GameContent.DefaultDataDirectory, "localization", "zh-Hans.json");
            var entries = new Dictionary<string, string>();
            foreach (var property in JObject.Parse(File.ReadAllText(tablePath)).Properties())
                entries[property.Name] = (string)property.Value;
            _game.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            _game.Ui.Text.Refresh();
        }

        private void BindTestDevices() => _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };

        private string Loc(string key) => _game.Localizer.Get(key);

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

        private IEnumerator WaitPilotReady(int frames, string message) =>
            WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Room != null, frames, message);

        private IEnumerator StartCrossing()
        {
            _game.ConfigureReplay(new[] { "-shardsSeed", "3" });
            yield return null;
            Assert.That(_game.Flow.Current, Is.EqualTo(FlowStateId.MainMenu), "应在主菜单。");
            Assert.That(_game.Journey.Run, Is.Null);
            VisualElement hud = _game.Ui.GetLayer(UiLayer.Hud);
            Assert.That(hud.Q<Button>("main-crossing"), Is.Not.Null, "主菜单缺少样局入口。");
            yield return Click(hud.Q<Button>("main-crossing"));
            yield return WaitPilotReady(6000, "样局未进入起始房间。");
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(0));
            BindTestDevices();
        }

        private IEnumerator CrossDoorToRoom(int targetRoom, int maxFrames = 2400)
        {
            RiftSites.Site door = _game.Interactions.Items.OfType<RiftSites.Site>()
                .First(s => s.PromptKey == "interact.rift.enter" && s.Plan != null);
            var player = _game.Journey.Player;
            Vector3 stand = _game.Journey.Room.NearestValidPosition(_game.Journey.Room.Exits[0].StandPosition);
            player.Teleport(stand);
            Vector3 toward = door.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => player.Interactor.Current == door, 240, "未选中房间出口裂隙。");
            yield return Tap(Keyboard.fKey);
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == targetRoom
                && _game.Journey.InControl, maxFrames, "未进入目标房间。");
        }

        private static void AssertRoomVisible(JourneyControllerAccess access, int roomIndex, RunPhase phase, string label)
        {
            Assert.That(access.Run, Is.Not.Null, label + ": 缺少局状态。");
            Assert.That(access.Room, Is.Not.Null, label + ": 没有搭建房间场景（空场）。");
            Assert.That(access.Player, Is.Not.Null, label + ": 缺少玩家。");
            Assert.That(access.Run.CurrentRoom.RoomIndex, Is.EqualTo(roomIndex), label + ": 房间索引不符。");
            Assert.That(access.Run.Phase, Is.EqualTo(phase), label + ": 阶段不符。");
            Assert.That(access.Room.Exits.Count, Is.GreaterThan(0), label + ": 房间出口为空（空场）。");
        }

        /// <summary>只是把控制器对象包成便于断言的访问器，不修改任何状态。</summary>
        private sealed class JourneyControllerAccess
        {
            private readonly JourneyController _controller;
            public JourneyControllerAccess(JourneyController controller) => _controller = controller;
            public RunState Run => _controller.Run;
            public Room Room => _controller.Room;
            public Shards.Game.Player.PlayerCharacter Player => _controller.Player;
        }

        private JourneyControllerAccess Access => new JourneyControllerAccess(_game.Journey);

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
            return JObject.Parse((string)envelope["payload"]);
        }

        private static string Envelope(string payload)
        {
            string sha;
            using (var hash = SHA256.Create())
                sha = Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(payload)));
            return new JObject
            {
                ["storageVersion"] = 2,
                ["sha256"] = sha,
                ["payload"] = payload,
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static string LegacyProgress(string settledRun) =>
            "{\"version\":1,\"profile\":{\"settledRuns\":[\"" + settledRun + "\"],\"lastOutcome\":\"Victory\"},\"checkpoint\":null}";

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            }
            foreach (string directory in Directory.GetDirectories(source))
            {
                string name = Path.GetFileName(directory);
                if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                CopyDirectory(directory, Path.Combine(target, name));
            }
        }

        private static void RunIcacls(string arguments)
        {
            var info = new ProcessStartInfo("icacls.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var process = Process.Start(info))
            {
                Assert.That(process, Is.Not.Null, "无法启动 icacls。");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.That(process.ExitCode, Is.EqualTo(0), "icacls 失败: " + arguments + "\n" + output + error);
            }
        }

        private static void DenyDirectoryWrite(string directory) =>
            RunIcacls("\"" + directory + "\" /deny \"" + Environment.UserDomainName + "\\" + Environment.UserName + ":(W)\"");

        private static void RestoreDirectoryWrite(string directory) =>
            RunIcacls("\"" + directory + "\" /remove:d \"" + Environment.UserDomainName + "\\" + Environment.UserName + "\"");

        private static void AssertMainMenuVisible(GameBootstrap game, bool startEnabled, bool continueVisible, bool crossingVisible,
            string noticeContains = null)
        {
            VisualElement hud = game.Ui.GetLayer(UiLayer.Hud);
            var start = hud.Q<Button>("main-start");
            var cont = hud.Q<Button>("main-continue");
            var crossing = hud.Q<Button>("main-crossing");
            var notice = hud.Q<Label>("main-notice");
            Assert.That(start, Is.Not.Null, "主菜单缺少 main-start：不能留成空场。");
            Assert.That(cont, Is.Not.Null, "主菜单缺少 main-continue。");
            Assert.That(crossing, Is.Not.Null, "主菜单缺少 main-crossing。");
            Assert.That(notice, Is.Not.Null, "主菜单缺少 main-notice。");
            Assert.That(start.enabledSelf, Is.EqualTo(startEnabled), "main-start 可用状态不符。");
            Assert.That(cont.style.display.value != DisplayStyle.None, Is.EqualTo(continueVisible), "main-continue 可见性不符。");
            Assert.That(crossing.style.display.value != DisplayStyle.None, Is.EqualTo(crossingVisible), "main-crossing 可见性不符。");
            if (noticeContains != null)
            {
                Assert.That(notice.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "配置/存档异常时必须显示说明。");
                Assert.That(notice.text, Does.Contain(noticeContains));
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DoorWriteInterrupted_RestartRestoresLastSuccessfulRoomBeforeDoor()
        {
            string dir = SubDir("door-interrupted");
            yield return StartSession(dir);
            yield return StartCrossing();
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(0));
            JObject initial = ReadPayload(dir);
            Assert.That(initial["checkpoint"], Is.Not.Null, "开局应写入房初快照。");
            Assert.That((int)initial["checkpoint"]["RoomIndex"], Is.EqualTo(0));
            Assert.That((int)initial["checkpoint"]["Phase"], Is.EqualTo((int)RunPhase.RoomCleared), "前提：起始房没有敌人，开局断点已是清房阶段。");
            byte[] committed = File.ReadAllBytes(ProgressPath(dir));

            // 过门提交时让写入不可用（锁住提交锁），控制器继续进房但磁盘上仍是上一个成功节点。
            _gate = new FileStream(ProgressPath(dir) + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            yield return CrossDoorToRoom(1);
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(1), "过门后内存里应进入房间 1。");
            CollectionAssert.AreEqual(committed, File.ReadAllBytes(ProgressPath(dir)), "写入失败不得改动已提交的存档。");
            Assert.That(File.Exists(ProgressPath(dir) + ".tmp"), Is.False, "写入未开始替换时不应留下暂存件。");

            // 模拟过门后进程被中断：释放进程句柄后直接销毁启动对象，不调用保存退出。
            _gate.Dispose();
            _gate = null;
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null, "启动只应停在主菜单，不自动开局。");
            Assert.That(_game.Journey.Room, Is.Null);
            CollectionAssert.AreEqual(committed, File.ReadAllBytes(ProgressPath(dir)), "重启读取不得改写存档。");
            AssertMainMenuVisible(_game, false, true, false);
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue").text, Is.EqualTo(Loc("journey.main.continue")));
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitPilotReady(6000, "继续游戏未成功恢复。");
            AssertRoomVisible(Access, 0, RunPhase.RoomCleared, "过门写入中断后");
            Assert.That(_game.Ui.TopModal, Is.Null, "恢复不应弹出失败对话框。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DoorCommitted_RestartRestoresNewRoomAfterDoor()
        {
            string dir = SubDir("door-committed");
            yield return StartSession(dir);
            yield return StartCrossing();
            yield return CrossDoorToRoom(1);
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(1));
            JObject committedPayload = ReadPayload(dir);
            Assert.That((int)committedPayload["checkpoint"]["RoomIndex"], Is.EqualTo(1), "过门后应保存房间 1 的节点。");
            Assert.That((int)committedPayload["checkpoint"]["Phase"], Is.EqualTo((int)RunPhase.InRoom));
            byte[] committed = File.ReadAllBytes(ProgressPath(dir));

            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Journey.Room, Is.Null);
            CollectionAssert.AreEqual(committed, File.ReadAllBytes(ProgressPath(dir)), "重启读取不得改写存档。");
            AssertMainMenuVisible(_game, false, true, false);
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue").text, Is.EqualTo(Loc("journey.main.continue")));
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitPilotReady(6000, "继续游戏未成功恢复过门后的节点。");
            AssertRoomVisible(Access, 1, RunPhase.InRoom, "过门成功节点恢复后");
            Assert.That(_game.Ui.TopModal, Is.Null, "恢复不应弹出失败对话框。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MisconfiguredCheckpointContent_KeepsProgressAndDoesNotOpenEmptyRecovery()
        {
            string dir = SubDir("checkpoint-misconfigured");
            yield return StartSession(dir);
            yield return StartCrossing();
            Assert.That(ReadPayload(dir)["checkpoint"], Is.Not.Null, "前提：已有房初快照。");
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;

            // 把这个断点改坏：构筑储备引用当前内容配置里不存在的模组。
            JObject payload = ReadPayload(dir);
            var reserve = (JArray)payload["checkpoint"]["Build"]["ModReserve"];
            reserve.Add("mod.missing_from_config");
            string badPayload = payload.ToString(Newtonsoft.Json.Formatting.None);
            if (File.Exists(ProgressPath(dir) + ".bak")) File.Delete(ProgressPath(dir) + ".bak");
            File.WriteAllText(ProgressPath(dir), Envelope(badPayload), Utf8);
            byte[] before = File.ReadAllBytes(ProgressPath(dir));
            string[] filesBefore = Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            byte[] backupBefore = File.Exists(ProgressPath(dir) + ".bak") ? File.ReadAllBytes(ProgressPath(dir) + ".bak") : null;

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null, "错误配置的断点不得进入空局。");
            Assert.That(_game.Journey.Room, Is.Null, "错误配置的断点不得搭建空房间。");
            Assert.That(_game.Ui.TopModal, Is.Null, "启动不应自动弹出空恢复对话框。");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(ProgressPath(dir)), "错误配置必须保留原进度字节。");
            string[] filesAfter = Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.That(filesAfter, Is.EqualTo(filesBefore), "不得静默新建、归档或改名进度档案。");
            if (backupBefore != null)
                CollectionAssert.AreEqual(backupBefore, File.ReadAllBytes(ProgressPath(dir) + ".bak"), "已有备份原件不得被改写。");
            AssertMainMenuVisible(_game, false, false, false, Loc("journey.save.damaged"));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MisconfiguredCrossingContent_WithSavedCheckpoint_KeepsProgressAndShowsNotice()
        {
            string dir = SubDir("crossing-config-misconfigured");
            yield return StartSession(dir);
            yield return StartCrossing();
            Assert.That(ReadPayload(dir)["checkpoint"], Is.Not.Null, "前提：已有样局断点。");
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;
            byte[] before = File.ReadAllBytes(ProgressPath(dir));

            string root = SubDir("broken-data");
            CopyDirectory(Path.Combine(Application.streamingAssetsPath, "Data"), Path.Combine(root, "Data"));
            CopyDirectory(Path.Combine(Application.streamingAssetsPath, "Crossing"), Path.Combine(root, "Crossing"));
            File.WriteAllText(Path.Combine(root, "Data", "crossing", "worlds.json"), "{ broken", Utf8);

            yield return StartSession(dir, Path.Combine(root, "Data"));
            Assert.That(_game.Journey.Run, Is.Null, "配置错误时不得进入空局。");
            Assert.That(_game.Journey.Room, Is.Null, "配置错误时不得搭建空房间。");
            Assert.That(_game.Ui.TopModal, Is.Null, "不应弹出空的恢复对话框。");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(ProgressPath(dir)), "配置错误必须保留原进度字节。");
            VisualElement hud = _game.Ui.GetLayer(UiLayer.Hud);
            Assert.That(hud.Q<Button>("main-start")?.enabledSelf, Is.False, "配置错误时不得开始覆盖原进度。");
            Assert.That(hud.Q<Button>("main-crossing").style.display.value, Is.EqualTo(DisplayStyle.None), "配置错误时不得开放样局。");
            var notice = hud.Q<Label>("main-notice");
            Assert.That(notice.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "配置错误必须显示说明。");
            Assert.That(new[] { Loc("journey.save.damaged"), Loc("journey.save.unavailable"), Loc("journey.save.future") }, Does.Contain(notice.text));

            // 若界面仍提供入口，点击后也必须留在主菜单并保留说明，而不是落成空场。
            var cont = hud.Q<Button>("main-continue");
            if (cont.style.display.value != DisplayStyle.None)
            {
                yield return Click(cont);
                yield return WaitFrames(3);
                VisualElement after = _game.Ui.GetLayer(UiLayer.Hud);
                Assert.That(after.Q<Button>("main-start"), Is.Not.Null, "点击后不得落成空场。");
                Assert.That(after.Q<Label>("main-notice").style.display.value, Is.Not.EqualTo(DisplayStyle.None));
                Assert.That(_game.Journey.Run, Is.Null);
                Assert.That(_game.Journey.Room, Is.Null);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(ProgressPath(dir)), "点击入口后仍须保留原进度字节。");
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator BothDamagedWithoutArchive_ShowsNoticeKeepsOriginalsAndNoEmptyDialog()
        {
            string dir = SubDir("both-damaged");
            Directory.CreateDirectory(dir);
            byte[] badMain = Utf8.GetBytes("{ broken");
            byte[] badBackup = Utf8.GetBytes("not json");
            File.WriteAllBytes(ProgressPath(dir), badMain);
            File.WriteAllBytes(ProgressPath(dir) + ".bak", badBackup);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null, "主备均坏不得自动开局。");
            Assert.That(_game.Journey.Room, Is.Null, "主备均坏不得进入房间。");
            Assert.That(_game.Ui.TopModal, Is.Null, "没有可恢复旧档时不应弹出空对话框。");
            AssertMainMenuVisible(_game, false, false, false, Loc("journey.save.damaged"));
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(ProgressPath(dir)), "损坏主档原件必须保留。");
            CollectionAssert.AreEqual(badBackup, File.ReadAllBytes(ProgressPath(dir) + ".bak"), "损坏备份原件必须保留。");
            string[] names = Directory.GetFiles(dir).Select(Path.GetFileName).ToArray();
            Assert.That(names.Any(n => n.StartsWith("progress.json.damaged.", StringComparison.Ordinal)), Is.False, "仅读取不得偷偷归档或覆盖。");
            Assert.That(names.Any(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal)), Is.False);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator LegacyProgressWithOldSettings_UpgradesProgressAndKeepsSettings()
        {
            string dir = SubDir("legacy-and-settings");
            Directory.CreateDirectory(dir);
            string settingsPath = SettingsStore.PathIn(dir);
            const string oldSettings = "{ \"version\": 1, \"masterVolume\": 0.25, \"musicVolume\": 0.5 }";
            File.WriteAllText(settingsPath, oldSettings, Utf8);
            byte[] settingsBytes = File.ReadAllBytes(settingsPath);

            string legacy = LegacyProgress("cx-old");
            byte[] legacyBytes = Utf8.GetBytes(legacy);
            File.WriteAllBytes(ProgressPath(dir), legacyBytes);

            yield return StartSession(dir);
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(0.25f).Within(1e-4f), "旧设置的音量应继续生效。");
            Assert.That(_game.Settings.MusicVolume, Is.EqualTo(0.5f).Within(1e-4f));
            CollectionAssert.AreEqual(settingsBytes, File.ReadAllBytes(settingsPath), "旧设置原件不得被进度迁移改写。");

            JObject envelope = ReadEnvelope(dir);
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2), "旧进度应升级到当前存储封装。");
            JObject payload = ReadPayload(dir);
            Assert.That(payload["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-old"), "旧档内容应原样保留。");
            Assert.That(payload["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
            string[] names = Directory.GetFiles(dir).Select(Path.GetFileName).ToArray();
            string archive = names.Single(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal));
            CollectionAssert.AreEqual(legacyBytes, File.ReadAllBytes(Path.Combine(dir, archive)), "旧档原始字节应归档保留。");
            AssertMainMenuVisible(_game, true, false, true);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FutureStorageVersion_LeavesEnvelopeUntouchedAndHidesContinue()
        {
            string dir = SubDir("future-storage");
            Directory.CreateDirectory(dir);
            const string future = "{\"storageVersion\":99,\"sha256\":\"future\",\"payload\":\"{}\"}";
            byte[] before = Utf8.GetBytes(future);
            File.WriteAllBytes(ProgressPath(dir), before);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Journey.Room, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMainMenuVisible(_game, false, false, false, Loc("journey.save.future"));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(ProgressPath(dir)), "未来版本原件不得被改写。");
            Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(1), "未来版本不得被归档或替换。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator InterruptedWrite_CompleteTempIsNotPromotedOnRestart()
        {
            string dir = SubDir("interrupted-tmp");
            yield return StartSession(dir);
            yield return StartCrossing();
            byte[] committed = File.ReadAllBytes(ProgressPath(dir));
            string stagedPayload = "{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-staged\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            File.WriteAllText(ProgressPath(dir) + ".tmp", Envelope(stagedPayload), Utf8);
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            CollectionAssert.AreEqual(committed, File.ReadAllBytes(ProgressPath(dir)), "重启不得提升暂存文件覆盖主档。");
            JObject payload = ReadPayload(dir);
            Assert.That(payload["profile"]["settledRuns"].Select(t => (string)t), Does.Not.Contain("cx-staged"), "暂存载荷不得生效。");
            Assert.That(payload["checkpoint"], Is.Not.Null, "主档断点应保持原来的成功节点。");
            AssertMainMenuVisible(_game, false, true, false);
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue").text, Is.EqualTo(Loc("journey.main.continue")));
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitPilotReady(6000, "继续游戏未成功恢复。");
            AssertRoomVisible(Access, 0, RunPhase.RoomCleared, "暂存件不得覆盖成功节点");
            Assert.That(_game.Ui.TopModal, Is.Null);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator FirstWriteInterrupted_PartialTempIgnoredThenFirstSaveCreatesProgress()
        {
            string dir = SubDir("first-write-interrupted");
            Directory.CreateDirectory(dir);
            string tmp = ProgressPath(dir) + ".tmp";
            byte[] partial = Utf8.GetBytes("{\"storageVersion\":2,\"sha256\":\"future\",\"payload\":\"{\\\"schema\\\":1");
            File.WriteAllBytes(tmp, partial);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "首次写入中断不得被视为存在进度。");
            Assert.That(File.Exists(ProgressPath(dir) + ".bak"), Is.False);
            AssertMainMenuVisible(_game, true, false, true);
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Label>("main-notice").style.display.value, Is.EqualTo(DisplayStyle.None), "首次写入中断不应显示损坏提示。");
            CollectionAssert.AreEqual(partial, File.ReadAllBytes(tmp), "启动读取不得改写中断留下的暂存件。");

            yield return StartCrossing();
            Assert.That(File.Exists(ProgressPath(dir)), Is.True, "从缺档开始新局后应成功写入主档。");
            Assert.That(File.Exists(tmp), Is.False, "成功提交后暂存件被移动，不留半截。");
            Assert.That((int)ReadPayload(dir)["checkpoint"]["RoomIndex"], Is.EqualTo(0));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ReadOnlyDirectory_LegacyUpgradeRejectedWithNoticeAndRetryAfterRestore()
        {
            string dir = SubDir("readonly-dir");
            Directory.CreateDirectory(dir);
            string file = ProgressPath(dir);
            File.WriteAllText(file, LegacyProgress("cx-readonly"), Utf8);
            byte[] before = File.ReadAllBytes(file);
            DenyDirectoryWrite(dir);
            _deniedDirectory = dir;
            try
            {
                yield return StartSession(dir);
                Assert.That(_game.Journey.Run, Is.Null);
                Assert.That(_game.Ui.TopModal, Is.Null);
                AssertMainMenuVisible(_game, false, true, false, Loc("journey.save.unavailable"));
                var retry = _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue");
                Assert.That(retry.enabledSelf, Is.True);
                Assert.That(retry.text, Is.EqualTo(Loc("journey.save.retry")));
                CollectionAssert.AreEqual(before, File.ReadAllBytes(file), "只读目录升级失败不得改写旧档原件。");
            }
            finally
            {
                RestoreDirectoryWrite(dir);
                _deniedDirectory = null;
            }

            Assert.That(Directory.GetFiles(dir).Select(Path.GetFileName).Any(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal)), Is.False,
                "升级失败不得留下半成品归档。");
            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-start")?.enabledSelf == true, 240, "恢复写权限后重试升级未成功。");
            AssertMainMenuVisible(_game, true, false, true);
            Assert.That((int)ReadEnvelope(dir)["storageVersion"], Is.EqualTo(2));
            Assert.That(ReadPayload(dir)["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-readonly"));
            string archive = Directory.GetFiles(dir).Select(Path.GetFileName).Single(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(Path.Combine(dir, archive)), "升级成功后旧档原始字节归档保留。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BusinessValidationFailedPrimary_RequiresConfirmAndArchivesDamage()
        {
            string dir = SubDir("business-damaged");
            Directory.CreateDirectory(dir);
            string validPayload = "{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-business-backup\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            string invalidPayload = "{\"schema\":1,\"profile\":{\"settledRuns\":\"broken\"},\"checkpoint\":null}";
            byte[] badMain = Utf8.GetBytes(Envelope(invalidPayload));
            byte[] backup = Utf8.GetBytes(Envelope(validPayload));
            File.WriteAllBytes(ProgressPath(dir), badMain);
            File.WriteAllBytes(ProgressPath(dir) + ".bak", backup);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMainMenuVisible(_game, false, true, false, Loc("journey.save.backup"));
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue").text, Is.EqualTo(Loc("journey.save.restore")));
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(ProgressPath(dir)), "确认前不得改写损坏主档。");
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(ProgressPath(dir) + ".bak"), "确认前不得改写备份。");

            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("recovery-yes") != null, 240, "未打开备份恢复确认。");
            Assert.That(_game.Ui.TopModal.Root.Query<Label>().ToList().Select(l => l.text), Does.Contain(Loc("journey.save.backup")));
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(ProgressPath(dir)), "进入确认对话框仍不得改写损坏主档。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("recovery-yes"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen && _game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-start")?.enabledSelf == true, 240, "确认恢复后未回到可用主菜单。");
            AssertMainMenuVisible(_game, true, false, true, noticeContains: Loc("journey.save.restored"));
            Assert.That(ReadPayload(dir)["profile"]["settledRuns"].Select(t => (string)t), Does.Contain("cx-business-backup"));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(ProgressPath(dir) + ".bak"), "备份原件必须保留。");
            string damaged = Directory.GetFiles(dir).Select(Path.GetFileName).Single(n => n.StartsWith("progress.json.damaged.", StringComparison.Ordinal));
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(Path.Combine(dir, damaged)), "业务校验失败的损坏主档原件归档保留。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator FutureBusinessSchemaEnvelope_ShowsFutureNoticeAndIsNeverOverwritten()
        {
            string dir = SubDir("future-schema");
            Directory.CreateDirectory(dir);
            string payload = "{\"schema\":3,\"profile\":{\"settledRuns\":[\"cx-future-schema\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            byte[] future = Utf8.GetBytes(Envelope(payload));
            File.WriteAllBytes(ProgressPath(dir), future);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMainMenuVisible(_game, false, false, false, Loc("journey.save.future"));
            CollectionAssert.AreEqual(future, File.ReadAllBytes(ProgressPath(dir)), "未来业务版本原件不得被改写。");
            Assert.That(Directory.GetFiles(dir).Select(Path.GetFileName), Is.EqualTo(new[] { CrossingProgress.FileName }),
                "未来业务版本不得被归档、替换或另建空档。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator LegacyProgressWithCheckpoint_MigratesAndContinuesSameRun()
        {
            string dir = SubDir("legacy-checkpoint");
            yield return StartSession(dir);
            yield return StartCrossing();
            yield return CrossDoorToRoom(1);
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(1));
            ulong seed = _game.Journey.Run.Seed;
            JObject payload = ReadPayload(dir);
            Assert.That((int)payload["checkpoint"]["RoomIndex"], Is.EqualTo(1), "前提：样局已写入房间 1 的断点。");

            var legacy = (JObject)payload.DeepClone();
            legacy.Remove("schema");
            legacy["version"] = 1;
            string legacyJson = legacy.ToString(Newtonsoft.Json.Formatting.None);
            byte[] legacyBytes = Utf8.GetBytes(legacyJson);

            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;
            foreach (string leftover in Directory.GetFiles(dir))
            {
                if (!leftover.EndsWith("progress.json", StringComparison.Ordinal)) File.Delete(leftover);
            }
            File.WriteAllBytes(ProgressPath(dir), legacyBytes);

            yield return StartSession(dir);
            Assert.That(_game.Journey.Run, Is.Null);
            Assert.That(_game.Ui.TopModal, Is.Null);
            AssertMainMenuVisible(_game, false, true, false);
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue").text, Is.EqualTo(Loc("journey.main.continue")));
            Assert.That((int)ReadEnvelope(dir)["storageVersion"], Is.EqualTo(2), "旧进度带断点时应升级到当前信封。");
            Assert.That((string)ReadEnvelope(dir)["payload"], Is.EqualTo(legacyJson), "升级保留旧档载荷逐字一致（进度、装备与种子）。");
            string archive = Directory.GetFiles(dir).Select(Path.GetFileName).Single(n => n.StartsWith("progress.json.v1.", StringComparison.Ordinal));
            CollectionAssert.AreEqual(legacyBytes, File.ReadAllBytes(Path.Combine(dir, archive)), "旧进度原始字节应归档保留。");

            yield return Click(_game.Ui.GetLayer(UiLayer.Hud).Q<Button>("main-continue"));
            yield return WaitPilotReady(6000, "旧档升级后未成功续玩。");
            AssertRoomVisible(Access, 1, RunPhase.InRoom, "旧档升级后续玩");
            Assert.That(_game.Journey.Run.Seed, Is.EqualTo(seed), "旧档迁移后种子保持一致。");
            Assert.That(_game.Journey.Run.Build.Weapons, Is.Not.Null, "旧档迁移后构筑装备仍可用。");
            Assert.That(_game.Journey.Run.IsCrossing, Is.True);
            Assert.That(_game.Ui.TopModal, Is.Null);
        }
    }
}
