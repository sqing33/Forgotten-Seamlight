using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 房间布局数据格式的读取与数据校验(任务 10.1;design.md D12)。这些检查不需要场景:
    /// 每个问题都要写明模板和字段,并且覆盖 room-system 规格"房间模板"对各档位的承诺。
    /// </summary>
    public sealed class RoomLayoutFormatTests
    {
        private const string Sample = RoomTestSupport.SampleTemplateId;

        private RoomBuildConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = new RoomBuildConfig();
        }

        [Test]
        public void SampleLayout_ReadsEveryField_InMetresWithTheDocumentedAxes()
        {
            var layout = RoomTestSupport.LoadLayout();

            Assert.That(layout.Id, Is.EqualTo(Sample));
            Assert.That(layout.World, Is.EqualTo("world.pastoral"));
            Assert.That(layout.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
            Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat));
            Assert.That(layout.Arena.Size, Is.EqualTo(new Vector2(36f, 28f)));
            Assert.That(layout.Arena.WallHeight, Is.EqualTo(6f));
            Assert.That(layout.Cover, Has.Count.EqualTo(8));
            Assert.That(layout.Cover[5].Yaw, Is.EqualTo(20f), "yaw 是可选字段,写了就要读出来。");
            Assert.That(layout.Cover[7].Base, Is.EqualTo(1f), "base 是可选字段,写了就要读出来。");
            Assert.That(layout.Cover[0].Base, Is.EqualTo(0f), "base 缺省是 0。");
            Assert.That(layout.Platforms, Has.Count.EqualTo(1));
            Assert.That(layout.Ramps, Has.Count.EqualTo(2));
            Assert.That(layout.Ramps[0].Rise, Is.EqualTo(1f));
            Assert.That(layout.PlayerSpawn.Position, Is.EqualTo(new Vector3(0f, 0f, -11f)));
            Assert.That(layout.EnemySpawns, Has.Count.EqualTo(9));
            Assert.That(layout.EnemySpawns[7].Tags, Is.EquivalentTo(new[] { RoomSpawnTags.Elevated }));
            Assert.That(layout.Doors, Has.Count.EqualTo(4));
            Assert.That(layout.Doors[0].Role, Is.EqualTo(RoomDoorRole.Entry));
            Assert.That(layout.Doors[1].Position, Is.EqualTo(new Vector2(-18f, 4f)));
            Assert.That(layout.Props.WindFlags, Has.Count.EqualTo(3));
            Assert.That(layout.Props.GrassPatches[0].Radius, Is.EqualTo(2.5f));
            Assert.That(layout.RewardSpot, Is.EqualTo(new Vector3(0f, 0f, -7f)));
        }

        [Test]
        public void SampleLayout_PassesDataValidation()
        {
            var issues = RoomTestSupport.ValidateLayout(RoomTestSupport.LoadLayout(), _config);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
        }

        [Test]
        public void Reader_MissingField_NamesTheTemplateAndTheField()
        {
            var json = RoomTestSupport.LoadText().Replace("\"rewardSpot\": [0, 0, -7]", "\"description2\": \"\"");
            var issues = RoomTestSupport.ReadIssues(json);

            RoomTestSupport.AssertIssue(issues, "rewardSpot");
            RoomTestSupport.AssertIssue(issues, "description2");
        }

        [Test]
        public void Reader_WrongShapeOrUnknownValue_NamesTheExactElement()
        {
            var json = RoomTestSupport.LoadText()
                .Replace("\"position\": [14, 0, 10]", "\"position\": [14, 10]")
                .Replace("\"viewMode\": \"overTheShoulder\"", "\"viewMode\": \"overShoulder\"")
                .Replace("\"role\": \"entry\"", "\"role\": \"entrance\"")
                .Replace("{ \"center\": [9, -5], \"size\": [5, 1], \"height\": 1.2 }", "{ \"center\": [9, -5], \"size\": [5, \"wide\"], \"height\": 1.2 }");
            var issues = RoomTestSupport.ReadIssues(json);

            RoomTestSupport.AssertIssue(issues, "enemySpawns[1].position");
            RoomTestSupport.AssertIssue(issues, "viewMode");
            RoomTestSupport.AssertIssue(issues, "doors[0].role");
            RoomTestSupport.AssertIssue(issues, "cover[1].size[1]");
        }

        [Test]
        public void Reader_IdDifferentFromTheIndexEntry_IsAnError()
        {
            var issues = RoomTestSupport.ReadIssues(RoomTestSupport.LoadText(), "pastoral.ots.combat.other");
            RoomTestSupport.AssertIssue(issues, "id", "pastoral.ots.combat.other");
        }

        [Test]
        public void Reader_BrokenJson_IsReportedAgainstTheTemplateFile()
        {
            var issues = RoomTestSupport.ReadIssues("{ \"id\": ");
            Assert.That(issues, Has.Count.EqualTo(1));
            Assert.That(issues[0].Table, Is.EqualTo(RoomLayoutFiles.FileOf(Sample)));
            Assert.That(issues[0].Code, Is.EqualTo(ContentIssueCode.ParseError));
        }

        [Test]
        public void Validation_DoorSocketOffTheBoundary_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Doors[2].Position = new Vector2(0f, 12f);

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "doors[2].position");
        }

        [Test]
        public void Validation_DoorSocketInACornerOrCrowdingAnother_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Doors[1].Position = new Vector2(-18f, 13f);
            layout.Doors[3].Position = new Vector2(3f, 14f);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "doors[1].position");
            RoomTestSupport.AssertIssue(issues, "doors[3].position");
        }

        [Test]
        public void Validation_WrongNumberOfDoors_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Doors.RemoveAt(3);
            layout.Doors.RemoveAt(0);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "doors");
            Assert.That(issues.FindAll(issue => issue.Field == "doors"), Has.Count.EqualTo(2), "没有入口、出口不够各算一条。");
        }

        [Test]
        public void Validation_SpawnInsideGeometry_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();

            // 敌人出现点压在一段矮墙上;玩家出生点紧贴一个粗树桩;奖励点埋在平台的侧面里。
            layout.EnemySpawns[5].Position = new Vector3(-9f, 0f, -5f);
            layout.PlayerSpawn.Position = new Vector3(-11.5f, 0f, 5f);
            layout.RewardSpot = new Vector3(0f, 0f, 1f);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "enemySpawns[5].position");
            RoomTestSupport.AssertIssue(issues, "playerSpawn.position");
            RoomTestSupport.AssertIssue(issues, "rewardSpot");
        }

        [Test]
        public void Validation_PositionFloatingOrOutsideTheArena_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.EnemySpawns[0].Position = new Vector3(-14f, 1f, 10f);
            layout.EnemySpawns[0].Tags = new List<string> { RoomSpawnTags.Elevated };
            layout.EnemySpawns[1].Position = new Vector3(17.8f, 0f, 10f);
            layout.Props.WindFlags[0] = new Vector3(-30f, 0f, 0f);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "enemySpawns[0].position");
            RoomTestSupport.AssertIssue(issues, "enemySpawns[1].position");
            RoomTestSupport.AssertIssue(issues, "props.windFlags[0]");
        }

        [Test]
        public void Validation_EnemySpawnOnTopOfThePlayer_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.EnemySpawns[5].Position = new Vector3(2f, 0f, -11f);

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "enemySpawns[5].position");
        }

        [Test]
        public void Validation_SpawnTagsMustBeKnownAndMatchTheHeight()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.EnemySpawns[0].Tags = new List<string> { RoomSpawnTags.Ground, "flying" };
            layout.EnemySpawns[7].Tags = new List<string> { RoomSpawnTags.Ground };
            layout.EnemySpawns[2].Tags = new List<string>();

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "enemySpawns[0].tags[1]");
            RoomTestSupport.AssertIssue(issues, "enemySpawns[7].tags");
            RoomTestSupport.AssertIssue(issues, "enemySpawns[2].tags");
        }

        [Test]
        public void Validation_RampTooSteepOrHangingInTheAir_IsRejected()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Ramps[0].Size = new Vector2(3f, 1f);
            layout.Ramps[1].Base = 0.5f;
            layout.Ramps[1].Rise = 0.5f;

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "ramps[0].rise");
            RoomTestSupport.AssertIssue(issues, "ramps[1].base");
        }

        [Test]
        public void Validation_TopDown2DTemplate_MustStayOnOnePlaneWithNothingToJumpOnto()
        {
            // room-system"房间模板":2D 档位的模板保证在平面内可玩。把样例改成 2D 俯视,它的平台、坡道、
            // 平台上的出现点和旗帜、悬空的掩体都要被指出来。
            var layout = RoomTestSupport.LoadLayout();
            layout.ViewMode = ViewModeId.TopDown2D;

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "platforms");
            RoomTestSupport.AssertIssue(issues, "ramps");
            RoomTestSupport.AssertIssue(issues, "cover[7].base");
            RoomTestSupport.AssertIssue(issues, "enemySpawns[7].position");
            RoomTestSupport.AssertIssue(issues, "enemySpawns[8].position");
            RoomTestSupport.AssertIssue(issues, "props.windFlags[2]");
        }

        [Test]
        public void Validation_TopDown2DTemplate_FlatLayoutPasses()
        {
            var layout = FlattenedSample();
            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
        }

        [Test]
        public void Validation_TopDown2DTemplate_ObstaclesMustBeTallEnoughToBlockShots()
        {
            var layout = FlattenedSample();
            layout.Cover[0].Height = 1.2f;

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "cover[0].height");
        }

        [Test]
        public void Validation_3DTemplate_NeedsCover()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Cover.RemoveRange(2, layout.Cover.Count - 2);

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "cover");
        }

        [Test]
        public void Validation_3DTemplate_NeedsAHeightDifference()
        {
            var layout = FlattenedSample();
            layout.ViewMode = ViewModeId.FirstPerson;

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "platforms");
        }

        [Test]
        public void Validation_3DTemplate_PlatformMustBeReachableByRampOrJump()
        {
            // 把平台抬到跳不上去的高度,同时拆掉坡道:它成了一块上不去的台子。
            var layout = RoomTestSupport.LoadLayout();
            layout.Ramps.Clear();
            layout.Platforms[0].Height = 2.5f;
            layout.Cover.RemoveAt(7);
            layout.EnemySpawns.RemoveRange(7, 2);
            layout.Props.WindFlags.RemoveAt(2);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "platforms[0]");
            RoomTestSupport.AssertIssue(issues, "platforms");
        }

        [Test]
        public void Validation_3DTemplate_LowPlatformWithoutRampIsReachableByJump()
        {
            // 同一块平台只有 1 米高、没有坡道:玩家跳得上去,数据校验放行(敌人走不上去的问题由导航校验管)。
            var layout = RoomTestSupport.LoadLayout();
            layout.Ramps.Clear();
            layout.EnemySpawns.RemoveRange(7, 2);
            layout.EnemySpawns.Add(new RoomEnemySpawn { Position = new Vector3(0f, 0f, -1.5f), Tags = new List<string> { RoomSpawnTags.Ground } });

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
        }

        [Test]
        public void Validation_StartAndRestTemplates_MustNotHaveEnemySpawns()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.Function = RoomFunction.Rest;

            RoomTestSupport.AssertIssue(RoomTestSupport.ValidateLayout(layout, _config), "enemySpawns");
        }

        [Test]
        public void Validation_PastoralTemplate_NeedsWindFlagsAndGrass()
        {
            // shard-worlds"田园世界":草和旗帜指示风向,所以田园的模板必须给出它们的位置。
            var layout = RoomTestSupport.LoadLayout();
            layout.Props.WindFlags.Clear();
            layout.Props.GrassPatches.RemoveRange(1, layout.Props.GrassPatches.Count - 1);

            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            RoomTestSupport.AssertIssue(issues, "props.windFlags");
            RoomTestSupport.AssertIssue(issues, "props.grassPatches");
        }

        /// <summary>
        /// WP-06 补齐 TopDown3D / SideScroll25D / SideScroll2D 后,六个正式档位都有实现:
        /// 原来用 SideScroll2D 验证"未实现档位被拒"的断言失效了(它现在合法);这里改验它也通过实现检查,
        /// 不再报 "viewMode" 问题。未实现档案的拒绝路径改由 ViewModeProfileTests / ViewTransitionTests 用空档案覆盖。
        /// </summary>
        [Test]
        public void Validation_SideScroll2DMode_IsImplementedAndNoLongerRejectedAsUnimplemented()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.ViewMode = ViewModeId.SideScroll2D;
            var issues = RoomTestSupport.ValidateLayout(layout, _config);
            foreach (var issue in issues)
            {
                Assert.That(issue.Field, Is.Not.EqualTo("viewMode"), "六个正式档位都已实现,不应再因未实现被拒绝:" + issue);
            }
        }

        /// <summary>样例去掉一切高低差之后的样子:一份合法的 2D 俯视布局。</summary>
        private static RoomLayout FlattenedSample()
        {
            var layout = RoomTestSupport.LoadLayout();
            layout.ViewMode = ViewModeId.TopDown2D;
            layout.Platforms.Clear();
            layout.Ramps.Clear();
            layout.Cover.RemoveAt(7);
            layout.EnemySpawns.RemoveRange(7, 2);
            layout.EnemySpawns.Add(new RoomEnemySpawn { Position = new Vector3(0f, 0f, 2f), Tags = new List<string> { RoomSpawnTags.Ground } });
            layout.Props.WindFlags.RemoveAt(2);
            foreach (var cover in layout.Cover)
            {
                // 从正上方看不出高矮:2D 档位里的障碍都得高到确实挡得住子弹。
                cover.Height = 2.5f;
            }

            return layout;
        }
    }
}
