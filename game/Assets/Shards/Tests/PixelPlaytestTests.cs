using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using UnityEngine;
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
        public IEnumerator 房内移动与闪避_都落在八方向格距上()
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
                var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                    "2026-12-17-隙光-像素场景", "交付实拍"));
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
