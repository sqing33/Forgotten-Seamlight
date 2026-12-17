using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;
using RoomFunction = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 皮影戏世界三个战斗房模板的真实旅程实跑(种子自动筛选):在游戏里从主菜单开局,
    /// 首战门进入皮影戏房间,按 ×5 比例放大构建、进入(规则横幅/相机裁剪面)、清房并换到下一间房。
    /// 继承 SimulatedInputTestBase,由 JourneyPilot 走真实菜单与操作,不预建测试场景。
    /// </summary>
    public sealed class ShadowPlayJourneyTests : SimulatedInputTestBase
    {
        private const string WorldId = "world.shadowplay";

        private static readonly (string Plan, string Layout, Vector2 Base)[] Templates =
        {
            ("room.shadowplay.combat.a", "shadowplay.ots.combat.stage-backstage", new Vector2(40f, 30f)),
            ("room.shadowplay.combat.b", "shadowplay.ots.combat.lantern-corridor", new Vector2(46f, 24f)),
            ("room.shadowplay.combat.c", "shadowplay.ots.combat.prop-vault", new Vector2(36f, 32f)),
        };

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_StageBackstage_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.shadowplay.combat.a", "shadowplay.ots.combat.stage-backstage", new Vector2(40f, 30f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_LanternCorridor_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.shadowplay.combat.b", "shadowplay.ots.combat.lantern-corridor", new Vector2(46f, 24f));

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_PropVault_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.shadowplay.combat.c", "shadowplay.ots.combat.prop-vault", new Vector2(36f, 32f));

        private IEnumerator JourneysThrough(string planId, string layoutId, Vector2 baseSize)
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, WorldId, "overShoulder");
            var seed = FindSeed(WorldId, planId);
            Assert.That(seed, Is.GreaterThan(0), "在 400 个种子里应能筛到首战门通向 " + planId + " 的局");

            Bootstrap.ConfigureReplay(new[]
            {
                "-shardsSeed", seed.ToString(), "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod",
            });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null);
            Assert.That(game, Is.Not.Null);

            for (var i = 0; i < 30000 && !pilot.Finished && (game.Run == null || !game.InControl || game.Run.RoomsReached < 1); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "旅程未进入首个战斗房");
            Assert.That(game.Run, Is.Not.Null, pilot.Diagnostic ?? "旅程未开局");
            Assert.That(game.Run.CurrentRoom.WorldId, Is.EqualTo(WorldId), "首战应落在皮影戏世界");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.EqualTo(layoutId), "首战房间应是 " + layoutId);
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(5f), "真实旅程进入的房间应按 ×5 放大");
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(baseSize.x * 5f).Within(0.1f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(baseSize.y * 5f).Within(0.1f));
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(1500f).Within(0.5f), "越肩镜头在放大房间里的远景裁剪面按 ×5 放大");
            Assert.That(game.WorldRuleBanner(game.Run.CurrentRoom), Is.EqualTo(Bootstrap.Localizer.Get("world.shadowplay.rule.name")), "进房横幅应是皮影戏规则名");
            route.Dispose();

            var enteredAt = Time.time;
            for (var i = 0; i < 150000 && !pilot.Finished && !(game.Run.RoomsReached == 1 && game.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "清房超时");
            Assert.That(game.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), pilot.Diagnostic ?? "清房状态未到达");
            var clearedAt = Time.time;
            for (var i = 0; i < 80000 && !pilot.Finished && !(game.Run.RoomsReached >= 2 && game.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "换房超时");
            Assert.That(game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房");
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(layoutId), "换房后应进入下一间不同的房间");
            Debug.Log($"[Shards][ShadowPlay] real-flow seed={seed} room={layoutId} scale=5 bounds={baseSize.x * 5f}x{baseSize.y * 5f} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} transition_game_seconds={Time.time - clearedAt:0.00} next={game.Room.TemplateId}");
        }

        /// <summary>按 JourneyPilot 的默认选门策略,找一个首战门通向指定房间计划的种子。</summary>
        private int FindSeed(string worldId, string planId)
        {
            var content = Bootstrap.Combat.Content;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("shadowplay-scan", 100f));
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var run = RunState.Start(content, seed, Fresh());
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                var doors = run.Doors;
                if (doors == null || doors.Count == 0) continue;
                var pick = PickPilotDoor(doors);
                if (pick < 0 || pick >= doors.Count) continue;
                var door = doors[pick];
                if (door.Function == RoomFunction.Combat && door.WorldId == worldId && door.TemplateId == planId) return (int)seed;
            }

            return -1;
        }

        private static int PickPilotDoor(IReadOnlyList<RoomPlan> doors)
        {
            var normal = 0;
            for (var i = 0; i < doors.Count; i++)
            {
                if (doors[i].Function != RoomFunction.Combat) continue;
                normal = i;
                if (doors[i].Reward != RewardCategory.Heal) return i;
            }

            return normal;
        }
    }
}
