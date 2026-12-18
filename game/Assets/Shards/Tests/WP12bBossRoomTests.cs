using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>WP-12b 的 6 张新首领房独立布局：未登记共享表，直接读文件；×5 放大后布局、导航与首领生成/清房。</summary>
    public sealed class WP12bBossRoomTests : GameplayTestBase
    {
        private const float Factor = 5f;

        private struct RoomSpec
        {
            public string Id;
            public string World;
            public ViewModeId Mode;
            public string Boss;
        }

        private static readonly RoomSpec[] Rooms =
        {
            new RoomSpec { Id = "papercut.td3d.boss.fold-city", World = "world.papercut", Mode = ViewModeId.TopDown3D, Boss = "enemy.boss.zhe_cheng" },
            new RoomSpec { Id = "papercut.td3d.boss.paper-silhouette", World = "world.papercut", Mode = ViewModeId.TopDown3D, Boss = "enemy.boss.jian_ying" },
            new RoomSpec { Id = "papercut.sc25d.boss.stack-bridge", World = "world.papercut", Mode = ViewModeId.SideScroll25D, Boss = "enemy.boss.die_qiao" },
            new RoomSpec { Id = "papercut.sc25d.boss.kite-ridge", World = "world.papercut", Mode = ViewModeId.SideScroll25D, Boss = "enemy.boss.zhi_yuan" },
            new RoomSpec { Id = "pixel.ss2d.boss.broken-grid", World = "world.pixel", Mode = ViewModeId.SideScroll2D, Boss = "enemy.boss.duan_ge" },
            new RoomSpec { Id = "pixel.ss2d.boss.missing-frame", World = "world.pixel", Mode = ViewModeId.SideScroll2D, Boss = "enemy.boss.que_zhen" },
        };

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            SpawnPlayer(Views, Vector3.zero, 0f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NewBossRooms_IndependentData_X5LayoutNavAndBossSpawnClear()
        {
            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Data"));
            foreach (RoomSpec spec in Rooms)
            {
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(spec.Id, source.ReadText(RoomLayoutFiles.FileOf(spec.Id)), issues);
                Assert.That(issues, Is.Empty, spec.Id + " 布局读入:\n" + RoomTestSupport.Describe(issues));
                Assert.That(layout.World, Is.EqualTo(spec.World), spec.Id);
                Assert.That(layout.ViewMode, Is.EqualTo(spec.Mode), spec.Id);
                Assert.AreEqual(RoomFunction.Boss, layout.Function, spec.Id);
                Assert.That(Bootstrap.RoomTemplates.Find(spec.Id), Is.Null, spec.Id + " 不应登记进共享房间模板表");

                RoomLayoutScale.Apply(layout, Bootstrap.Tuning.Rooms);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), spec.Id);
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, issues);
                Assert.That(issues, Is.Empty, spec.Id + " ×5 布局校验:\n" + RoomTestSupport.Describe(issues));

                using var room = RoomBuilder.Build(layout, new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                var nav = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(nav, Is.Empty, spec.Id + " ×5 导航校验:\n" + RoomTestSupport.Describe(nav));
                Assert.That(room.EnemySpawns.Any(s => s.HasTag(RoomSpawnTags.Boss)), Is.True, spec.Id + " 要有 Boss 出现点");

                Player.Motor.Teleport(room.PlayerSpawn);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 12f);
                Bootstrap.Enemies.BindRoom(room);
                yield return null;

                var spawn = room.EnemySpawns.First(s => s.HasTag(RoomSpawnTags.Boss)).Position;
                var boss = Bootstrap.Enemies.Spawn(spec.Boss, spawn);
                Assert.That(boss.IsBoss, Is.True, spec.Id);
                Assert.That(boss.Navigator.UsesNavMesh, Is.True, spec.Id + " 放大的首领房首领应站在导航网格上");
                Assert.That(boss.Def.Id, Is.EqualTo(spec.Boss), spec.Id);

                Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 2f + 1000f);
                Assert.That(boss.IsDead, Is.True, spec.Id);
                Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, spec.Id + " 击败首领后清房");

                Bootstrap.Enemies.Clear();
                Views.Exit();
                yield return null;
            }
        }
    }
}
