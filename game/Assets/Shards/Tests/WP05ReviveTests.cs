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
    /// <summary>WP-05 复活、主动放弃与再入同层:J05 三场景与浮世绘里程碑不回退。</summary>
    public sealed class WP05ReviveTests : SimulatedInputTestBase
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
            _userData = Path.Combine(Application.temporaryCachePath, "shards-wp05-" + Guid.NewGuid().ToString("N"));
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
            return JObject.Parse((string)envelope["payload"]);
        }

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (wp05 revive tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            yield return null;
        }

        private void BindTestDevices() => _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };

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

        private VisualElement Hud => _game.Ui.GetLayer(UiLayer.Hud);
        private string Loc(string key) => _game.Localizer.Get(key);

        private static string Labels(VisualElement root) =>
            string.Join("\n", root.Query<Label>().ToList().Select(label => label.text));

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

        private static CrossingCheckpoint BuildLayerTwoStartCheckpoint(ulong seed)
        {
            var content = GameContent.Load(DataDirectory).Database;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("wp05-checkpoint", 100f));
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
            return CrossingCheckpoint.Capture(run, "fj-wp05-layer2-" + seed);
        }

        private IEnumerator BeginAtLayerTwoStart(string dir, ulong seed)
        {
            Directory.CreateDirectory(dir);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
            };
            string payload = new JObject
            {
                ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JToken.FromObject(BuildLayerTwoStartCheckpoint(seed)),
            }.ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl
                && _game.Journey.Run.CurrentRoom.Layer == 2 && _game.Journey.Run.CurrentRoom.Function == RoomFunction.Start, 6000,
                "继续后应恢复在第 2 层起点。");
            yield return WaitFrames(3);
            Assert.That(ReadPayload(dir)["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"),
                "首次抵达第 2 层起点即写入局外里程碑。");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator J05_SameFrameMultiHit_ConsumesOneRevive_RestoresInPlace_ThenDeathSettlesOnce()
        {
            string dir = SubDir("j05-revive");
            Directory.CreateDirectory(dir);
            var profile = new JObject
            {
                ["settledRuns"] = new JArray(), ["lastOutcome"] = JValue.CreateNull(), ["storyState"] = JValue.CreateNull(),
                ["growthCoins"] = 0, ["talents"] = new JObject { ["talent.revive"] = 1 },
            };
            string payload = new JObject { ["schema"] = 2, ["profile"] = profile, ["checkpoint"] = JValue.CreateNull() }
                .ToString(Newtonsoft.Json.Formatting.None);
            File.WriteAllText(ProgressPath(dir), Envelope(payload), Utf8);

            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            var run = _game.Journey.Run;
            Assert.That(run.RevivesLeft, Is.EqualTo(1), "永久天赋「回光」1 级:新局给 1 次复活。");
            var player = _game.Journey.Player;
            float max = player.MaxHealth;
            var attacker = _game.Combat.Context.CreateUnit("wp05-attacker", Faction.Enemy, 100f);

            HitResult first = _game.Combat.Context.Hits.Resolve(new HitRequest
            {
                Attacker = attacker, Target = player.Unit, BaseDamage = 100000f,
                Kind = AttackKind.Melee, AttackId = _game.Combat.Context.NextAttackId(),
            });
            HitResult second = _game.Combat.Context.Hits.Resolve(new HitRequest
            {
                Attacker = attacker, Target = player.Unit, BaseDamage = 100000f,
                Kind = AttackKind.Melee, AttackId = _game.Combat.Context.NextAttackId(),
            });

            Assert.That(first.Killed, Is.True, "第一击是致命伤。");
            Assert.That(second.Outcome, Is.EqualTo(HitOutcome.PassedThrough), "同帧第二击被复活的无敌挡下。");
            Assert.That(run.IsEnded, Is.False, "还有复活次数时不得以死亡结束。");
            Assert.That(run.Outcome, Is.EqualTo(RunOutcome.None));
            Assert.That(run.RevivesLeft, Is.EqualTo(0), "同帧多击只耗一次复活。");
            Assert.That(run.RevivesUsed, Is.EqualTo(1));
            Assert.That(player.IsDead, Is.False, "复活后角色还活着。");
            Assert.That(player.Health, Is.EqualTo(max * RunState.ReviveHealthFraction).Within(0.01f), "原地以部分生命复活。");
            Assert.That(player.Unit.IsInvincible, Is.True, "复活后短暂无敌。");
            Assert.That(Hud.Q<Label>("journey-banner").text, Is.EqualTo(Loc("journey.revive.banner")), "复活显示提示。");

            yield return WaitUntil(() => !player.Unit.IsInvincible, 600, "复活短暂无敌应结束。");
            HitResult third = _game.Combat.Context.Hits.Resolve(new HitRequest
            {
                Attacker = attacker, Target = player.Unit, BaseDamage = 100000f,
                Kind = AttackKind.Melee, AttackId = _game.Combat.Context.NextAttackId(),
            });
            Assert.That(third.Killed, Is.True);
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "无复活再死亡应进入结算。");

            Assert.That(run.Outcome, Is.EqualTo(RunOutcome.Death));
            Assert.That(run.Result, Is.Not.Null);
            Assert.That(run.Result.RevivesUsed, Is.EqualTo(1));
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("results-title").text, Is.EqualTo(Loc("journey.results.death")));
            JObject after = ReadPayload(dir);
            Assert.That(after["profile"]["settledRuns"].Select(t => (string)t).Count(id => id == (string)after["profile"]["settledRuns"][0]),
                Is.EqualTo(1), "结算入账一次。");
            Assert.That((string)after["profile"]["lastOutcome"], Is.EqualTo("Death"));
            Assert.That(after["profile"]["history"], Has.Count.EqualTo(1));
            Assert.That((int)after["profile"]["growthCoins"], Is.EqualTo(MetaRules.EvaluateSettlement(run.Result).Total));

            // 已结算后再次报告死亡不改写结果，也不重复入账。
            run.PlayerDied();
            yield return WaitFrames(5);
            JObject again = ReadPayload(dir);
            Assert.That(again["profile"]["settledRuns"].Count, Is.EqualTo(1), "只结算一次。");
            Assert.That((int)again["profile"]["growthCoins"], Is.EqualTo((int)after["profile"]["growthCoins"]));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator J05_Abandon_ConfirmationShowsPolicy_CancelContinues_ConfirmAbandonsWithoutCoins_ClearsResume()
        {
            string dir = SubDir("j05-abandon");
            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 3600, "未进入首战房。");
            string runId = (string)ReadPayload(dir)["checkpoint"]["RunId"];

            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-abandon") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-abandon"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("abandon-yes") != null, 240, "未打开放弃确认。");
            string dialog = Labels(_game.Ui.TopModal.Root);
            Assert.That(dialog, Does.Contain(Loc("journey.abandon.title")));
            Assert.That(dialog, Does.Contain(Loc("journey.results.abandonedPolicy")), "二次确认时显示 D06 收益政策。");

            // 取消可继续原局:回到暂停页,局还活着。
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("abandon-cancel"));
            yield return WaitFrames(2);
            Assert.That(_game.Journey.Run, Is.Not.Null);
            Assert.That(_game.Journey.Run.IsEnded, Is.False, "取消放弃可继续原局。");
            Assert.That(_game.Journey.Run.Outcome, Is.EqualTo(RunOutcome.None));
            Assert.That(_game.Ui.TopModal?.Root?.Q<Button>("pause-abandon") != null, Is.True, "取消后回到暂停页。");

            // 再确认放弃。
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-abandon"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("abandon-yes") != null, 240, "未再次打开放弃确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("abandon-yes"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "放弃后应显示结算。");

            Assert.That(_game.Ui.TopModal.Root.Q<Label>("results-title").text, Is.EqualTo(Loc("journey.results.abandoned")));
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("results-sources").text, Is.EqualTo(Loc("journey.results.abandonedPolicy")));
            JObject after = ReadPayload(dir);
            Assert.That((string)after["profile"]["lastOutcome"], Is.EqualTo("Abandoned"), "历史记 Abandoned,既无胜利也无死亡冒记。");
            Assert.That(after["profile"]["history"], Has.Count.EqualTo(1));
            Assert.That((string)after["profile"]["history"][0]["outcome"], Is.EqualTo("Abandoned"));
            Assert.That((int)after["profile"]["growthCoins"], Is.EqualTo(0), "主动放弃不发局外成长币。");
            Assert.That(after["profile"]["settledRuns"].Select(t => (string)t), Does.Contain(runId));
            Assert.That(after["checkpoint"].Type, Is.EqualTo(JTokenType.Null), "放弃清续玩入口。");

            yield return Click(_game.Ui.TopModal.Root.Q<Button>("results-menu"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "应回到主菜单。");
            Assert.That(Hud.Q<Button>("main-continue").style.display.value, Is.EqualTo(DisplayStyle.None), "放弃后没有可续玩的入口。");
        }

        [UnityTest, Timeout(480000)]
        public IEnumerator J05_FailureThenAgain_NewRunId_FromLayerOne_FreshBuild_KeepsSettledProgress()
        {
            string dir = SubDir("j05-again");
            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "五层旅程未进入起始房间。");
            var firstRun = _game.Journey.Run;
            string firstRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];

            firstRun.PlayerDied();
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-again") != null, 1200, "失败后应显示结算。");
            var results = _game.Ui.TopModal.Root;
            Assert.That(results.Q<Label>("results-title").text, Is.EqualTo(Loc("journey.results.death")));
            Assert.That(results.Q<Label>("results-layer").text, Is.EqualTo("1"));
            Assert.That(results.Q<Label>("results-rooms").text, Is.EqualTo("0"));
            Assert.That(results.Q<Label>("results-kills").text, Is.EqualTo("0"));
            JObject afterDeath = ReadPayload(dir);
            int coinsAfterDeath = (int)afterDeath["profile"]["growthCoins"];
            Assert.That(coinsAfterDeath, Is.GreaterThan(0), "死亡结算入账。");
            Assert.That(afterDeath["profile"]["settledRuns"].Select(t => (string)t), Does.Contain(firstRunId));

            yield return Click(results.Q<Button>("results-again"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 6000,
                "再来一局未进入新局。");
            var secondRun = _game.Journey.Run;
            Assert.That(secondRun.CurrentRoom.Layer, Is.EqualTo(1), "再来一局从首层开始。");
            Assert.That(secondRun.CurrentRoom.RoomIndex, Is.EqualTo(0));
            Assert.That(secondRun.RoomsReached, Is.EqualTo(0));
            Assert.That(secondRun.Kills, Is.EqualTo(0));
            Assert.That(secondRun.History.Count, Is.EqualTo(1), "只带起始房,不继承上一局房间。");
            Assert.That(secondRun.Build.Relics.Items.Count, Is.EqualTo(0));
            Assert.That(secondRun.Build.Boons.Items.Count, Is.EqualTo(0));
            Assert.That(secondRun.RevivesLeft, Is.EqualTo(0), "不继承上一局状态。");
            Assert.That(secondRun.LockedWorlds, Is.EquivalentTo(_game.Journey.LockedWorlds()), "沿用合法出发的锁定世界集合。");

            string secondRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];
            Assert.That(secondRunId, Is.Not.EqualTo(firstRunId), "重新分配局号。");
            JObject afterAgain = ReadPayload(dir);
            Assert.That(afterAgain["profile"]["settledRuns"].Count, Is.EqualTo(1), "已入账进度保留且不重复入账。");
            Assert.That((int)afterAgain["profile"]["growthCoins"], Is.EqualTo(coinsAfterDeath));
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator UkiyoMilestone_SurvivesDeath()
        {
            string dir = SubDir("j05-ukiyo-death");
            yield return BeginAtLayerTwoStart(dir, 31UL);
            var run = _game.Journey.Run;
            run.PlayerDied();
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "死亡应进入结算。");
            JObject after = ReadPayload(dir);
            Assert.That(after["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"), "失败不撤销浮世绘解锁里程碑。");
            Assert.That(MetaRules.IsConditionMet(ReadProfile(after), MetaRules.UkiyoUnlockId), Is.True);
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator UkiyoMilestone_SurvivesAbandon()
        {
            string dir = SubDir("j05-ukiyo-abandon");
            yield return BeginAtLayerTwoStart(dir, 32UL);
            BindTestDevices();
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-abandon") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-abandon"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("abandon-yes") != null, 240, "未打开放弃确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("abandon-yes"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "放弃后应显示结算。");
            JObject after = ReadPayload(dir);
            Assert.That(after["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"), "放弃不撤销浮世绘解锁里程碑。");
            Assert.That((string)after["profile"]["lastOutcome"], Is.EqualTo("Abandoned"));
            Assert.That(MetaRules.IsConditionMet(ReadProfile(after), MetaRules.UkiyoUnlockId), Is.True);
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator UkiyoMilestone_SurvivesSaveExit()
        {
            string dir = SubDir("j05-ukiyo-saveexit");
            yield return BeginAtLayerTwoStart(dir, 33UL);
            BindTestDevices();
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "保存退出后应回到主菜单。");
            JObject after = ReadPayload(dir);
            Assert.That(after["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"), "保存退出不撤销浮世绘解锁里程碑。");
            Assert.That(after["checkpoint"], Is.Not.Null, "保存退出保留续玩断点。");
            Assert.That(after["profile"]["settledRuns"].Count, Is.EqualTo(0), "保存退出不给结算收益。");

            yield return Click(Hud.Q<Button>("main-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "保存退出后应可继续。");
            Assert.That(ReadPayload(dir)["profile"]["milestones"].Select(t => (string)t), Does.Contain("reach.layer2"), "再启动后里程碑仍在。");
        }

        private static ProgressProfile ReadProfile(JObject payload) =>
            payload["profile"].ToObject<ProgressProfile>();
    }
}
