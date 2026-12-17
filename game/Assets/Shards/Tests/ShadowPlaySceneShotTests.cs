using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Combat;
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
    /// 皮影戏场景实拍(需要图形设备):每个战斗房模板在「放大前基础尺寸」与「×5 放大后」各拍
    /// 高位布局总览与越肩入场视角,均挂上 ShadowPlayWorld(暖色幕布、剪影、灯笼光晕)出图。
    /// 输出到 SHARDS_SHADOWPLAY_DIR 或 artifacts/screenshots/ShadowPlay。
    /// </summary>
    public sealed class ShadowPlaySceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_SHADOWPLAY_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "ShadowPlay"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private IEnumerator ShootMap(string templateId, string shortName, float originX, bool scaled)
        {
            RenderProbe.RequireGraphics();
            RoomLayout layout;
            if (scaled)
            {
                var template = Bootstrap.RoomTemplates.Find(templateId) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, templateId + " 应在模板池里");
                layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), templateId + " 放大后比例应为 5");
            }
            else
            {
                layout = RoomTestSupport.LoadLayout(templateId);
                Assert.That(layout.ScaleFactor, Is.EqualTo(1f).Within(0.001f), templateId + " 基础布局应为 1 倍");
            }

            using var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, templateId + ": " + RoomTestSupport.Describe(issues));
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            using var world = new ShadowPlayWorld(Bootstrap, room, Player, 7UL);
            Bootstrap.MainCamera.clearFlags = CameraClearFlags.Skybox;
            yield return WaitFrames(12);

            var prefix = shortName + (scaled ? "-scaled" : "-base");
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => SavePixels(prefix + "-ots-entry", frame.Pixels));

            // 高位布局总览:机位随场地最大边长等比拉远,放大前后构图一致。
            var span = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            var lookAt = room.Bounds.center;
            var overview = new GameObject("ShadowPlay Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.transform.position = lookAt + new Vector3(0f, span * 0.62f, -span * 0.95f);
            camera.transform.rotation = Quaternion.LookRotation(lookAt - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(prefix + "-overview", frame.Pixels));
            Object.Destroy(overview);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StageBackstage_Base_Shots() => ShootMap("shadowplay.ots.combat.stage-backstage", "stage-backstage", 300f, false);

        [UnityTest]
        public IEnumerator StageBackstage_Scaled_Shots() => ShootMap("shadowplay.ots.combat.stage-backstage", "stage-backstage", 300f, true);

        [UnityTest]
        public IEnumerator LanternCorridor_Base_Shots() => ShootMap("shadowplay.ots.combat.lantern-corridor", "lantern-corridor", 300f, false);

        [UnityTest]
        public IEnumerator LanternCorridor_Scaled_Shots() => ShootMap("shadowplay.ots.combat.lantern-corridor", "lantern-corridor", 300f, true);

        [UnityTest]
        public IEnumerator PropVault_Base_Shots() => ShootMap("shadowplay.ots.combat.prop-vault", "prop-vault", 300f, false);

        [UnityTest]
        public IEnumerator PropVault_Scaled_Shots() => ShootMap("shadowplay.ots.combat.prop-vault", "prop-vault", 300f, true);

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, "shadowplay-" + name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.Destroy(texture);
            Debug.Log($"[Shards][ShadowPlay] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024), "截图应写入磁盘: " + path);
        }
    }
}
