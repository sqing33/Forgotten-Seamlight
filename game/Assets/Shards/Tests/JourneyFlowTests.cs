using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Run;
using Shards.Core.Combat;
using Shards.Core.Build;
using Shards.Game.Boot;
using Shards.Game.Flow;
using Shards.Game.Rooms;
using Shards.Game.UI;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Function = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    public sealed class JourneyFlowTests : SimulatedInputTestBase
    {
        UiRoot Ui => Bootstrap.Ui;
        VisualElement Hud => Ui.GetLayer(UiLayer.Hud);
        JourneyController Game => Bootstrap.Journey;

        IEnumerator StartGame(string seed = "3")
        {
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", seed });
            Assert.That(Game.Run, Is.Null);
            yield return Click("main-start");
            Assert.That(Game.Run, Is.Not.Null);
            Assert.That(Game.Player.Unit.IsInvincible, Is.True);
            yield return Control();
            Assert.That(Game.Run.Build, Is.SameAs(Game.Player.Build));
            Assert.That(Game.Run.Build.Weapons.GetCarried().Select(w => w.Def.Id),
                Is.EqualTo(new[] { "weapon.iron_blade", "weapon.rifle" }));
            Assert.That(Game.Run.Reward, Is.Null);
            Assert.That(Game.Run.Doors.Count, Is.EqualTo(1));
            Assert.That(Game.Run.Doors[0].Function, Is.EqualTo(Function.Combat));
            Assert.That(Hud.Q<Label>("journey-intro").text ?? string.Empty, Does.Not.Contain("裂源"));
            var story = Ui.GetLayer(UiLayer.Overlay).Q<Label>("story-text");
            Assert.That(story, Is.Not.Null);
            Assert.That(story.text, Is.Not.Empty);
        }

        IEnumerator Control()
        {
            for (int i = 0; i < 160 && !Game.InControl; i++) yield return null;
            Assert.That(Game.InControl, Is.True);
            Assert.That(Game.Room.PropRoot.Find("Rift Sites/Sealed seam").GetComponent<MeshRenderer>().enabled, Is.True);
            Assert.That(Game.Player.Unit.IsInvincible, Is.False);
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero);
        }

        IEnumerator FirstDoor()
        {
            var run = Game.Run;
            var plan = run.Doors.Single();
            var old = Game.Room;
            Press(Keyboard.wKey);
            // 房间面积 ×25 后走到首门的距离也 ×5；等待帧数按当前房间比例换算，不再写死 300 帧。
            var walkFrames = Mathf.CeilToInt(300 * Mathf.Max(1f, Game.Room.ScaleFactor));
            for (int i = 0; i < walkFrames && Game.Player.Interactor.Current == null; i++) yield return null;
            Release(Keyboard.wKey);
            var site = Game.Player.Interactor.Current as RiftSites.Site;
            Assert.That(site?.Plan, Is.SameAs(plan));
            yield return Tap(Keyboard.fKey);
            Assert.That(Game.Run, Is.SameAs(run));
            Assert.That(run.CurrentRoom, Is.SameAs(plan));
            Assert.That(site.IsAvailable, Is.False);
            Assert.That(Game.Player.Unit.IsInvincible, Is.True);
            yield return Control();
            Assert.That(old.IsDisposed, Is.True);
            var start = Game.Player.Position;
            Press(Keyboard.wKey);
            yield return WaitFrames(15);
            Release(Keyboard.wKey);
            Assert.That(Vector3.Distance(start, Game.Player.Position), Is.GreaterThan(0.4f));
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero);
            yield return WaitFrames(45);
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(plan.Encounter.Waves[0].Enemies.Count));
        }

        [UnityTest]
        public IEnumerator MenuSettingsCrossMode_PauseFocusAndFreshRestarts()
        {
            yield return Click("main-settings");
            yield return Click("back");
            int rules = 0, controls = 0, results = 0;
            Game.RuleShown += plan => rules++;
            Game.ControlGranted += plan => controls++;
            Game.ResultShown += result => results++;
            yield return StartGame();
            yield return FirstDoor();
            Assert.That(rules, Is.EqualTo(2));
            Assert.That(controls, Is.EqualTo(2));
            Assert.That(Bootstrap.MainCamera.orthographic, Is.EqualTo(Game.Room.ViewMode == ViewModeId.TopDown2D));
            yield return WaitFrames(30);
            var enemy = Bootstrap.Enemies.Enemies[0];
            var before = enemy.Position;
            yield return WaitFrames(20);
            Assert.That(Vector3.Distance(before, enemy.Position), Is.GreaterThan(0.1f));
            yield return Tap(Keyboard.tabKey);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            yield return Tap(Keyboard.escapeKey);
            Assert.That(Game.InControl, Is.True);
            Bootstrap.SendMessage("OnApplicationFocus", false);
            Bootstrap.SendMessage("OnApplicationFocus", true);
            yield return WaitFrames(3);
            var frozen = enemy.Position;
            var roomTime = Game.Timing.Rooms[1];
            Assert.That(roomTime.Transition, Is.Positive);
            Assert.That(roomTime.Fight, Is.Positive);
            var paused = roomTime.Pause;
            var fought = roomTime.Fight;
            var elapsed = Game.Run.ElapsedSeconds;
            yield return WaitFrames(30);
            Assert.That(enemy.Position, Is.EqualTo(frozen));
            Assert.That(Game.Run.ElapsedSeconds, Is.EqualTo(elapsed));
            Assert.That(roomTime.Pause, Is.GreaterThan(paused));
            Assert.That(roomTime.Fight, Is.EqualTo(fought));
            Assert.That(roomTime.Choice, Is.Zero);
            yield return Click("pause-resume");
            yield return WaitFrames(10);
            Assert.That(Game.Run.ElapsedSeconds, Is.GreaterThan(elapsed));
            for (var i = 0; i < 2; i++)
            {
                var run = Game.Run;
                var world = Bootstrap.Combat;
                yield return Tap(Keyboard.escapeKey);
                yield return Click("pause-abandon");
                yield return Click("abandon-cancel");
                Assert.That(run.IsEnded, Is.False);
                Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
                yield return Click("pause-abandon");
                yield return Click("abandon-yes");
                Assert.That(run.Result.Outcome, Is.EqualTo(RunOutcome.Abandoned));
                var timing = Game.Timing;
                Assert.That(timing.Rooms.Sum(r => r.Total), Is.EqualTo(timing.WallSeconds).Within(0.00001));
                yield return Click("results-again");
                Assert.That(Game.Timing, Is.Not.SameAs(timing));
                Assert.That(Game.Timing.Rooms.Count, Is.EqualTo(1));
                yield return Control();
                Assert.That(Game.Run.Seed, Is.Not.EqualTo(run.Seed));
                Assert.That(Game.Run.Build, Is.Not.SameAs(run.Build));
                Assert.That(Bootstrap.Combat, Is.Not.SameAs(world));
                Assert.That(Game.Run.Build.Weapons.Count, Is.EqualTo(2));
                Assert.That(Game.Run.RoomsReached, Is.Zero);
                Assert.That(Bootstrap.Transitions.ModesSeenThisRun.Count, Is.EqualTo(1));
            }
            Game.Player.Unit.SetHealth(0f); // S10 单独注入非击杀归零
            yield return WaitFrames(3);
            Assert.That(Game.Run.Result.Outcome, Is.EqualTo(RunOutcome.Death));
            Assert.That(results, Is.EqualTo(3));
            yield return Click("results-menu");
            Assert.That(Game.Run, Is.Null);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
        }

        [UnityTest]
        public IEnumerator PausingWithFlyingShotAndCooldown_FreezesUntilManualResume()
        {
            yield return StartGame();
            yield return FirstDoor();
            var enemy = Bootstrap.Enemies.Enemies[0];
            var weapons = Game.Player.Build.Weapons;
            Assert.That(weapons.TryUseSkill(), Is.True);
            var cooldown = weapons.Held.SkillCooldown;
            var shot = Bootstrap.Projectiles.Launch(
                new ProjectileState(Game.Player.Unit, Bootstrap.Combat.Context.NextAttackId()),
                new ProjectileSpec { Speed = 2f, Range = 30f, Radius = 0.05f, Motion = ProjectileMotion.Straight },
                Game.Player.AimOrigin, Vector3.right);
            foreach (var trigger in new[] { "escape", "tab", "focus", "hit-stop" })
            {
                var start = shot.Position;
                var timer = cooldown.Remaining;
                yield return WaitFrames(6);
                Assert.That(shot.IsFlying && shot.Position != start, Is.True, trigger);
                Assert.That(cooldown.Remaining, Is.GreaterThan(0f).And.LessThan(timer));
                if (trigger == "hit-stop") Bootstrap.TimeControl.RequestHitStop(0.12f);
                if (trigger == "focus")
                {
                    Bootstrap.SendMessage("OnApplicationFocus", false);
                    Bootstrap.SendMessage("OnApplicationFocus", true);
                }
                else yield return Tap(trigger == "tab" ? Keyboard.tabKey : Keyboard.escapeKey);
                yield return WaitFrames(2);
                Assert.That(Bootstrap.TimeControl.IsPaused, Is.True, trigger);
                var frozen = shot.Position;
                var foe = enemy.Position;
                var time = Game.Run.ElapsedSeconds;
                var wave = Game.Waves.WaveIndex;
                timer = cooldown.Remaining;
                yield return WaitFrames(30);
                Assert.That(shot.IsFlying, Is.True);
                Assert.That(shot.Position, Is.EqualTo(frozen));
                Assert.That(enemy.Position, Is.EqualTo(foe));
                Assert.That(Game.Run.ElapsedSeconds, Is.EqualTo(time));
                Assert.That(Game.Waves.WaveIndex, Is.EqualTo(wave));
                Assert.That(cooldown.Remaining, Is.EqualTo(timer));
                if (trigger == "tab") yield return Tap(Keyboard.escapeKey);
                else yield return Click("pause-resume");
                Assert.That(Game.InControl, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator SameModeRefreshesRoom_BoundaryRecoveryDoesNotKill()
        {
            yield return StartGame("3");
            var mode = Game.Room.ViewMode;
            yield return FirstDoor();
            Assert.That(Game.Room.ViewMode, Is.EqualTo(mode));
            var fall = Game.Room.PlayerSpawn + Vector3.down * 100f;
            var safe = Game.Room.NearestValidPosition(fall);
            foreach (var hp in new[] { 100f, 2f })
            {
                Game.Player.Unit.SetHealth(hp);
                Game.Player.Teleport(fall);
                Assert.That(Game.Room.IsOutOfBounds(Game.Player.Position), Is.True);
                yield return WaitFrames(2);
                Assert.That(Vector3.Distance(safe, Game.Player.Position), Is.LessThan(0.3f));
                Assert.That(Game.Player.Health, Is.GreaterThan(0f).And.LessThan(hp));
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator ActualInputs_CancelThenConfirmUnclaimed() => Replay("leave");

        [UnityTest, Timeout(480000)]
        public IEnumerator ActualInputs_SixFightsRestBossVictory() => Replay("full");

        [UnityTest, Timeout(480000)]
        public IEnumerator ActualInputs_DefendWithoutGod() => Replay("defend");

        [UnityTest, Timeout(120000)]
        public IEnumerator ActualInputs_AgainStartsFreshRunAndReturnsToMenu()
        {
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "again", "-shardsPilotDir", "unused" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            RunState first = null;
            int starts = 0, results = 0;
            Game.ControlGranted += plan =>
            {
                starts++;
                if (Game.Run.RoomsReached == 1) return;
                if (first == null) first = Game.Run;
                else
                {
                    Assert.That(Game.Run, Is.Not.SameAs(first));
                    Assert.That(Game.Run.Build.Player, Is.Not.SameAs(first.Build.Player));
                    Assert.That(first.Outcome, Is.EqualTo(RunOutcome.Abandoned));
                }
                Assert.That(Game.Run.RoomsReached, Is.Zero);
            };
            Game.ResultShown += result =>
            {
                Assert.That(result.Outcome, Is.EqualTo(RunOutcome.Abandoned));
                Assert.That(Game.Run.RoomsReached, Is.EqualTo(1));
                results++;
            };
            for (var i = 0; i < 16000 && !pilot.Finished; i++)
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(pilot.Passed, Is.True, pilot.Diagnostic ?? $"starts={starts} results={results} " +
                $"time={Game.Run?.ElapsedSeconds} mode={Bootstrap.Input.Mode} modal={Ui.TopModal?.Root?.name} alive={Bootstrap.Enemies.AliveCount}");
            Assert.That(starts, Is.EqualTo(4));
            Assert.That(results, Is.EqualTo(2));
            Assert.That(Game.Run, Is.Null);
        }

        IEnumerator Replay(string mode)
        {
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", mode, "-shardsPilotDir", "unused",
                "-shardsFixedStep", "-shardsDoors", "0,0,0,0,0", "-shardsReroute", mode == "defend" ? "-windowed" : "-shardsGod" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            int count = 0, clears = 0, reminders = 0, bossDodges = 0;
            if (mode == "defend")
            {
                // 典范样局的单层池已接入多个世界;非 Boss 房用测试无敌护送到 Boss,保证"无神守首领"测的是首领战本身。
                Game.ControlGranted += plan =>
                {
                    if (plan.Function == Function.Boss) Game.Player.Unit.Invincibility.Remove("defend-route-guard");
                    else Game.Player.Unit.Invincibility.Add("defend-route-guard");
                };
                Game.ControlGranted += plan =>
                {
                    if (plan.Function != Function.Boss) return;
                    var bus = Game.Run.Build.Context.Bus;
                    bus.Subscribe<DodgeStartedEvent>(e => { if (e.Unit == Game.Player.Unit) bossDodges++; });
                    bus.Subscribe<AfterHitEvent>(e =>
                    {
                        if (e.Hit.Target == Game.Player.Unit && e.Result.HealthLost > 0)
                            Debug.Log($"Boss fight: hp={e.Hit.Target.Health} dodges={bossDodges} source={e.Hit.Attacker?.Id}");
                    });
                };
            }
            var style = Bootstrap.Rendering.Style;
            bool phaseTwo = false;
            RunResult result = null;
            RoomPlan reported = null;
            RewardOffer offer = null;
            Game.ControlGranted += plan => { count++; reported = plan; };
            Game.ResultShown += snapshot => result = snapshot;
            Button lastReminder = null;
            for (int i = 0; i < 150000 && !pilot.Finished; i++)
            {
                yield return null;
                UiInputPump.Pump();
                var reminder = Ui.TopModal?.Root?.Q<Button>("leave-yes");
                if (reminder != null && reminder != lastReminder)
                {
                    lastReminder = reminder;
                    reminders++;
                    Assert.That(Game.Run.Reward, Is.SameAs(offer));
                    Assert.That(offer.HasUnclaimed, Is.True);
                    Assert.That(Game.Run.RoomsReached, Is.EqualTo(1));
                }
                if (!Game.InControl) continue;
                var run = Game.Run;
                Assert.That(run.CurrentRoom, Is.SameAs(reported));
                Assert.That(Bootstrap.Views.Current.Id, Is.EqualTo(Game.Room.ViewMode));
                Assert.That(Bootstrap.Combat.Content.Worlds.Contains(reported.WorldId), Is.True, reported.WorldId);
                Assert.That(Game.Room.World, Is.EqualTo(reported.WorldId));
                Assert.That(PlanLayouts.Mode(reported.ViewMode), Is.EqualTo(Game.Room.ViewMode));
                Assert.That(Bootstrap.Rendering.Style, Is.SameAs(style));
                if (count == 9 && !phaseTwo)
                    phaseTwo = Bootstrap.Enemies.Enemies.Any(e => e && e.IsBoss && e.PhaseIndex == 1);
                if (count == 8) Assert.That(reported.Function, Is.EqualTo(Function.Rest));
                if (count == 9) Assert.That(reported.Function, Is.EqualTo(Function.Boss));
                if (run.Reward == null || run.Reward == offer) continue;
                clears++;
                offer = run.Reward;
                Assert.That(offer.Category, Is.EqualTo(reported.Reward));
                foreach (var door in run.Doors)
                {
                    Assert.That(Bootstrap.Combat.Content.Worlds.Contains(door.WorldId), Is.True, door.ToString());
                    Assert.That(Bootstrap.Layouts.Resolve(door).World, Is.EqualTo(door.WorldId), door.ToString());
                    Assert.That(PlanLayouts.Mode(door.ViewMode), Is.Not.Null);
                    Assert.That(Bootstrap.Layouts.Resolve(door).ViewMode, Is.EqualTo(PlanLayouts.Mode(door.ViewMode)));
                }
                Assert.That(run.Doors.Select(d => d.Reward).Distinct().Count(), Is.EqualTo(run.Doors.Count));
                Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero);
                // 清房只要求收走敌方的残留投射物；玩家在同一帧射出的子弹可以继续飞。
                var activeProjectiles = Bootstrap.Projectiles.Active;
                Assert.That(activeProjectiles.Where(p => p.Faction != Faction.Player), Is.Empty,
                    string.Join(",", activeProjectiles.Select(p => p.name + ":" + p.Faction)));
                Assert.That(run.Doors.Count, clears == 6 ? Is.EqualTo(1) : Is.InRange(2, 3));
                Assert.That(Game.Room.PropRoot.Find("Rift Sites/Rift 0"), Is.Not.Null);
            }
            Assert.That(pilot.Passed, Is.True, pilot.Diagnostic ?? Game.Run?.CurrentRoom?.ToString());
            if (mode == "leave")
            {
                Assert.That(reminders, Is.EqualTo(2));
                Assert.That(offer.IsSkipped, Is.True);
                Assert.That(clears, Is.EqualTo(1));
                Assert.That(count, Is.EqualTo(3));
                yield break;
            }
            if (mode == "defend") Assert.That(bossDodges, Is.Positive);
            Assert.That(Game.Timing.Rooms.Count, Is.EqualTo(9));
            Assert.That(Game.Timing.Rooms.Count(r => r.Fight > 0), Is.EqualTo(7));
            Assert.That(Game.Timing.Rooms.Any(r => r.Choice > 0), Is.True);
            Assert.That(Game.Timing.Rooms.Sum(r => r.Total), Is.EqualTo(Game.Timing.WallSeconds).Within(0.00001));
            Assert.That(phaseTwo, Is.True, "未经历稻草人二阶段");
            Assert.That(clears, Is.EqualTo(6));
            Assert.That(count, Is.EqualTo(9));
            Assert.That(result.Outcome, Is.EqualTo(RunOutcome.Victory));
            Assert.That(result.RoomsReached, Is.EqualTo(8));
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
        }

        private IEnumerator Click(string name)
        {
            yield return WaitFrames(2);
            var button = (Ui.TopModal?.Root ?? Hud).Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            var center = button.worldBound.center * (Screen.height / Ui.PanelSize.y);
            Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
            yield return null;
            UiInputPump.Pump();
            Press(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            Release(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            yield return null;
        }
    }
}
