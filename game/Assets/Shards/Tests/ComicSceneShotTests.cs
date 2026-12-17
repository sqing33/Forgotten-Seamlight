using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Stats;
using Shards.Game.Comic;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Skins = Shards.Game.Rendering.Style.StyleSlot;

namespace Shards.Tests
{
    /// <summary>
    /// 美漫世界房间的真实渲染画面:全部模板（6 战斗 + 1 休整）各拍放大前(×1)与放大后(×5)的布局总览与游玩视角,
    /// 证明粗线半调布景、纸白天穹与按面积/周长生成的布景在画面里成立且放大后不空旷。
    /// 需要图形设备:pwsh tools/unity.ps1 playmode -Graphics -TestFilter ComicSceneShot
    /// 输出目录可用 SHARDS_COMIC_SHOT_DIR 覆盖；默认落在工作树的「2026-12-18-隙光-美漫世界-面积25/实拍」。
    /// </summary>
    public sealed class ComicSceneShotTests : GameplayTestBase
    {
        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_COMIC_SHOT_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "2026-12-18-隙光-美漫世界-面积25", "实拍"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static readonly string[] LayoutIds =
        {
            "comic.ots.combat.newsstand",
            "comic.ots.combat.rooftop",
            "comic.fp.combat.grandstreet",
            "comic.fp.combat.printworks",
            "comic.td2d.combat.panels",
            "comic.td2d.combat.halftone",
            "comic.ots.rest.darkroom",
        };

        [UnityTest]
        public IEnumerator Newsstand_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[0], 300f);

        [UnityTest]
        public IEnumerator Rooftop_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[1], 600f);

        [UnityTest]
        public IEnumerator GrandStreet_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[2], 900f);

        [UnityTest]
        public IEnumerator Printworks_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[3], 1200f);

        [UnityTest]
        public IEnumerator Panels_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[4], 1500f);

        [UnityTest]
        public IEnumerator Halftone_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[5], 1800f);

        [UnityTest]
        public IEnumerator Darkroom_ShowsComicLook_ScaledAndUnscaled() => Shoot(LayoutIds[6], 2100f);

        private IEnumerator Shoot(string layoutId, float originX)
        {
            RenderProbe.RequireGraphics();
            var scaled = ((LayoutRoomTemplate)Bootstrap.RoomTemplates.Find(layoutId)).Layout;
            yield return ShootRoom(layoutId, scaled, originX, "x5");
            var raw = RoomTestSupport.LoadLayout(layoutId);
            yield return ShootRoom(layoutId, raw, originX + 400f, "x1");
        }

        private IEnumerator ShootRoom(string templateId, RoomLayout layout, float originX, string tag)
        {
            Bootstrap.Enemies.Clear();
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(Skins.Ground),
            });
            try
            {
                var playerPosition = room.PlayerSpawn;
                if (layout.ViewMode == ViewModeId.TopDown2D && room.EnemySpawns.Count > 0)
                {
                    // 俯视正交视野保持基线 9（一屏约 32×18 米）：把玩家放在中央出现点南侧，敌人与拟声字才能同框。
                    var centerSpawn = room.EnemySpawns
                        .OrderBy(spawn => Vector3.Distance(spawn.Position, room.Bounds.center)).First();
                    var z = Mathf.Max(room.Bounds.min.z + 2f, centerSpawn.Position.z - 6f);
                    playerPosition = new Vector3(centerSpawn.Position.x, room.PlayerSpawn.y, z);
                }

                var player = SpawnPlayer(Views, playerPosition, room.PlayerSpawnYaw);
                Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
                Bootstrap.Views.Enter(layout.ViewMode, room.CreateViewContext(player));
                ComicContent.EnsureContent(Bootstrap.Combat.Content);
                Bootstrap.Enemies.BindRoom(room);
                var comic = new ComicWorld(Bootstrap, room);
                try
                {
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);

                    var spawns = room.EnemySpawns
                        .OrderBy(spawn => Vector3.Distance(spawn.Position, playerPosition))
                        .ToList();
                    EnemyActor victim = null;
                    for (var i = 0; i < 3 && i < spawns.Count; i++)
                    {
                        var spawned = Bootstrap.Enemies.Spawn(ComicContent.HeavyPuncherId, spawns[i].Position);
                        if (spawned != null) victim = victim ?? spawned;
                    }

                    if (victim != null)
                    {
                        Strike(Player.Unit, victim.Unit, 20f);
                        var facing = player.transform.position - victim.transform.position;
                        facing.y = 0f;
                        Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
                        {
                            Shape = EnemyWarningShape.Sector,
                            Position = victim.transform.position,
                            Direction = facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward,
                            Radius = 3.6f,
                            Angle = 100f,
                            Duration = 6f,
                            Parryable = true,
                            Delivery = EnemyWarningDelivery.Melee,
                        });
                    }

                    var settle = Time.time + 1.8f;
                    while (Time.time < settle)
                    {
                        comic.Tick(Time.deltaTime);
                        yield return null;
                    }

                    // 游玩视角实拍(真实机位)。
                    yield return RenderProbe.Capture(Bootstrap.MainCamera, frame =>
                        SavePixels($"{templateId}-{tag}-gameplay", frame.Pixels));

                    // 高位总览:临时相机读整张布局并随房间尺寸升高。
                    var overview = new GameObject("Comic Overview Camera");
                    var camera = overview.AddComponent<Camera>();
                    var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                        "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                    overview.AddComponent(urpType);
                    camera.fieldOfView = 50f;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = ComicStyles.Paper;
                    camera.farClipPlane = 2000f;
                    var center = room.Bounds.center;
                    var height = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z) * 0.72f + 8f;
                    camera.transform.position = center + new Vector3(0f, height, -height * 0.62f);
                    camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
                    yield return RenderProbe.Capture(camera, frame =>
                        SavePixels($"{templateId}-{tag}-overview", frame.Pixels));
                    UnityEngine.Object.Destroy(overview);
                }
                finally
                {
                    comic.Dispose();
                    Bootstrap.Enemies.Clear();
                    Bootstrap.Views.Exit();
                }
            }
            finally
            {
                room.Dispose();
            }

            yield return null;
        }

        private static void SavePixels(string name, Color32[] pixels)
        {
            var directory = OutputDirectory();
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, "comic-" + name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][Comic][Shot] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
