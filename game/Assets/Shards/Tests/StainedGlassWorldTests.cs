using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 彩色玻璃世界规则实跑:暗处承伤降低、棱镜哨兵抢转镜、交互键转镜、
    /// 以及离房(Dispose)之后规则与场景不残留。
    /// </summary>
    public sealed class StainedGlassWorldTests : GameplayTestBase
    {
        private const string LayoutId = "glass.ots.combat.rose-nave";

        private Room BuildGlassRoom(string layoutId = LayoutId)
        {
            SpawnPlayer();
            DisablePlayerCrits();
            return StainedGlassLayouts.Resolve(layoutId).Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 100f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
        }

        private CombatUnit AttachUnit(string id, Vector2 groundPoint)
        {
            var unit = CreateEnemyUnit(id, 500f);
            var root = new GameObject("glass-" + id);
            root.transform.position = new Vector3(groundPoint.x, 0f, groundPoint.y);
            Combat.Attach(root, unit, new Vector3(0f, 1f, 0f));
            return unit;
        }

        private static Vector2 FindDarkPoint(StainedGlassWorld world)
        {
            var half = StainedGlassLayouts.LayoutOf(LayoutId).Arena.Size * 0.5f - Vector2.one * 2f;
            for (var x = -half.x; x <= half.x; x += 2f)
            {
                for (var z = -half.y; z <= half.y; z += 2f)
                {
                    if (!world.IsIlluminated(new Vector3(x, 1f, z)))
                    {
                        return new Vector2(x, z);
                    }
                }
            }

            Assert.Fail("rose-nave 应当存在暗区");
            return Vector2.zero;
        }

        private static int FirstLitMirror(StainedGlassWorld world)
        {
            foreach (var segment in world.Segments)
            {
                foreach (var endpoint in new[] { segment.From, segment.To })
                {
                    for (var i = 0; i < world.MirrorCount; i++)
                    {
                        if (Vector2.Distance(endpoint, world.MirrorPosition(i)) <= 0.9f)
                        {
                            return i;
                        }
                    }
                }
            }

            return 0;
        }

        private static string Snapshot(StainedGlassWorld world) =>
            string.Join("|", world.Segments.Select(segment => segment.From + "->" + segment.To));

        [UnityTest]
        public IEnumerator DarkTarget_TakesReducedDamage_LitTarget_Full()
        {
            using var room = BuildGlassRoom();
            Bootstrap.Enemies.BindRoom(room);
            using var world = new StainedGlassWorld(Bootstrap, room, 7);
            Assert.That(world.Segments.Count, Is.GreaterThan(0), "前提:rose-nave 有光路");
            var first = world.Segments[0];
            var lit = AttachUnit("lit", (first.From + first.To) * 0.5f);
            var dark = AttachUnit("dark", FindDarkPoint(world));
            var litLoss = Strike(Player.Unit, lit, 20f).HealthLost;
            var darkLoss = Strike(Player.Unit, dark, 20f).HealthLost;
            Assert.That(litLoss, Is.EqualTo(20f).Within(0.01f), "前提:光中目标吃全额");
            Assert.That(darkLoss, Is.EqualTo(11f).Within(0.01f), "暗处承伤 ×0.55");
            yield break;
        }

        /// <summary>第二张战斗布局(lattice)同样执行暗×0.55/光全额的规则实跑。</summary>
        [UnityTest]
        public IEnumerator DarkTarget_SecondCombatLayout_RoseNaveAndLattice()
        {
            using var room = BuildGlassRoom("glass.td2d.combat.lattice");
            Bootstrap.Enemies.BindRoom(room);
            using var world = new StainedGlassWorld(Bootstrap, room, 7);
            Assert.That(world.Segments.Count, Is.GreaterThan(0), "前提:lattice 有光路");
            var first = world.Segments[0];
            var lit = AttachUnit("lit", (first.From + first.To) * 0.5f);
            var dark = AttachUnit("dark", FindDarkPoint(world));
            Assert.That(Strike(Player.Unit, lit, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f), "光中目标吃全额");
            Assert.That(Strike(Player.Unit, dark, 20f).HealthLost, Is.EqualTo(11f).Within(0.01f), "暗处承伤 ×0.55");
            yield break;
        }

        [UnityTest]
        public IEnumerator SentinelNearMirror_GrabTurnsIt()
        {
            using var room = BuildGlassRoom();
            Bootstrap.Enemies.BindRoom(room);
            using var world = new StainedGlassWorld(Bootstrap, room, 7);
            var mirrorPos = world.MirrorPosition(0);
            Bootstrap.Enemies.Spawn(StainedGlassWorld.SentinelId, room.Origin + new Vector3(mirrorPos.x, 0f, mirrorPos.y) + Vector3.right);
            yield return null;
            yield return null;
            var before = world.MirrorYaw(0);
            world.Tick(0.1f);
            Assert.That(world.MirrorYaw(0), Is.EqualTo(before + 45f).Within(0.001f), "哨兵靠近棱镜抢转镜");
            yield break;
        }

        [UnityTest]
        public IEnumerator RotateLitMirror_RewritesSegmentsAndFiresEvent()
        {
            using var room = BuildGlassRoom();
            using var world = new StainedGlassWorld(Bootstrap, room, 7);
            var lit = FirstLitMirror(world);
            var before = Snapshot(world);
            var fired = 0;
            world.MirrorTurned += _ => fired++;
            world.RotateMirror(lit, 45f);
            Assert.That(fired, Is.EqualTo(1));
            Assert.That(Snapshot(world), Is.Not.EqualTo(before), "转镜必须改写光路");
            yield break;
        }

        [UnityTest]
        public IEnumerator InteractKeyPath_RotatesExactlyOneMirror()
        {
            using var room = BuildGlassRoom();
            using var world = new StainedGlassWorld(Bootstrap, room, 7);
            var prism = Bootstrap.Interactions.Items.FirstOrDefault(item => item.PromptKey == StainedGlassScenery.MirrorPromptKey);
            Assert.That(prism, Is.Not.Null, "前提:棱镜登记为可交互体");
            var before = Enumerable.Range(0, world.MirrorCount).Select(world.MirrorYaw).ToArray();
            prism.Interact(Player.Interactor);
            var after = Enumerable.Range(0, world.MirrorCount).Select(world.MirrorYaw).ToArray();
            var turned = 0;
            for (var i = 0; i < before.Length; i++)
            {
                if (Mathf.Approximately(after[i] - before[i], 45f))
                {
                    turned++;
                }
            }
            Assert.That(turned, Is.EqualTo(1), "交互键路径恰好转一面棱镜 45°");
            yield break;
        }

        [UnityTest]
        public IEnumerator InjectedFixture_DrivesBeamGeometry()
        {
            var fixture = new StainedGlassFixture
            {
                Layout = "glass.td2d.combat.lattice",
                BeamHeight = 1.3f,
            };
            fixture.Emitters.Add(new StainedGlassEmitterDef { From = new Vector2(-10f, 0f), Direction = Vector2.right, Color = Color.red });
            fixture.Mirrors.Add(new StainedGlassMirrorDef { Position = new Vector2(0f, 0f), YawDegrees = 45f });
            StainedGlassLayouts.InjectFixture("glass.td2d.combat.lattice", fixture);
            try
            {
                SpawnPlayer();
                var room = StainedGlassLayouts.Resolve("glass.td2d.combat.lattice").Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * 120f,
                    Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                });
                using var world = new StainedGlassWorld(Bootstrap, room, 7);
                Assert.That(world.Segments.Count, Is.GreaterThan(0), "注入的发射器必须产出光段");
                Assert.That(world.Segments[0].From.x, Is.EqualTo(-10f).Within(0.4f), "光段起点必须贴着注入夹具的窗(含 EmitterInset 内偏移)");
                Assert.That(world.Segments[0].From.y, Is.EqualTo(0f).Within(0.01f));
                Assert.That(world.MirrorCount, Is.EqualTo(1), "注入夹具的棱镜数量生效");
                Assert.That(world.MirrorPosition(0).x, Is.EqualTo(0f).Within(0.01f), "注入夹具的棱镜位置生效");
                Assert.That(world.MirrorPosition(0).y, Is.EqualTo(0f).Within(0.01f));
                var yawBefore = world.MirrorYaw(0);
                world.RotateMirror(0, 45f);
                Assert.That(world.MirrorYaw(0), Is.EqualTo(yawBefore + 45f).Within(0.001f), "注入的棱镜被世界规则接管转动");
            }
            finally
            {
                StainedGlassLayouts.ReloadFixture("glass.td2d.combat.lattice");
            }

            yield break;
        }

        [UnityTest]
        public IEnumerator Dispose_UnsubscribesRulesAndClearsBeams()
        {
            using var room = BuildGlassRoom();
            var originals = room.Root.GetComponentsInChildren<MeshRenderer>().ToDictionary(r => r, r => r.sharedMaterial);
            var world = new StainedGlassWorld(Bootstrap, room, 7);
            var dark = AttachUnit("dark-left", FindDarkPoint(world));
            world.Dispose();
            foreach (var pair in originals)
            {
                Assert.That(pair.Key.sharedMaterial, Is.SameAs(pair.Value), "离房后原始材质必须还原");
            }
            var loss = Strike(Player.Unit, dark, 20f).HealthLost;
            Assert.That(loss, Is.EqualTo(20f).Within(0.01f), "离房后暗处减伤不得残留");
            var fired = 0;
            world.MirrorTurned += _ => fired++;
            world.RotateMirror(0, 45f);
            Assert.That(fired, Is.EqualTo(0), "Dispose 后转镜不再响应");
            Assert.That(world.Segments, Is.Empty, "离房后光段清空");
            yield break;
        }
    }
}
