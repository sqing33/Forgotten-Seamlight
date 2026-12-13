using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Enemies;
using Shards.Game.Rendering.Readability;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    // 固定 60 Hz,直接使用 Main 的敌人调度、房间模板、镜头和真实输入链。不要搭 TestArena。
    public sealed class CombatReadabilityTests : GameplayTestBase
    {
        private Room _room;
        private Camera Camera => Bootstrap.MainCamera;

        protected override IEnumerator OnSceneReady()
        {
            RenderProbe.RequireGraphics();
            Camera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            Bootstrap.Settings.CameraShakeStrength = 0f;
            yield return null;
        }

        [TearDown]
        public void ReleaseRoom() => _room?.Dispose();

        private IEnumerator Enter(string template, Vector3 position, float yaw)
        {
            _room = Bootstrap.RoomTemplates.Find(template).Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            SpawnPlayer(Views, position, yaw);
            Views.Enter(_room.ViewMode, _room.CreateViewContext(Player));
            if (_room.ViewMode != ViewModeId.TopDown2D)
            {
                Views.SetLook(yaw, 17f);
            }

            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            Assert.That(Player.Weapons.Give("weapon.iron_blade"), Is.Not.Null);
            yield return WaitFrames(CameraSettleFrames);
        }

        [UnityTest]
        public IEnumerator Orchard_SwipeAndCounter()
        {
            yield return Enter("pastoral.ots.combat.orchard", new Vector3(-3f, 0f, -9f), 65f);
            var chaser = Bootstrap.Enemies.Spawn("enemy.chaser", Player.Position + new Vector3(1.52f, 0f, 0.03f));
            var hp = Player.Health;
            yield return Telegraph(chaser, "sector");
            var sector = chaser.CurrentWarning;
            var mark = sector.Mark.transform;
            var shape = chaser.Attack.Def.Shape;
            var towardPlayer = Planar(Player.Position - chaser.Position).normalized;
            Assert.That(Mathf.Abs(towardPlayer.x), Is.GreaterThan(0.5f), "前提:斜向横扫");
            Assert.That(Vector3.Angle(mark.forward, towardPlayer), Is.LessThan(0.5f));
            Assert.That(Planar(mark.position - chaser.Position).magnitude, Is.LessThan(0.01f));
            Assert.That(mark.lossyScale.x, Is.EqualTo(2f * shape.Radius).Within(0.001f));
            Assert.That(mark.lossyScale.z, Is.EqualTo(mark.lossyScale.x).Within(0.001f));
            var props = new MaterialPropertyBlock();
            mark.GetComponent<Renderer>().GetPropertyBlock(props);
            Assert.That(props.GetFloat(ReadabilityKit.SectorHalfAngleId) * 2f, Is.EqualTo(shape.Angle).Within(0.01f));
            for (var i = 0; i < 60 && Player.Health == hp; i++) yield return null;
            Assert.That(Player.Health, Is.LessThan(hp), "前提:横扫实际造成伤害");
            Assert.That(sector.IsFinished, Is.True, "生效时预警结束");
            Assert.That(Player.Weapons.Feedback.HurtIndicatorVisible, Is.True);
            yield return Snapshot("hurt");
            yield return WaitGameSeconds(0.35f);
            Assert.That(Player.Weapons.Feedback.HurtIndicatorVisible, Is.False);
            var enemyHp = chaser.Unit.Health;
            yield return Tap(Mouse.leftButton);
            for (var i = 0; i < 60 && chaser.Unit.Health == enemyHp; i++) yield return null;
            Assert.That(chaser.Unit.Health, Is.LessThan(enemyHp), "前提:铁刃实际命中追击者");
            Assert.That(Player.Weapons.Feedback.ActiveEffectCount, Is.Positive);
            yield return Snapshot("hit");
            yield return WaitGameSeconds(0.25f);
            Assert.That(Player.Weapons.Feedback.ActiveEffectCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Orchard_Shot() => Shot("pastoral.ots.combat.orchard", "shoulder");

        [UnityTest]
        public IEnumerator Courtyard_Shot() => Shot("pastoral.fp.combat.courtyard", "first");

        [UnityTest]
        public IEnumerator Pillars_Shot() => Shot("pastoral.td2d.combat.pillars", "top");

        private IEnumerator Shot(string template, string id)
        {
            yield return Enter(template, new Vector3(-3f, 0f, -10f), 50f);
            var shooter = Bootstrap.Enemies.Spawn("enemy.shooter", Player.Position + new Vector3(7f, 0f, 2.6f));
            Vector3? shot = null;
            Bootstrap.Projectiles.Spawned += p =>
            {
                if (ReferenceEquals(p.State.Owner, shooter.Unit)) shot = p.Direction;
            };
            yield return Telegraph(shooter, id);
            var warning = shooter.CurrentWarning;
            var mark = warning.Mark.transform;
            var facing = mark.forward;
            var shape = shooter.Attack.Def.Shape;
            Assert.That(mark.lossyScale.x, Is.EqualTo(shape.Radius * 2f).Within(0.001f));
            Assert.That(mark.lossyScale.z, Is.EqualTo(shape.Length).Within(0.001f));
            Assert.That(Planar(mark.TransformPoint(Vector3.back * 0.5f) - shooter.Position).magnitude, Is.LessThan(0.01f));
            for (var i = 0; i < 60 && !shot.HasValue; i++) yield return null;
            Assert.That(shot.HasValue, Is.True, "前提:射手已经发射");
            var dir = Planar(shot.Value).normalized;
            Assert.That(Mathf.Abs(dir.x), Is.GreaterThan(0.5f), "前提:实际弹道偏离世界 Z 轴超过 30°");
            Assert.That(Vector3.Angle(facing, dir), Is.LessThan(0.5f));
            Assert.That(warning.IsFinished, Is.True);
            yield return null;
            Assert.That(mark == null, Is.True);
        }

        private IEnumerator Telegraph(EnemyActor enemy, string id)
        {
            for (var i = 0; i < 180 && enemy.CurrentWarning == null; i++) yield return null;
            var warning = enemy.CurrentWarning;
            Assert.That(warning, Is.Not.Null, "前提:真实敌人起手");
            Assert.That(warning.Duration, Is.EqualTo(enemy.Attack.Def.Windup).Within(0.001f));
            yield return WaitFrames(12);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(warning.Mark.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(warning.Mark.Progress, Is.EqualTo(enemy.Attack.PhaseProgress).Within(0.001f));
            yield return Snapshot(id);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Windup), "前提:图形读回期间仍在起手");
        }

        private IEnumerator Snapshot(string id)
        {
            RenderProbe.Frame frame = null;
            yield return RenderProbe.Capture(Camera, f => frame = f);
            Assert.That(frame, Is.Not.Null);
            if (id != "hit" && id != "hurt")
            {
                var danger = (Color32)ReadabilityPalette.Get(ReadabilityRole.HostileDanger).Fill;
                Assert.That(frame.Count(p => RenderProbe.Near(p, danger, 20)), Is.GreaterThan(16),
                    "前提:实机预警必须在画面中可见");
            }

            var directory = System.Environment.GetEnvironmentVariable("SHARDS_COMBAT_FRAMES");
            if (string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGB24, false);
            image.SetPixels32(frame.Pixels);
            image.Apply();
            try
            {
                var bytes = image.EncodeToPNG();
                using var output = File.Open(Path.Combine(directory, id + ".png"), FileMode.CreateNew);
                output.Write(bytes, 0, bytes.Length);
            }
            finally
            {
                Object.Destroy(image);
            }
            Debug.Log($"[CombatFrame] {id} camera={Camera.transform.position:F4} rotation={Camera.transform.eulerAngles:F4} hp={Player.Health}");
        }
    }
}
