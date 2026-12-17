using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 水彩场景的真实渲染画面:每张水彩战斗房拍三张——放大前(1:1)布局总览、放大后(×5)布局总览、放大后的越肩实拍。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -TestFilter WatercolorSceneShot -Graphics。
    /// 输出目录默认 artifacts/screenshots/Watercolor,可用环境变量 SHARDS_WATERCOLOR_DIR 覆盖。
    /// </summary>
    public sealed class WatercolorSceneShotTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private static readonly string[] TemplateIds = WatercolorPlaytest.TemplateIds;

        private static readonly string[] EnemyIds =
        {
            "enemy.chaser", "enemy.shooter", "enemy.charger", "enemy.fluff",
        };

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_WATERCOLOR_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Watercolor"));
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

        private IEnumerator ShootTemplate(string id, string shortName, float rawX, float scaledX)
        {
            RenderProbe.RequireGraphics();
            var style = Bootstrap.Rendering.Style;
            style.SetProfile(WatercolorStyles.Profile);
            if (Bootstrap.MainCamera != null) style.ConfigureCamera(Bootstrap.MainCamera);
            try
            {
                // ---- 放大前(1:1)布局总览 ----
                var raw = RoomTestSupport.LoadLayout(id);
                using (var plain = RoomBuilder.Build(raw, new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * rawX, Style = ResolveStyle,
                }))
                using (var plainWorld = new WatercolorWorld(Bootstrap, plain, null, 11UL))
                {
                    yield return WaitFrames(3);
                    yield return Overview(plain, "watercolor-" + shortName + "-overview-1x");
                    Debug.Log($"[Shards][Watercolor] shot {id} scale=1 decorations={plainWorld.DecorationCount}");
                }

                // ---- 放大后(×5)布局总览 + 越肩实拍 ----
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                Assert.That(template.Layout.ScaleFactor, Is.EqualTo(Factor));
                using (var scaled = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * scaledX, Style = ResolveStyle,
                }))
                using (var scaledWorld = new WatercolorWorld(Bootstrap, scaled, template.Layout, 11UL))
                {
                    yield return WaitFrames(3);
                    yield return Overview(scaled, "watercolor-" + shortName + "-overview-5x");

                    if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
                    Bootstrap.Enemies.BindRoom(scaled);
                    SpawnPlayer(Views, scaled.PlayerSpawn, scaled.PlayerSpawnYaw);
                    Views.Enter(ViewModeId.OverTheShoulder, scaled.CreateViewContext(Player));
                    if (Bootstrap.MainCamera != null) style.ConfigureCamera(Bootstrap.MainCamera);
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);

                    var spawns = scaled.EnemySpawns;
                    for (var i = 0; i < spawns.Count && i < 6; i++)
                    {
                        Bootstrap.Enemies.Spawn(EnemyIds[i % EnemyIds.Length], spawns[i].Position);
                    }

                    yield return WaitFrames(24);
                    yield return SaveShot(Bootstrap.MainCamera, "watercolor-" + shortName + "-ots-5x");
                    Debug.Log($"[Shards][Watercolor] shot {id} scale={scaled.ScaleFactor} bounds={scaled.Bounds.size} decorations={scaledWorld.DecorationCount} batches={scaledWorld.BatchCount}");
                }

                if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
                Views.Exit();
                Bootstrap.Enemies.Clear();
                yield return null;
            }
            finally
            {
                style.SetProfile(WorldStyles.CreatePastoral());
            }
        }

        private static IEnumerator Overview(Room room, string name)
        {
            var overview = new GameObject("Watercolor Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            var center = room.Bounds.center;
            var span = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            camera.transform.position = new Vector3(center.x, room.Bounds.max.y + span * 0.72f, center.z - span * 0.92f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
            UnityEngine.Object.Destroy(overview);
        }

        [UnityTest]
        public IEnumerator Rainpark_OverviewBeforeAfter_AndOverShoulderShot() =>
            ShootTemplate("watercolor.ots.combat.rainpark", "rainpark", 200f, 1800f);

        [UnityTest]
        public IEnumerator Lotuswalk_OverviewBeforeAfter_AndOverShoulderShot() =>
            ShootTemplate("watercolor.ots.combat.lotuswalk", "lotuswalk", 200f, 2600f);

        [UnityTest]
        public IEnumerator Teahill_OverviewBeforeAfter_AndOverShoulderShot() =>
            ShootTemplate("watercolor.ots.combat.teahill", "teahill", 200f, 3400f);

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
            Debug.Log($"[Shards][Watercolor] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
