using System;
using System.Collections;
using System.Collections.Generic;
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
    /// 浮世绘场景的真实渲染画面:每张地图(含休整房)拍放大前(1:1)与放大后(×5)的布局总览和越肩实拍,
    /// 礁岸在 ×5 下再加预告与扫过两张,证明巨浪预警和浪头在放大后的画面里仍然清楚。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -TestFilter UkiyoSceneShotTests -Graphics。
    /// </summary>
    public sealed class UkiyoSceneShotTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_UKIYO_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Ukiyo"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private Material GroundStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(
            Shards.Game.Rendering.Style.StyleSlot.Ground);

        private void ClearActors()
        {
            if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
            Views.Exit();
            Bootstrap.Enemies.Clear();
        }

        private IEnumerator ShootTemplate(string templateId, string shortName, bool withWavePhases)
        {
            RenderProbe.RequireGraphics();
            UkiyoContent.ApplyTo(Combat.Content, UkiyoContent.Load(GameContent.DefaultDataDirectory));

            // 放大前(1:1):直接搭原始布局。两个镜头的原点按场地宽度推算并留出间距,避免放大后的房间重叠。
            var raw = RoomTestSupport.LoadLayout(templateId);
            Assert.That(raw.ScaleFactor, Is.EqualTo(1f), templateId + " 基准布局应为 1:1");
            var rawOrigin = 300f;
            var scaledOrigin = rawOrigin + (raw.Arena.Size.x + raw.Arena.Size.x * Factor) * 0.5f + 160f;
            yield return ShootLayout(raw, rawOrigin, shortName, withWavePhases: false, disposeShot: false);
            ClearActors();
            yield return null;

            // 放大后(×5):共享池里按核心层比例放大的模板。
            var template = UkiyoLayouts.Resolve(templateId) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, templateId + " 应在浮世绘模板源里");
            Assert.That(template.Layout.ScaleFactor, Is.EqualTo(Factor), templateId + " 应按 ×5 放大");
            yield return ShootLayout(template.Layout, scaledOrigin, shortName, withWavePhases, disposeShot: true);
            ClearActors();
            yield return null;
        }

        private IEnumerator ShootLayout(RoomLayout layout, float originX, string shortName, bool withWavePhases, bool disposeShot)
        {
            var scaleTag = layout.ScaleFactor > 1.5f ? "5x" : "1x";
            using var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = GroundStyle,
            });
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            // 木版布景与巨浪先摆好:本画风配色与同一个波向。
            using var wave = new UkiyoWave(Bootstrap, room, 23UL, layout);
            wave.SelectHeading(Vector3.back);
            Bootstrap.MainCamera.clearFlags = CameraClearFlags.Skybox;

            // 场里放几只原生敌人,画面里才有敌我对比。
            if (layout.Function == Shards.Game.Rooms.RoomFunction.Combat)
            {
                var spawns = room.EnemySpawns;
                for (var i = 0; i < spawns.Count && i < 5; i++)
                {
                    Bootstrap.Enemies.Spawn(
                        i % 2 == 0 ? UkiyoContent.ReefbackId : UkiyoContent.CrestletId,
                        spawns[i].Position);
                }
            }

            yield return WaitFrames(20);
            yield return SaveShot(Bootstrap.MainCamera, $"ukiyo-{shortName}-ots-{scaleTag}");
            yield return Overview(room, $"ukiyo-{shortName}-overview-{scaleTag}");

            if (withWavePhases)
            {
                // 让巨浪从北岸扫向玩家面朝的方向:警示带与浪头都落在越肩镜头里。
                wave.BeginWarning();
                for (var i = 0; i < 40; i++)
                {
                    wave.Tick(Time.deltaTime);
                    yield return null;
                }
                yield return SaveShot(Bootstrap.MainCamera, $"ukiyo-{shortName}-warning-{scaleTag}");
                yield return Overview(room, $"ukiyo-{shortName}-warning-overview-{scaleTag}");

                wave.BeginSweep();
                for (var i = 0; i < 240 && wave.FrontProgress < 0.4f; i++)
                {
                    wave.Tick(Time.deltaTime);
                    yield return null;
                }
                yield return SaveShot(Bootstrap.MainCamera, $"ukiyo-{shortName}-sweep-{scaleTag}");
            }

            if (disposeShot)
            {
                // 离房不残留的实拍:拆掉巨浪与木版布景后再拍一张总览,画面应回到房间裸几何。
                wave.Dispose();
                yield return WaitFrames(10);
                yield return Overview(room, $"ukiyo-{shortName}-dispose-overview-{scaleTag}");
            }

            Debug.Log($"[Shards][Ukiyo] shot {layout.Id} scale={layout.ScaleFactor} bounds={room.Bounds.size} " +
                      $"decorations={wave.SceneryDecorationCount} foam={wave.TideFoamCount} pools={wave.TidePoolCount} " +
                      $"ripples={wave.SandRippleCount} reeds={wave.ShoreReedCount} clusters={wave.MidfieldClusterCount}");
            yield return null;
        }

        private static IEnumerator Overview(Room room, string name)
        {
            var overview = new GameObject("Ukiyo Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            var center = room.Bounds.center;
            // 相机距离按房间水平跨度换算:放大前后都能一眼读完整张布局。
            var span = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            camera.transform.position = new Vector3(center.x, room.Bounds.max.y + span * 0.72f, center.z - span * 0.92f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
            UnityEngine.Object.Destroy(overview);
        }

        [UnityTest]
        public IEnumerator Reefshore_OverviewAndGameplay_BeforeAfter_WithWavePhases() =>
            ShootTemplate("ukiyo.ots.combat.reefshore", "reefshore", true);

        [UnityTest]
        public IEnumerator Tideterminate_OverviewAndGameplay_BeforeAfter() =>
            ShootTemplate("ukiyo.ots.combat.tideterminate", "tideterminate", false);

        [UnityTest]
        public IEnumerator Harbor_OverviewAndGameplay_BeforeAfter() =>
            ShootTemplate("ukiyo.ots.combat.harbor", "harbor", false);

        [UnityTest]
        public IEnumerator Teahouse_Rest_OverviewAndGameplay_BeforeAfter() =>
            ShootTemplate("ukiyo.ots.rest.teahouse", "teahouse", false);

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
            Debug.Log($"[Shards][Ukiyo] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
