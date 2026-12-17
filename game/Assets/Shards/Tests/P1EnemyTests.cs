using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Stats;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Projectiles;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class P1EnemyTests : EnemyTestBase
    {
        private EncounterEnemy Elite(string affix)
        {
            var data = Combat.Content;
            var plan = EncounterBuilder.Build(data.Difficulty, RoomFunction.Elite, 45f, new Rng(123UL),
                new[] { data.Enemies.Get("enemy.chaser") }, new[] { data.Affixes.Get(affix) });
            return plan.Waves.SelectMany(wave => wave.Enemies).First(entry => entry.IsElite);
        }

        [UnityTest]
        public IEnumerator Charger_BackHitIsStronger_AndSidestepEvadesCommittedChargeOnPlane()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D, Vector3.zero);
            DisablePlayerCrits();
            var charger = Enemies.Spawn("enemy.charger", Vector3.left * 7f + Vector3.up * 3f);
            var front = Strike(Player.Unit, charger.Unit, 10f);
            var back = Combat.ResolveHit(new HitRequest
            {
                Attacker = Player.Unit, Target = charger.Unit, Kind = AttackKind.Melee, BaseDamage = 10f,
                AttackId = Combat.Context.NextAttackId(), CanCrit = false,
            }, charger.Center, charger.Actor.Facing);
            Assert.That(front.IsWeakPoint, Is.False);
            Assert.That(back.NumberKind, Is.EqualTo(DamageNumberKind.WeakPoint));
            Assert.That(back.HealthLost, Is.EqualTo(front.HealthLost * 1.75f).Within(0.001f));
            yield return WaitGameSeconds(1.1f);
            Assert.That(charger.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(charger.CurrentWarning.Shape, Is.EqualTo(EnemyWarningShape.Box));
            Assert.That(Vector3.Dot(charger.CurrentWarning.Direction, Vector3.right), Is.GreaterThan(0.999f));
            var start = charger.Position;
            var health = Player.Unit.Health;
            Player.Teleport(Vector3.forward * 3f);
            for (var i = 0; i < 90; i++)
            {
                yield return null;
                Assert.That(charger.Position.y, Is.EqualTo(Arena.FloorHeight).Within(0.001f));
                Assert.That(charger.Position.z, Is.EqualTo(start.z).Within(0.001f));
            }
            Assert.That(charger.Position.x - start.x, Is.EqualTo(9f).Within(0.02f));
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
        }

        [UnityTest]
        public IEnumerator Charger_PassingThroughPlayer_HitsOnlyOnce()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            var charger = Enemies.Spawn("enemy.charger", Vector3.left * 7f);
            var hits = 0;
            Combat.HitResolved += hit => { if (hit.Attacker == charger.Actor && hit.Target == Combat.Player) hits++; };
            yield return WaitGameSeconds(2.6f);
            Assert.That(hits, Is.EqualTo(1));
            Assert.That(Player.Unit.Health, Is.LessThan(Player.Unit.MaxHealth));
        }

        [UnityTest]
        public IEnumerator Fluff_PlanKeepsThePackAndLowHealth()
        {
            var data = Combat.Content;
            // 用磁盘上的核心默认难度参数验证「絮团只成小群」；运行中内容库已被面积 ×25 口径调成 24–32 只/房。
            var raw = JObject.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", DifficultyConfig.FileName)));
            var coreDifficulty = raw.ToObject<DifficultyConfig>(ContentJson.CreateSerializer());
            var plan = EncounterBuilder.Build(coreDifficulty, RoomFunction.Combat, 9f, new Rng(321UL),
                new[] { data.Enemies.Get("enemy.fluff") }, null);
            var pack = plan.Waves.Single().Enemies;
            Assert.That(pack.Count, Is.InRange(3, 5));
            Assert.That(pack[0].PackId, Is.GreaterThanOrEqualTo(0));
            for (var i = 0; i < pack.Count; i++)
            {
                var fluff = Enemies.Spawn(pack[i], Vector3.right * (i * 1.5f));
                Assert.That(fluff.PackId, Is.EqualTo(pack[0].PackId));
                Assert.That(fluff.Unit.MaxHealth, Is.EqualTo(12f * pack[i].HealthMultiplier).Within(0.001f));
                Assert.That(fluff.Def.Movement.WindFactor, Is.GreaterThan(data.Enemies.Get("enemy.chaser").Movement.WindFactor));
            }
            yield return null;
            Assert.That(Enemies.AliveCount, Is.EqualTo(pack.Count));
        }

        [UnityTest]
        public IEnumerator ShieldElite_AnnouncesStatsOnSpawn_AndAbsorbsBeforeHealthThenRenews()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            MakePlayerInvincible();
            var plan = Elite("affix.shield");
            var announced = 0f;
            Enemies.Spawned += actor => actor.HealthChanged += (_, health) => announced = health;
            var elite = Enemies.Spawn(plan, Vector3.forward * 6f);
            Assert.That(announced, Is.EqualTo(1f));
            Assert.That(elite.HealthBarVisible && elite.IsElite, Is.True);
            Assert.That(elite.Affixes, Is.EquivalentTo(new[] { "affix.shield" }));
            var max = elite.Unit.MaxHealth;
            Assert.That(max, Is.EqualTo(plan.Resolve(Combat.Content).MaxHealth));
            Assert.That(max, Is.GreaterThan(elite.Def.Health));
            Assert.That(elite.Unit.Poise.Toughness, Is.GreaterThan(elite.Def.Poise.Toughness));
            Assert.That(elite.Unit.Stats.GetBase(StatIds.DamageDealt), Is.EqualTo(plan.DamageMultiplier));
            Assert.That(elite.Shield, Is.Zero);
            yield return WaitGameSeconds(2.1f);
            Assert.That(elite.Shield, Is.EqualTo(max * 0.25f).Within(0.001f));
            Assert.That(Strike(Player.Unit, elite.Unit, 5f).HealthLost, Is.Zero);
            Assert.That(Strike(Player.Unit, elite.Unit, elite.Shield).HealthLost, Is.Zero);
            Assert.That(elite.Shield, Is.Zero);
            Assert.That(elite.Unit.Health, Is.EqualTo(max));
            Assert.That(Strike(Player.Unit, elite.Unit, 5f).HealthLost, Is.EqualTo(5f).Within(0.001f));
            yield return WaitGameSeconds(8.1f);
            Assert.That(elite.Shield, Is.EqualTo(max * 0.25f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SplitElite_ReservesTwoChildrenBeforeDefeat_WithoutRecursiveAffixes()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            var parent = Enemies.Spawn(Elite("affix.split"), Vector3.forward * 5f);
            var stats = parent.Stats;
            var pendingAtDeath = -1;
            Enemies.Defeated += _ => pendingAtDeath = Enemies.PendingEffects;
            Strike(Player.Unit, parent.Unit, stats.MaxHealth * 2f);
            Assert.That(pendingAtDeath, Is.EqualTo(2));
            Assert.That(Enemies.AliveCount, Is.Zero);
            Assert.That(Enemies.transform.Find("Reinforcement"), Is.Not.Null);
            yield return WaitGameSeconds(Enemies.Config.ReinforcementWarning + 0.1f);
            Assert.That(Enemies.PendingEffects, Is.Zero);
            Assert.That(Enemies.AliveCount, Is.EqualTo(2));
            foreach (var child in Enemies.Enemies.Where(e => e && !e.IsDead))
            {
                Assert.That(child.IsElite, Is.False);
                Assert.That(child.Affixes, Is.Empty);
                Assert.That(child.Unit.MaxHealth, Is.EqualTo(stats.MaxHealth * 0.3f).Within(0.001f));
                Assert.That(child.transform.localScale.x, Is.EqualTo(stats.SizeScale * 0.65f).Within(0.001f));
                Strike(Player.Unit, child.Unit, child.Unit.MaxHealth * 2f);
            }
            Assert.That(Enemies.AliveCount, Is.Zero);
            Assert.That(Enemies.PendingEffects, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ExplosiveElite_SurvivesCorpseCleanup_AndClearCancelsDelayedDamage()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            var health = Player.Unit.Health;
            var plan = Elite("affix.explosive");
            var elite = Enemies.Spawn(plan, Vector3.forward * 2f);
            var pendingAtDeath = -1;
            Enemies.Defeated += _ => pendingAtDeath = Enemies.PendingEffects;
            Strike(Player.Unit, elite.Unit, elite.Unit.MaxHealth * 2f);
            Assert.That(pendingAtDeath, Is.EqualTo(1));
            var warning = Warnings.Active.Single();
            Assert.That(warning.Shape, Is.EqualTo(EnemyWarningShape.Circle));
            Assert.That(Planar(warning.Position), Is.EqualTo(elite.Position));
            Assert.That(warning.Parryable, Is.False);
            yield return WaitGameSeconds(warning.Duration - 0.15f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
            Assert.That(Enemies.PendingEffects, Is.EqualTo(1));
            yield return WaitGameSeconds(0.25f);
            Assert.That(elite == null, Is.True);
            Assert.That(Enemies.GetComponentInChildren<AreaEffectVisual>(), Is.Not.Null);
            Assert.That(Player.Unit.Health, Is.LessThan(health));
            Assert.That(Enemies.PendingEffects, Is.Zero);
            Assert.That(Enemies.Tokens.ActiveCount, Is.Zero);
            health = Player.Unit.Health;
            var cancelled = Enemies.Spawn(plan, Player.Position + Vector3.forward * 2f);
            Strike(Player.Unit, cancelled.Unit, cancelled.Unit.MaxHealth * 2f);
            Assert.That(Enemies.PendingEffects, Is.EqualTo(1));
            Enemies.Clear();
            Assert.That(Warnings.Active, Is.Empty);
            Assert.That(Enemies.PendingEffects, Is.Zero);
            yield return WaitGameSeconds(1.1f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
        }

        [UnityTest]
        public IEnumerator TopDown_WeakPointAndEliteCrestChangeActualRenderedPixels()
        {
            RenderProbe.RequireGraphics();
            yield return SpawnPlayerInView(ViewModeId.TopDown2D, Vector3.zero);
            Combat.RemoveTickable(Enemies);
            var charger = Enemies.Spawn("enemy.charger", new Vector3(-4f, 0f, 2f));
            var normal = Enemies.Spawn("enemy.chaser", Vector3.forward * 2f);
            var elite = Enemies.Spawn(Elite("affix.shield"), new Vector3(4f, 0f, 2f));
            Assert.That(elite.transform.localScale.x, Is.GreaterThan(normal.transform.localScale.x));
            Assert.That(normal.transform.Find("Elite crest"), Is.Null);
            var weak = charger.transform.Find("Back weak point").GetComponent<Renderer>();
            var crests = elite.GetComponentsInChildren<Renderer>().Where(r => r.name == "Elite crest").ToArray();
            Assert.That(crests.Length, Is.EqualTo(4));
            RenderProbe.Frame shown = null, hidden = null;
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => shown = frame);
            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots"));
            Directory.CreateDirectory(output);
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            image.SetPixels32(shown.Pixels);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, "P1Enemy-weakpoint-elite.png"), image.EncodeToPNG());
            Object.Destroy(image);
            weak.enabled = false;
            foreach (var crest in crests) crest.enabled = false;
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => hidden = frame);
            weak.enabled = true;
            foreach (var crest in crests) crest.enabled = true;
            Assert.That(ChangedPixels(weak, shown, hidden), Is.GreaterThan(40), "背后晶核在俯视图中应实际可见。");
            foreach (var crest in crests)
                Assert.That(ChangedPixels(crest, shown, hidden), Is.GreaterThan(40), "精英冠标在俯视图中应实际可见。");
        }

        private static int ChangedPixels(Renderer part, RenderProbe.Frame shown, RenderProbe.Frame hidden)
        {
            var low = shown.PixelOf(part.bounds.min);
            var high = shown.PixelOf(part.bounds.max);
            var count = 0;
            for (var y = low.y; y <= high.y; y++)
            for (var x = low.x; x <= high.x; x++)
                if (RenderProbe.MaxChannelDifference(shown.At(x, y), hidden.At(x, y)) > 50) count++;
            return count;
        }
    }
}
