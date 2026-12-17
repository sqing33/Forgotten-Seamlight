using System.Collections;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>W04 像素世界专属规则「量化」:八方向吸附、固定格距闪避、敌弹同限、离房不残留。</summary>
    public sealed class PixelWorldTests : GameplayTestBase
    {
        private static Vector3 Planar(Vector3 value) => new Vector3(value.x, 0f, value.z);

        private static Vector3 AtDegrees(float degrees, float magnitude = 1f)
        {
            var radians = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * magnitude;
        }

        [Test]
        public void Snap8_取最近八方向_保留长度与竖直分量()
        {
            var snapped = PixelWorld.Snap8(AtDegrees(20f, 2f) + Vector3.up * 0.3f);
            Assert.That(Vector3.Angle(Planar(snapped), Vector3.right), Is.LessThan(0.01f), "20° 应吸附到 0°。");
            Assert.That(Planar(snapped).magnitude, Is.EqualTo(2f).Within(0.0001f));
            Assert.That(snapped.y, Is.EqualTo(0.3f).Within(0.0001f), "竖直分量保留。");

            var diagonal = PixelWorld.Snap8(AtDegrees(44f));
            Assert.That(Vector3.Angle(Planar(diagonal), Planar(AtDegrees(45f))), Is.LessThan(0.01f), "44° 应吸附到 45°。");

            var back = PixelWorld.Snap8(AtDegrees(-160f));
            Assert.That(Vector3.Angle(Planar(back), Vector3.left), Is.LessThan(0.01f), "-160° 应吸附到 180°。");

            Assert.That(PixelWorld.Snap8(Vector3.up), Is.EqualTo(Vector3.up), "纯竖直位移不吸附。");
            Assert.That(PixelWorld.Snap8(Vector3.zero), Is.EqualTo(Vector3.zero), "零向量原样返回。");
        }

        [Test]
        public void QuantizeDistance_圆整到整格_至少一格()
        {
            var grid = PixelWorld.GridSize;
            Assert.That(PixelWorld.QuantizeDistance(grid * 3f), Is.EqualTo(grid * 3f).Within(0.0001f));
            Assert.That(PixelWorld.QuantizeDistance(grid * 3.33f), Is.EqualTo(grid * 3f).Within(0.0001f));
            Assert.That(PixelWorld.QuantizeDistance(grid * 3.6f), Is.EqualTo(grid * 4f).Within(0.0001f));
            Assert.That(PixelWorld.QuantizeDistance(grid * 0.27f), Is.EqualTo(grid).Within(0.0001f), "至少一格。");
        }

        [UnityTest]
        public IEnumerator 位移修正_把场上每一步改写成八方向_离房全部撤销()
        {
            SpawnPlayer();
            yield return null;
            var diagonal = AtDegrees(20f, 2f);
            var request = new DisplacementRequest(DisplacementKind.Unit, Player.Position, diagonal, FrameSeconds);

            // 前提:没有量化时 20° 位移原样通过。
            var plain = Bootstrap.Displacement.Resolve(request);
            Assert.That(Vector3.Angle(Planar(plain), Planar(diagonal)), Is.LessThan(0.5f), "前提:无量化时位移应原样。");

            using (new PixelWorld(Bootstrap, Player))
            {
            var quantized = Bootstrap.Displacement.Resolve(request);
            Assert.That(Vector3.Angle(Planar(quantized), Vector3.right), Is.LessThan(0.5f), "20° 应吸附到 0°。");
                Assert.That(Planar(quantized).magnitude, Is.EqualTo(2f).Within(0.001f), "长度保留。");

                // 敌弹同限:投射物位移同样吸附。
            var shot = Bootstrap.Displacement.Resolve(
                new DisplacementRequest(DisplacementKind.Projectile, Player.Position, AtDegrees(20f, 5f), FrameSeconds));
            Assert.That(Vector3.Angle(Planar(shot), Vector3.right), Is.LessThan(0.5f), "敌弹位移同限。");
            }

            var after = Bootstrap.Displacement.Resolve(request);
            Assert.That(Vector3.Angle(Planar(after), Planar(diagonal)), Is.LessThan(0.5f), "离房后修正应撤销。");
        }

        [UnityTest]
        public IEnumerator 投射物_发射方向吸附八方向()
        {
            SpawnPlayer();
            yield return null;
            var spec = new ProjectileSpec { Speed = 24f, Range = 60f, Radius = 0.1f };
            var origin = Player.Position + Vector3.up * 1.2f + Vector3.right * 1.5f;
            using (new PixelWorld(Bootstrap, Player))
            {
                var state = new ProjectileState(Player.Unit, Combat.Context.NextAttackId());
                var shot = Bootstrap.Projectiles.Launch(state, spec, origin, AtDegrees(20f));
                Assert.That(shot, Is.Not.Null, "前提:投射物应发射成功。");
                Assert.That(Vector3.Angle(Planar(shot.Direction), Vector3.right), Is.LessThan(0.5f), "20° 偏轴应吸附到 0°。");
                Bootstrap.Projectiles.ClearAll();
            }
        }

        [UnityTest]
        public IEnumerator 闪避_固定格距八方向轨迹_离房还原距离()
        {
            SpawnPlayer();
            yield return WaitFrames(3);
            var original = Player.Config.Dodge.Distance;
            Player.Config.Dodge.Distance = original + 0.7f; // 故意造一个非格值,证明规则改写了它
            try
            {
                using (new PixelWorld(Bootstrap, Player))
                {
                    var quantized = PixelWorld.QuantizeDistance(original + 0.7f);
                    Assert.That(Player.Config.Dodge.Distance, Is.EqualTo(quantized).Within(0.001f), "闪避距离应固定为整格数。");
                    Player.SnapFacing(Quaternion.Euler(0f, 30f, 0f) * Vector3.forward);
                    var start = Player.Position;
                    yield return Tap(Keyboard.leftShiftKey);
                    Assert.That(Player.Controller.IsDodging, Is.True, "前提:闪避应被触发。");
                    yield return WaitGameSeconds(1.0f);
                    var travelled = Planar(Player.Position - start);
                    Assert.That(travelled.magnitude, Is.EqualTo(quantized).Within(0.05f), "闪避走出固定格距。");
                    Assert.That(Vector3.Angle(travelled, Planar(AtDegrees(-135f))), Is.LessThan(2f), "210° 的闪避应吸附到 225°(-135°)。");
                }

                Assert.That(Player.Config.Dodge.Distance, Is.EqualTo(original + 0.7f).Within(0.0001f), "离房后闪避距离还原。");
            }
            finally
            {
                Player.Config.Dodge.Distance = original;
            }
        }
    }
}
