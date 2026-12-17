using System;
using System.Collections;
using System.IO;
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
    /// 青花瓷场景的真实渲染画面:三张战斗图在 ×1(未放大)与 ×5(放大后)各截一张布局总览和一张越肩实拍,
    /// 证明放大后房间不空旷、布景与纹样仍在、地面釉面贴图不明显变粗。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -Graphics。
    /// </summary>
    public sealed class PorcelainSceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_PORCELAIN_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Porcelain"));
            Directory.CreateDirectory(directory);
            return directory;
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
            Debug.Log($"[Shards][Porcelain] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }

        private Room BuildFrom(RoomLayout layout, float originX)
        {
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
        }

        private static string ShortName(string templateId) => templateId.Substring(templateId.LastIndexOf('.') + 1);

        private IEnumerator Shoot(string templateId, float originX, bool scaled)
        {
            RenderProbe.RequireGraphics();
            // GameplayTestBase 的测试夹具在原点,会与真实房间重叠;本用例只要青花瓷房间本身。
            if (Arena != null && Arena.Root != null)
            {
                UnityEngine.Object.Destroy(Arena.Root.gameObject);
                yield return null;
            }
            var layout = scaled
                ? ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(templateId)).Layout
                : RoomTestSupport.LoadLayout(templateId);
            using var room = BuildFrom(layout, originX);
            using var world = new PorcelainWorld(Bootstrap, room);
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);

            // 场里放几只原生敌人,实拍里才有敌我对比。
            var defs = new[] { "enemy.chaser", "enemy.shooter", "enemy.charger" };
            var spawns = room.EnemySpawns;
            for (var i = 0; i < spawns.Count && i < 4; i++)
            {
                Bootstrap.Enemies.Spawn(defs[i % defs.Length], spawns[i].Position);
            }
            yield return WaitFrames(20);
            var suffix = scaled ? "x5" : "x1";
            yield return SaveShot(Bootstrap.MainCamera, $"porcelain-{ShortName(templateId)}-ots-{suffix}");

            // 高位总览:临时相机读整张布局。
            var overview = new GameObject("Porcelain Overview Camera");
            var camera = overview.AddComponent<Camera>();
            var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            overview.AddComponent(urpType);
            camera.fieldOfView = 50f;
            camera.orthographic = false;
            var center = room.Bounds.center;
            var reach = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z);
            camera.transform.position = center + new Vector3(0f, reach * 0.9f, -reach * 0.72f);
            camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
            yield return RenderProbe.Capture(camera, frame => SavePixels($"porcelain-{ShortName(templateId)}-overview-{suffix}", frame.Pixels));
            UnityEngine.Object.Destroy(overview);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator KilnCourt_BeforeAndAfterScaling()
        {
            yield return Shoot("porcelain.ots.combat.kiln-court", 0f, scaled: false);
            yield return Shoot("porcelain.ots.combat.kiln-court", 900f, scaled: true);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator DryingYard_BeforeAndAfterScaling()
        {
            yield return Shoot("porcelain.ots.combat.drying-yard", 0f, scaled: false);
            yield return Shoot("porcelain.ots.combat.drying-yard", 900f, scaled: true);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator GalleryCorridor_BeforeAndAfterScaling()
        {
            yield return Shoot("porcelain.ots.combat.gallery-corridor", 0f, scaled: false);
            yield return Shoot("porcelain.ots.combat.gallery-corridor", 900f, scaled: true);
        }
    }
}
