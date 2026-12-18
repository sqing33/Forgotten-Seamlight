using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Camp;
using Shards.Game.Combat;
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
    /// <summary>WP-03 控制器级定向验证:五层入口、浮世绘解锁口径、结算来源/余额/历史与种子重开。</summary>
    public sealed class MetaProgressTests : SimulatedInputTestBase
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

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-meta-play-" + Guid.NewGuid().ToString("N"));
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
        private static string DataDirectory => Path.Combine(Application.streamingAssetsPath, "Data");

        private static string Envelope(string payload)
        {
            string sha;
            using (var hash = SHA256.Create()) sha = Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(payload)));
            return new JObject { ["storageVersion"] = 2, ["sha256"] = sha, ["payload"] = payload }.ToString(Newtonsoft.Json.Formatting.None);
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

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (meta progress tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            yield return null;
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

        private void BindTestDevices() => _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };
        private VisualElement Hud => _game.Ui.GetLayer(UiLayer.Hud);

        private IEnumerator OpenCampFromMainMenu()
        {
            yield return WaitUntil(() => Hud.Q<Button>("main-camp") != null, 240, "主菜单应显示营地入口。");
            yield return Click(Hud.Q<Button>("main-camp"));
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Ui.TopModal is CampScreen, 240, "点击入口后应打开营地。");
        }

        private IEnumerator SaveExitToMainMenu()
        {
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "保存退出后应回到主菜单。");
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

        private static CrossingCheckpoint BuildCrossingLayerTwoStartCheckpoint(ulong seed)
        {
            var content = GameContent.LoadCrossing(DataDirectory).Database;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("meta-crossing-checkpoint", 100f));
            RunState run = RunState.StartCrossing(content, seed, build);
            int guard = 0;
            while (!(run.CurrentRoom.Layer == 2 && run.CurrentRoom.Function == RoomFunction.Start) && guard++ < 80)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                if (run.IsEnded) break;
                if (run.Phase == RunPhase.RoomCleared) run.EnterDoor(0);
                else break;
            }

            Assert.That(run.CurrentRoom.Layer, Is.EqualTo(2), "样局模拟路线应抵达第 2 层。");
            Assert.That(run.CurrentRoom.Function, Is.EqualTo(RoomFunction.Start), "应停在样局第 2 层起点。");
            return CrossingCheckpoint.Capture(run, "cx-layer2");
        }

        private static CrossingCheckpoint BuildLayerTwoStartCheckpoint(ulong seed)
        {
            var content = GameContent.Load(DataDirectory).Database;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("meta-checkpoint", 100f));
            RunState run = RunState.StartJourney(content, seed, build, false, new[] { "world.ukiyo" });
            int guard = 0;
            while (!(run.CurrentRoom.Layer == 2 && run.CurrentRoom.Function == RoomFunction.Start) && guard++ < 200)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                if (run.IsEnded) break;
                if (run.Phase == RunPhase.RoomCleared) run.EnterDoor(0);
                else break;
            }

            Assert.That(run.CurrentRoom.Layer, Is.EqualTo(2), "模拟路线应抵达第 2 层。");
            Assert.That(run.CurrentRoom.Function, Is.EqualTo(RoomFunction.Start), "应停在第 2 层起点。");
            return CrossingCheckpoint.Capture(run, "fj-layer2");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator MainMenu_FullJourneyEntry_StartsFiveLayers_WithUkiyoLockedByDefault()
        {
            string dir = SubDir("main-journey");
            yield return StartSession(dir);
            Assert.That(Hud.Q<Button>("main-journey"), Is.Not.Null, "主菜单应有五层完整旅程入口。");
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层完整旅程未进入起始房间。");
            var run = _game.Journey.Run;
            Assert.That(run.IsFullJourney, Is.True);
            Assert.That(run.IsCrossing, Is.False);
            Assert.That(run.TotalLayers, Is.EqualTo(5));
            Assert.That(run.CurrentRoom.Layer, Is.EqualTo(1));
            Assert.That(run.IsWorldEligible("world.ukiyo"), Is.False, "新档默认锁定浮世绘。");
            Assert.That(run.IsWorldEligible("world.pastoral"), Is.True, "首发入门世界可用。");
            Assert.That(_game.Journey.LockedWorlds(), Does.Contain("world.ukiyo"));
            JObject payload = ReadPayload(dir);
            Assert.That((int)payload["schema"], Is.EqualTo(2), "进度写入新业务 schema。");
            var checkpoint = payload["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null);
            Assert.That((string)checkpoint["RunId"], Does.StartWith("fj-"));
            Assert.That((bool)checkpoint["IsFullJourney"], Is.True);
            Assert.That(checkpoint["LockedWorlds"].Select(t => (string)t), Does.Contain("world.ukiyo"));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator CampDepart_StartsFullJourney_AndConfirmNewRunAbandonsOldRunWithoutCoins()
        {
            string dir = SubDir("camp-full");
            yield return StartSession(dir);
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            yield return Click(camp.Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "营地出发应进入五层完整旅程。");
            string firstRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];
            Assert.That(firstRunId, Does.StartWith("fj-"));
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.False, "新档营地出发锁定浮世绘。");
            yield return SaveExitToMainMenu();

            yield return OpenCampFromMainMenu();
            camp = (CampScreen)_game.Ui.TopModal;
            var depart = camp.Root.Q<Button>("camp-depart");
            Assert.That(depart.enabledSelf, Is.True, "已有未完成局时可另开新局，点击先确认。");
            yield return Click(depart);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("newrun-yes") != null, 240, "未打开另开新局确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("newrun-yes"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "确认后应开始新的五层旅程。");
            string secondRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];
            Assert.That(secondRunId, Is.Not.EqualTo(firstRunId), "另开新局重新分配局号。");
            JObject payload = ReadPayload(dir);
            var profile = (JObject)payload["profile"];
            Assert.That(profile["settledRuns"].Select(t => (string)t), Does.Contain(firstRunId), "旧局按放弃结算一次。");
            Assert.That((int)profile["growthCoins"], Is.Zero, "主动放弃不发局外成长币。");
            Assert.That((string)profile["history"][0]["outcome"], Is.EqualTo("Abandoned"), "历史记 Abandoned。");
            Assert.That((string)profile["history"][0]["runId"], Is.EqualTo(firstRunId));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Talents_StartingCoinsAndRerolls_ApplyOnNewRun_AndNotDoubledOnResume()
        {
            string dir = SubDir("talents-start");
            Directory.CreateDirectory(dir);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
                ["growthCoins"] = 50,
                ["talents"] = new JObject { ["talent.purse"] = 1, ["talent.reroll"] = 1 },
            };
            string payload = new JObject { ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JValue.CreateNull() }
                .ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            JObject checkpoint = (JObject)ReadPayload(dir)["checkpoint"];
            Assert.That((int)checkpoint["Trade"]["Coins"], Is.EqualTo(8), "盘缠 1 级开局多带 8 局内币。");
            Assert.That((int)checkpoint["Trade"]["Rerolls"], Is.EqualTo(1), "余裕 1 级开局多 1 次重掷。");
            yield return SaveExitToMainMenu();

            yield return Click(Hud.Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "续玩未恢复。");
            JObject resumed = (JObject)ReadPayload(dir)["checkpoint"];
            Assert.That((int)resumed["Trade"]["Coins"], Is.EqualTo(8), "续玩不重复发初始币。");
            Assert.That((int)resumed["Trade"]["Rerolls"], Is.EqualTo(1), "续玩不重复发重掷。");
            Assert.That(resumed["Trade"]["Income"].Select(t => (string)t).Count(id => id == "meta.talent.purse"), Is.EqualTo(1));
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator Ukiyo_ReachLayerTwoStart_ClaimInCampFree_OnlyAffectsNewRuns()
        {
            string dir = SubDir("ukiyo-unlock");
            Directory.CreateDirectory(dir);
            CrossingCheckpoint checkpoint = BuildLayerTwoStartCheckpoint(7UL);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
                ["growthCoins"] = 11,
            };
            string payload = new JObject
            {
                ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JToken.FromObject(checkpoint),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl
                && _game.Journey.Run.CurrentRoom.Layer == 2 && _game.Journey.Run.CurrentRoom.Function == RoomFunction.Start, 6000,
                "继续后应恢复在第 2 层起点。");
            yield return WaitFrames(3);
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.False, "抵达第 2 层只达成条件，尚未领取资格。");
            JObject afterReach = ReadPayload(dir);
            Assert.That(afterReach["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"),
                "首次抵达第 2 层起点即写入局外里程碑。");
            yield return SaveExitToMainMenu();

            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            var claim = camp.Root.Q<Button>("camp-claim");
            Assert.That(claim.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "达标后营地显示浮世绘免费领取。");
            Assert.That(camp.Root.Q<Label>("camp-coins").text, Does.Contain("11"));
            yield return Click(claim);
            yield return WaitUntil(() => ReadPayload(dir)["profile"]["unlocks"].Select(t => (string)t).Contains("unlock.world.ukiyo"), 240,
                "领取后写入浮世绘解锁。");
            JObject afterClaim = ReadPayload(dir);
            Assert.That((int)afterClaim["profile"]["growthCoins"], Is.EqualTo(11), "浮世绘免费领取，不扣成长币。");
            Assert.That(afterClaim["checkpoint"]?["LockedWorlds"]?.Select(t => (string)t), Does.Contain("world.ukiyo"),
                "进行中的局冻结不变：断点仍锁定浮世绘。");
            Assert.That(camp.Root.Q<Button>("camp-claim").style.display.value, Is.EqualTo(DisplayStyle.None), "一次性领取后按钮收起。");

            // 另开新局:新局才放开浮世绘；旧的未完成局按放弃结算且不加币。
            yield return Click(camp.Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("newrun-yes") != null, 240, "未打开另开新局确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("newrun-yes"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "确认后应开始新局。");
            Assert.That(_game.Journey.Run.LockedWorlds, Is.Empty, "领取后新局不再锁定浮世绘。");
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.True);
            JObject afterNewRun = ReadPayload(dir);
            Assert.That((int)afterNewRun["profile"]["growthCoins"], Is.EqualTo(11), "放弃旧局不发币，领取也不扣币。");
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator Results_ShowGrowthSources_AndHistorySeedReplayKeepsOriginal()
        {
            string dir = SubDir("results-history");
            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            ulong seed = _game.Journey.Run.Seed;
            _game.Journey.Run.PlayerDied();
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "失败后应显示结算。");
            var results = _game.Ui.TopModal.Root;
            Assert.That(results.Q<Label>("results-growth").text, Does.Contain("10").And.Contain("10"), "起始房阵亡:到达层 1 给 10 币,余额 10。");
            Assert.That(results.Q<Label>("results-sources").text, Does.Contain("到达层").And.Contain("到达房"));

            JObject afterDeath = ReadPayload(dir);
            Assert.That((int)afterDeath["profile"]["growthCoins"], Is.EqualTo(10), "余额=旧额 0 + 本局 10");
            Assert.That(afterDeath["profile"]["history"], Has.Count.EqualTo(1));
            Assert.That((string)afterDeath["profile"]["history"][0]["outcome"], Is.EqualTo("Death"));
            Assert.That((ulong)afterDeath["profile"]["history"][0]["seed"], Is.EqualTo(seed));
            Assert.That((string)afterDeath["profile"]["history"][0]["character"], Is.EqualTo("knight"));
            Assert.That((string)afterDeath["profile"]["history"][0]["version"], Is.Not.Empty, "历史记录版本。");
            Assert.That((bool)afterDeath["profile"]["history"][0]["fixedDifficulty"], Is.False, "动态难度标记。");
            string firstRunId = (string)afterDeath["profile"]["settledRuns"][0];
            Assert.That(afterDeath["profile"]["history"][0]["build"]["weapons"], Has.Count.EqualTo(2), "历史保存最终构筑。");

            yield return Click(results.Q<Button>("results-menu"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "应回到主菜单。");
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            Assert.That(camp.Root.Q<Label>("camp-coins").text, Does.Contain("10"), "营地显示余额。");
            yield return Click(camp.Root.Q<Button>("camp-history"));
            yield return WaitUntil(() => _game.Ui.TopModal is MetaScreen
                && _game.Ui.TopModal.Root.Q<Button>("meta-action-0") != null, 240, "未打开最近局历史面板。");
            var panel = _game.Ui.TopModal;
            Assert.That(panel.Root.Q<Label>("meta-summary").text, Does.Contain("1").And.Contain("20"), "历史面板明示容量。");
            Assert.That(panel.Root.Q<Label>("meta-row-title-0").text, Does.Contain("阵亡").And.Contain("骑士"), "历史显示结果与角色。");
            Assert.That(panel.Root.Q<Label>("meta-row-detail-0").text, Does.Contain("版本").And.Contain("种子"), "历史显示版本与种子。");

            yield return Click(panel.Root.Q<Button>("meta-action-0"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "历史种子重开未进入新局。");
            Assert.That(_game.Journey.Run.Seed, Is.EqualTo(seed), "按历史种子重开。");
            _game.Journey.Run.PlayerDied();
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "重开后再结算应显示结算。");
            JObject afterReplay = ReadPayload(dir);
            Assert.That(afterReplay["profile"]["history"], Has.Count.EqualTo(2), "种子重开追加新历史,不覆盖原记录。");
            Assert.That(afterReplay["profile"]["history"].Select(h => (string)h["runId"]), Does.Contain(firstRunId));
            Assert.That((int)afterReplay["profile"]["growthCoins"], Is.EqualTo(20), "两局各入账一次。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Codex_SeenThenDiscovered_ThreeStatesReachableInRealRun()
        {
            string dir = SubDir("codex-run");
            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 3600, "未进入首战房间。");
            yield return WaitFrames(3);
            var run = _game.Journey.Run;
            Assert.That(run.Phase, Is.EqualTo(RunPhase.InRoom));
            var enemies = run.CurrentRoom.Encounter.Waves.SelectMany(w => w.Enemies).Select(e => e.EnemyId).Distinct().ToList();
            Assert.That(enemies, Is.Not.Empty, "首战房应有敌人编组。");
            string enemyId = enemies[0];

            // 进入首战房:世界与敌人都只算「初见」,尚未击败/清房;角色与携带武器已「发现」;其它内容仍「未知」。
            JObject entered = ReadPayload(dir);
            var profile = (JObject)entered["profile"];
            var seen = profile["codexSeen"].Select(t => (string)t).ToList();
            var discovered = profile["codexDiscovered"].Select(t => (string)t).ToList();
            Assert.That(seen, Does.Contain("world.pastoral"), "首次遇到的世界记初见。");
            Assert.That(seen, Does.Contain(enemyId), "首次遇到的敌人记初见。");
            Assert.That(discovered, Does.Not.Contain(enemyId), "尚未击败的敌人不能算已发现。");
            Assert.That(discovered, Does.Contain("character.knight"), "实际选择使用的角色算已发现。");
            Assert.That(discovered, Does.Contain("weapon.iron_blade").And.Contain("weapon.rifle"), "实际携带的起始武器算已发现。");
            Assert.That(seen, Does.Not.Contain("combo.frostfire"));
            Assert.That(discovered, Does.Not.Contain("combo.frostfire"), "未触发组合仍是未知。");

            // 击败首战房敌人并清房:敌人与世界由初见转为已发现。
            yield return WaitUntil(() => _game.Enemies.AliveCount > 0, 1200, "首战房应刷出敌人。");
            for (int i = 0; i < 3600 && _game.Journey.Run != null && _game.Journey.Run.Phase == RunPhase.InRoom; i++)
            {
                foreach (var actor in _game.Combat.Actors)
                {
                    if (actor?.Unit != null && actor.Unit.Faction == Faction.Enemy && actor.Unit.Health > 0f)
                        actor.Unit.SetHealth(0f);
                }

                yield return null;
            }

            Assert.That(_game.Journey.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), "击败敌人后应清房。");
            yield return WaitFrames(3);
            JObject cleared = ReadPayload(dir);
            var afterProfile = (JObject)cleared["profile"];
            var afterSeen = afterProfile["codexSeen"].Select(t => (string)t).ToList();
            var afterDiscovered = afterProfile["codexDiscovered"].Select(t => (string)t).ToList();
            Assert.That(afterSeen, Does.Contain(enemyId), "初见集合保留。");
            Assert.That(afterDiscovered, Does.Contain(enemyId), "实际击败的敌人记已发现。");
            Assert.That(afterDiscovered, Does.Contain("world.pastoral"), "清空战斗房后的世界记已发现。");
            var reward = _game.Journey.Run.Reward;
            if (reward != null && reward.Candidates != null && reward.Candidates.Count > 0)
            {
                string offered = reward.Candidates[0].Def.Id;
                Assert.That(afterSeen, Does.Contain(offered), "奖励候选只算初见。");
                Assert.That(afterDiscovered, Does.Not.Contain(offered), "未领取的候选尚未发现。");
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Results_Again_RecomputesLockedWorlds_AfterPostRunUnlock()
        {
            string dir = SubDir("again-recompute");
            Directory.CreateDirectory(dir);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
                ["milestones"] = new JArray { "reach.layer2" },
            };
            string payload = new JObject { ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JValue.CreateNull() }
                .ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.False, "领取前新局锁定浮世绘。");
            _game.Journey.Run.PlayerDied();
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-again") != null, 1200, "失败后应显示结算。");
            Assert.That(_game.Journey.ClaimUkiyo(), Is.EqualTo(UnlockPurchase.Bought), "结算后可在营地免费领取浮世绘。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("results-again"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "再来一局未进入新局。");
            Assert.That(_game.Journey.Run.IsWorldEligible("world.ukiyo"), Is.True, "结算后领取的解锁应对再来一局生效。");
            Assert.That(_game.Journey.Run.LockedWorlds, Is.Empty);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Crossing_ReachingLayerTwo_DoesNotGrantFullJourneyMilestone()
        {
            string dir = SubDir("crossing-no-milestone");
            Directory.CreateDirectory(dir);
            CrossingCheckpoint checkpoint = BuildCrossingLayerTwoStartCheckpoint(11UL);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
            };
            string payload = new JObject
            {
                ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JToken.FromObject(checkpoint),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl
                && _game.Journey.Run.CurrentRoom.Layer == 2 && _game.Journey.Run.CurrentRoom.Function == RoomFunction.Start, 6000,
                "样局未恢复在第 2 层起点。");
            yield return WaitFrames(3);
            Assert.That(_game.Journey.Run.IsCrossing, Is.True);
            JObject after = ReadPayload(dir);
            var milestones = after["profile"]["milestones"].Select(t => (string)t).ToList();
            Assert.That(milestones, Does.Not.Contain("reach.layer2"), "两层样局抵达第 2 层不应授予五层里程碑。");
            yield return SaveExitToMainMenu();
            JObject saved = ReadPayload(dir);
            Assert.That(saved["profile"]["milestones"].Select(t => (string)t), Does.Not.Contain("reach.layer2"));
        }
    }
}
