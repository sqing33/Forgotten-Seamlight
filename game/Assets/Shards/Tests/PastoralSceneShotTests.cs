using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 田园场景的真实渲染画面：本世界 9 个模板各拍 4 张——×1 布局总览、×5 布局总览、×1 实拍、×5 实拍，
    /// 用来核对放大前后房间不空旷、布景按面积/周长增长、地面水彩洗色贴图不随放大变粗。
    /// 需要图形设备：pwsh tools/unity.ps1 playmode -Graphics -TestFilter PastoralSceneShotTests。
    /// 输出目录默认 artifacts/screenshots/Pastoral，可用环境变量 SHARDS_PASTORAL_DIR 覆盖。
    /// </summary>
    public sealed class PastoralSceneShotTests : GameplayTestBase
    {
        private const float Factor = 5f;

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(Shards.Game.Input.InputMode.Gameplay);
            yield break;
        }

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_PASTORAL_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Pastoral"));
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

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][Pastoral][Shot] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图。");
        }

        private IEnumerator Overview(Room room, string name)
        {
            var overview = new GameObject("Pastoral Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            var center = room.Bounds.center;
            var span = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            camera.transform.position = new Vector3(center.x, room.Bounds.max.y + span * 0.62f, center.z - span * 0.78f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            // 布局总览是读图机位：临时关掉远景洗色（大房间俯瞰距离超过 35 m 洗色起点会把整张图洗淡），拍完立即还原风格档案。
            Shader.SetGlobalVector("_ShardsDistanceWashColor", Vector4.zero);
            yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
            UnityEngine.Object.Destroy(overview);
            Bootstrap.Rendering.Style.ApplyEnvironment(Bootstrap.MainCamera);
        }

        private IEnumerator GameplayShot(Room room, string name)
        {
            Bootstrap.Enemies.Clear();
            Bootstrap.Enemies.BindRoom(room);
            if (Player != null && Player.gameObject != null)
            {
                UnityEngine.Object.Destroy(Player.gameObject);
                yield return null;
            }

            // 俯视基线视野仍是一屏约 32×18 米；放大后的俯视房从西/南出生点只看到空草地，实拍移到房间中央奖励点附近取景。
            var spawnAt = room.ViewMode == ViewModeId.TopDown2D ? room.RewardSpot : room.PlayerSpawn;
            SpawnPlayer(Views, spawnAt, room.PlayerSpawnYaw);
            Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            if (room.ViewMode == ViewModeId.FirstPerson) Views.SetLook(room.PlayerSpawnYaw, 4f);
            else if (room.ViewMode == ViewModeId.OverTheShoulder) Views.SetLook(room.PlayerSpawnYaw, 12f);
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            // 近前放几只田园敌人作敌我尺度对比（都在出生点前 5–8 米，不挡镜头）。
            var ids = new[] { "enemy.chaser", "enemy.shooter", "enemy.charger", "enemy.fluff" };
            var turn = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f);
            var forward = turn * Vector3.forward;
            var right = turn * Vector3.right;
            for (var i = 0; i < ids.Length; i++)
            {
                var offset = forward * (5f + (i % 2) * 3f) + right * ((i - 1.5f) * 2.5f);
                var position = Player.Position + offset;
                if (!room.Bounds.Contains(new Vector3(position.x, room.Bounds.center.y, position.z))) continue;
                Bootstrap.Enemies.Spawn(ids[i], new Vector3(position.x, room.FloorHeight, position.z));
            }

            yield return WaitFrames(20);
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => SavePixels(name, frame.Pixels));
            Views.Exit();
            Bootstrap.Enemies.Clear();
            if (Player != null && Player.gameObject != null)
            {
                UnityEngine.Object.Destroy(Player.gameObject);
                yield return null;
            }
        }

        private IEnumerator ShootTemplate(string id, string shortName, float rawOriginX, float scaledOriginX)
        {
            RenderProbe.RequireGraphics();
            var style = Bootstrap.Rendering.Style;
            style.SetProfile(WorldStyles.CreatePastoral());
            var camera = Bootstrap.MainCamera;
            camera.aspect = 16f / 9f;
            style.ApplyEnvironment(camera);
            style.ConfigureCamera(camera);
            try
            {
                // ---- 放大前（×1）布局总览与实拍 ----
                var rawLayout = RoomTestSupport.LoadLayout(id);
                Assert.That(rawLayout.ScaleFactor, Is.EqualTo(1f), id);
                using (var raw = RoomBuilder.Build(rawLayout, new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * rawOriginX, Style = ResolveStyle,
                }))
                using (var rawWind = new PastoralWind(Bootstrap, raw, 7UL))
                {
                    yield return WaitFrames(3);
                    yield return Overview(raw, "pastoral-" + shortName + "-overview-1x");
                    style.ApplyEnvironment(camera);
                    style.ConfigureCamera(camera);
                    yield return GameplayShot(raw, "pastoral-" + shortName + "-gameplay-1x");
                }

                // ---- 放大后（×5）布局总览与实拍 ----
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                Assert.That(template.Layout.ScaleFactor, Is.EqualTo(Factor), id);
                using (var scaled = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * scaledOriginX, Style = ResolveStyle,
                }))
                using (var scaledWind = new PastoralWind(Bootstrap, scaled, 7UL))
                {
                    yield return WaitFrames(3);
                    yield return Overview(scaled, "pastoral-" + shortName + "-overview-5x");
                    style.ApplyEnvironment(camera);
                    style.ConfigureCamera(camera);
                    yield return GameplayShot(scaled, "pastoral-" + shortName + "-gameplay-5x");
                    Debug.Log($"[Shards][Pastoral][Shot] template={id} scale={scaled.ScaleFactor} bounds={scaled.Bounds.size} " +
                              $"covers={template.Layout.Cover.Count} clusters={template.Layout.MidfieldClusters.Count} " +
                              $"spawns={scaled.EnemySpawns.Count} doors={scaled.Doors.Count}");
                }
            }
            finally
            {
                Views.Exit();
                Bootstrap.Enemies.Clear();
                if (Player != null && Player.gameObject != null) UnityEngine.Object.Destroy(Player.gameObject);
                style.SetProfile(WorldStyles.CreatePastoral());
            }
            yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Orchard_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.ots.combat.orchard", "orchard", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Terrace_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.ots.combat.terrace", "terrace", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Lanes_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.fp.combat.lanes", "lanes", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Courtyard_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.fp.combat.courtyard", "courtyard", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Hedges_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.td2d.combat.hedges", "hedges", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Pillars_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.td2d.combat.pillars", "pillars", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Meadow_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.ots.start.meadow", "meadow", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Well_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.ots.rest.well", "well", 200f, 1800f);

        [UnityTest, Timeout(300000)]
        public IEnumerator ThreshingFloor_BeforeAfterOverviewsAndGameplay() =>
            ShootTemplate("pastoral.ots.boss.threshing-floor", "threshing-floor", 200f, 1800f);
    }
}
