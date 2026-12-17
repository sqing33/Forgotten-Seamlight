using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 铅笔素描场景的真实渲染画面:三张战斗房各拍放大前(1:1)与放大后(×5)的总览与越肩游玩视角,
    /// 证明石墨排线、纸底与按面积生成的布景在画面里成立且放大后不空旷。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -Graphics -TestFilter SketchSceneShot。
    /// </summary>
    public sealed class SketchSceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_SKETCH_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Sketch"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        [UnityTest]
        public IEnumerator Classroom_ShowsGraphiteLook_ScaledAndUnscaled() => Shoot(SketchLayoutTests.LayoutIds[0], 300f);

        [UnityTest]
        public IEnumerator Rooftop_ShowsGraphiteLook_ScaledAndUnscaled() => Shoot(SketchLayoutTests.LayoutIds[1], 600f);

        [UnityTest]
        public IEnumerator Bleachers_ShowsGraphiteLook_ScaledAndUnscaled() => Shoot(SketchLayoutTests.LayoutIds[2], 900f);

        private IEnumerator Shoot(string templateId, float originX)
        {
            RenderProbe.RequireGraphics();
            var scaled = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(templateId)).Layout;
            yield return ShootRoom(templateId, scaled, originX, "x5");
            var raw = RoomTestSupport.LoadLayout(templateId);
            yield return ShootRoom(templateId, raw, originX + 400f, "x1");
        }

        private IEnumerator ShootRoom(string templateId, RoomLayout layout, float originX, string tag)
        {
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            try
            {
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                using var world = new SketchWorld(Bootstrap, room, Player, layout);
                Bootstrap.Enemies.BindRoom(room);
                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);

                // 场里放几只共享敌人池的基础敌人,画面里才有敌我对照与炭笔擦痕。
                var spawns = room.EnemySpawns;
                for (var i = 0; i < spawns.Count && i < 4; i++)
                {
                    Bootstrap.Enemies.Spawn(i % 2 == 0 ? "enemy.chaser" : "enemy.shooter", spawns[i].Position);
                }

                yield return WaitFrames(24);
                yield return SaveShot(Bootstrap.MainCamera, templateId + "-" + tag + "-gameplay");

                // 高位总览:临时相机读整张布局,高度随房间尺寸调整。
                var overview = new GameObject("Sketch Overview Camera");
                var camera = overview.AddComponent<Camera>();
                var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                overview.AddComponent(urpType);
                camera.fieldOfView = 50f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = SketchWorld.PaperBackdrop;
                camera.farClipPlane = 2000f;
                var center = room.Bounds.center;
                var height = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z) * 0.72f + 8f;
                camera.transform.position = center + new Vector3(0f, height, -height * 0.62f);
                camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
                yield return RenderProbe.Capture(camera, frame => SavePixels(templateId + "-" + tag + "-overview", frame.Pixels));
                UnityEngine.Object.Destroy(overview);

                Bootstrap.Enemies.Clear();
                yield return WaitFrames(5);
            }
            finally
            {
                room.Dispose();
            }

            yield return null;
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
            var path = Path.Combine(directory, "sketch-" + name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][Sketch] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
