using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 黏土场景的真实渲染画面:黏土全部 7 张模板各拍 4 张——放大前(1:1)与放大后(×5)的布局总览、
    /// 放大前与放大后的真实游玩视角(越肩或第一人称)。证明按面积/周长生成的泥陶布景与 ×5 布局在画面里
    /// 不空旷、地面贴图不变粗;首领/起始/休整房同时展示非战斗房不被加中场掩体簇。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -TestFilter ClaySceneShot -Graphics。
    /// 输出目录默认 artifacts/screenshots/Clay,可用环境变量 SHARDS_CLAY_DIR 覆盖。
    /// </summary>
    public sealed class ClaySceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_CLAY_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Clay"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private Material ResolveStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        [UnityTest]
        public IEnumerator Kiln_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.ots.combat.kiln", "kiln");

        [UnityTest]
        public IEnumerator Press_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.ots.combat.press", "press");

        [UnityTest]
        public IEnumerator Workshop_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.fp.combat.workshop", "workshop");

        [UnityTest]
        public IEnumerator Shelf_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.fp.combat.shelf", "shelf");

        [UnityTest]
        public IEnumerator Soften_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.ots.rest.soften", "soften");

        [UnityTest]
        public IEnumerator Kilnyard_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.ots.start.kilnyard", "kilnyard");

        [UnityTest]
        public IEnumerator Kilnhall_OverviewAndGameplay_BeforeAndAfterScale() => ShootTemplate("clay.fp.boss.kilnhall", "kilnhall");

        private IEnumerator ShootTemplate(string id, string shortName)
        {
            RenderProbe.RequireGraphics();
            var raw = ClayLayouts.RawLayout(id);
            var template = ClayLayouts.Resolve(id) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, id + " 应是布局模板");
            var scaled = template.Layout;
            Assert.That(raw.ScaleFactor, Is.EqualTo(1f), id + " 放大前应为 1:1");
            Assert.That(scaled.ScaleFactor, Is.EqualTo(5f), id + " 放大后应为 ×5");

            // 两个房间原点按模板尺寸错开,不写死固定世界坐标。
            var rawOriginX = raw.Arena.Size.x + 100f;
            var scaledOriginX = rawOriginX + raw.Arena.Size.x + 80f;
            yield return ShootRoom(id, raw, rawOriginX, "1x", shortName);
            yield return ShootRoom(id, scaled, scaledOriginX, "5x", shortName);
        }

        private IEnumerator ShootRoom(string id, RoomLayout layout, float originX, string tag, string shortName)
        {
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = ResolveStyle,
            });
            try
            {
                if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                using (var world = new ClayWorld(Bootstrap, room, layout, 11UL))
                {
                    ClayWorld.ConfigureCamera(Bootstrap.MainCamera);
                    yield return WaitFrames(3);
                    yield return Overview(room, "clay-" + shortName + "-overview-" + tag);

                    Bootstrap.Enemies.BindRoom(room);
                    Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                    ClayWorld.ConfigureCamera(Bootstrap.MainCamera);
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);

                    var spawns = room.EnemySpawns;
                    for (var i = 0; i < spawns.Count && i < 3; i++)
                    {
                        Bootstrap.Enemies.Spawn("enemy.clay_lump", spawns[i].Position);
                    }

                    yield return WaitFrames(24);
                    yield return SaveShot(Bootstrap.MainCamera, "clay-" + shortName + "-gameplay-" + tag);
                    Debug.Log($"[Shards][Clay] shot {id} tag={tag} scale={room.ScaleFactor} bounds={room.Bounds.size} " +
                        $"clusters={layout.MidfieldClusters.Count}/{world.MidfieldClustersUsed} props={world.DecorationCount} " +
                        $"mounds={world.MoundCount} batches={world.BatchCount} view={room.ViewMode}");

                    Bootstrap.Enemies.Clear();
                    yield return WaitFrames(5);
                }
            }
            finally
            {
                if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
                Views.Exit();
                room.Dispose();
            }

            yield return null;
        }

        private static IEnumerator Overview(Room room, string name)
        {
            var overview = new GameObject("Clay Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            camera.farClipPlane = 4000f;
            var center = room.Bounds.center;
            var span = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            var height = room.Bounds.max.y + span * 0.72f;
            camera.transform.position = new Vector3(center.x, height, center.z - span * 0.92f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
            UnityEngine.Object.Destroy(overview);
        }

        private static IEnumerator SaveShot(Camera camera, string name)
        {
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
        }

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][Clay] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
