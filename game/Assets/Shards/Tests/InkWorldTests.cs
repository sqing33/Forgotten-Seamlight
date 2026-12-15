using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class InkWorldTests : GameplayTestBase
    {
        private Room Build()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            var layout = RoomTestSupport.LoadLayout();
            layout.World = "world.ink";
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 100f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
        }

        [UnityTest]
        public IEnumerator EachTargetUsesPreviousStacks_FullInkRaisesDamageBothWays_ThenResets()
        {
            using (var room = Build())
            {
                var first = CreateEnemyUnit("first", 500f);
                var second = CreateEnemyUnit("second", 500f);
                var attack = Combat.Context.NextAttackId();
                var bus = Combat.Bus;
                var stages = bus.SubscriberCount<DamageStageEvent>();
                var hits = bus.SubscriberCount<AfterHitEvent>();
                using (var ink = new InkWorld(Bootstrap, room))
                {
                    foreach (var target in new[] { first, second })
                    {
                        var result = Combat.Context.Hits.Resolve(new HitRequest
                        {
                            Attacker = Player.Unit, Target = target, BaseDamage = 20f, AttackId = attack,
                        });
                        Assert.That(result.HealthLost, Is.EqualTo(target == first ? 20f : 22f).Within(0.001f));
                    }
                    Assert.That(ink.Stacks, Is.EqualTo(2));
                    Assert.That(Strike(Player.Unit, first, 20f, AttackKind.Ranged).HealthLost, Is.EqualTo(24f).Within(0.001f));
                    Assert.That(Strike(Player.Unit, first, 20f, AttackKind.Skill).HealthLost, Is.EqualTo(26f).Within(0.001f));
                    ink.Tick(1.25f);
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(28f).Within(0.001f));
                    ink.Tick(1.4f);
                    Assert.That(ink.Stacks, Is.EqualTo(4));
                    Assert.That(Strike(first, Player.Unit, 10f).HealthLost, Is.EqualTo(14f).Within(0.001f));
                    ink.Tick(0f);
                    ink.Tick(0.1f);
                    Assert.That(ink.Stacks, Is.EqualTo(3), "受击不续墨");
                    ink.Tick(0.5f);
                    Assert.That(ink.Stacks, Is.EqualTo(2));
                    ink.Tick(1f);
                    Assert.That(ink.Stacks, Is.Zero);
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(20f).Within(0.001f));
                    ink.Dispose();
                    Assert.That(ink.Stacks, Is.Zero);
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(20f).Within(0.001f));
                    Assert.That(ink.Stacks, Is.Zero);
                }
                Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages));
                Assert.That(bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(hits));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OnlyDirectHealthLossRefreshesInk_PauseFreezesDecay_StatsSurviveExit()
        {
            using (var room = Build())
            {
                var target = CreateEnemyUnit(maxHealth: 500f);
                var stats = Player.Unit.Stats;
                stats.Add(StatIds.DamageDealt, ModifierKind.Multiply, 1.5f, this);
                var originalCount = stats.Modifiers.Count;
                using (var ink = new InkWorld(Bootstrap, room))
                {
                    Strike(Player.Unit, target, 20f);
                    ink.Tick(1.25f);
                    var pause = Bootstrap.TimeControl.RequestPause("Ink");
                    try
                    {
                        for (var i = 0; i < 20; i++)
                        {
                            yield return null;
                            ink.Tick(Time.deltaTime);
                        }
                        Assert.That(ink.Stacks, Is.EqualTo(1));
                    }
                    finally { pause.Release(); }
                    Assert.That(Strike(Player.Unit, target, 10f, AttackKind.Status).HealthLost, Is.EqualTo(11f).Within(0.001f));
                    Strike(Player.Unit, target, 10f, AttackKind.Environment);
                    Strike(Player.Unit, target, 0f);
                    target.Invincibility.Add("test");
                    Assert.That(Strike(Player.Unit, target, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
                    target.Invincibility.Remove("test");
                    Assert.That(ink.Stacks, Is.EqualTo(1));
                    ink.Tick(0.25f);
                    Assert.That(ink.Stacks, Is.Zero);
                    Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(30f).Within(0.001f));
                    Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(33f).Within(0.001f));
                }
                Assert.That(stats.Modifiers.Count, Is.EqualTo(originalCount));
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(30f).Within(0.001f));
            }
        }

        [UnityTest]
        public IEnumerator InkDarkensAndCountsStrokes_DisposalRestoresRoomAndReleasesResources()
        {
            using (var room = Build())
            {
                var ground = room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>();
                var original = ground.sharedMaterial;
                var color = original.color;
                var oldSky = RenderSettings.skybox;
                var target = CreateEnemyUnit();
                using (var ink = new InkWorld(Bootstrap, room))
                {
                    var sky = RenderSettings.skybox;
                    var paper = ground.sharedMaterial;
                    Assert.That(paper, Is.Not.SameAs(original));
                    Assert.That(original.color, Is.EqualTo(color));
                    Assert.That(sky, Is.Not.SameAs(oldSky));
                    var root = room.PropRoot.Find("Ink Landscape");
                    Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
                    var peaks = root.Find("Ink Peaks");
                    var mesh = peaks.GetComponent<MeshFilter>().sharedMesh;
                    var wash = peaks.GetComponent<MeshRenderer>().sharedMaterial;
                    var initial = wash.color.grayscale;
                    for (var level = 0; level <= 4; level++)
                    {
                        if (level > 0) Strike(Player.Unit, target, 5f);
                        for (var i = 1; i <= 4; i++)
                            Assert.That(root.Find("Ink Stroke " + i).GetComponent<MeshRenderer>().enabled, Is.EqualTo(i <= level));
                    }
                    Assert.That(wash.color.grayscale, Is.LessThan(initial));
                    ink.Tick(3f);
                    Assert.That(wash.color.grayscale, Is.EqualTo(initial).Within(0.001f));
                    ink.Dispose();
                    Assert.That(root.gameObject.activeSelf, Is.False);
                    Assert.That(ground.sharedMaterial, Is.SameAs(original));
                    Assert.That(RenderSettings.skybox, Is.SameAs(oldSky));
                    yield return null;
                    Assert.That(root == null && mesh == null && paper == null && wash == null && sky == null, Is.True);
                }
            }
        }
    }
}
