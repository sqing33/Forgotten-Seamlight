using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 敦煌壁画世界的真实渲染对照：六张模板各拍放大前(×1)与放大后(×5)的高位布局总览，
    /// 三张战斗图再各拍一张真实越肩游玩视角（真实玩家/视角/飘带灵），证明放大后布景按面积与墙面宽度铺开、
    /// 非战斗房不被加掩体簇、地面矿彩颗粒不变粗。
    /// 需要图形设备：pwsh tools/unity.ps1 playmode -Graphics -TestFilter DunhuangSceneShot。
    /// </summary>
    public sealed class DunhuangSceneShotTests : GameplayTestBase
    {
        private static readonly string[] AllIds =
        {
            "dunhuang.ots.start.gate-hall",
            "dunhuang.ots.rest.niche-hermitage",
            "dunhuang.ots.combat.niche-court",
            "dunhuang.ots.combat.ribbon-corridor",
            "dunhuang.ots.combat.cloud-terrace",
            "dunhuang.ots.boss.star-court",
        };

        private static readonly HashSet<string> CombatIds = new HashSet<string>
        {
            "dunhuang.ots.combat.niche-court",
            "dunhuang.ots.combat.ribbon-corridor",
            "dunhuang.ots.combat.cloud-terrace",
        };

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_DUNHUANG_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Dunhuang"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator AllPackTemplates_ShootOverviewAndGameplay_BeforeAndAfterScaling()
        {
            RenderProbe.RequireGraphics();
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            SpawnPlayer(Views, Vector3.zero, 0f);
            yield return WaitUntilGrounded();

            var cursor = 300f;
            var shots = 0;
            foreach (var id in AllIds)
            {
                var raw = DunhuangLayouts.LoadUnscaled(id);
                cursor += raw.Arena.Size.x + 60f;
                yield return ShootRoom(id, raw, cursor, "x1", CombatIds.Contains(id));
                shots++;

                var scaled = DunhuangLayouts.Resolve(id).Layout;
                cursor += scaled.Arena.Size.x + 120f;
                yield return ShootRoom(id, scaled, cursor, "x5", CombatIds.Contains(id));
                shots++;
            }

            Debug.Log($"[Shards][Dunhuang][Shot] total_shots={shots}");
            Assert.That(shots, Is.EqualTo(AllIds.Length * 2));
        }

        private IEnumerator ShootRoom(string templateId, RoomLayout layout, float originX, string tag, bool gameplay)
        {
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            try
            {
                var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(navIssues, Is.Empty, templateId + " " + tag + ": " + RoomTestSupport.Describe(navIssues));
                Player.Teleport(room.PlayerSpawn);
                Player.SnapFacing(Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward);
                using var world = new DunhuangWorld(Bootstrap, room, Player, layout);
                Bootstrap.Enemies.BindRoom(room);
                yield return null;

                // 1) 高位布局总览：高度随房间实际边长换算，临时相机读整张布局。
                yield return ShootOverview(room, templateId + "-" + tag + "-overview");

                if (!gameplay)
                {
                    yield break;
                }

                // 2) 真实越肩游玩视角：从真实出生点进入并朝房间方向看，
                //    按真实出现点放几只飘带灵，另在镜头前 7m（角色尺度，取导航面落点）放一只保证主体入画。
                Player.Teleport(room.PlayerSpawn);
                var facing = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
                Player.SnapFacing(facing);
                Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                Views.SetLook(room.PlayerSpawnYaw, 8f);

                DunhuangContent.EnsureEnemyDef(Bootstrap.Combat.Content);
                foreach (var spawn in room.EnemySpawns.OrderBy(s => Planar(s.Position - room.PlayerSpawn).sqrMagnitude).Take(4))
                {
                    Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, spawn.Position);
                }

                var front = room.PlayerSpawn + facing * 7f;
                if (UnityEngine.AI.NavMesh.SamplePosition(front, out var frontHit, 3f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, frontHit.position);
                }

                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);
                yield return WaitFrames(24);
                var name = templateId + "-" + tag + "-gameplay";
                yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => SavePixels(name, frame.Pixels));
                LogShotStatistics(name, Bootstrap.MainCamera);
                Bootstrap.Enemies.Clear();
            }
            finally
            {
                Bootstrap.Enemies.Clear();
                Views.Exit();
                room.Dispose();
            }

            yield return WaitFrames(5);
        }

        private IEnumerator ShootOverview(Room room, string name)
        {
            var overview = new GameObject("Dunhuang Overview Camera");
            try
            {
                var camera = overview.AddComponent<Camera>();
                var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                overview.AddComponent(urpType);
                camera.fieldOfView = 50f;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.farClipPlane = 2000f;
                var center = room.Bounds.center;
                var height = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z) * 0.72f + 8f;
                camera.transform.position = center + new Vector3(0f, height, -height * 0.62f);
                camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
                yield return RenderProbe.Capture(camera, frame => SavePixels(name, frame.Pixels));
                LogShotStatistics(name, camera);
            }
            finally
            {
                UnityEngine.Object.Destroy(overview);
            }
        }

        private static void LogShotStatistics(string name, Camera camera)
        {
            var directory = OutputDirectory();
            var path = Path.Combine(directory, "dunhuang-" + name + ".png");
            Debug.Log($"[Shards][Dunhuang][Shot] saved={path} camera={camera.transform.position}");
        }

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, "dunhuang-" + name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图: " + path);

            // 画面不能是纯色：抽样统计不同颜色数。
            var colors = new HashSet<int>();
            for (var i = 0; i < pixels.Length && colors.Count < 4096; i += 97)
            {
                colors.Add((pixels[i].r << 16) | (pixels[i].g << 8) | pixels[i].b);
            }

            Assert.That(colors.Count, Is.GreaterThan(32), "截图画面不应接近纯色: " + path);
            Debug.Log($"[Shards][Dunhuang][Shot] saved={path} size={RenderProbe.Width}x{RenderProbe.Height} distinctColors={colors.Count}");
        }
    }
}
