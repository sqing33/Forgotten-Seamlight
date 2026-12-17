using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 水墨世界 6 张模板在 ×1（放大前）与 ×5（放大后）各拍一张布局总览和一张实拍：
    /// 证明放大后地面墨渍/沿岸墨痕按面积与周长铺开、房间不空旷、地面宣纸纹样不变粗。
    /// 需要图形设备：pwsh tools/unity.ps1 playmode -Graphics -TestFilter InkSceneShotTests。
    /// </summary>
    public sealed class InkSceneShotTests : GameplayTestBase
    {
        private const string Shadow = "enemy.ink_shadow";
        private const string Tide = "enemy.boss.ink_tide";
        private Camera Camera => Bootstrap.MainCamera;

        protected override IEnumerator OnSceneReady() { yield break; }

        private static string OutputDirectory()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_INK_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "Ink"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static RoomLayout Raw(string id)
        {
            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Crossing"));
            var issues = new List<ContentIssue>();
            var layout = RoomLayoutReader.Read(id, source.ReadText(RoomLayoutFiles.FileOf(id)), issues);
            Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
            return layout;
        }

        private static string ShortName(string id) => id.Substring(id.LastIndexOf('.') + 1);

        private void EnsureInkEnemies()
        {
            var crossing = GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database;
            foreach (var id in new[] { Shadow, Tide })
            {
                if (!Combat.Content.Enemies.Contains(id))
                    Combat.Content.Enemies.Add(crossing.Enemies.Get(id));
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Bay_BeforeAndAfterScaling() => ShootBoth("ink.ots.combat.bay", 200f);

        [UnityTest, Timeout(180000)]
        public IEnumerator Bridge_BeforeAndAfterScaling() => ShootBoth("ink.ots.combat.bridge", 500f);

        [UnityTest, Timeout(180000)]
        public IEnumerator Gallery_BeforeAndAfterScaling() => ShootBoth("ink.fp.combat.gallery", 800f);

        [UnityTest, Timeout(180000)]
        public IEnumerator Ferry_BeforeAndAfterScaling() => ShootBoth("ink.fp.combat.ferry", 1100f);

        [UnityTest, Timeout(180000)]
        public IEnumerator Pool_BeforeAndAfterScaling() => ShootBoth("ink.fp.boss.pool", 1400f);

        [UnityTest, Timeout(180000)]
        public IEnumerator Inkstall_BeforeAndAfterScaling() => ShootBoth("ink.ots.event.inkstall", 1700f);

        private IEnumerator ShootBoth(string id, float originX)
        {
            RenderProbe.RequireGraphics();
            EnsureInkEnemies();
            Camera.aspect = RenderProbe.Width / (float)RenderProbe.Height;
            GameInput.SetMode(InputMode.Gameplay);
            Bootstrap.Rendering.Style.ApplyEnvironment(Camera);

            var raw = Raw(id);
            yield return Shoot(id, raw, originX, "x1");
            var template = (LayoutRoomTemplate)CrossingLayouts.Resolve(id);
            yield return Shoot(id, template.Layout, originX + 500f, "x5");
        }

        private IEnumerator Shoot(string id, RoomLayout layout, float originX, string tag)
        {
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            try
            {
                // InkWorld 需要已存在的玩家单位（墨势挂在玩家属性上），先出生并进入视角再挂布景。
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                Views.SetLook(room.PlayerSpawnYaw, room.ViewMode == ViewModeId.FirstPerson ? 5f : 11f);
                using var world = new InkWorld(Bootstrap, room);
                Bootstrap.Enemies.BindRoom(room);
                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);

                // 战斗/首领房放几只水墨敌影与首领，实拍里有敌我对照；事件房无敌人。
                var spawns = room.EnemySpawns;
                for (var i = 0; i < spawns.Count && i < 4; i++)
                {
                    Bootstrap.Enemies.Spawn(spawns[i].HasTag(RoomSpawnTags.Boss) ? Tide : Shadow, spawns[i].Position);
                }

                yield return WaitFrames(24);
                var name = $"ink-{ShortName(id)}-{tag}";
                yield return SaveShot(Bootstrap.MainCamera, name + "-gameplay");

                // 高位总览：临时相机读整张布局，高度随房间尺寸调整。
                var overview = new GameObject("Ink Overview Camera");
                var camera = overview.AddComponent<Camera>();
                var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                overview.AddComponent(urpType);
                camera.fieldOfView = 50f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(244, 236, 212, 255);
                camera.farClipPlane = 2000f;
                var center = room.Bounds.center;
                var height = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z) * 0.72f + 8f;
                camera.transform.position = center + new Vector3(0f, height, -height * 0.62f);
                camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
                yield return RenderProbe.Capture(camera, frame => SavePixels(name + "-overview", frame.Pixels));
                UnityEngine.Object.Destroy(overview);

                Debug.Log($"[Shards][InkShot] template={id} scale={room.ScaleFactor} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                          $"washes={world.WashCount} shore={world.ShoreInkCount} spawns={room.EnemySpawns.Count} tag={tag}");
                Bootstrap.Enemies.Clear();
                Views.Exit();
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
            var path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[Shards][InkShot] saved={path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(10240), "截图不应是空图");
        }
    }
}
