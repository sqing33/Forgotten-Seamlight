using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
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
    /// 蓝图制图世界的真实渲染画面(需要图形设备:pwsh tools/unity.ps1 playmode -Graphics):
    /// 每个模板拍放大前(×1)与放大后(×5)两张正交俯视布局总览,再拍一张放大后的越肩游玩实拍。
    /// 输出目录取环境变量 SHARDS_BLUEPRINT_DIR 下的"放大前/放大后",缺省落 artifacts/screenshots/Blueprint。
    /// </summary>
    public sealed class BlueprintSceneShotTests : GameplayTestBase
    {
        private Texture2D _shotTexture;

        [TearDown]
        public void ReleaseShotTexture()
        {
            if (_shotTexture != null)
            {
                Object.DestroyImmediate(_shotTexture);
                _shotTexture = null;
            }
        }

        private static string OutputRoot()
        {
            var root = Environment.GetEnvironmentVariable("SHARDS_BLUEPRINT_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Blueprint"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static string SubDirectory(string name)
        {
            var directory = Path.Combine(OutputRoot(), name);
            Directory.CreateDirectory(directory);
            return directory;
        }

        private Material BlueprintStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        [UnityTest]
        public IEnumerator MachineShop_BeforeAfterOverviews_AndGameplay() =>
            Shoot(BlueprintContent.MachineShopTemplateId, 100f, 1000f);

        [UnityTest]
        public IEnumerator AssemblyLine_BeforeAfterOverviews_AndGameplay() =>
            Shoot(BlueprintContent.AssemblyLineTemplateId, 220f, 1500f);

        [UnityTest]
        public IEnumerator RackAisle_BeforeAfterOverviews_AndGameplay() =>
            Shoot(BlueprintContent.RackAisleTemplateId, 340f, 2000f);

        private IEnumerator Shoot(string templateId, float beforeX, float afterX)
        {
            RenderProbe.RequireGraphics();
            Bootstrap.Rendering.Style.SetProfile(BlueprintStyles.Profile);
            var savedWash = Shader.GetGlobalVector("_ShardsDistanceWashColor");
            var savedRange = Shader.GetGlobalVector("_ShardsDistanceWashRange");

            // 放大前:原始布局(44×34 / 46×30 / 42×36)按 Factor=1 搭建,布景与地面网格同一套代码。
            var rawLayout = RoomTestSupport.LoadLayout(templateId);
            var rawConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var beforeRoom = RoomBuilder.Build(rawLayout, new RoomBuildContext
            {
                Config = rawConfig,
                Origin = Vector3.right * beforeX,
                Style = BlueprintStyle,
            });
            var beforeWorld = new BlueprintWorld(Bootstrap, beforeRoom, rawLayout, 7UL);
            DisableWash();
            yield return CaptureOverview(beforeRoom, Path.Combine(SubDirectory("放大前"), "blueprint-" + templateId + "-before-overview.png"));
            beforeWorld.Dispose();
            yield return null;
            beforeRoom.Dispose();
            yield return null;

            // 放大后:模板池里已按 ×5 放大的蓝图房。
            var template = Bootstrap.RoomTemplates.Find(templateId) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, templateId + " 应已登记进模板池");
            var afterRoom = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * afterX,
                Style = BlueprintStyle,
            });
            var afterWorld = new BlueprintWorld(Bootstrap, afterRoom, template.Layout, 7UL);
            DisableWash();
            yield return CaptureOverview(afterRoom, Path.Combine(SubDirectory("放大后"), "blueprint-" + templateId + "-after-overview.png"));

            // 越肩与室内实拍前把远景洗色恢复成蓝图档案的真实设置,并让主镜头走天空盒。
            Shader.SetGlobalVector("_ShardsDistanceWashColor", savedWash);
            Shader.SetGlobalVector("_ShardsDistanceWashRange", savedRange);
            Bootstrap.Rendering.Style.ApplyEnvironment(Bootstrap.MainCamera);
            yield return CaptureSceneView(afterRoom, Path.Combine(SubDirectory("放大后"), "blueprint-" + templateId + "-after-scene.png"));
            Bootstrap.Enemies.BindRoom(afterRoom);
            SpawnPlayer(Views, afterRoom.PlayerSpawn, afterRoom.PlayerSpawnYaw);
            Views.Enter(ViewModeId.OverTheShoulder, afterRoom.CreateViewContext(Player));
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            // 取离出生点最近的五个出现点放敌人,实拍里敌我距离与真实首波接近。
            var spawns = afterRoom.EnemySpawns
                .OrderBy(spawn => Vector3.Distance(spawn.Position, afterRoom.PlayerSpawn))
                .Take(5)
                .ToList();
            var agentTypeId = Bootstrap.Tuning.Rooms.Navigation.AgentTypeId;
            string[] cycle = { "enemy.chaser", "enemy.shooter", "enemy.charger" };
            for (var i = 0; i < spawns.Count; i++)
            {
                Bootstrap.Enemies.Spawn(cycle[i % cycle.Length], spawns[i].Position, agentTypeId);
            }

            yield return WaitFrames(20);
            yield return SaveCameraShot(Bootstrap.MainCamera,
                Path.Combine(SubDirectory("放大后"), "blueprint-" + templateId + "-after-gameplay.png"));

            Views.Exit();
            Bootstrap.Enemies.Clear();
            if (Player != null) Object.Destroy(Player.gameObject);
            afterWorld.Dispose();
            yield return null;
            afterRoom.Dispose();
            yield return null;
            Shader.SetGlobalVector("_ShardsDistanceWashColor", savedWash);
            Shader.SetGlobalVector("_ShardsDistanceWashRange", savedRange);
            Bootstrap.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
            yield return Resources.UnloadUnusedAssets();
        }

        private static void DisableWash()
        {
            Shader.SetGlobalVector("_ShardsDistanceWashColor", new Vector4(0.12f, 0.28f, 0.54f, 0f));
        }

        private IEnumerator CaptureOverview(Room room, string path)
        {
            var go = new GameObject("Blueprint Overview Camera");
            var camera = go.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            go.AddComponent(urpType);
            camera.orthographic = true;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 400f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.045f, 0.125f, 0.30f);
            var bounds = room.Bounds;
            var aspect = RenderProbe.Width / (float)RenderProbe.Height;
            camera.orthographicSize = Mathf.Max(bounds.extents.z, bounds.extents.x / aspect) * 1.08f + 2.5f;
            camera.transform.position = new Vector3(bounds.center.x, bounds.max.y + 80f, bounds.center.z);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            yield return RenderProbe.Capture(camera, frame => SavePixels(path, frame.Pixels));
            Object.DestroyImmediate(go);
            yield return null;
        }

        private IEnumerator CaptureSceneView(Room room, string path)
        {
            var go = new GameObject("Blueprint Scene Camera");
            var camera = go.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            go.AddComponent(urpType);
            camera.orthographic = false;
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 400f;
            camera.clearFlags = CameraClearFlags.Skybox;
            var bounds = room.Bounds;
            var eye = new Vector3(bounds.center.x - bounds.extents.x * 0.32f, 6.2f, bounds.center.z - bounds.extents.z * 0.30f);
            var look = new Vector3(bounds.center.x, 1.5f, bounds.center.z);
            camera.transform.position = eye;
            camera.transform.rotation = Quaternion.LookRotation(look - eye, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels(path, frame.Pixels));
            Object.DestroyImmediate(go);
            yield return null;
        }

        private IEnumerator SaveCameraShot(Camera camera, string path)
        {
            yield return RenderProbe.Capture(camera, frame => SavePixels(path, frame.Pixels));
        }

        private void SavePixels(string path, Color32[] pixels)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            if (_shotTexture == null)
            {
                _shotTexture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            }

            _shotTexture.SetPixels32(pixels);
            _shotTexture.Apply();
            File.WriteAllBytes(path, _shotTexture.EncodeToPNG());
            Debug.Log($"[Shards][Blueprint] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
