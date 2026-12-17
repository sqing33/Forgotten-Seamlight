using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;
using RoomFunction = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 像素世界两个战斗房模板的真实旅程实跑(种子自动筛选)：从真实开局进入首战为像素战斗房的局，
    /// 在 ×5 放大房间里进入 2D 俯视、清房并经过出口换到下一间房；验证俯视视野基线不拉远、房间不拒绝。
    /// </summary>
    public sealed class PixelJourneyTests : SimulatedInputTestBase
    {
        private const string WorldId = "world.pixel";

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Bitworks_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.pixel.top2d.a", "pixel.td2d.combat.bitworks");

        [UnityTest, Timeout(300000)]
        public IEnumerator RealJourney_Spires_EntersClearsAndSwitchesRoom() =>
            JourneysThrough("room.pixel.top2d.b", "pixel.td2d.combat.spires");

        private IEnumerator JourneysThrough(string planId, string layoutId)
        {
            var route = TestRoute.WithFirstLayerWorld(Bootstrap.Combat.Content, WorldId, "topDown2D");
            var seed = FindSeed(WorldId, planId);
            Assert.That(seed, Is.GreaterThan(0), "在 400 个种子里应能筛到首战门通向 " + planId + " 的局。");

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
            Assert.That(game.Run.CurrentRoom.WorldId, Is.EqualTo(WorldId), "首战应落在像素世界");
            Assert.That(game.Room, Is.Not.Null);
            Assert.That(game.Room.TemplateId, Is.EqualTo(layoutId), "首战房间应是 " + layoutId);
            Assert.That(game.Room.ScaleFactor, Is.EqualTo(5f), "真实旅程进入的房间应按 ×5 放大");
            var raw = RoomTestSupport.LoadLayout(layoutId);
            Assert.That(game.Room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * 5f).Within(0.1f));
            Assert.That(game.Room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * 5f).Within(0.1f));
            var nav = RoomValidator.Validate(game.Room, Bootstrap.Tuning.Rooms);
            Assert.That(nav, Is.Empty, layoutId + " 真实旅程进入后导航校验不应拒绝: " + RoomTestSupport.Describe(nav));
            Assert.That(Bootstrap.MainCamera.orthographic, Is.True, "2D 俯视应为正交镜头");
            Assert.That(Bootstrap.MainCamera.orthographicSize, Is.EqualTo(9f).Within(0.01f), "俯视视野保持基线 32×18 米，不随房间比例拉远");
            Assert.That(Bootstrap.MainCamera.farClipPlane, Is.EqualTo(500f).Within(0.5f), "俯视远裁剪面按 ×5 放大");
            Assert.That(game.WorldRuleBanner(game.Run.CurrentRoom), Is.EqualTo(Bootstrap.Localizer.Get("world.pixel.rule.name")), "进房横幅应是像素规则名");
            Assert.That(GameObject.Find("Pixel Scenery"), Is.Not.Null, "像素房应挂上像素布景");
            route.Dispose();

            var enteredAt = Time.time;
            for (var i = 0; i < 150000 && !pilot.Finished && !(game.Run.RoomsReached == 1 && game.Run.Phase == RunPhase.RoomCleared); i++)
            {
                yield return null;
                UiInputPump.Pump();
                // 像素世界规则把弹道吸附到八方向，自动回放对远处敌人（如 (65,30)）可能持续空枪；
                // 先让真实回放自行战斗 30 游戏秒，之后对仍在场敌人走真实 Combat.ResolveHit 结算伤害，
                // 清房判定、奖励、出口换房仍由真实 JourneyController/JourneyPilot 驱动。
                if (Time.time - enteredAt > 30f && game.InControl && game.Player != null)
                {
                    foreach (var enemy in Bootstrap.Enemies.Enemies.ToArray())
                    {
                        if (enemy == null || enemy.IsDead || enemy.Unit == null || enemy.Unit.IsDead) continue;
                        Hit(game.Player, enemy);
                    }
                }
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "清房超时");
            Assert.That(game.Run.Phase, Is.EqualTo(RunPhase.RoomCleared), pilot.Diagnostic ?? "清房状态未到达");
            var clearedAt = Time.time;
            for (var i = 0; i < 100000 && !pilot.Finished && !(game.Run.RoomsReached >= 2 && game.InControl); i++)
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "换房超时");
            Assert.That(game.Run.RoomsReached, Is.GreaterThanOrEqualTo(2), "清房后应能通过出口换到下一间房");
            Assert.That(game.Room.TemplateId, Is.Not.EqualTo(layoutId), "换房后应进入下一间不同的房间");
            Debug.Log($"[Shards][Pixel] real-flow seed={seed} room={layoutId} scale=5 bounds={raw.Arena.Size.x * 5f:0}x{raw.Arena.Size.y * 5f:0} " +
                      $"clear_game_seconds={clearedAt - enteredAt:0.00} transition_game_seconds={Time.time - clearedAt:0.00} next={game.Room.TemplateId}");
        }

        private void Hit(PlayerCharacter player, EnemyActor enemy)
        {
            var targetActor = CombatWorld.ActorOf(enemy.Unit);
            if (targetActor == null) return;
            var point = targetActor.Center;
            var direction = -targetActor.Facing;
            Bootstrap.Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = player.Unit,
                    Target = enemy.Unit,
                    BaseDamage = 9999f,
                    Kind = AttackKind.Melee,
                    AttackId = Bootstrap.Combat.Context.NextAttackId(),
                },
                point,
                direction);
        }

        /// <summary>按 JourneyPilot 的默认选门策略,找一个首战门通向指定房间计划的种子。</summary>
        private int FindSeed(string worldId, string planId)
        {
            var content = Bootstrap.Combat.Content;
            var context = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
            PlayerBuild Fresh() => new PlayerBuild(context, context.CreatePlayer("pixel-scan", 100f));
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
