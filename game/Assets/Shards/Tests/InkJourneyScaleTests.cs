using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Progress;
using Shards.Game.Rooms;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 水墨世界的真实旅程 ×5 定向验证：用核心规则快速推进到指定房位、写一份真实断点，再让产品自身的
    /// JourneyController + JourneyPilot（resume 回放）恢复并走真实房间：
    /// 进入砚湾（清房并换到下一间）、进入洗字摊（事件房直接可离开）、进入环砚池（击败首领通关）。
    /// </summary>
    public sealed class InkJourneyScaleTests : SimulatedInputTestBase
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private const ulong Seed = 3UL;
        private string _userData;
        private GameBootstrap _game;
        private float _previousCaptureDelta;

        protected override IEnumerator OnSceneReady()
        {
            _previousCaptureDelta = Time.captureDeltaTime;
            _userData = Path.Combine(Application.temporaryCachePath, "shards-ink-journey-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void Cleanup()
        {
            Time.captureDeltaTime = _previousCaptureDelta;
            if (_game != null) UnityEngine.Object.Destroy(_game.gameObject);
            _game = null;
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (ink journey scale tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
        }

        private static CrossingCheckpoint BuildCheckpoint(int targetRoomIndex, string expectedTargetTemplate, Func<int, int, int> doorAt = null)
        {
            var content = GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            var build = new PlayerBuild(context, context.CreatePlayer("ink-scale-checkpoint", 100f));
            var run = RunState.StartCrossing(content, Seed, build);
            while (run.CurrentRoom.RoomIndex < targetRoomIndex)
            {
                var index = run.CurrentRoom.RoomIndex;
                // 非战斗房（起始/休整/事件）进门即已清空并开门，只有战斗/首领房需要先 CompleteRoom。
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                var door = doorAt != null ? doorAt(index, run.Doors.Count) : 0;
                Assert.That(door, Is.InRange(0, run.Doors.Count - 1), $"房位 {index} 没有第 {door} 扇门（共 {run.Doors.Count} 扇）");
                run.EnterDoor(door);
            }

            Assert.That(run.CurrentRoom.RoomIndex, Is.EqualTo(targetRoomIndex), "断点房位不符");
            Assert.That(run.CurrentRoom.TemplateId, Is.EqualTo(expectedTargetTemplate), "断点模板不符");
            Assert.That(run.History.Count, Is.EqualTo(targetRoomIndex + 1), "断点历史应与房位一致");
            return CrossingCheckpoint.Capture(run, "cx-ink-scale-" + targetRoomIndex, null, null);
        }

        private void WriteProgress(CrossingCheckpoint checkpoint)
        {
            var progress = new CrossingProgress(Path.Combine(_userData, CrossingProgress.FileName));
            progress.Open();
            var write = progress.Save(checkpoint, null);
            Assert.That(write, Is.EqualTo(ProgressWrite.Saved), "断点写入失败");
            Assert.That(File.Exists(Path.Combine(_userData, CrossingProgress.FileName)), Is.True);
        }

        private void ConfigureResumePilot(int timeoutSeconds)
        {
            _game.ConfigureReplay(new[]
            {
                "-shardsSeed", Seed.ToString(), "-shardsPilot", "resume", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsFixedStep", "-shardsTimeout", timeoutSeconds.ToString(),
            });
            Assert.That(_game.GetComponent<JourneyPilot>(), Is.Not.Null, "未创建续玩回放驾驶器");
        }

        private IEnumerator WaitJourney(Func<bool> condition, int maxFrames, string message, string progressLabel = null)
        {
            var pilot = _game.GetComponent<JourneyPilot>();
            for (var i = 0; i < maxFrames && !condition(); i++)
            {
                if (pilot != null && pilot.Finished && !pilot.Passed) Assert.Fail(message + "：回放提前失败 " + pilot.Diagnostic);
                if (progressLabel != null && i > 0 && i % 6000 == 0)
                    Debug.Log($"[Shards][InkJourney] {progressLabel} frame={i} room={_game.Journey.Run?.CurrentRoom?.RoomIndex} " +
                              $"phase={_game.Journey.Run?.Phase} in_control={_game.Journey.InControl}");
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(condition(), Is.True, message + (pilot != null ? "：" + pilot.Diagnostic : string.Empty));
        }

        private IEnumerator WaitEnteredInkRoom(int roomIndex, string layoutId, string message)
        {
            yield return WaitJourney(
                () => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Room != null
                    && _game.Journey.Run.CurrentRoom.RoomIndex == roomIndex,
                12000, message, "enter");
            var room = _game.Journey.Room;
            Assert.That(_game.Journey.Run.CurrentRoom.RoomIndex, Is.EqualTo(roomIndex));
            Assert.That(room.TemplateId, Is.EqualTo(layoutId), "进入的应是目标布局");
            Assert.That(room.ScaleFactor, Is.EqualTo(5f), "真实旅程里水墨房应按 ×5 放大");
            var issues = RoomValidator.Validate(room, _game.Tuning.Rooms);
            Assert.That(issues, Is.Empty, layoutId + " 真实旅程房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator InkBay_X5_RealJourney_EntersClearsAndTransitions()
        {
            var checkpoint = BuildCheckpoint(10, "ink.ots.combat.bay");
            WriteProgress(checkpoint);
            yield return StartSession(_userData);
            ConfigureResumePilot(900);
            yield return WaitEnteredInkRoom(10, "ink.ots.combat.bay", "未从断点恢复到砚湾");
            var room = _game.Journey.Room;
            var layout = ((LayoutRoomTemplate)CrossingLayouts.Resolve("ink.ots.combat.bay")).Layout;
            Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat));
            Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), "砚湾 ×5 应有核心中场簇");
            Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.1f));
            Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.1f));
            var enteredAt = Time.time;

            yield return WaitJourney(
                () => _game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 10
                    && _game.Journey.Run.Phase == RunPhase.RoomCleared,
                180000, "砚湾清房超时", "bay-clear");
            var clearedAt = Time.time;
            var clearedRoom = _game.Journey.Run.CurrentRoom.TemplateId;
            Assert.That(clearedRoom, Is.EqualTo("ink.ots.combat.bay"));

            yield return WaitJourney(
                () => _game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex > 10
                    && _game.Journey.InControl && _game.Journey.Room != null,
                180000, "砚湾清房后未能换到下一间房", "bay-transition");
            var next = _game.Journey.Run.CurrentRoom;
            Assert.That(next.RoomIndex, Is.GreaterThan(10), "应已离开砚湾");
            Assert.That(next.TemplateId, Is.Not.EqualTo("ink.ots.combat.bay"));
            // 共享池模板的计划 id（room.pastoral.*）与实际布局 id（pastoral.*）不同名；换房后应真的搭出另一间房。
            Assert.That(_game.Journey.Room.TemplateId, Is.Not.EqualTo("ink.ots.combat.bay"));
            Assert.That(_game.Journey.Room.ScaleFactor, Is.EqualTo(5f));
            var nextIssues = RoomValidator.Validate(_game.Journey.Room, _game.Tuning.Rooms);
            Assert.That(nextIssues, Is.Empty, "换房后的下一间 ×5 房间校验:\n" + RoomTestSupport.Describe(nextIssues));
            var pilot = _game.GetComponent<JourneyPilot>();
            if (pilot != null) pilot.enabled = false;
            Debug.Log($"[Shards][InkJourney] template=ink.ots.combat.bay scale=5 cover={layout.Cover.Count} clusters={layout.MidfieldClusters.Count} " +
                      $"spawns={layout.EnemySpawns.Count} entered_room={next.RoomIndex} next={next.TemplateId} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} transition_game_seconds={Time.time - clearedAt:0.00} issues=0");
            yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InkStallEvent_X5_RealJourney_EntersAndLeaves()
        {
            var checkpoint = BuildCheckpoint(13, "ink.ots.event.inkstall", (index, doors) => index == 12 ? 1 : 0);
            WriteProgress(checkpoint);
            yield return StartSession(_userData);
            ConfigureResumePilot(900);
            yield return WaitEnteredInkRoom(13, "ink.ots.event.inkstall", "未从断点恢复到洗字摊");
            var room = _game.Journey.Room;
            var layout = ((LayoutRoomTemplate)CrossingLayouts.Resolve("ink.ots.event.inkstall")).Layout;
            Assert.That(layout.Function, Is.EqualTo(RoomFunction.Event));
            Assert.That(layout.Cover.Count, Is.EqualTo(4), "事件房保持原模板掩体，不按面积增加");
            Assert.That(layout.MidfieldClusters.Count, Is.Zero, "事件房不应有中场簇");
            Assert.That(layout.EnemySpawns.Count, Is.Zero, "事件房没有出现点");
            Assert.That(room.EnemySpawns, Is.Empty);
            var enteredAt = Time.time;
            yield return WaitJourney(
                () => _game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex > 13 && _game.Journey.InControl,
                120000, "洗字摊未能走到出口换房", "stall-leave");
            var pilot = _game.GetComponent<JourneyPilot>();
            if (pilot != null) pilot.enabled = false;
            Debug.Log($"[Shards][InkJourney] template=ink.ots.event.inkstall scale=5 cover={layout.Cover.Count} clusters=0 spawns=0 " +
                      $"entered_room={_game.Journey.Run.CurrentRoom.RoomIndex} next={_game.Journey.Run.CurrentRoom.TemplateId} " +
                      $"leave_game_seconds={Time.time - enteredAt:0.00} issues=0");
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator InkBossPool_X5_RealJourney_EntersAndDefeatsBoss()
        {
            var checkpoint = BuildCheckpoint(17, "ink.fp.boss.pool");
            WriteProgress(checkpoint);
            yield return StartSession(_userData);
            ConfigureResumePilot(900);
            yield return WaitEnteredInkRoom(17, "ink.fp.boss.pool", "未从断点恢复到环砚池");
            var room = _game.Journey.Room;
            var layout = ((LayoutRoomTemplate)CrossingLayouts.Resolve("ink.fp.boss.pool")).Layout;
            Assert.That(layout.Function, Is.EqualTo(RoomFunction.Boss));
            Assert.That(layout.Cover.Count, Is.EqualTo(4), "首领房保持原模板掩体，不按面积增加");
            Assert.That(layout.MidfieldClusters.Count, Is.Zero, "首领房不应有中场簇");
            Assert.That(layout.EnemySpawns.Count, Is.EqualTo(6), "首领房保持原出现点数量");
            Assert.That(room.EnemySpawns.Any(s => s.HasTag(RoomSpawnTags.Boss)), Is.True);
            var enteredAt = Time.time;
            yield return WaitJourney(
                () => _game.Journey.Run != null && _game.Journey.Run.IsEnded,
                240000, "环砚池首领战超时", "boss-fight");
            Assert.That(_game.Journey.Run.Outcome, Is.EqualTo(RunOutcome.Victory), "击败水墨首领后应通关");
            var pilot = _game.GetComponent<JourneyPilot>();
            if (pilot != null) pilot.enabled = false;
            Debug.Log($"[Shards][InkJourney] template=ink.fp.boss.pool scale=5 cover={layout.Cover.Count} clusters=0 spawns={layout.EnemySpawns.Count} " +
                      $"outcome={_game.Journey.Run.Outcome} fight_game_seconds={Time.time - enteredAt:0.00} issues=0");
            yield return null;
        }
    }
}
