using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 真实旅程回放（固定步长 + 无敌护航，种子 4）中等到并清空一间田园放大房，再验证经真实门/换房流程切到下一间房。
    /// 只做田园的换房取证，不复用/不放宽共享覆盖测试的断言。
    /// </summary>
    public sealed class PastoralJourneyTests : SimulatedInputTestBase
    {
        private const float Factor = 5f;

        private static RoomLayout LoadRawTemplate(string templateId)
        {
            foreach (var directory in new[] { "Data", "Crossing", "Clay", "Dunhuang", "StainedGlass" })
            {
                var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, directory));
                var file = RoomLayoutFiles.FileOf(templateId);
                if (!source.Exists(file)) continue;
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(templateId, source.ReadText(file), issues);
                Assert.That(issues, Is.Empty, templateId + " 原始布局应可读:\n" + RoomTestSupport.Describe(issues));
                return layout;
            }
            return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator RealJourney_ClearsPastoralCombatRoom_AndTransitionsToNextRoom()
        {
            Bootstrap.ConfigureReplay(new[] { "-shardsSeed", "4", "-shardsPilot", "full", "-shardsPilotDir", "unused", "-shardsFixedStep", "-shardsGod" });
            var pilot = Bootstrap.GetComponent<JourneyPilot>();
            var game = Bootstrap.Journey;
            Assert.That(pilot, Is.Not.Null, "真实旅程回放驱动应存在。");
            Assert.That(game, Is.Not.Null, "旅程控制器应存在。");
            RoomPlan activePlan = null;
            RoomPlan lastCleared = null;
            var pendingTransition = false;
            var clearedRoomsReached = 0;
            var pastoralEntered = false;
            var pastoralCleared = false;
            var transitioned = false;
            var enteredAt = 0f;
            var clearedAt = 0f;
            var route = new List<string>();
            for (var i = 0; i < 300000 && !pilot.Finished && !(pastoralCleared && transitioned); i++)
            {
                yield return null;
                UiInputPump.Pump();
                if (game.Run == null) continue;
                if (pendingTransition && game.InControl && game.Run.RoomsReached > clearedRoomsReached)
                {
                    Debug.Log($"[Shards][Pastoral][Journey] transition_seconds={(Time.time - clearedAt):0.00} rooms={game.Run.RoomsReached} " +
                              $"to={game.Run.CurrentRoom?.TemplateId} world={game.Run.CurrentRoom?.WorldId}");
                    if (pastoralCleared) transitioned = true;
                    pendingTransition = false;
                }

                if (!game.InControl) continue;
                var plan = game.Run.CurrentRoom;
                if (plan == null || plan == lastCleared) continue;
                if (plan.HasEnemies && plan != activePlan)
                {
                    activePlan = plan;
                    var room = game.Room;
                    Assert.That(room, Is.Not.Null);
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), room.TemplateId + " 应处于 ×5 缩放房间。");
                    var raw = LoadRawTemplate(room.TemplateId);
                    Assert.That(raw, Is.Not.Null, "找不到模板 " + room.TemplateId + " 的原始布局。");
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f), room.TemplateId);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f), room.TemplateId);
                    enteredAt = Time.time;
                    route.Add(plan.WorldId + "/" + room.TemplateId);
                    if (plan.WorldId == "world.pastoral")
                    {
                        pastoralEntered = true;
                        Debug.Log($"[Shards][Pastoral][Journey] enter world={plan.WorldId} template={room.TemplateId} " +
                                  $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} build_ms={room.Stats.TotalMilliseconds:0.0} " +
                                  $"enemies={plan.Encounter.EnemyCount} waves={plan.Encounter.Waves.Count}");
                    }
                }

                if (activePlan != null && plan == activePlan && game.Run.Phase == RunPhase.RoomCleared)
                {
                    if (plan.WorldId == "world.pastoral")
                    {
                        pastoralCleared = true;
                        Debug.Log($"[Shards][Pastoral][Journey] cleared world={plan.WorldId} template={game.Room?.TemplateId} " +
                                  $"clear_seconds={(Time.time - enteredAt):0.00} roomsCleared={game.Run.RoomsCleared}");
                    }
                    clearedAt = Time.time;

                    lastCleared = activePlan;
                    activePlan = null;
                    clearedRoomsReached = game.Run.RoomsReached;
                    pendingTransition = true;
                }
            }

            Debug.Log($"[Shards][Pastoral][Journey] route={string.Join(" -> ", route)} pastoral_entered={pastoralEntered} " +
                      $"pastoral_cleared={pastoralCleared} transitioned={transitioned} pilot_finished={pilot.Finished}");
            Assert.That(pilot.Finished, Is.False, pilot.Diagnostic ?? "真实旅程在田园房清房换房前结束。");
            Assert.That(pastoralEntered, Is.True, "真实旅程应进入至少一间田园 ×5 战斗房。");
            Assert.That(pastoralCleared, Is.True, "真实旅程应清空至少一间田园 ×5 战斗房。");
            Assert.That(transitioned, Is.True, "田园房清房后应通过真实换房流程进入下一间房。");
        }
    }
}
