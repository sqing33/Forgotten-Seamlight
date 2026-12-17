using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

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
            var layout = StainedGlassLayouts.LayoutOf(LayoutId);
            var half = layout.Arena.Size * 0.45f;
            var step = Mathf.Max(1.5f, Mathf.Min(half.x, half.y) / 35f);
            for (var x = -half.x; x <= half.x; x += step)
            {
                for (var z = -half.y; z <= half.y; z += step)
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
            var layout = StainedGlassLayouts.LayoutOf("glass.td2d.combat.lattice");
            var half = layout.Arena.Size.x * 0.5f;
            var emitterX = -half * 0.5f;
            var fixture = new StainedGlassFixture
            {
                Layout = "glass.td2d.combat.lattice",
                BeamHeight = 1.3f,
            };
            fixture.Emitters.Add(new StainedGlassEmitterDef { From = new Vector2(emitterX, 0f), Direction = Vector2.right, Color = Color.red });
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
                // 独立基准:内缩量写死字面量 0.35 m,不引用产品常量,避免期望值与被测公式同源而恒真。
                const float ExpectedEmitterInset = 0.35f;
                Assert.That(world.Segments[0].From.x, Is.EqualTo(emitterX + ExpectedEmitterInset).Within(0.05f),
                    "光段起点必须贴着注入夹具的窗(含独立基准的 0.35 m 内缩)");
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

    /// <summary>
    /// 彩色玻璃第一人称房的真实渲染可辨性:灯楼房里玩家(第一人称手持)与棱镜哨兵的贴地预警
    /// 必须真的画进画面,且关掉对应渲染器后同一帧画面确有去色可辨的像素差;需要图形设备(-Graphics)。
    /// </summary>
    public sealed class StainedGlassReadabilityTests : GameplayTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        // 可辨像素阈值按整帧像素数给比例,不绑定固定分辨率下的绝对像素窗口。
        private const float PlayerMinFrameFraction = 800f / (1920f * 1080f);
        private const float WarningMinFrameFraction = 400f / (1920f * 1080f);

        // 只用待测房间的地形和导航,不叠加 TestArena。
        protected override IEnumerator OnSceneReady() { yield break; }

        [UnityTest, Timeout(600000)]
        public IEnumerator FirstPersonLantern_PlayerAndWarning_AreVisibleInFrame()
        {
            RenderProbe.RequireGraphics();
            var quality = QualitySettings.GetQualityLevel();
            var volume = AudioListener.volume;
            try
            {
                QualitySettings.SetQualityLevel(0);
                AudioListener.volume = 0f;
                yield return null;
                var style = Bootstrap.Rendering.Style;
                style.SetProfile(StainedGlassStyle.CreateStainedGlass());
                style.ApplyEnvironment(Camera);
                Camera.aspect = RenderProbe.Width / (float)RenderProbe.Height;
                Bootstrap.Input.SetMode(InputMode.Gameplay);
                using var room = StainedGlassLayouts.Resolve("glass.fp.combat.lantern").Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Style = slot => style.GetMaterial(slot switch
                    {
                        RoomStyleSlots.Ground => StyleSlot.Ground,
                        RoomStyleSlots.Wall => StyleSlot.Wall,
                        RoomStyleSlots.Cover => StyleSlot.Wood,
                        RoomStyleSlots.Platform => StyleSlot.Platform,
                        _ => StyleSlot.Prop,
                    }),
                });
                Assert.That(room.ViewMode, Is.EqualTo(ViewModeId.FirstPerson));
                var player = SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                player.Weapons.Give("weapon.rifle");
                Bootstrap.Enemies.BindRoom(room);
                using var world = new StainedGlassWorld(Bootstrap, room, 7UL);
                Views.Enter(room.ViewMode, room.CreateViewContext(player));
                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);

                var spawn = room.EnemySpawns
                    .OrderBy(s => Vector3.Distance(s.Position, room.PlayerSpawn))
                    .First();
                var forward = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
                Assert.That(Vector3.Dot(forward, (spawn.Position - room.PlayerSpawn).normalized), Is.GreaterThan(0.5f),
                    "最近的刷怪点应落在第一人称视线前方。");
                var sentinel = Bootstrap.Enemies.Spawn(StainedGlassWorld.SentinelId, spawn.Position);
                Assert.That(sentinel, Is.Not.Null);
                EnemyWarning warning = null;
                for (var i = 0; i < 1200; i++)
                {
                    var current = sentinel.CurrentWarning;
                    if (current != null && !current.IsFinished && current.Progress >= 0.15f && sentinel.State == EnemyState.Windup)
                    {
                        warning = current;
                        break;
                    }
                    yield return null;
                }
                Assert.That(warning, Is.Not.Null, "棱镜哨兵应在本房起手并显示贴地预警。");
                Assert.That(sentinel.State, Is.EqualTo(EnemyState.Windup));
                Assert.That(warning.Mark, Is.Not.Null);

                // 预警网格与玩家手臂/武器都必须在相机视锥内,不能拿画外物体充数。
                var planes = GeometryUtility.CalculateFrustumPlanes(Camera);
                var warningRenderers = warning.Mark.GetComponentsInChildren<Renderer>()
                    .Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
                Assert.That(warningRenderers, Is.Not.Empty);
                Assert.That(warningRenderers.Any(r => GeometryUtility.TestPlanesAABB(planes, r.bounds)), Is.True,
                    "预警网格应在相机视锥内。");
                var playerRenderers = player.Avatar.WeaponRenderers
                    .Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy).ToArray();
                Assert.That(playerRenderers, Is.Not.Empty, "第一人称应有可见的玩家手臂/武器渲染器。");
                Assert.That(playerRenderers.Any(r => GeometryUtility.TestPlanesAABB(planes, r.bounds)), Is.True,
                    "玩家手臂/武器应在相机视锥内。");

                yield return RenderProbe.Capture(Camera, _ => { }); // 预热预警材质,之后同一帧做显隐对照。
                Assert.That(sentinel.CurrentWarning, Is.SameAs(warning));
                Assert.That(warning.Mark.Progress, Is.InRange(0.15f, 0.99f));
                CaptureAndCheck("glass-fp-lantern", sentinel, warning, playerRenderers);
            }
            finally
            {
                Bootstrap.Enemies.Clear();
                Views.Exit();
                AudioListener.volume = volume;
                QualitySettings.SetQualityLevel(quality);
            }
        }

        private void CaptureAndCheck(string name, EnemyActor sentinel, EnemyWarning warning, Renderer[] playerRenderers)
        {
            var warningRenderers = warning.Mark.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff).ToArray();
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots"));
            Directory.CreateDirectory(directory);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(RenderProbe.Width, RenderProbe.Height,
                RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var request = new RenderPipeline.StandardRequest { destination = target };
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                Assert.That(RenderPipeline.SupportsRenderRequest(Camera, request), Is.True);
                RenderPipeline.SubmitRenderRequest(Camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, RenderProbe.Width, RenderProbe.Height), 0, 0, false);
                RenderTexture.active = previous;
                return image.GetPixels32();
            }

            try
            {
                var full = Read();
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
                int Check(string label, IEnumerable<Renderer> group, int minimum)
                {
                    var visible = group.Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff).ToArray();
                    Assert.That(visible, Is.Not.Empty, label);
                    Color32[] without;
                    try
                    {
                        foreach (var renderer in visible) renderer.forceRenderingOff = true;
                        without = Read();
                    }
                    finally
                    {
                        foreach (var renderer in visible) renderer.forceRenderingOff = false;
                    }

                    var count = 0;
                    for (var i = 0; i < full.Length; i++)
                        if (Mathf.Abs(((Color)full[i]).grayscale - ((Color)without[i]).grayscale) >= 0.1f) count++;
                    Debug.Log($"[Shards][Glass] {name} {label} visible={count}");
                    Assert.That(count, Is.AtLeast(minimum), $"{name} {label} 去色后可辨像素不足");
                    return count;
                }

                Assert.That(sentinel.State, Is.EqualTo(EnemyState.Windup));
                var framePixels = RenderProbe.Width * RenderProbe.Height;
                Check("玩家手臂/武器", playerRenderers, Mathf.Max(1, Mathf.RoundToInt(framePixels * PlayerMinFrameFraction)));
                Check("贴地预警", warningRenderers, Mathf.Max(1, Mathf.RoundToInt(framePixels * WarningMinFrameFraction)));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
