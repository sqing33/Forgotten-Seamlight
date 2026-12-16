using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 浮世绘场景的真实渲染画面:每张地图截越肩游玩视角与高位总览,
    /// 礁岸再加预告与扫过两张,证明巨浪预警和浪头在画面里。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -Graphics。
    /// </summary>
    public sealed class UkiyoSceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_UKIYO_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Ukiyo"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private Room BuildUkiyo(string templateId, float originX)
        {
            var layout = ((LayoutRoomTemplate)UkiyoLayouts.Resolve(templateId)).Layout;
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(
                    Shards.Game.Rendering.Style.StyleSlot.Ground),
            });
        }

        private IEnumerator ShootMap(string templateId, float originX, bool withWavePhases)
        {
            RenderProbe.RequireGraphics();
            using var room = BuildUkiyo(templateId, originX);
            UkiyoContent.ApplyTo(Combat.Content, UkiyoContent.Load(GameContent.DefaultDataDirectory));
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            // 木版布景与巨浪先摆好:游玩、总览、预警几张图都要浮世绘配色与同一个波向。
            using var wave = new UkiyoWave(Bootstrap, room, 23UL);
            wave.SelectHeading(Vector3.back);
            Bootstrap.MainCamera.clearFlags = CameraClearFlags.Skybox;

            // 场里放几只原生敌人,画面里才有敌我对比。
            var spawns = room.EnemySpawns;
            for (var i = 0; i < spawns.Count && i < 5; i++)
            {
                Bootstrap.Enemies.Spawn(
                    i % 2 == 0 ? UkiyoContent.ReefbackId : UkiyoContent.CrestletId,
                    spawns[i].Position);
            }

            yield return WaitFrames(20);
            yield return SaveShot(Bootstrap.MainCamera, templateId + "-gameplay");

            // 高位总览:临时相机读整张布局。新相机要补 URP 的相机数据才走得了渲染请求。
            var overview = new GameObject("Ukiyo Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            var center = room.Bounds.center;
            camera.transform.position = center + new Vector3(0f, 30f, -36f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(templateId + "-overview", frame.Pixels));
            UnityEngine.Object.Destroy(overview);

            if (withWavePhases)
            {
                // 让巨浪从北岸扫向玩家面朝的方向:警示带与浪头都落在越肩镜头里。
                wave.BeginWarning();
                for (var i = 0; i < 40; i++)
                {
                    wave.Tick(Time.deltaTime);
                    yield return null;
                }
                yield return SaveShot(Bootstrap.MainCamera, templateId + "-warning");

                // 预告期间再补一张高位总览:警示带与隆起的浪头在高处最清楚。
                var warnOverview = new GameObject("Ukiyo Warning Overview");
                var warnCam = warnOverview.AddComponent<Camera>();
                var warnUrType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                warnOverview.AddComponent(warnUrType);
                warnCam.fieldOfView = 50f;
                warnCam.transform.position = room.Bounds.center + new Vector3(0f, 30f, -36f);
                warnCam.transform.rotation =
                    Quaternion.LookRotation(room.Bounds.center - warnCam.transform.position, Vector3.up);
                yield return RenderProbe.Capture(warnCam, frame => SavePixels(templateId + "-warning-overview", frame.Pixels));
                UnityEngine.Object.Destroy(warnOverview);
                wave.BeginSweep();
                for (var i = 0; i < 240 && wave.FrontProgress < 0.4f; i++)
                {
                    wave.Tick(Time.deltaTime);
                    yield return null;
                }
                yield return SaveShot(Bootstrap.MainCamera, templateId + "-sweep");
            }

            // 离房不残留的实拍:拆掉巨浪与木版布景后再拍一张总览,画面应回到房间裸几何。
            wave.Dispose();
            yield return WaitFrames(10);
            var clean = new GameObject("Ukiyo Clean Overview");
            var cleanCam = clean.AddComponent<Camera>();
            var cleanUrType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            clean.AddComponent(cleanUrType);
            cleanCam.fieldOfView = 50f;
            cleanCam.transform.position = room.Bounds.center + new Vector3(0f, 30f, -36f);
            cleanCam.transform.rotation =
                Quaternion.LookRotation(room.Bounds.center - cleanCam.transform.position, Vector3.up);
            yield return RenderProbe.Capture(cleanCam, frame => SavePixels(templateId + "-dispose-overview", frame.Pixels));
            UnityEngine.Object.Destroy(clean);

            yield return null;
        }

        [UnityTest]
        public IEnumerator Reefshore_WarningAndSweepAreVisible() => ShootMap("ukiyo.ots.combat.reefshore", 300f, true);

        [UnityTest]
        public IEnumerator Tideterminate_LayoutIsReadable() => ShootMap("ukiyo.ots.combat.tideterminate", 340f, false);

        [UnityTest]
        public IEnumerator Harbor_LayoutIsReadable() => ShootMap("ukiyo.ots.combat.harbor", 380f, false);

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
            var path = Path.Combine(directory, "ukiyo-" + name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][Ukiyo] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
