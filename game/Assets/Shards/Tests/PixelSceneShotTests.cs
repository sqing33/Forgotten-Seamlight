using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Shards.Tests
{
    /// <summary>
    /// 像素场景的真实渲染画面：每张像素模板拍四张——放大前(1:1)布局总览、放大后(×5)布局总览、
    /// 放大前(1:1)俯视实拍、放大后(×5)俯视实拍。
    /// 需要图形设备：pwsh tools/unity.ps1 playmode -TestFilter PixelSceneShotTests -Graphics。
    /// 输出目录默认 2026-12-18-隙光-像素世界/实拍，可用环境变量 SHARDS_PIXEL_DIR 覆盖。
    /// </summary>
    public sealed class PixelSceneShotTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private static readonly (string Id, string Short, float RawOriginX, float ScaledOriginX)[] Templates =
        {
            ("pixel.td2d.combat.bitworks", "bitworks", 300f, 1800f),
            ("pixel.td2d.combat.spires", "spires", 300f, 1800f),
            ("pixel.td2d.rest.recharge", "recharge", 300f, 1800f),
        };

        private static readonly string[] EnemyIds =
        {
            "enemy.pixel_gridhopper", "enemy.pixel_gridhopper", "enemy.shooter", "enemy.pixel_gridhopper",
        };

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_PIXEL_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "2026-12-18-隙光-像素世界", "实拍"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        [UnityTest]
        public IEnumerator Bitworks_OverviewAndGameplay_BeforeAndAfterScale() =>
            Shoot(Templates[0].Id, Templates[0].Short, Templates[0].RawOriginX, Templates[0].ScaledOriginX);

        [UnityTest]
        public IEnumerator Spires_OverviewAndGameplay_BeforeAndAfterScale() =>
            Shoot(Templates[1].Id, Templates[1].Short, Templates[1].RawOriginX, Templates[1].ScaledOriginX);

        [UnityTest]
        public IEnumerator Recharge_OverviewAndGameplay_BeforeAndAfterScale() =>
            Shoot(Templates[2].Id, Templates[2].Short, Templates[2].RawOriginX, Templates[2].ScaledOriginX);

        private IEnumerator Shoot(string id, string shortName, float rawX, float scaledX)
        {
            RenderProbe.RequireGraphics();

            // ---- 放大前 1:1 ----
            var raw = RoomTestSupport.LoadLayout(id);
            var plainRoom = RoomBuilder.Build(raw, new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * rawX });
            PixelScenery plainScenery = null;
            try
            {
                plainScenery = new PixelScenery(plainRoom, PixelWorld.GridSize, raw);
                yield return WaitFrames(3);
                yield return Overview(plainRoom, "pixel-" + shortName + "-overview-1x");
                yield return Gameplay(plainRoom, "pixel-" + shortName + "-gameplay-1x");
                Debug.Log($"[Shards][Pixel][Shot] {id} scale=1 bounds={plainRoom.Bounds.size.x:0}x{plainRoom.Bounds.size.z:0} " +
                          $"floorCell={plainScenery.FloorCellSize:0.###} floorTiles={plainScenery.FloorTileCount} decorations={plainScenery.DecorationCount}");
            }
            finally
            {
                plainScenery?.Dispose();
                plainRoom.Dispose();
            }

            // ---- 放大后 ×5 ----
            var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, id + " 应在共享模板池中");
            Assert.That(template.Layout.ScaleFactor, Is.EqualTo(Factor));
            var scaledRoom = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * scaledX });
            PixelScenery scaledScenery = null;
            try
            {
                scaledScenery = new PixelScenery(scaledRoom, PixelWorld.GridSize, template.Layout);
                yield return WaitFrames(3);
                yield return Overview(scaledRoom, "pixel-" + shortName + "-overview-5x");
                yield return Gameplay(scaledRoom, "pixel-" + shortName + "-gameplay-5x");
                Debug.Log($"[Shards][Pixel][Shot] {id} scale={scaledRoom.ScaleFactor} bounds={scaledRoom.Bounds.size.x:0}x{scaledRoom.Bounds.size.z:0} " +
                          $"floorCell={scaledScenery.FloorCellSize:0.###} floorTiles={scaledScenery.FloorTileCount} decorations={scaledScenery.DecorationCount}");
            }
            finally
            {
                scaledScenery?.Dispose();
                scaledRoom.Dispose();
            }

            yield return null;
        }

        private IEnumerator Gameplay(Room room, string name)
        {
            if (Player != null) Object.Destroy(Player.gameObject);
            yield return null;
            Views.Exit();
            Bootstrap.Enemies.Clear();
            yield return null;

            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(ViewModeId.TopDown2D, room.CreateViewContext(Player));
            yield return WaitFrames(5);

            var spawns = room.EnemySpawns.OrderBy(s => (s.Position - room.PlayerSpawn).sqrMagnitude).ToList();
            for (var i = 0; i < spawns.Count && i < 4; i++)
            {
                Bootstrap.Enemies.Spawn(EnemyIds[i % EnemyIds.Length], spawns[i].Position);
            }

            yield return WaitFrames(20);
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => SavePixels(name, frame.Pixels));

            Bootstrap.Enemies.Clear();
            if (Player != null) Object.Destroy(Player.gameObject);
            Views.Exit();
            yield return null;
        }

        private static IEnumerator Overview(Room room, string name)
        {
            var overview = new GameObject("Pixel Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.06f, 0.065f, 0.12f, 1f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            var center = room.Bounds.center;
            var size = room.Bounds.size;
            const float aspect = RenderProbe.Width / (float)RenderProbe.Height;
            camera.orthographicSize = Mathf.Max(size.z * 0.5f, size.x * 0.5f / aspect) * 1.06f;
            camera.transform.position = new Vector3(center.x, center.y + 100f, center.z);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
            Object.Destroy(overview);
        }

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.Destroy(texture);
            Debug.Log($"[Shards][Pixel] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
