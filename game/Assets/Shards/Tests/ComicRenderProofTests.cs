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
        // 本轮产物只写在本任务自己的交付目录，不再改写其他任务目录里的旧实拍。
        private static string RenderDirectory =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "2026-12-18-隙光-美漫世界-面积25", "实拍", "render-proof"));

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

            // 玩家真的站进房间,机位由 Views.Enter 按档位接管。俯视正交范围保持基线 9（一屏约 32×18 米），
            // 放大后的房间从西侧出生点看不到中央出现点：把玩家放到中央出现点南侧 6 米，敌人与拟声字才落在同一屏。
            var playerPosition = room.PlayerSpawn;
            if (layout.ViewMode == Shards.Game.Views.ViewModeId.TopDown2D)
            {
                var centerSpawn = room.EnemySpawns
                    .OrderBy(spawn => Vector3.Distance(spawn.Position, room.Bounds.center)).First();
                playerPosition = new Vector3(centerSpawn.Position.x, room.PlayerSpawn.y, centerSpawn.Position.z - 6f);
            }

            var player = SpawnPlayer(Views, playerPosition, room.PlayerSpawnYaw);
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            Bootstrap.Views.Enter(layout.ViewMode, room.CreateViewContext(player));

            // 三位重拳怪站上离玩家最近的出现点(字与预警才进得了机位);第一位挨一记暴击并摆一条扇形预警。
            var spawns = room.EnemySpawns
                .OrderBy(spawn => Vector3.Distance(spawn.Position, playerPosition))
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

            // 画面验收前提与断言都无条件:没造出字就直接失败,像素断言打在落盘的那张图上。
            Assert.That(comic.LetterCount, Is.EqualTo(1), "暴击应造出一个实字,画面验收才有对象。");
            var glyphRenders = comic.Letters[0].Root.transform.Find("Glyph")?.GetComponentsInChildren<MeshRenderer>();
            var letterColor = glyphRenders != null && glyphRenders.Length > 0
                ? glyphRenders[0].sharedMaterial.GetColor("_BaseColor")
                : Color.magenta;

            Capture(fileName);
            AssertSavedShotShowsLetter(Path.Combine(RenderDirectory, fileName), comic.Letters[0].Center, letterColor);

            comic.Dispose();
            room.Dispose();
            Bootstrap.Enemies.Clear();
        }


        /// <summary>直接对落盘的实拍 PNG 做区域限定断言:字专属色像素必须落在字的屏幕投影区域里。</summary>
        private void AssertSavedShotShowsLetter(string path, Vector3 worldCenter, Color letterColor)
        {
            Assert.That(File.Exists(path), Is.True, "落盘实拍应存在。");
            var tex = new Texture2D(2, 2);
            Assert.That(tex.LoadImage(File.ReadAllBytes(path)), Is.True, "落盘实拍应是可读的 PNG。");
            var viewport = Bootstrap.MainCamera.WorldToViewportPoint(worldCenter);
            Assert.That(viewport.z, Is.GreaterThan(0f), "前提:实字应在相机前方。");
            var cx = Mathf.Clamp((int)(viewport.x * tex.width), 0, tex.width - 1);
            var cy = Mathf.Clamp((int)(viewport.y * tex.height), 0, tex.height - 1);
            // 检查窗口按画面短边的比例取（720p 下为 140 px），分辨率或宽高比变化时同步换算，不写死像素。
            const float WindowFraction = 140f / 720f;
            var radius = Mathf.RoundToInt(Mathf.Min(tex.width, tex.height) * WindowFraction);
            var count = 0;
            for (var y = Mathf.Max(0, cy - radius); y <= Mathf.Min(tex.height - 1, cy + radius); y++)
            {
                for (var x = Mathf.Max(0, cx - radius); x <= Mathf.Min(tex.width - 1, cx + radius); x++)
                {
                    var pixel = tex.GetPixel(x, y);
                    if (Mathf.Abs(pixel.r - letterColor.r) < 0.12f
                        && Mathf.Abs(pixel.g - letterColor.g) < 0.12f
                        && Mathf.Abs(pixel.b - letterColor.b) < 0.12f)
                    {
                        count++;
                    }
                }
            }

            Assert.That(count, Is.GreaterThan(0), "落盘实拍里字的屏幕区域应有字专属色像素,证明拟声字在画面上。");

            // 联合判定:同一区域内还必须有黑描边像素,只有彩字没有描边不算完整实字。
            var inkCount = 0;
            for (var y = Mathf.Max(0, cy - radius); y <= Mathf.Min(tex.height - 1, cy + radius); y++)
            {
                for (var x = Mathf.Max(0, cx - radius); x <= Mathf.Min(tex.width - 1, cx + radius); x++)
                {
                    var pixel = tex.GetPixel(x, y);
                    if (pixel.r < 0.15f && pixel.g < 0.15f && pixel.b < 0.15f)
                    {
                        inkCount++;
                    }
                }
            }

            Assert.That(inkCount, Is.GreaterThan(0), "落盘实拍里字的屏幕区域应有黑描边像素,彩字与描边联合才算实字。");
            Object.DestroyImmediate(tex);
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
