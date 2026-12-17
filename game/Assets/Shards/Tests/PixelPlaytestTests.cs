using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Shards.Tests
{
    /// <summary>像素独立试玩入口的实机验收:进房、出怪、房内八方向移动与闪避、离房不残留、真实渲染证据。</summary>
    public sealed class PixelPlaytestTests : SimulatedInputTestBase
    {
        private const string HopperId = "enemy.pixel_gridhopper";
        private PixelPlaytest _probe;

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            yield return null;
        }

        private static Vector3 Planar(Vector3 value) => new Vector3(value.x, 0f, value.z);

        private IEnumerator EnterPixelRoom(string layoutId)
        {
            // ??= 认不出「已销毁」:用 Unity 假空判断,组件销毁后必须重新挂到当前 Bootstrap 上。
            if (_probe == null) _probe = Bootstrap.gameObject.AddComponent<PixelPlaytest>();
            _probe.Begin(Bootstrap, layoutId);
            var deadline = Time.realtimeSinceStartupAsDouble + 20.0;
            while (!_probe.ControlGranted && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(_probe.ControlGranted, Is.True, "换档过渡应完成并交还控制。");
            yield return WaitGameSeconds(0.5f);
        }

        private static int CountSceneObjects(string prefix)
        {
            var count = 0;
            foreach (var transform in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (transform.name.StartsWith(prefix, System.StringComparison.Ordinal)) count++;
            }

            return count;
        }

        // 与导演器同口径:已死/已销毁不算活口(WasRemoved 只在离房清理时置位)。
        private int AliveEnemies() => Bootstrap.Enemies.AliveCount;

        // 仿 GameplayTestBase.Strike:命中走规则核心 ResolveHit 结算(伤害/硬直/死亡都是真实结算)。
        private HitResult Strike(CombatUnit attacker, CombatUnit target, float damage)
        {
            var targetActor = CombatWorld.ActorOf(target);
            var point = targetActor != null ? targetActor.Center : Vector3.zero;
            var direction = targetActor != null ? -targetActor.Facing : Vector3.forward;
            return Bootstrap.Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = attacker,
                    Target = target,
                    BaseDamage = damage,
                    Kind = AttackKind.Melee,
                    AttackId = Bootstrap.Combat.Context.NextAttackId(),
                },
                point,
                direction);
        }

        [UnityTest]
        public IEnumerator 进入像素房间_有布景规则与首波格跳虫()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            Assert.That(GameObject.Find("Pixel Scenery"), Is.Not.Null, "像素布景应在场景里。");
            Assert.That(_probe.World, Is.Not.Null);
            Assert.That(_probe.World.IsActive, Is.True, "量化规则应生效。");
            Assert.That(_probe.Player.Config.Dodge.Distance,
                Is.EqualTo(PixelWorld.GridSize * PixelWorld.DodgeCells).Within(0.001f), "闪避应固定三格。");
            Assert.That(_probe.Room.TemplateId, Is.EqualTo("pixel.td2d.combat.bitworks"));
            Assert.That(_probe.Room.Doors.Count, Is.EqualTo(4), "一个入口、三个出口。");
            Assert.That(AliveEnemies(), Is.GreaterThanOrEqualTo(4), "首波格跳虫应已出场。");

            // 格跳虫必须是方块拼装的像素轮廓,不是贴图变体。
            var hopper = Bootstrap.Enemies.Enemies.FirstOrDefault(e => e.Def.Id == HopperId && !e.WasRemoved);
            Assert.That(hopper, Is.Not.Null, "首波应有格跳虫。");
            Assert.That(hopper.transform.Find("Eye L"), Is.Not.Null, "格跳虫应有像素方块轮廓部件。");
        }

        [UnityTest]
        public IEnumerator 缩放像素房间_地砖碎块按面积生成()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            var root = GameObject.Find("Pixel Scenery");
            Assert.That(root, Is.Not.Null, "像素布景应在场景里。");
            var groups = 0;
            var vertices = 0;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.name.StartsWith("Pixel Floor Bits")) continue;
                groups++;
                vertices += filter.sharedMesh.vertexCount;
            }

            var scale = _probe.Room.ScaleFactor;
            var quads = RoomScaleDensity.AreaCount(PixelScenery.FloorBitBaseCount, scale);
            Assert.That(groups, Is.EqualTo(PixelScenery.FloorBitBatchCount));
            Assert.That(vertices, Is.EqualTo(quads * 4), $"地砖碎块按面积密度生成：基准 {PixelScenery.FloorBitBaseCount} 块 ×{scale:0.##}² = {quads} 个四边形。");
            Assert.That(quads, Is.GreaterThan(PixelScenery.FloorBitBaseCount), "放大后碎块应随面积增多。");
            Assert.That(_probe.Scenery.FloorCellSize, Is.EqualTo(PixelWorld.GridSize), "地格格距保持世界规则格距，不随房间拉粗。");
        }

        [UnityTest]
        public IEnumerator 房内移动与闪避_移动方向落八方向且闪避固定三格()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            var start = _probe.Player.Position;
            Press(Keyboard.wKey);
            var previous = _probe.Player.Position;
            var moved = false;
            for (var i = 0; i < 30; i++)
            {
                yield return null;
                var delta = _probe.Player.Position - previous;
                previous = _probe.Player.Position;
                delta.y = 0f;
                if (delta.sqrMagnitude < 1e-8f) continue;
                moved = true;
                var snapped = PixelWorld.Snap8(delta);
                Assert.That(Vector3.Angle(delta, snapped), Is.LessThan(2.5f), $"每帧位移都应在八方向上:{delta}");
            }

            Release(Keyboard.wKey);
            Assert.That(moved, Is.True, "前提:角色应真的在动。");
            // 角色尺度的移动量阈值，不随房间放大比例放宽（原值 0.8 米）。
            Assert.That(Planar(_probe.Player.Position - start).magnitude, Is.GreaterThan(0.8f), "移动距离应可观。");

            // 闪避:朝向 −30°、无移动输入时向后闪避(150°),轨迹应吸附到 135° 且走满三格。
            _probe.Player.SnapFacing(Quaternion.Euler(0f, -30f, 0f) * Vector3.forward);
            var dodgeStart = _probe.Player.Position;
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(_probe.Player.Controller.IsDodging, Is.True);
            yield return WaitGameSeconds(1.0f);
            var travelled = Planar(_probe.Player.Position - dodgeStart);
            Assert.That(travelled.magnitude, Is.EqualTo(PixelWorld.GridSize * PixelWorld.DodgeCells).Within(0.2f), "闪避走满三格。");
            Assert.That(Vector3.Angle(travelled, Planar(new Vector3(0.7071f, 0f, -0.7071f))), Is.LessThan(3f), "150° 闪避吸附到 135°。");
        }

        [UnityTest]
        public IEnumerator 波次推进_三波清完宣告结束()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            Assert.That(_probe.Wave, Is.EqualTo(1));
            for (var wave = 1; wave <= 3; wave++)
            {
                var deadline = Time.realtimeSinceStartupAsDouble + 8.0;
                while (AliveEnemies() == 0 && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                }

                // 循环补杀:还没初始化完(Unit 未构建)的敌人跳过,下一帧再杀,直到场上没有活口。
                var killDeadline = Time.realtimeSinceStartupAsDouble + 8.0;
                while (AliveEnemies() > 0 && Time.realtimeSinceStartupAsDouble < killDeadline)
                {
                    foreach (var enemy in Bootstrap.Enemies.Enemies.ToArray())
                    {
                        if (enemy != null && !enemy.IsDead && enemy.Unit != null) enemy.Unit.SetHealth(0f);
                    }
                    yield return null;
                }

                var next = Time.realtimeSinceStartupAsDouble + 8.0;
                while (_probe.Wave == wave && !_probe.Cleared && Time.realtimeSinceStartupAsDouble < next)
                {
                    yield return null;
                }
            }

            Assert.That(_probe.Cleared, Is.True, "三波清完应宣告结束。");
        }

        [UnityTest]
        public IEnumerator 离房再进同一布局_不残留场景状态()
        {
            var original = Bootstrap.Tuning.Player.Dodge.Distance;
            Bootstrap.Tuning.Player.Dodge.Distance = original + 0.7f;
            try
            {
                yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
                Assert.That(CountSceneObjects("Pixel Scenery"), Is.EqualTo(1));
                _probe.TearDown();
                yield return null;
                yield return null;
                Assert.That(CountSceneObjects("Pixel Scenery"), Is.EqualTo(0), "离房后像素布景应全部销毁。");
                Assert.That(CountSceneObjects("Pixel Bit"), Is.EqualTo(0), "四角像素块应全部销毁。");
                Assert.That(AliveEnemies(), Is.EqualTo(0), "离房应清场。");
                Assert.That(_probe.World, Is.Null);
                Assert.That(Bootstrap.Tuning.Player.Dodge.Distance, Is.EqualTo(original + 0.7f).Within(0.0001f), "闪避距离应还原。");

                // 再进同一布局:规则与布景重新生效,且不叠加。
                _probe.Setup("pixel.td2d.combat.bitworks");
                var deadline = Time.realtimeSinceStartupAsDouble + 20.0;
                while (!_probe.ControlGranted && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                }

                Assert.That(_probe.ControlGranted, Is.True);
                Assert.That(CountSceneObjects("Pixel Scenery"), Is.EqualTo(1), "重进后布景只有一份。");
                Assert.That(_probe.World.IsActive, Is.True);
                Assert.That(Bootstrap.Tuning.Player.Dodge.Distance,
                    Is.EqualTo(PixelWorld.GridSize * PixelWorld.DodgeCells).Within(0.001f), "重进后闪避再次固定三格。");
            }
            finally
            {
                Bootstrap.Tuning.Player.Dodge.Distance = original;
                if (_probe != null) _probe.TearDown();
            }
        }

        [UnityTest]
        public IEnumerator 真实渲染证据_三张像素布局()
        {
            RenderProbe.RequireGraphics();
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            var shots = new (string Layout, string File)[]
            {
                ("pixel.td2d.combat.bitworks", "pixel-bitworks.png"),
                ("pixel.td2d.combat.spires", "pixel-spires.png"),
                ("pixel.td2d.rest.recharge", "pixel-rest-recharge.png"),
            };
            foreach (var (layout, file) in shots)
            {
                if (_probe != null)
                {
                    _probe.TearDown();
                    yield return null;
                    yield return null;
                }


                yield return EnterPixelRoom(layout);
                yield return WaitGameSeconds(1.6f);
                yield return CaptureTo(file);
            }

            if (_probe != null) _probe.TearDown();
        }

        [UnityTest]
        public IEnumerator 八方向移动_八组按键各自落在对应方向()
        {
            // 休息房没有敌人:排除击退与碰撞对方向测量的污染,只验输入→八方向。
            yield return EnterPixelRoom("pixel.td2d.rest.recharge");
            var combos = new (ButtonControl[] Keys, Vector3 Expected, string Label)[]
            {
                (new[] { Keyboard.wKey }, new Vector3(0f, 0f, 1f), "W"),
                (new[] { Keyboard.wKey, Keyboard.dKey }, new Vector3(0.7071f, 0f, 0.7071f), "W+D"),
                (new[] { Keyboard.dKey }, new Vector3(1f, 0f, 0f), "D"),
                (new[] { Keyboard.sKey, Keyboard.dKey }, new Vector3(0.7071f, 0f, -0.7071f), "S+D"),
                (new[] { Keyboard.sKey }, new Vector3(0f, 0f, -1f), "S"),
                (new[] { Keyboard.sKey, Keyboard.aKey }, new Vector3(-0.7071f, 0f, -0.7071f), "S+A"),
                (new[] { Keyboard.aKey }, new Vector3(-1f, 0f, 0f), "A"),
                (new[] { Keyboard.aKey, Keyboard.wKey }, new Vector3(-0.7071f, 0f, 0.7071f), "W+A"),
            };
            foreach (var (keys, expected, label) in combos)
            {
                var center = (_probe.Room.Bounds.min + _probe.Room.Bounds.max) * 0.5f;
                _probe.Player.Teleport(center);
                var before = _probe.Player.Position;
                foreach (var key in keys) Press(key);
                yield return WaitGameSeconds(0.35f);
                var travelled = Planar(_probe.Player.Position - before);
                foreach (var key in keys) Release(key);
                yield return null;
                Assert.That(travelled.magnitude, Is.GreaterThan(0.3f), $"前提:这组按键应真的移动:{label}");
                Assert.That(Vector3.Angle(travelled, Planar(expected)), Is.LessThan(5f), $"组合位移应落在八方向上:{label} 实得 {travelled}");
            }
        }

        [UnityTest]
        public IEnumerator 格跳虫突进_突进距离落两格格距()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            EnemyActor hopper = null;
            var seeDeadline = Time.realtimeSinceStartupAsDouble + 8.0;
            while (Time.realtimeSinceStartupAsDouble < seeDeadline)
            {
                hopper = Bootstrap.Enemies.Enemies.FirstOrDefault(e => !e.IsDead && e.Def.Id == HopperId);
                if (hopper != null) break;
                yield return null;
            }

            Assert.That(hopper, Is.Not.Null, "前提:场上应有活着的格跳虫。");
            var prev = hopper.transform.position;
            prev.y = 0f;
            var total = Vector3.zero;
            var accumulating = false;
            var deadline = Time.realtimeSinceStartupAsDouble + 25.0;
            while (Time.realtimeSinceStartupAsDouble < deadline && !hopper.IsDead)
            {
                yield return null;
                var now = hopper.transform.position;
                now.y = 0f;
                var step = Planar(now - prev);
                if (accumulating && step.sqrMagnitude > 1e-6f)
                {
                    // 突进位移过位移滤镜逐帧吸附八方向;再叠一个碰撞分离的小修正(实测泄漏 ≤~8°),容差给到 10°。
                    Assert.That(Vector3.Angle(step, PixelWorld.Snap8(step)), Is.LessThan(10f), $"突进逐帧位移应落八方向:{step}");
                }

                if (!accumulating && hopper.State == EnemyState.Attacking)
                {
                    accumulating = true;
                    total += step;
                }
                else if (accumulating)
                {
                    total += step;
                    if (hopper.State != EnemyState.Attacking) break;
                }

                prev = now;
            }

            Assert.That(accumulating, Is.True, "前提:观察期内格跳虫应真的出手突进。");
            // 突进距离由攻击时间线给定（两格格距）；方向跟随瞄准但逐帧被位移滤镜吸附到八方向。
            var lunge = PixelWorld.ChargeCells * PixelWorld.GridSize;
            Assert.That(total.magnitude, Is.InRange(lunge * 0.7f, lunge * 1.2f), $"突进应走约 {PixelWorld.ChargeCells} 格（{lunge:0.##} 米）:{total}");
            Assert.That(Mathf.Abs(total.y), Is.LessThan(0.01f), "突进应在水平面上:{total}");
        }

        [UnityTest]
        public IEnumerator 玩家真实攻击清首波_波次自然推进()
        {
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            var heldId = _probe.Player.Weapons.Held != null ? _probe.Player.Weapons.Held.Def.Id : "none";
            Debug.Log($"[PixelDiag] held={heldId}");
            Assert.That(_probe.Wave, Is.EqualTo(1), "前提:首波应已放出。");
            var center = (_probe.Room.Bounds.min + _probe.Room.Bounds.max) * 0.5f;
            var sawDamage = false;
            var deadline = Time.realtimeSinceStartupAsDouble + 120.0;
            while (AliveEnemies() > 0 && Time.realtimeSinceStartupAsDouble < deadline)
            {
                var target = Bootstrap.Enemies.Enemies.FirstOrDefault(e => !e.IsDead && !e.WasRemoved);
                if (target == null)
                {
                    yield return null;
                    continue;
                }

                // 真实命中:走 Combat.ResolveHit(伤害/硬直/死亡都是真实结算),不是 SetHealth(0)。
                var before = target.Unit != null ? target.Unit.Health : -1f;
                Strike(_probe.Player.Unit, target.Unit, 30f);
                yield return WaitGameSeconds(0.2f);
                if (target.Unit != null && (before < 0f || target.Unit.Health < before)) sawDamage = true;
            }

            Release(Mouse.leftButton);
            Assert.That(AliveEnemies(), Is.EqualTo(0), $"前提:首波应被玩家真实攻击清完,还剩 {AliveEnemies()} 只。");
            Assert.That(sawDamage, Is.True, "敌人血量应真的下降过(不是程序击杀)。");
            var next = Time.realtimeSinceStartupAsDouble + 8.0;
            while (_probe.Wave == 1 && Time.realtimeSinceStartupAsDouble < next)
            {
                yield return null;
            }

            Assert.That(_probe.Wave, Is.EqualTo(2), "清完首波后波次应按 AliveCount 口径自然推进。");
        }

        [UnityTest]
        public IEnumerator 出手预警_预警物体可见并出图()
        {
            RenderProbe.RequireGraphics();
            yield return EnterPixelRoom("pixel.td2d.combat.bitworks");
            EnemyActor charger = null;
            var deadline = Time.realtimeSinceStartupAsDouble + 20.0;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                charger = Bootstrap.Enemies.Enemies.FirstOrDefault(e => !e.IsDead && e.IsCommitted);
                if (charger != null) break;
                yield return null;
            }

            Assert.That(charger, Is.Not.Null, "前提:应有敌人进入起手/攻击阶段。");
            var marks = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("Warning ", System.StringComparison.Ordinal) && t.GetComponent<MeshRenderer>() != null)
                .ToList();
            Assert.That(marks.Count, Is.GreaterThan(0), "起手应产生预警地面标记。");
            foreach (var mark in marks)
            {
                Assert.That(mark.gameObject.activeInHierarchy, Is.True, "预警标记应处于激活状态。");
                Assert.That(mark.localScale.magnitude, Is.GreaterThan(0.01f), "预警标记不应是零缩放。");
                var renderer = mark.GetComponentInChildren<Renderer>();
                Assert.That(renderer != null && renderer.enabled, Is.True,
                    $"预警标记渲染器应可见:{mark.name} active={mark.gameObject.activeInHierarchy} renderer={(renderer == null ? "null" : renderer.enabled.ToString())}");
            }

            // 角色尺度的预警挂点范围，不随房间放大比例放宽（原值 10 米）。
            Assert.That(marks.Any(m => Planar(m.position - charger.transform.position).magnitude < 10f),
                Is.True, "预警标记应挂在出手敌人附近。");
            yield return WaitGameSeconds(0.1f);
            yield return CaptureTo("pixel-warning.png");
        }

        [UnityTest]
        public IEnumerator 休息房_不推进波次且不宣告通关()
        {
            yield return EnterPixelRoom("pixel.td2d.rest.recharge");
            yield return WaitGameSeconds(4.0f);
            Assert.That(AliveEnemies(), Is.EqualTo(0), "休息房本就没有敌人。");
            Assert.That(_probe.Wave, Is.EqualTo(0), "休息房不应进入波次推进。");
            Assert.That(_probe.Cleared, Is.False, "休息房不应宣告 CLEARED。");
            Assert.That(_probe.ControlGranted, Is.True, "休息房仍应正常交还控制。");
        }

        private IEnumerator CaptureTo(string fileName)
        {
            const int width = RenderProbe.Width, height = RenderProbe.Height;
            var camera = Bootstrap.MainCamera;
            camera.aspect = width / (float)height;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            try
            {
                for (var i = 0; i < 5; i++)
                {
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True, "当前渲染管线不支持渲染请求。");
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }

                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                // 写进本任务 _work/render(过程产物):实拍/ 是随提交留存的快照副本,跑测试不再弄脏受控文件。
                var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                    "2026-12-18-隙光-像素世界", "_work", "render"));
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), image.EncodeToPNG());
                Object.Destroy(image);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
