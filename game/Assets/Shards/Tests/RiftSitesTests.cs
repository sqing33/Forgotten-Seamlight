using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class RiftSitesTests : SimulatedInputTestBase
    {
        [UnityTest]
        public IEnumerator Start_OnlyExitIsInteractive_UsesCurrentBindingAndClearsFocus()
        {
            using var room = Build("pastoral.ots.start.meadow");
            using var sites = new RiftSites(Bootstrap, room);
            var player = Spawn(room, room.Exits[0].StandPosition);
            var run = RunState.Start(Bootstrap.Combat.Content, 7UL, player.Build);
            sites.SealEntrance();
            sites.SealEntrance();
            Assert.That(Bootstrap.Interactions.Items, Is.Empty);
            var plan = run.Doors.Single();
            var point = sites.AddDoor(0, plan, () =>
            {
                run.EnterDoor(0);
                sites.Dispose();
            });
            yield return WaitFrames(3);

            var target = (RiftSites.Site)Bootstrap.Interactions.Items.Single();
            Assert.That(target.Plan, Is.SameAs(plan));
            Assert.That(target.InteractionPoint, Is.EqualTo(point));
            Assert.That(player.Interactor.Current, Is.SameAs(target));
            var prompt = player.Interactor.CurrentPrompt.Value;
            Assert.That(prompt.PromptKey, Is.EqualTo("interact.rift.enter"));
            Assert.That(prompt.KeyName, Is.EqualTo(GameInput.GetBindingDisplayName(GameInput.Interact)));
            Assert.That(room.PropRoot.GetComponentsInChildren<ReadabilityGroundMark>(), Has.Length.EqualTo(1));
            yield return Tap(Keyboard.fKey);
            Assert.That(run.CurrentRoom, Is.SameAs(plan));
            Assert.That(target.IsAvailable, Is.False);
            Assert.That(Bootstrap.Interactions.Items, Is.Empty);
            Assert.That(player.Interactor.CurrentPrompt, Is.Null);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator Cleared_RewardAndDoorsSurviveCancel_CommitRetiresEveryOldCallback()
        {
            using var room = Build(RoomTestSupport.SampleTemplateId);
            using var sites = new RiftSites(Bootstrap, room);
            var player = Spawn(room, room.RewardSpot);
            var run = RunState.Start(Bootstrap.Combat.Content, 17UL, player.Build);
            run.EnterDoor(0);
            run.CompleteRoom();
            var plans = run.Doors;
            int claims = 0, intents = 0;
            sites.AddReward(() => claims++);
            var reward = Bootstrap.Interactions.Items.Single();
            Assert.That(reward.InteractionPoint, Is.EqualTo(room.RewardSpot));
            Assert.That(reward.PromptKey, Is.EqualTo("interact.reward.claim"));
            for (var i = 0; i < plans.Count; i++)
            {
                int index = i;
                sites.AddDoor(i, plans[i], () =>
                {
                    if (++intents == 1) return; // 第一次取消,不提交。
                    run.EnterDoor(index);
                    sites.Dispose();
                });
            }
            var old = Bootstrap.Interactions.Items.ToArray();
            Assert.That(old, Has.Length.EqualTo(plans.Count + 1));
            yield return WaitFrames(3);
            yield return Tap(Keyboard.fKey);
            Assert.That(claims, Is.EqualTo(1));
            Assert.That(intents, Is.Zero);
            player.Motor.Teleport(room.Exits[1].StandPosition);
            yield return WaitFrames(3);
            yield return Tap(Keyboard.fKey);
            Assert.That(intents, Is.EqualTo(1));
            Assert.That(Bootstrap.Interactions.Items, Is.EqualTo(old));
            Assert.That(run.Doors, Is.SameAs(plans));
            Assert.That(reward.IsAvailable, Is.True);
            sites.RemoveReward();
            sites.RemoveReward();
            Assert.That(Bootstrap.Interactions.Items, Has.Count.EqualTo(plans.Count));
            Assert.That(reward.IsAvailable, Is.False);
            yield return Tap(Keyboard.fKey);
            Assert.That(run.CurrentRoom, Is.SameAs(plans[1]));
            Assert.That(Bootstrap.Interactions.Items, Is.Empty);
            Assert.That(room.PropRoot.Find("Rift Sites") == null, Is.True);
            foreach (var stale in old)
            {
                Assert.That(stale.IsAvailable, Is.False);
                stale.Interact(player.Interactor);
            }
            Assert.That(claims, Is.EqualTo(1));
            Assert.That(intents, Is.EqualTo(2));
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator Rest_SecondPressCannotHealAgain_BossExitRemains()
        {
            using var room = Build("pastoral.ots.rest.well");
            using var sites = new RiftSites(Bootstrap, room);
            var player = Spawn(room, room.RewardSpot);
            var run = RunState.Start(Bootstrap.Combat.Content, 31UL, player.Build);
            for (var i = 0; i < run.Content.Run.FindLayer(1).CombatRooms; i++)
            {
                run.EnterDoor(0);
                run.CompleteRoom();
            }
            run.EnterDoor(0);
            Assert.That(run.CanUseRestPoint, Is.True);
            player.Unit.SetHealth(player.Unit.MaxHealth * 0.25f);
            sites.AddRest(() =>
            {
                run.UseRestPoint();
                sites.RemoveRest();
            });
            var rest = Bootstrap.Interactions.Items.Single();
            Assert.That(rest.PromptKey, Is.EqualTo("interact.rest.heal"));
            sites.AddDoor(0, run.Doors.Single(), () => Assert.Fail("恢复时不应穿过裂隙。"));
            yield return WaitFrames(3);
            yield return Tap(Keyboard.fKey);
            yield return Tap(Keyboard.fKey);
            Assert.That(player.Unit.Health, Is.EqualTo(player.Unit.MaxHealth * 0.75f).Within(0.001f));
            Assert.That(run.CanUseRestPoint, Is.False);
            Assert.That(rest.IsAvailable, Is.False);
            Assert.That(player.Interactor.Current, Is.Null);
            Assert.That(Bootstrap.Interactions.Items.Single().IsAvailable, Is.True);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator TopDown_HardAndNormalRiftsHaveDistinctSilhouettesAndColoursFacingUp()
        {
            using var room = Build("pastoral.td2d.combat.pillars");
            using var sites = new RiftSites(Bootstrap, room);
            var player = Spawn(room, room.PlayerSpawn);
            var run = RunState.Start(Bootstrap.Combat.Content, 11UL, player.Build);
            var context = new DoorContext { Current = run.EnterDoor(0), PlayerPower = 300f };
            var plans = Enumerable.Range(1, 20)
                .Select(seed => RunPlanner.PlanDoors(run.Content, new RunRandom((ulong)seed), player.Build, context))
                .First(batch => batch.Any(plan => plan.Tier == DifficultyTier.Hard));
            sites.AddDoor(0, plans.First(plan => plan.Tier == DifficultyTier.Normal), () => { });
            sites.AddDoor(1, plans.First(plan => plan.Tier == DifficultyTier.Hard), () => { });
            var normal = room.PropRoot.Find("Rift Sites/Rift 0").GetComponent<MeshFilter>();
            var hard = room.PropRoot.Find("Rift Sites/Rift 1").GetComponent<MeshFilter>();
            Assert.That(hard.transform.forward.y, Is.GreaterThan(0.99f));
            Assert.That(hard.sharedMesh.vertexCount, Is.GreaterThan(normal.sharedMesh.vertexCount));
            Assert.That(hard.sharedMesh.colors32.Except(normal.sharedMesh.colors32), Is.Not.Empty);
            var mesh = hard.sharedMesh;
            var material = hard.GetComponent<Renderer>().sharedMaterial;
            sites.Dispose();
            Assert.That(Bootstrap.Interactions.Items, Is.Empty);
            yield return null;
            Assert.That(mesh == null && material == null, Is.True);
            run.Abandon();
        }

        private Room Build(string template) => Bootstrap.RoomTemplates.Find(template).Build(
            new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });

        private PlayerCharacter Spawn(Room room, Vector3 position)
        {
            GameInput.SetMode(InputMode.Gameplay);
            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = Bootstrap.Tuning.Player,
                Input = GameInput,
                Displacement = Bootstrap.Displacement,
                Combat = Bootstrap.Combat,
                Interactions = Bootstrap.Interactions,
                View = Bootstrap.Views,
            }, position, 0f);
            Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(player));
            return player;
        }
    }
}
