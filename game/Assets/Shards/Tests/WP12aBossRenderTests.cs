using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>WP-12a 两位新首领的 -Graphics 实拍：新首领房 + 新首领模型同框，出 PNG 证据。</summary>
    public sealed class WP12aBossRenderTests : GameplayTestBase
    {
        private const int Width = RenderProbe.Width, Height = RenderProbe.Height;
        private Camera Camera => Bootstrap.MainCamera;

        protected override IEnumerator OnSceneReady() { yield break; }

        [UnityTest]
        public IEnumerator MuZhong_Pastoral_OverShoulder_Renders()
            => Shot("pastoral.ots.boss.bell-meadow", "enemy.boss.mu_zhong", ViewModeId.OverTheShoulder, "wp12a-muzhong-phase1");

        [UnityTest]
        public IEnumerator LiuBai_FirstPerson_Renders()
            => Shot("ink.fp.boss.blank-sheet", "enemy.boss.liu_bai", ViewModeId.FirstPerson, "wp12a-liubai-phase1");

        private IEnumerator Shot(string roomId, string enemyId, ViewModeId mode, string shot)
        {
            RenderProbe.RequireGraphics();
            if (enemyId == "enemy.boss.liu_bai" && !Combat.Content.Enemies.Contains(enemyId))
                Combat.Content.Enemies.Add(GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database.Enemies.Get(enemyId));

            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Data"));
            var issues = new List<ContentIssue>();
            var layout = RoomLayoutReader.Read(roomId, source.ReadText(RoomLayoutFiles.FileOf(roomId)), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            RoomLayoutScale.Apply(layout, Bootstrap.Tuning.Rooms);
            var template = new LayoutRoomTemplate(layout);

            var quality = QualitySettings.GetQualityLevel();
            var volume = AudioListener.volume;
            try
            {
                QualitySettings.SetQualityLevel(0);
                AudioListener.volume = 0f;
                yield return null;
                GameInput.SetMode(InputMode.Gameplay);
                Camera.aspect = Width / (float)Height;
                var style = Bootstrap.Rendering.Style;
                style.ApplyEnvironment(Camera);
                using var room = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Style = slot => style.GetMaterial(slot switch
                    {
                        RoomStyleSlots.Ground => StyleSlot.Ground,
                        RoomStyleSlots.Wall => StyleSlot.Wall,
                        RoomStyleSlots.Cover => StyleSlot.Wood,
                        RoomStyleSlots.Platform => StyleSlot.Platform,
                        _ => StyleSlot.Prop,
                    }),
                });
                Assert.That(room.Function, Is.EqualTo(RoomFunction.Boss));
                Assert.That(room.ViewMode, Is.EqualTo(mode));
                var spawn = room.EnemySpawns.Single(s => s.HasTag(RoomSpawnTags.Boss)).Position;
                var offset = mode == ViewModeId.FirstPerson ? new Vector3(-5f, 0f, -12f) : new Vector3(7f, 0f, -10f);
                var yaw = Quaternion.LookRotation(-offset).eulerAngles.y;
                SpawnPlayer(Views, spawn + offset, yaw);
                Views.Enter(mode, room.CreateViewContext(Player));
                Views.SetLook(yaw, 6f);
                var enemies = Bootstrap.Enemies;
                enemies.BindRoom(room);
                try
                {
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);
                    var boss = enemies.Spawn(enemyId, spawn);
                    Assert.That(boss.IsBoss, Is.True);
                    DisablePlayerCrits();
                    for (var i = 0; i < 400; i++)
                    {
                        if (boss.State == EnemyState.Windup && boss.CurrentWarning != null && boss.CurrentWarning.Progress >= 0.35f) break;
                        yield return null;
                    }

                    Assert.That(boss.State, Is.EqualTo(EnemyState.Windup), shot);
                    var captured = false;
                    yield return RenderProbe.Capture(Camera, frame =>
                    {
                        captured = true;
                        var distinct = new HashSet<int>(frame.Pixels.Select(p => (p.r << 16) | (p.g << 8) | p.b));
                        Assert.That(distinct.Count, Is.GreaterThan(200), shot + " 画面应有内容");
                        var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots"));
                        Directory.CreateDirectory(directory);
                        var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                        image.SetPixels32(frame.Pixels);
                        image.Apply();
                        File.WriteAllBytes(Path.Combine(directory, shot + ".png"), image.EncodeToPNG());
                        Object.Destroy(image);
                    });
                    Assert.That(captured, Is.True);
                }
                finally
                {
                    enemies.Clear();
                    Views.Exit();
                }
            }
            finally
            {
                AudioListener.volume = volume;
                QualitySettings.SetQualityLevel(quality);
            }
        }
    }
}
