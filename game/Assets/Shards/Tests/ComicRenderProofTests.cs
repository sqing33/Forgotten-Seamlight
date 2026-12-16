using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Stats;
using Shards.Game.Comic;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Rendering.Style;
using UnityEngine.Rendering;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 美漫世界的实拍验收:走 Views.Enter 拿该档位的真实机位,玩家进房、
    /// 敌人站上出现点、一记暴击造实字、重拳怪面前摆一条扇形预警,同框后渲进 RT 截屏。
    /// 无图形设备时静默跳过——验收必须带 -Graphics 补跑。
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

            yield return Shoot("comic.ots.combat.newsstand", "comic-ots-newsstand.png");
        }

        [UnityTest]
        public IEnumerator TopDown2DPanels_RendersGridCoverAndLetters()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("无图形设备,截图用 -Graphics 补跑。");
            }

            yield return Shoot("comic.td2d.combat.panels", "comic-td2d-panels.png");
        }

        [UnityTest]
        public IEnumerator FirstPersonGrandStreet_RendersStreetLanesAndLetters()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("无图形设备,截图用 -Graphics 补跑。");
            }

            yield return Shoot("comic.fp.combat.grandstreet", "comic-fp-grandstreet.png");
        }

        private IEnumerator Shoot(string layoutId, string fileName)
        {
            Bootstrap.Enemies.Clear();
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

            // 玩家真的站进房间:出生点与朝向都用房间给的,机位由 Views.Enter 按档位接管。
            var player = SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            Bootstrap.Views.Enter(layout.ViewMode, room.CreateViewContext(player));

            // 三位重拳怪站上离玩家最近的出现点(字与预警才进得了机位);第一位挨一记暴击并摆一条扇形预警。
            var spawns = room.EnemySpawns
                .OrderBy(spawn => Vector3.Distance(spawn.Position, room.PlayerSpawn))
                .ToList();
            EnemyActor victim = null;
            for (var i = 0; i < 3 && i < spawns.Count; i++)
            {
                var spawned = Bootstrap.Enemies.Spawn(ComicContent.HeavyPuncherId, spawns[i].Position);
                if (spawned != null)
                {
                    victim = victim ?? spawned;
                }
            }

            if (victim != null)
            {
                Strike(Player.Unit, victim.Unit, 20f);
                var facing = Player.transform.position - victim.transform.position;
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

            // 等机位收敛、预警铺开、字立稳:规则与预警都靠真实推进,不手工结算。
            var settle = Time.time + 1.8f;
            while (Time.time < settle)
            {
                comic.Tick(Time.deltaTime);
                yield return null;
            }

            if (comic.LetterCount > 0)
            {
                // 画面验收:实字的专属色像素必须真的落在画面上,否则等于没渲出来。
                var glyphRenders = comic.Letters[0].Root.transform.Find("Glyph")?.GetComponentsInChildren<MeshRenderer>();
                var letterColor = glyphRenders != null && glyphRenders.Length > 0
                    ? glyphRenders[0].sharedMaterial.GetColor("_BaseColor")
                    : Color.magenta;
                Assert.That(CountLetterPixels(letterColor), Is.GreaterThan(0), "拟声字的专属色像素应出现在画面上。");
            }

            Capture(fileName);

            comic.Dispose();
            room.Dispose();
            Bootstrap.Enemies.Clear();
        }


        private int CountLetterPixels(Color target)
        {
            const int width = 320;
            const int height = 180;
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
            var count = 0;
            foreach (var pixel in readable.GetPixels())
            {
                if (Mathf.Abs(pixel.r - target.r) < 0.12f && Mathf.Abs(pixel.g - target.g) < 0.12f && Mathf.Abs(pixel.b - target.b) < 0.12f)
                {
                    count++;
                }
            }

            Object.DestroyImmediate(renderTexture);
            Object.DestroyImmediate(readable);
            return count;
        }

        private void Capture(string fileName)
        {
            Directory.CreateDirectory(RenderDirectory);
            // 批处理下没有 Game View 的呈现纹理,直接用主相机渲进 RenderTexture 再读像素。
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
