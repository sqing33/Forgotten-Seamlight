using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Flow;
using Shards.Game.Projectiles;
using Shards.Game.Rooms;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Rarity = Shards.Core.Data.Rarity;

namespace Shards.Tests
{
    public sealed class JourneyClearTests : SimulatedInputTestBase
    {
        JourneyController Game => Bootstrap.Journey;
        JourneyPilot _pilot;

        // 与 JourneyFlowTests.Replay 共用正式菜单、首门 F、瞄准和开火输入，不开无敌。
        IEnumerator FirstFight()
        {
            Assert.That(Game.Run, Is.Null);
            // 放大后首房 24–32 只 / 4–5 波，自动回放不加无敌会在最后一波前死亡；用回放无敌源保住流程，
            // 与死亡相关的用例在触发致命命中前撤掉它。
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsGod" });
            _pilot = Bootstrap.GetComponent<JourneyPilot>();
            yield return DriveUntil(() => Game.InControl && Game.Run.RoomsReached == 0);
            var run = Game.Run;
            var first = run.Doors.Single();
            yield return DriveUntil(() => Game.InControl && Bootstrap.Enemies.AliveCount > 0);
            Assert.That(Game.Run, Is.SameAs(run));
            Assert.That(run.CurrentRoom, Is.SameAs(first));
            Assert.That(run.RoomsReached, Is.EqualTo(1));
            Assert.That(run.Reward, Is.Null);
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.RoomWaves));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator NaturalDoorRoute_FullWithoutRerouteFlag_UsesDefaultDoorChoice()
        {
            // 不传 -shardsDoors、不传 -shardsReroute：覆盖自然门路与 full 原始不绕行对照臂。
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "3", "-shardsPilot", "full", "-shardsPilotDir", "unused",
                "-shardsFixedStep", "-shardsGod" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null);
            for (int i = 0; i < 120000 && !pilot.Finished && (Game.Run == null || Game.Run.RoomsReached < 2); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(Game.Run, Is.Not.Null, pilot.Diagnostic ?? "未开局");
            Assert.That(Game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2),
                pilot.Diagnostic ?? $"未沿自然门路进入第二个战斗房:rooms={Game.Run.RoomsReached} room={Game.Run.CurrentRoom}");
        }

        IEnumerator DriveUntil(System.Func<bool> ready)
        {
            // 放大后每房 24–32 只、清房目标约 100–120 秒；按真实时间给足预算（不再用与帧率绑定的固定帧数）。
            var deadline = Time.realtimeSinceStartup + 180f;
            while (!_pilot.Finished && !ready() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                UiInputPump.Pump();
            }
            Assert.That(ready(), Is.True, _pilot.Diagnostic ?? $"{Bootstrap.Flow.Current} alive={Bootstrap.Enemies.AliveCount}");
        }

        // 只在末波唯一存活目标已被玩家攻击命中、尚未扣血时布置前提。
        // 由原攻击完成结算，并核对击杀通知确实来自这次命中。
        IEnumerator LastHit(System.Action<CombatUnit> prepare, System.Action<CombatUnit> afterKill = null)
        {
            var run = Game.Run;
            var plan = run.CurrentRoom.Encounter;
            var player = Game.Player.Unit;
            HitRequest last = null;
            UnitKilledEvent death = null;
            var bus = Bootstrap.Combat.Bus;
            bus.Subscribe<BeforeHitEvent>(evt =>
            {
                var hit = evt.Hit;
                if (last != null || hit.Attacker != player || hit.Target.Faction != Faction.Enemy
                    || Game.Waves?.WaveIndex != plan.Waves.Count - 1 || Bootstrap.Enemies.AliveCount != 1
                    || run.Kills != plan.EnemyCount - 1) return;
                last = hit;
                hit.Target.SetHealth(1f);
                prepare?.Invoke(hit.Target);
            }, this);
            bus.Subscribe<UnitKilledEvent>(evt =>
            {
                if (last == null || evt.Unit != last.Target) return;
                death = evt;
                _pilot.enabled = false;
                afterKill?.Invoke(evt.Unit);
            }, this);
            yield return DriveUntil(() => death != null || run.IsEnded || run.Reward != null);
            bus.UnsubscribeSource(this);
            GameInput.Asset.devices = new InputDevice[] { Keyboard, Mouse };
            Assert.That(death, Is.Not.Null);
            Assert.That(death.Killer, Is.SameAs(player));
            Assert.That(death.Result.Hit, Is.SameAs(last));
            Assert.That(death.Result.HealthLost, Is.GreaterThan(0f));
            Assert.That(run.Kills, Is.EqualTo(plan.EnemyCount));
            yield return null; // 等待本帧 LateUpdate 裁决。
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator LastHit_ClearsHazardsAndHealsOnce_OldWeaponCanBeReclaimed()
        {
            yield return FirstFight();
            var run = Game.Run;
            var room = Game.Room;
            var player = Game.Player;
            var kit = run.Content.Relics.Get("relic.sewing_kit");
            var heal = kit.GetValue("heal");
            var weapons = run.Build.Weapons;
            var blade = weapons.Slots[0];
            var replacement = weapons.Create("weapon.rapier", Rarity.Rare);
            WeaponPickup pickup = null;
            EnemyWarning warning = null;
            Projectile shot = null;
            ProjectileEndReason? shotEnd = null;
            var shotClearedInFlight = false;
            Projectile playerShot = null;
            ProjectileEndReason? playerShotEnd = null;
            var playerShotClearedInFlight = false;
            Bootstrap.Projectiles.Despawned += (projectile, reason) =>
            {
                // 回收的对象可能马上被同帧玩家子弹复用，这里只记第一次回收瞬间的状态而不是事后看池对象。
                if (projectile == shot && !shotEnd.HasValue)
                {
                    shotEnd = reason;
                    shotClearedInFlight = !projectile.IsFlying;
                }
                if (projectile == playerShot && !playerShotEnd.HasValue)
                {
                    playerShotEnd = reason;
                    playerShotClearedInFlight = !projectile.IsFlying;
                }
            };
            int clears = 0, heals = 0, rewards = 0;
            UnitHealedEvent recovery = null;
            Bootstrap.Combat.Bus.Subscribe<RoomClearedEvent>(_ => clears++);
            Bootstrap.Combat.Bus.Subscribe<UnitHealedEvent>(evt => { heals++; recovery = evt; });
            Bootstrap.Flow.StateChanged += (_, state) => { if (state == FlowStateId.RoomReward) rewards++; };
            run.Build.AcquireRelic(kit);
            Assert.That(run.Build.Relics.Items.Single().Def, Is.SameAs(kit));
            float wounded = player.MaxHealth - 3f * heal;
            yield return LastHit(enemy =>
            {
                player.Unit.SetHealth(wounded);
                weapons.Replace(blade, replacement);
                pickup = Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single();
                var toward = (player.Center - Bootstrap.Enemies.Enemies.Single(e => e && e.Unit == enemy).Center).normalized;
                shot = Bootstrap.Projectiles.Launch(
                    new ProjectileState(enemy, Bootstrap.Combat.Context.NextAttackId()) { BaseDamage = 12f },
                    new ProjectileSpec { Speed = 2f, Range = 6f, Radius = 0.05f, Motion = ProjectileMotion.Straight },
                    player.Center - toward * 2f, toward);
                warning = Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
                {
                    Position = player.Position, Shape = EnemyWarningShape.Circle, Radius = 2f, Duration = 2f,
                });
                Assert.That(shot.IsFlying && shot.Faction == Faction.Enemy, Is.True);
                // 同时留一发玩家在场子弹：清房必须把玩家与敌方的在场投射物一并回收（原场景）。
                playerShot = Bootstrap.Projectiles.Launch(
                    new ProjectileState(player.Unit, Bootstrap.Combat.Context.NextAttackId()) { BaseDamage = 1f },
                    new ProjectileSpec { Speed = 1f, Range = 3f, Radius = 0.05f, Motion = ProjectileMotion.Straight },
                    player.Center - toward * 2f, -toward);
                Assert.That(playerShot != null && playerShot.IsFlying && playerShot.Faction == Faction.Player, Is.True);
                Assert.That(Bootstrap.Enemies.Warnings.Active, Does.Contain(warning));
                Assert.That(pickup.IsAvailable, Is.True);
                Assert.That(pickup.Weapon, Is.SameAs(blade));
                Assert.That(player.Health, Is.EqualTo(wounded).And.GreaterThan(0f));
            });

            var offer = run.Reward;
            Assert.That(offer, Is.Not.Null);
            Assert.That(shotEnd, Is.EqualTo(ProjectileEndReason.Cleared));
            Assert.That(shotClearedInFlight, Is.True);
            Assert.That(playerShotEnd, Is.EqualTo(ProjectileEndReason.Cleared), "清房应回收玩家的在场子弹。");
            Assert.That(playerShotClearedInFlight, Is.True, "回收瞬间玩家子弹应停止飞行。");
            Assert.That(warning.IsFinished, Is.True);
            // 清房收回敌方残留投射物；玩家同一帧射出的子弹按设计可以继续飞。
            Assert.That(Bootstrap.Projectiles.Active.Where(p => p.Faction != Faction.Player), Is.Empty);
            Assert.That(Bootstrap.Enemies.Warnings.Active, Is.Empty);
            Assert.That(Bootstrap.Enemies.PendingEffects, Is.Zero);
            Assert.That(Bootstrap.Ui.Root.Q<Label>("journey-banner").text, Is.EqualTo(Bootstrap.Localizer.Get("journey.field.clear")));
            Assert.That(Bootstrap.Audio.GetComponentsInChildren<AudioSource>().Count(s => s.clip && s.clip.name == "confirmation_002"), Is.EqualTo(1));
            Assert.That(player.Health, Is.EqualTo(wounded + heal));
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero);
            Bootstrap.Enemies.Clear(); // 已清房后重复回收，仅触发调度器的空场通知。
            yield return WaitGameSeconds(2.2f);
            Assert.That(Bootstrap.Projectiles.Active, Is.Empty);
            Assert.That(Bootstrap.Enemies.Warnings.Active, Is.Empty);
            Assert.That(clears, Is.EqualTo(1));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(recovery.Source, Is.SameAs(kit));
            Assert.That(recovery.Unit, Is.SameAs(player.Unit));
            Assert.That(recovery.Amount, Is.EqualTo(heal));
            Assert.That(player.Health, Is.EqualTo(wounded + heal));
            Assert.That(rewards, Is.EqualTo(1));
            Assert.That(run.RoomsCleared, Is.EqualTo(1));
            Assert.That(Game.Room, Is.SameAs(room));
            Assert.That(room.IsDisposed, Is.False);
            Assert.That(run.Reward, Is.SameAs(offer));
            Assert.That(offer.HasUnclaimed, Is.True);
            Assert.That(run.Doors.Count, Is.InRange(2, 3));
            var sites = Bootstrap.Interactions.Items.OfType<RiftSites.Site>().Where(s => s.IsAvailable).ToArray();
            Assert.That(sites.Count(s => s.PromptKey == "interact.reward.claim"), Is.EqualTo(1));
            Assert.That(sites.Where(s => s.Plan != null).Select(s => s.Plan), Is.EquivalentTo(run.Doors));
            Assert.That(weapons.DroppedInRoom.Single(), Is.SameAs(blade));
            Assert.That(Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single(), Is.SameAs(pickup));
            Assert.That(player.Interactor.Current, Is.SameAs(pickup));
            Assert.That(pickup.Comparison.Candidate.Weapon, Is.SameAs(blade));
            yield return Tap(Keyboard.fKey);
            LootPanelTests.Click(Bootstrap.Ui, "loot-replace-0");
            yield return WaitFrames(3);
            Assert.That(weapons.Slots[0], Is.SameAs(blade));
            Assert.That(weapons.DroppedInRoom.Single(), Is.SameAs(replacement));
            Assert.That(offer.HasUnclaimed, Is.True);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator LastEnemyAndPlayerDieSameFrame_DeathWinsWithoutClearOrReward()
        {
            yield return FirstFight();
            var run = Game.Run;
            var player = Game.Player;
            int clears = 0, results = 0, enemyFrame = -1, playerFrame = -1;
            RunResult shown = null;
            Bootstrap.Combat.Bus.Subscribe<RoomClearedEvent>(_ => clears++);
            Bootstrap.Combat.PlayerDied += _ => playerFrame = Time.frameCount;
            Game.ResultShown += result => { results++; shown = result; };
            yield return LastHit(null, enemy =>
            {
                // 模拟末敌已出手的致命命中落在同一帧，仍走正式伤害和死亡订阅。
                enemyFrame = Time.frameCount;
                player.Unit.Invincibility.Remove("shardsPilot");
                player.Unit.Invincibility.Remove(InvincibilitySources.HurtProtection);
                Bootstrap.Combat.ResolveHit(new HitRequest
                {
                    Attacker = enemy, Target = player.Unit, Kind = AttackKind.Ranged, BaseDamage = 2f * player.MaxHealth,
                    AttackId = Bootstrap.Combat.Context.NextAttackId(), CanCrit = false, Parryable = false,
                }, player.Center, Vector3.forward);
            });
            yield return WaitFrames(3);
            Assert.That(playerFrame, Is.EqualTo(enemyFrame).And.GreaterThanOrEqualTo(0));
            Assert.That(results, Is.EqualTo(1));
            Assert.That(shown, Is.SameAs(run.Result));
            Assert.That(shown.Outcome, Is.EqualTo(RunOutcome.Death));
            Assert.That(shown.Kills, Is.EqualTo(run.Kills));
            Assert.That(shown.RoomsCleared, Is.Zero);
            Assert.That(clears, Is.Zero);
            Assert.That(run.Reward, Is.Null);
            Assert.That(run.Doors, Is.Empty);
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.Results));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator DeathDuringReward_LatePickCannotChangeResult()
        {
            yield return FirstFight();
            var run = Game.Run;
            var ui = Bootstrap.Ui;
            yield return DriveUntil(() => ui.TopModal?.Root.Q<Button>("loot-pick-0") != null);
            _pilot.enabled = false;
            var panel = ui.TopModal;
            var pick = panel.Root.Q<Button>("loot-pick-0");
            var offer = run.Reward;
            Assert.That(offer.HasUnclaimed, Is.True);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            int results = 0, delivered = 0;
            Game.ResultShown += _ => results++;
            pick.clicked += () => delivered++;
            Game.Player.Unit.Invincibility.Remove("shardsPilot");
            Game.Player.Unit.SetHealth(0f); // 模态暂停期间的非击杀归零。
            yield return WaitFrames(3);
            var snapshot = run.Result;
            Assert.That(snapshot.Outcome, Is.EqualTo(RunOutcome.Death));
            Assert.That(panel.IsOpen, Is.False);
            // 离树按钮收不到 Toolkit 事件。仅临时挂回原树，不重开弹窗，验证旧委托实际执行。
            ui.Root.Add(panel.Root);
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = pick;
                pick.SendEvent(submit);
            }
            panel.Root.RemoveFromHierarchy();
            yield return WaitFrames(3);
            Assert.That(delivered, Is.EqualTo(1));
            Assert.That(offer.IsSkipped, Is.True);
            Assert.That(offer.PicksTaken, Is.Zero);
            Assert.That(offer.Pending, Is.Null);
            Assert.That(offer.Candidates.Any(c => c.IsTaken), Is.False);
            Assert.That(run.Result, Is.SameAs(snapshot));
            Assert.That(results, Is.EqualTo(1));
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.Results));
        }
    }
}
