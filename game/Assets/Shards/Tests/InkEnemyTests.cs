using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class InkEnemyTests : EnemyTestBase
    {
        private const string Shadow = "enemy.ink_shadow";
        private const string Tide = "enemy.boss.ink_tide";

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            Combat.RemoveTickable(Enemies); // 测试手动推进敌人，等待物理步时不能额外消耗预警时间。
            var path = Path.Combine(Application.streamingAssetsPath, "Data", "crossing", "enemies.json");
            var issues = new List<ContentIssue>();
            var data = new ContentDatabase();
            data.Enemies.Load(ContentJson.Parse(File.ReadAllText(path)), ContentJson.CreateSerializer(), issues);
            Assert.That(issues, Is.Empty);
            Assert.That(data.Enemies.Count, Is.EqualTo(3), "crossing/enemies.json 现有墨影、墨潮、留白（WP-12a 新增）");
            foreach (var def in data.Enemies.Items)
            {
                def.Validate(new ContentIssueReporter(issues, "enemies", def.Id));
                if (!Combat.Content.Enemies.Contains(def.Id)) Combat.Content.Enemies.Add(def);
            }
            Assert.That(issues, Is.Empty);
        }

        private void Tick(float dt) => ((ICombatTickable)Enemies).CombatTick(dt);

        private void Strafe(float speed, int steps)
        {
            Player.Motor.SetPlanarVelocity(Vector3.right * speed);
            for (var i = 0; i < steps; i++)
            {
                Player.Motor.Simulate(Vector3.right * speed, 0.02f);
                Physics.SyncTransforms();
                Tick(0.02f);
            }
        }

        private static EnemyWarning CheckLine(EnemyActor enemy, float duration)
        {
            var line = enemy.CurrentWarning;
            Assert.That(line.Shape, Is.EqualTo(EnemyWarningShape.Line));
            Assert.That(line.Duration, Is.EqualTo(duration).Within(0.001f));
            Assert.That(line.Duration, Is.GreaterThanOrEqualTo(0.4f));
            Assert.That(line.Parryable, Is.False);
            Assert.That(line.UnparryableMarker.activeInHierarchy, Is.True);
            var edges = line.Mark.GetComponentsInChildren<LineRenderer>();
            Assert.That(edges.Length, Is.EqualTo(2));
            Assert.That(Vector3.Distance(edges[0].GetPosition(1), edges[1].GetPosition(1)),
                Is.EqualTo(enemy.CurrentAttack.Timeline.Shape.Radius * 2f).Within(0.01f));
            Assert.That(Vector3.Angle(line.Mark.transform.forward, line.Direction), Is.LessThan(0.1f));
            return line;
        }

        [UnityTest]
        public IEnumerator ShadowApproachesLeavesPrintsRevealsAndStopsAfterOneLine()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder, Vector3.zero);
            var shadow = Enemies.Spawn(Shadow, Vector3.forward * 9f);
            shadow.ConfigureInkRoom(2, 1);
            var body = shadow.transform.Find("Body").GetComponent<Renderer>();
            Assert.That(body.enabled, Is.False);
            Tick(0.5f);
            Assert.That(shadow.Position.z, Is.LessThan(9f));
            Assert.That(shadow.GetComponentsInChildren<Renderer>().Any(r => r.name == "Wet footprint"), Is.True);
            Assert.That(Warnings.Active, Is.Empty);
            Strike(Player.Unit, shadow.Unit, 1f);
            Assert.That(body.enabled, Is.True);
            Tick(0.51f);
            var line = CheckLine(shadow, 1.1f);
            var before = Player.Unit.Health;
            Tick(0.41f);
            Assert.That(line.Mark.Progress, Is.GreaterThan(0f));
            Assert.That(Player.Unit.Health, Is.EqualTo(before));
            Tick(0.85f);
            Assert.That(Player.Unit.Health, Is.LessThan(before));
            CheckOpening(shadow, 1.2f);
        }

        [UnityTest]
        public IEnumerator SixthNormalRoomMarksThePositionAtImpactAndHitsOnReturn()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson, Vector3.zero);
            var shadow = Enemies.Spawn(Shadow, Vector3.forward * 10f);
            Assert.That(shadow.IsElite, Is.False);
            shadow.ConfigureInkRoom(2, 6);
            Tick(1.01f);
            yield return CheckRetrace(shadow, 1.1f, 0.85f, true);
        }

        [UnityTest]
        public IEnumerator TideLineDamagesThroughParryWindowThenOffersShortParryableSweep()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson, Vector3.zero);
            var boss = Enemies.Spawn(Tide, Vector3.forward * 5.6f);
            Tick(1f);
            var line = CheckLine(boss, 0.9f);
            HitResult hit = null;
            Combat.HitResolved += result => { if (result.Target == Combat.Player) hit = result.Result; };
            Assert.That(Player.Unit.Guard.TryPress(), Is.True);
            Assert.That(Player.Unit.Guard.IsInParryWindow, Is.True);
            Tick(line.Duration + 0.14f);
            Assert.That(hit.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(hit.HealthLost, Is.GreaterThan(0f));
            CheckOpening(boss, 1.2f);
            for (var i = 0; i < 40 && !boss.IsCommitted; i++) Tick(0.02f);
            Assert.That(boss.CurrentWarning.Shape, Is.EqualTo(EnemyWarningShape.Sector));
            Assert.That(boss.CurrentWarning.Parryable, Is.True);
            Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.False);
        }

        [UnityTest]
        public IEnumerator HalfHealthCancelsLineProtectsBothThenAllowsSidestepAndCounter()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson, Vector3.zero);
            DisablePlayerCrits();
            var boss = Enemies.Spawn(Tide, Vector3.forward * 12f);
            Tick(1.01f);
            var first = CheckLine(boss, 0.9f);
            var crest = boss.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Moon_Crest");
            var folded = crest.transform.localScale.magnitude;
            Assert.That(folded, Is.LessThan(0.5f), "前提：月弧一阶段收起");
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.5f);
            Assert.That(first.IsFinished, Is.True);
            Assert.That(first.Mark.gameObject.activeSelf, Is.False);
            Assert.That(Enemies.Tokens.ActiveCount, Is.Zero);
            Assert.That(boss.IsTransitioning && boss.PhaseIndex == 1, Is.True);
            Assert.That(Strike(Player.Unit, boss.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(Strike(boss.Unit, Player.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Tick(boss.Def.Boss.TransitionDuration);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False);
            Assert.That(boss.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False);
            Assert.That(crest.enabled && crest.gameObject.activeInHierarchy, Is.True);
            Assert.That(crest.transform.localScale.magnitude, Is.GreaterThan(folded * 4f));
            Tick(0.02f);
            yield return CheckRetrace(boss, 0.9f, 0.7f, false);
        }

        // CharacterController.Move 在同一渲染帧内多次移动，Transform 到位不代表物理场景已完成该步。
        private IEnumerator CheckLane(EnemyWarning warning, bool inside)
        {
            Player.Motor.SetPlanarVelocity(Vector3.zero);
            yield return new WaitForFixedUpdate();
            var body = Player.GetComponent<CharacterController>();
            var offset = Planar(body.bounds.center - warning.Position);
            var halfWidth = warning.Mark.transform.localScale.x * 0.5f;
            var lateral = Vector3.Cross(offset, warning.Direction).magnitude;
            Assert.That(Mathf.Abs(Vector3.Dot(offset, warning.Direction)), Is.LessThan(warning.Mark.transform.localScale.z * 0.5f));
            if (inside) Assert.That(lateral, Is.LessThan(halfWidth));
            else Assert.That(lateral, Is.GreaterThan(halfWidth + body.radius + body.skinWidth));
        }

        private IEnumerator CheckRetrace(EnemyActor enemy, float firstDuration, float secondDuration, bool returnToLine)
        {
            var health = Player.Unit.Health;
            var first = CheckLine(enemy, firstDuration);
            Strafe(5f, 20);
            yield return CheckLane(first, false);
            Tick(first.Duration - first.Elapsed + 0.005f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health), "横移离开首划后不应扣血");
            var old = Combat.Player.Position;
            Assert.That(first.IsFinished, Is.True);
            Assert.That(old.x, Is.GreaterThan(1.8f));
            Strafe(8f, 5); // 首划生效窗内再走一步，防止实际用的是第二次起手的位置。
            Tick(0.02f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health), "首划整个生效窗内都在双边线外");
            Assert.That(enemy.CurrentAttack.Id, Is.EqualTo("retrace"));
            var second = CheckLine(enemy, secondDuration);
            Assert.That(Vector3.Angle(Planar(old - enemy.Position), second.Direction), Is.LessThan(0.1f));
            Assert.That(Vector3.Angle(first.Direction, second.Direction), Is.GreaterThan(5f));
            Strafe(returnToLine ? -2f : 5f, 20);
            yield return CheckLane(second, returnToLine);
            Assert.That(second.Mark.gameObject.activeInHierarchy, Is.True);
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
            Tick(second.Duration - second.Elapsed + 0.14f);
            Assert.That(Player.Unit.Health < health, Is.EqualTo(returnToLine));
            CheckOpening(enemy, 1.5f);
        }

        private void CheckOpening(EnemyActor enemy, float duration)
        {
            var open = enemy.transform.Find(enemy.IsBoss ? "Open seal" : "Ink robe/Open seal");
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Recovery));
            Assert.That(open.gameObject.activeInHierarchy, Is.True);
            Assert.That(Warnings.Active, Is.Empty);
            Assert.That(Enemies.Tokens.ActiveCount, Is.Zero);
            var position = enemy.Position;
            Tick(duration - 0.1f);
            Assert.That(enemy.Position, Is.EqualTo(position));
            Assert.That(open.gameObject.activeInHierarchy, Is.True);
            Assert.That(Strike(Player.Unit, enemy.Unit, 5f).HealthLost, Is.GreaterThan(0f));
            Tick(0.15f);
            Assert.That(open.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator TallCoverStopsBothWarningAndDamage()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson, new Vector3(-6f, 0f, 0f));
            var shadow = Enemies.Spawn(Shadow, new Vector3(-6f, 0f, 13f));
            Tick(1.01f);
            var line = CheckLine(shadow, 1.1f);
            var end = line.Position + line.Direction * (line.Mark.transform.localScale.z * 0.5f);
            Assert.That(end.z, Is.EqualTo(Arena.TallBlock.bounds.max.z).Within(0.05f));
            var health = Player.Unit.Health;
            Tick(line.Duration + 0.15f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
        }
    }
}
