using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Difficulty;
using Shards.Core.Narrative;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Camp;
using Shards.Game.Flow;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>WP-04 五层叙事、结局与回看:J04 三场景与回看/制作名单/退出续播。</summary>
    public sealed class JourneyStoryTests : SimulatedInputTestBase
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private static readonly MethodInfo ObserveStoryMethod =
            typeof(JourneyController).GetMethod("ObserveStory", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo StoryField =
            typeof(JourneyController).GetField("_story", BindingFlags.Instance | BindingFlags.NonPublic);
        private static Dictionary<string, string> _storyTable;

        private string _userData;
        private GameBootstrap _game;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-journey-story-" + Guid.NewGuid().ToString("N"));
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

        private static string Story(string key)
        {
            if (_storyTable == null)
            {
                _storyTable = new Dictionary<string, string>();
                string path = Path.Combine(DataDirectory, "narrative", "seamlight.zh-Hans.json");
                foreach (var property in JObject.Parse(File.ReadAllText(path)).Properties())
                    _storyTable[property.Name] = (string)property.Value;
            }
            return _storyTable[key];
        }

        private static JObject ReadPayload(string dir)
        {
            string path = ProgressPath(dir);
            Assert.That(File.Exists(path), Is.True, "缺少进度文件: " + path);
            JObject envelope = JObject.Parse(File.ReadAllText(path));
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2));
            return JObject.Parse((string)envelope["payload"]);
        }

        private string Loc(string key) => _game.Localizer.Get(key);
        private VisualElement Hud => _game.Ui.GetLayer(UiLayer.Hud);
        private VisualElement Overlay => _game.Ui.GetLayer(UiLayer.Overlay);

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (journey story tests)");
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

        private IEnumerator WaitStory(string key)
        {
            yield return WaitUntil(() =>
            {
                var label = Overlay?.Q<Label>("story-text");
                return label != null && label.text == Story(key);
            }, 240, "未显示字幕:" + key);
        }

        private IEnumerator WaitStoryHidden()
        {
            yield return WaitUntil(() => Overlay?.Q<Label>("story-text") == null, 240, "字幕播完后应收起。");
        }

        private static string Labels(VisualElement root) =>
            string.Join("\n", root.Query<Label>().ToList().Select(label => label.text));

        private void FinishJourney(bool victory)
        {
            var journey = _game.Journey;
            var run = journey.Run;
            Assert.That(run, Is.Not.Null, "前提:五层局已开始。");
            int guard = 0;
            while (!run.IsEnded && guard++ < 200)
            {
                ObserveStoryMethod.Invoke(journey, null);
                if (run.Phase == RunPhase.InRoom)
                {
                    bool finalBoss = run.CurrentRoom.Layer == run.TotalLayers && run.CurrentRoom.Function == RoomFunction.Boss;
                    if (finalBoss)
                    {
                        if (victory) run.CompleteRoom();
                        else run.PlayerDied();
                        ObserveStoryMethod.Invoke(journey, null);
                        break;
                    }
                    run.CompleteRoom();
                    ObserveStoryMethod.Invoke(journey, null);
                    continue;
                }
                if (run.Phase == RunPhase.RoomCleared)
                {
                    Assert.That(run.Doors.Count, Is.GreaterThan(0), "非终局房间应仍有下一扇门");
                    run.EnterDoor(0);
                    continue;
                }
                Assert.Fail("意外的局阶段: " + run.Phase);
            }
            Assert.That(run.IsEnded, Is.True, "快进后应到达结局");
            if (victory)
            {
                Assert.That(run.Outcome, Is.EqualTo(RunOutcome.Victory));
                Assert.That(run.CurrentRoom.Layer, Is.EqualTo(5));
                Assert.That(run.Doors, Is.Empty, "终局胜利不生成过层门与第六层");
            }
            else Assert.That(run.Outcome, Is.EqualTo(RunOutcome.Death));
        }

        private void DismissPending(bool keepEnding)
        {
            var story = (StoryJournal)StoryField.GetValue(_game.Journey);
            Assert.That(story, Is.Not.Null);
            for (int i = story.Pending.Count - 1; i >= 0; i--)
            {
                var cue = story.Pending[i];
                if (keepEnding && cue.Kind == StoryCueKind.Ending) continue;
                story.Dismiss(cue.Id);
            }
        }

        private static List<string> Strings(JToken array) => array.Select(t => (string)t).ToList();

        [UnityTest, Timeout(300000)]
        public IEnumerator J04_RefuseBranches_FullJourneyVictory_EndingOnce_ExitMidPlaybackResumes_CampArchiveAndCredits()
        {
            string dir = SubDir("j04-victory");
            yield return StartSession(dir);
            Assert.That(Hud.Q<Button>("main-journey"), Is.Not.Null, "主菜单应有五层入口。");
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "未进入五层旅程起始房。");
            Assert.That(_game.Journey.Run.IsFullJourney, Is.True);
            Assert.That(_game.Journey.Run.TotalLayers, Is.EqualTo(5));
            JObject startPayload = ReadPayload(dir);
            JObject startStory = JObject.Parse((string)startPayload["profile"]["storyState"]);
            Assert.That(JObject.Parse((string)startPayload["checkpoint"]["StoryState"])["version"].Value<int>(), Is.EqualTo(2));
            Assert.That(startStory["run"]["mode"].Value<int>(), Is.EqualTo((int)StoryRunMode.FullJourney), "五层开局使用独立叙事模式。");
            Assert.That((string)startStory["run"]["openingKey"], Is.EqualTo("story.open.journey"));
            yield return WaitStory("story.open.journey");

            // 暂停页回看已见内容。
            BindTestDevices();
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-story") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-story"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("archive-close") != null, 240, "暂停页未打开旅程回看。");
            string pauseArchive = Labels(_game.Ui.TopModal.Root);
            Assert.That(pauseArchive, Does.Contain(Story("story.open.journey")).And.Contain(Story("story.field.rice")));
            Assert.That(_game.Ui.TopModal.Root.Q<Button>("archive-replay-ending").style.display.value,
                Is.EqualTo(DisplayStyle.None), "未通关时不显示重看结局。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("archive-close"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-resume") != null, 240, "关闭回看应回到暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-resume"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen, 240, "继续后应关闭暂停页。");

            // 全程不进入交易/支线，只按必经节点推进到终局胜利。
            FinishJourney(victory: true);
            DismissPending(keepEnding: true);
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "终战胜利应显示结果页。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("results-title").text, Is.EqualTo(Loc("journey.results.victory")));
            yield return WaitStory("story.ending.untie");

            JObject won = ReadPayload(dir);
            var profile = (JObject)won["profile"];
            string runId = Strings(profile["settledRuns"]).Single();
            Assert.That(Strings(profile["settledRuns"]).Count(id => id == runId), Is.EqualTo(1), "终战胜利只结算一次。");
            Assert.That(profile["history"], Has.Count.EqualTo(1));
            Assert.That((string)profile["history"][0]["outcome"], Is.EqualTo("Victory"));
            Assert.That(Strings(profile["milestones"]).Count(id => id == "clear.victory"), Is.EqualTo(1));
            Assert.That(Strings(profile["unlocks"]).Count(id => id == "unlock.character.cloak-woman"), Is.EqualTo(1));
            int coins = (int)profile["growthCoins"];
            Assert.That(coins, Is.GreaterThan(0));
            JObject wonStory = JObject.Parse((string)profile["storyState"]);
            Assert.That(wonStory["run"]["result"].Value<int>(), Is.EqualTo((int)StoryRunResult.JourneyCompleted));
            var seen = Strings(wonStory["seenKeys"]);
            foreach (string key in new[]
            {
                "story.clue.crack", "story.clue.link", "story.clue.path", "story.clue.cost", "story.clue.rift",
                "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
            })
                Assert.That(seen, Does.Contain(key), "拒绝全部支线仍应读到结局与线索:" + key);
            Assert.That(seen, Does.Not.Contain("story.ink.witness"), "未走支线不应出现旁证。");
            var pending = wonStory["run"]["pending"].Select(p => (string)p["key"]).ToList();
            CollectionAssert.AreEqual(new[]
            {
                "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
            }, pending, "终战胜利的尾声段落排队等待播放。");

            // 结果页制作名单入口。
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("results-credits"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("credits-close") != null, 240, "结果页未打开制作名单。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("dialog-title").text, Is.EqualTo(Loc("journey.credits.title")));
            Assert.That(Labels(_game.Ui.TopModal.Root), Does.Contain(Loc("journey.credits.tech")).And.Contain("Noto Sans SC"));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("credits-close"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("results-credits") != null, 240, "关闭制作名单应回到结果页。");

            // 结局播放中退出：不跳过任何结局段落，直接注销会话。
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            _game = null;

            // 新会话回到主菜单时从排队处继续播放结局，结算不重复入账。
            yield return StartSession(dir);
            yield return WaitStory("story.ending.untie");
            JObject resumed = ReadPayload(dir);
            Assert.That((int)resumed["profile"]["growthCoins"], Is.EqualTo(coins), "退出再继续不重复发币。");
            Assert.That(Strings(resumed["profile"]["settledRuns"]).Count(id => id == runId), Is.EqualTo(1));
            Assert.That(resumed["profile"]["history"], Has.Count.EqualTo(1));
            Assert.That(Strings(resumed["profile"]["milestones"]).Count(id => id == "clear.victory"), Is.EqualTo(1));

            string[] endingKeys = { "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road" };
            for (int i = 0; i < endingKeys.Length; i++)
            {
                if (i > 0) yield return WaitStory(endingKeys[i]);
                Assert.That(Overlay.Q<Label>("story-text").text, Is.EqualTo(Story(endingKeys[i])));
                yield return Click(Overlay.Q<Button>("story-skip"));
                yield return null;
            }
            yield return WaitStoryHidden();
            JObject skipped = ReadPayload(dir);
            JObject skippedStory = JObject.Parse((string)skipped["profile"]["storyState"]);
            Assert.That(skippedStory["run"]["pending"], Is.Empty, "跳过结局后排队清空。");
            Assert.That(Strings(skippedStory["seenKeys"]), Does.Contain("story.ending.road"), "跳过不删除已见结局。");
            Assert.That((int)skipped["profile"]["growthCoins"], Is.EqualTo(coins));
            Assert.That(Strings(skipped["profile"]["settledRuns"]).Count(id => id == runId), Is.EqualTo(1));
            Assert.That(skipped["profile"]["history"], Has.Count.EqualTo(1));
            Assert.That(Strings(skipped["profile"]["milestones"]).Count(id => id == "clear.victory"), Is.EqualTo(1));

            // 主菜单制作名单入口。
            yield return WaitUntil(() => Hud.Q<Button>("main-credits") != null, 240, "主菜单应有制作名单入口。");
            yield return Click(Hud.Q<Button>("main-credits"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("credits-close") != null, 240, "主菜单未打开制作名单。");
            Assert.That(Labels(_game.Ui.TopModal.Root), Does.Contain(Loc("journey.credits.intro")));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("credits-close"));
            yield return WaitUntil(() => !_game.Ui.IsModalOpen, 240, "关闭制作名单后应回到主菜单。");

            // 营地回看：已见内容可查，可重看结局，不重复结算。
            yield return Click(Hud.Q<Button>("main-camp"));
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Ui.TopModal is CampScreen, 360, "未打开营地。");
            var camp = (CampScreen)_game.Ui.TopModal;
            var campStory = camp.Root.Q<Button>("camp-story");
            Assert.That(campStory, Is.Not.Null, "营地应有回看入口。");
            Assert.That(campStory.text, Is.EqualTo(Loc("journey.camp.story")));
            yield return Click(campStory);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("archive-close") != null, 240, "营地未打开旅程回看。");
            var archiveRoot = _game.Ui.TopModal.Root;
            Assert.That(Labels(archiveRoot), Does.Contain(Story("story.clue.rift")).And.Contain(Story("story.ending.road")));
            var replay = archiveRoot.Q<Button>("archive-replay-ending");
            Assert.That(replay, Is.Not.Null);
            Assert.That(replay.style.display.value, Is.Not.EqualTo(DisplayStyle.None), "通关后回看可重看结局。");
            yield return Click(replay);
            yield return WaitStory("story.ending.untie");
            for (int i = 0; i < endingKeys.Length; i++)
            {
                if (i > 0) yield return WaitStory(endingKeys[i]);
                yield return Click(Overlay.Q<Button>("story-skip"));
                yield return null;
            }
            yield return WaitStoryHidden();
            JObject replayed = ReadPayload(dir);
            Assert.That((int)replayed["profile"]["growthCoins"], Is.EqualTo(coins), "重看结局不重复发奖。");
            Assert.That(Strings(replayed["profile"]["settledRuns"]).Count(id => id == runId), Is.EqualTo(1));
            Assert.That(replayed["profile"]["history"], Has.Count.EqualTo(1));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator J04_RiftDefeat_EntersFailureSettlement_KeepsClues_NoEndingOrVictoryReward()
        {
            string dir = SubDir("j04-defeat");
            yield return StartSession(dir);
            yield return Click(Hud.Q<Button>("main-journey"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl, 6000, "未进入五层旅程起始房。");

            FinishJourney(victory: false);
            DismissPending(keepEnding: false);
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 1200, "裂源战败应进入失败结算。");
            Assert.That(_game.Ui.TopModal.Root.Q<Label>("results-title").text, Is.EqualTo(Loc("journey.results.death")));
            yield return null;
            Assert.That(Overlay?.Q<Label>("story-text"), Is.Null, "裂源战败不播放结局。");

            JObject defeated = ReadPayload(dir);
            var profile = (JObject)defeated["profile"];
            string runId = Strings(profile["settledRuns"]).Single();
            Assert.That((string)profile["lastOutcome"], Is.EqualTo("Death"));
            Assert.That(profile["history"], Has.Count.EqualTo(1));
            Assert.That((string)profile["history"][0]["outcome"], Is.EqualTo("Death"));
            Assert.That((int)profile["history"][0]["layer"], Is.EqualTo(5), "抵达第 5 层后在裂源战败");
            Assert.That(Strings(profile["milestones"]), Does.Not.Contain("clear.victory"), "裂源战败不授予通关标志。");
            Assert.That(Strings(profile["unlocks"]), Does.Not.Contain("unlock.character.cloak-woman"), "裂源战败不授予通关解锁。");
            JObject story = JObject.Parse((string)profile["storyState"]);
            Assert.That(story["run"]["result"].Value<int>(), Is.EqualTo((int)StoryRunResult.Failed));
            var seen = Strings(story["seenKeys"]);
            foreach (string clue in new[] { "story.clue.crack", "story.clue.link", "story.clue.path", "story.clue.cost" })
                Assert.That(seen, Does.Contain(clue), "失败结算保留已见线索:" + clue);
            Assert.That(seen, Does.Not.Contain("story.clue.rift"));
            foreach (string ending in new[] { "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road" })
                Assert.That(seen, Does.Not.Contain(ending), "裂源战败不授予结局:" + ending);

            // 回主菜单进营地:营地迎接与回看都保留线索，没有重看结局入口。
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("results-menu"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "应回到主菜单。");
            yield return WaitStory("story.camp.rift");
            yield return Click(Overlay.Q<Button>("story-skip"));
            yield return WaitStoryHidden();
            yield return Click(Hud.Q<Button>("main-story"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("archive-close") != null, 240, "主菜单未打开旅程回看。");
            Assert.That(Labels(_game.Ui.TopModal.Root), Does.Contain(Story("story.clue.cost")).And.Not.Contain(Story("story.ending.road")));
            Assert.That(_game.Ui.TopModal.Root.Q<Button>("archive-replay-ending").style.display.value,
                Is.EqualTo(DisplayStyle.None), "未通关不可重看结局。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("archive-close"));
        }
    }
}
