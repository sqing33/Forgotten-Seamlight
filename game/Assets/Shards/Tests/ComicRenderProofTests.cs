using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Comic;
using Shards.Game.Enemies;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 美漫世界的实拍验收:三个启用档位各进一张战术布局,带上专属敌人、实字与飘字,
    /// 用游戏主相机截真实渲染画面。无图形设备时静默跳过——验收必须带 -Graphics 补跑。
    /// 截图落在工作树的「2026-12-17-隙光-美漫场景/renders」。
    /// </summary>
    public sealed class ComicRenderProofTests : GameplayTestBase
    {
        private static string RenderDirectory =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "2026-12-17-隙光-美漫场景", "renders"));

        [UnityTest]
        public IEnumerator OverTheShoulderNewsstand_RendersPanelsLettersAndBoxers()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("无图形设备,截图用 -Graphics 补跑。");
            }

            yield return Shoot("comic.ots.combat.newsstand", "comic-ots-newsstand.png", shot =>
            {
                var camera = Bootstrap.MainCamera;
                camera.orthographic = false;
                camera.transform.SetPositionAndRotation(
                    shot.Center + new Vector3(-13f, 9.5f, -13f),
                    Quaternion.LookRotation(shot.Center + Vector3.up * 1.2f - (shot.Center + new Vector3(-13f, 9.5f, -13f))));
            });
        }

        [UnityTest]
        public IEnumerator TopDown2DPanels_RendersGridCoverAndLetters()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("无图形设备,截图用 -Graphics 补跑。");
            }

            yield return Shoot("comic.td2d.combat.panels", "comic-td2d-panels.png", shot =>
            {
                var camera = Bootstrap.MainCamera;
                camera.orthographic = true;
                camera.orthographicSize = 9.6f;
                camera.transform.SetPositionAndRotation(shot.Center + Vector3.up * 30f, Quaternion.Euler(90f, 0f, 0f));
            });
        }

        [UnityTest]
        public IEnumerator FirstPersonGrandStreet_RendersStreetLanesAndLetters()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("无图形设备,截图用 -Graphics 补跑。");
            }

            yield return Shoot("comic.fp.combat.grandstreet", "comic-fp-grandstreet.png", shot =>
            {
                var camera = Bootstrap.MainCamera;
                camera.orthographic = false;
                var facing = Quaternion.Euler(0f, shot.SpawnYaw, 0f) * Vector3.forward;
                var eye = shot.Spawn + Vector3.up * 1.7f;
                camera.transform.SetPositionAndRotation(eye - facing * 0.4f, Quaternion.LookRotation(eye + facing * 8f + Vector3.up * 0.4f - (eye - facing * 0.4f)));
            });
        }

        private struct ShotContext
        {
            public Vector3 Center;
            public Vector3 Spawn;
            public float SpawnYaw;
        }

        private IEnumerator Shoot(string layoutId, string fileName, System.Action<ShotContext> placeCamera)
        {
            SpawnPlayer();
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);

            var layout = ComicContent.GetLayout(layoutId);
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 200f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });

            ComicContent.EnsureContent(Bootstrap.Combat.Content);
            Bootstrap.Enemies.BindRoom(room);
            var comic = new ComicWorld(Bootstrap, room);

            // 三位重拳怪站上出现点,其中一位挨一记暴击:实字、飘字、预警同框。
            var spawns = room.EnemySpawns;
            for (var i = 0; i < 3 && i < spawns.Count; i++)
            {
                Bootstrap.Enemies.Spawn(ComicContent.HeavyPuncherId, spawns[i].Position);
            }

            var victim = Bootstrap.Enemies.Enemies.Count > 0 ? Bootstrap.Enemies.Enemies[0] : null;
            if (victim != null)
            {
                Strike(Player.Unit, victim.Unit, 20f);
            }

            // 让规则推进几帧:字立稳、飘字弹出,再等渲染稳定。
            for (var frame = 0; frame < 24; frame++)
            {
                comic.Tick(Time.deltaTime);
                yield return null;
            }

            var context = new ShotContext
            {
                Center = room.Bounds.center,
                Spawn = room.PlayerSpawn,
                SpawnYaw = room.PlayerSpawnYaw,
            };
            placeCamera(context);
            for (var frame = 0; frame < 6; frame++)
            {
                yield return null;
            }

            Capture(fileName);

            comic.Dispose();
            room.Dispose();
            Bootstrap.Enemies.Clear();
        }

        private void Capture(string fileName)
        {
            Directory.CreateDirectory(RenderDirectory);
            // 批处理下没有 Game View 的呈现纹理，直接用主相机渲进 RenderTexture 再读像素。
            const int width = 1280;
            const int height = 720;
            var camera = Bootstrap.MainCamera;
            var renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.Default);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            camera.targetTexture = renderTexture;
            camera.Render();
            RenderTexture.active = renderTexture;
            var readable = new Texture2D(width, height, TextureFormat.RGB24, false);
            readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readable.Apply();
            RenderTexture.active = previousActive;
            camera.targetTexture = previousTarget;
            File.WriteAllBytes(Path.Combine(RenderDirectory, fileName), readable.EncodeToPNG());
            Object.DestroyImmediate(renderTexture);
            Object.DestroyImmediate(readable);
        }
    }
}
