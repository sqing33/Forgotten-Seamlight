using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Game.Enemies.Warnings;
using Shards.Game.UI;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    public sealed class FieldHudTests : GameplayTestBase
    {
        private RunState _run;
        private FieldHud _hud;
        private VisualElement Root => Bootstrap.Ui.Root;

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            // 种子 73 的起始类别是田园(敦煌登记后 71 会选中敦煌起始房);本用例核对田园 HUD。
            _run = RunState.Start(Combat.Content, 73UL, Player.Build);
            _hud = new FieldHud(Bootstrap);
            Refresh();
            yield return null;
        }

        [TearDown]
        public void CloseHud() => _hud?.Dispose();

        private void Refresh(float warning = 0f) => _hud.Refresh(_run, Vector3.right, Vector3.back, warning);
        private bool Visible(string name) => Root.Q(name).style.display.value == DisplayStyle.Flex;

        [UnityTest]
        public IEnumerator HealthAndCooldownFollowBuild_OnlyTheHeldGunShowsMagazine()
        {
            var build = Player.Build;
            var weapons = build.Weapons;
            Assert.That(Root.Q("hud-weapon-0").ClassListContains("fh-held"), Is.True);
            Assert.That(Root.Q("hud-weapon-1").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Visible("hud-magazine"), Is.False);
            Player.Unit.SetHealth(Player.MaxHealth * 0.5f);
            Assert.That(build.AcquireSkill(Combat.Content.Skills.Get("skill.shockwave")).Succeeded, Is.True);
            Assert.That(build.Skills.TryUse(0), Is.True);
            Assert.That(weapons.TryUseSkill(), Is.True);
            Refresh();
            Assert.That(Root.Q("hud-health-fill").style.width.value.value, Is.EqualTo(50f).Within(0.1f));
            for (var i = 0; i < 2; i++)
                Assert.That(Root.Q("hud-skill-" + i).ClassListContains("fh-ready"), Is.False);

            var seconds = Mathf.Max(weapons.Held.SkillCooldown.Remaining, build.Skills.CooldownOf(0).Remaining);
            yield return WaitGameSeconds(seconds + 0.1f);
            Refresh();
            for (var i = 0; i < 2; i++)
            {
                var slot = Root.Q("hud-skill-" + i);
                Assert.That(slot.ClassListContains("fh-ready"), Is.True);
                Assert.That(slot.Q<Label>(className: "fh-skill-value").text, Is.EqualTo(Bootstrap.Localizer.Get("hud.ready")));
            }
            Assert.That(weapons.SwitchTo(1), Is.True);
            yield return WaitGameSeconds(weapons.SwapDuration + 0.1f);
            Assert.That(weapons.Held.Gun.Magazine.TryFire(), Is.True);
            Refresh();
            Assert.That(Visible("hud-magazine"), Is.True);
            var caption = Root.Q<Label>("hud-magazine-caption");
            Assert.That(caption.text, Does.Contain("16 / 17").And.Contain("备弹无限").And.Contain("T"));
            GameInput.Reload.ApplyBindingOverride("<Keyboard>/y");
            Refresh();
            Assert.That(caption.text, Does.Contain("Y"));
            Assert.That(weapons.TryReload(), Is.True);
            Refresh();
            Assert.That(caption.text, Does.Contain("换弹中").And.Contain("2.0"));
            yield return WaitGameSeconds(2.1f);
            Refresh();
            Assert.That(caption.text, Does.Contain("17 / 17").And.Not.Contain("换弹中"));
            Assert.That(Root.Q("hud-weapon-1").ClassListContains("fh-held"), Is.True);
            Assert.That(weapons.SwitchTo(0), Is.True);
            yield return WaitGameSeconds(weapons.SwapDuration + 0.1f);
            Refresh();
            Assert.That(Visible("hud-magazine"), Is.False);
        }

        [UnityTest]
        public IEnumerator AimFollowsCameraAndPointer_WindForecastDoesNotMoveVitalsOrSkills()
        {
            var hp = Root.Q("hud-vitals").worldBound.position;
            var skills = Root.Q("hud-skills").worldBound.position;
            Assert.That(Visible("hud-crosshair"), Is.True);
            Assert.That(Visible("hud-forecast"), Is.False);
            Views.Enter(ViewModeId.FirstPerson, ArenaContext());
            Views.SetLook(0f, 0f);
            Refresh(2f);
            Assert.That(Visible("hud-crosshair"), Is.True);
            Assert.That(Visible("hud-forecast"), Is.True);
            Assert.That(Root.Q("hud-direction").style.rotate.value.angle.value, Is.EqualTo(90f).Within(1f));
            Assert.That(Mathf.Abs(Root.Q("hud-next-direction").style.rotate.value.angle.value), Is.EqualTo(180f).Within(1f));
            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            Set(Mouse.position, new Vector2(Screen.width * 0.25f, Screen.height * 0.75f));
            yield return null;
            Refresh();
            yield return null;
            Assert.That(Visible("hud-crosshair"), Is.False);
            Assert.That(Visible("hud-cursor"), Is.True);
            Assert.That(Visible("hud-forecast"), Is.False);
            var cursor = Root.Q("hud-cursor").style.translate.value;
            Assert.That(cursor.x.value, Is.EqualTo(Bootstrap.Ui.PanelSize.x * 0.25f).Within(1f));
            Assert.That(cursor.y.value, Is.EqualTo(Bootstrap.Ui.PanelSize.y * 0.25f).Within(1f));
            Assert.That(Root.Q<Label>("hud-view").text, Is.EqualTo(Bootstrap.Localizer.Get(ViewModes.NameKey(ViewMode.TopDown2D))));
            Assert.That(Root.Q<Label>("hud-world").text, Is.EqualTo(Bootstrap.Localizer.Get("world.pastoral.name")));
            Assert.That(Root.Q("hud-vitals").worldBound.position, Is.EqualTo(hp));
            Assert.That(Root.Q("hud-skills").worldBound.position, Is.EqualTo(skills));
        }

        [UnityTest]
        public IEnumerator HitsAndStacksUseCoreEvents_SettingsAndDeathClearTheirViews()
        {
            Bootstrap.Settings.DamageNumbersEnabled = true;
            var enemy = Bootstrap.Enemies.Spawn("enemy.chaser", Player.Position + Vector3.forward * 5f);
            Refresh();
            var anchor = "hud-enemy-" + enemy.Unit.Id;
            Assert.That(Visible(anchor), Is.False);
            DisablePlayerCrits();
            Strike(Player.Unit, enemy.Unit, 1f);
            Combat.Context.Hits.Resolve(new HitRequest { Attacker = Player.Unit, Target = enemy.Unit, BaseDamage = 1f, HitWeakPoint = true });
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            Strike(Player.Unit, enemy.Unit, 1f);
            enemy.Unit.Statuses.Apply(StatusIds.Burn, 1, Player.Unit);
            enemy.Unit.Statuses.Apply(StatusIds.Freeze, 2, Player.Unit);
            enemy.Unit.Statuses.Apply("status.shock", 3, Player.Unit);
            enemy.Unit.Statuses.Apply("status.poison", 2, Player.Unit);
            enemy.Unit.Statuses.Tick(0.51f);
            Player.Unit.Statuses.Apply(StatusIds.OffBalance, 1, enemy.Unit);
            Refresh();
            Assert.That(Visible(anchor), Is.True);
            Assert.That(Root.Q(anchor).Q(StatusIds.Freeze).Q<Label>().text, Does.Contain("2"));
            Assert.That(Root.Q(anchor).Q("status.shock"), Is.Not.Null);
            Assert.That(Root.Q(anchor).Q("status.shock").Q<Label>().text, Does.Contain("3"));
            Assert.That(Root.Q(anchor).Q("status.poison"), Is.Not.Null);
            Assert.That(Root.Q(anchor).Q("status.poison").Q<Label>().text, Does.Contain("2"));
            Assert.That(Root.Q("hud-player-status").Q(StatusIds.OffBalance), Is.Not.Null);
            Assert.That(Root.Query<Label>(className: "fh-number").ToList(), Has.Count.EqualTo(4));
            foreach (var style in new[] { "fh-crit", "fh-weak", "fh-status-hit" })
                Assert.That(Root.Query<Label>(className: style).ToList(), Has.Count.EqualTo(1));
            Bootstrap.Settings.DamageNumbersEnabled = false;
            Strike(Player.Unit, enemy.Unit, 1f);
            Refresh();
            Assert.That(Root.Q("hud-damage"), Is.Null);
            Assert.That(Visible(anchor), Is.True);
            Strike(Player.Unit, enemy.Unit, 9999f);
            Refresh();
            Assert.That(Root.Q(anchor), Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EliteIsMarkedBeforeDamage_BossHasFixedPhaseDivider_AlertTracksCancellation()
        {
            var plan = HardDoor(needAffix: "affix.shield");
            var elite = plan.Encounter.Waves.SelectMany(w => w.Enemies).First(e => e.Affixes.Contains("affix.shield"));
            var actor = Bootstrap.Enemies.Spawn(elite, Player.Position + Vector3.forward * 6f);
            var boss = Bootstrap.Enemies.Spawn("enemy.boss.scarecrow", Player.Position - Vector3.forward * 5f);
            var warning = Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line, Delivery = EnemyWarningDelivery.Ranged, Source = boss.Actor,
                Duration = 1f, Direction = Vector3.forward, Position = boss.Position, Length = 5f, Width = 0.5f, Parryable = true,
            });
            Refresh();
            Assert.That(Visible("hud-enemy-" + actor.Unit.Id), Is.True);
            Assert.That(Root.Q("affix.shield"), Is.Not.Null);
            Assert.That(Visible("hud-boss"), Is.True);
            Assert.That(Root.Q(className: "fh-phase").style.left.value.value, Is.EqualTo(50f));
            Assert.That(Visible("hud-offscreen"), Is.True);
            warning.Cancel();
            Refresh();
            Assert.That(Root.Q("hud-offscreen"), Is.Null);
            Bootstrap.Enemies.Clear();
            Refresh();
            Assert.That(Visible("hud-boss"), Is.False);
            Assert.That(Root.Q("affix.shield"), Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ThreeDoorPlansAreReadableAtRange_ApproachShowsDetailsAndCurrentBinding()
        {
            var hard = HardDoor();
            var plans = _choice;
            var point = Player.Position + Vector3.forward * 1.5f + Vector3.up;
            foreach (var plan in plans)
                _hud.TrackDoor(plan == hard ? point : Player.Position + Vector3.right * (plan.DoorIndex + 1) * 6f, plan);
            Player.Teleport(Player.Position - Vector3.forward * 4f);
            Refresh();
            Assert.That(Root.Query(className: "fh-door").ToList(), Has.Count.EqualTo(3));
            foreach (var plan in plans)
            {
                var door = Root.Q("hud-door-" + plan.DoorIndex);
                Assert.That(Visible(door.name), Is.True);
                Assert.That(door.Q(className: "fh-door-detail").style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(door.Q<Label>(className: "fh-door-title").text, Does.Contain(Bootstrap.Localizer.Get(RewardCategories.NameKey(plan.Reward))));
            }
            var plate = Root.Q(className: "fh-hard");
            Assert.That(plate.Q<Label>(className: "fh-bonus").text, Is.EqualTo(Bootstrap.Localizer.Get(HardRewardBonuses.NameKey(hard.Bonus))));
            var site = new Site(point);
            Bootstrap.Interactions.Register(site);
            Player.Teleport(point - Vector3.up - Vector3.forward * 1.5f);
            yield return null;
            GameInput.Interact.ApplyBindingOverride("<Keyboard>/g");
            Refresh();
            var detail = plate.Q<Label>(className: "fh-door-detail");
            Assert.That(detail.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(detail.text, Does.Contain(Bootstrap.Localizer.Get(ViewModes.NameKey(hard.ViewMode))));
            Assert.That(detail.text, Does.Contain(Bootstrap.Localizer.Get(DifficultyTiers.NameKey(hard.Tier))));
            Assert.That(Visible("hud-prompt"), Is.True);
            Assert.That(Root.Q("hud-prompt").Q<Label>(className: "fh-key").text, Is.EqualTo(GameInput.GetBindingDisplayName(GameInput.Interact)));
            Bootstrap.Interactions.Unregister(site);
            _hud.ClearDoors();
            Assert.That(Root.Q(className: "fh-door"), Is.Null);
            Assert.That(Visible("hud-prompt"), Is.False);
            _hud.Dispose();
            Assert.That(Root.Q("field-world"), Is.Null);
            Assert.That(Root.Q("field-hud"), Is.Null);
        }

        private System.Collections.Generic.List<RoomPlan> _choice;

        private RoomPlan HardDoor(string needAffix = null)
        {
            var context = new DoorContext { Current = _run.Doors[0], PlayerPower = 250f };
            for (ulong seed = 1; seed <= 128; seed++)
            {
                _choice = RunPlanner.PlanDoors(Combat.Content, new RunRandom(seed), Player.Build, context);
                var hard = _choice.FirstOrDefault(p => p.Tier == DifficultyTier.Hard);
                if (_choice.Count == 3 && hard != null && (needAffix == null ||
                    hard.Encounter.Waves.SelectMany(w => w.Enemies).Any(e => e.Affixes.Contains(needAffix)))) return hard;
            }
            Assert.Fail("未找到符合前提的正式高难门计划。");
            return null;
        }

        private sealed class Site : Shards.Game.Interaction.IInteractable
        {
            public Site(Vector3 point) => InteractionPoint = point;
            public Vector3 InteractionPoint { get; }
            public string PromptKey => "interact.rift.enter";
            public bool IsAvailable => true;
            public void SetFocused(bool focused) { }
            public void Interact(Shards.Game.Interaction.Interactor interactor) { }
        }
    }
}
