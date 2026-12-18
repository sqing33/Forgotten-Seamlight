using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Narrative;
using Shards.Core.Run;
using Shards.Core.Tests.Difficulty;
using Shards.Core.Tests.Run;

namespace Shards.Core.Tests.Enemies
{
    /// <summary>WP-12b 首领池：第 3–5 层候选（剪纸 H×2、剪纸 B×2、像素 P×2）与终局候选。</summary>
    public class WP12bBossPoolTests
    {
        private static readonly string[] Layer3 = { "enemy.boss.zhe_cheng", "enemy.boss.jian_ying" };
        private static readonly string[] Layer4 = { "enemy.boss.die_qiao", "enemy.boss.zhi_yuan" };
        private static readonly string[] Layer5 = { "enemy.boss.duan_ge", "enemy.boss.que_zhen" };
        private static readonly string[] All = Layer3.Concat(Layer4).Concat(Layer5).ToArray();

        private static ContentDatabase Db() => TestData.RealContent().Database;

        private static JObject Handoff()
        {
            string path = Path.Combine(TestData.DataDirectory, "wp12b", "boss_pool_handoff.json");
            Assert.That(File.Exists(path), Is.True, path);
            return JObject.Parse(File.ReadAllText(path));
        }

        [Test]
        public void 第3至5层首领候选在独立数据里_主表run还是临时占位()
        {
            JObject root = Handoff();
            string[][] expected = { Layer3, Layer4, Layer5 };
            string[] worlds = { "world.papercut", "world.papercut", "world.pixel" };
            string[] modes = { "topDown3D", "sideScroll25D", "sideScroll2D" };
            for (int i = 0; i < 3; i++)
            {
                JArray layer = (JArray)root["bossCandidates"]["layer" + (i + 3)];
                Assert.That(layer, Is.Not.Null, "layer" + (i + 3));
                CollectionAssert.AreEquivalent(expected[i], layer.Select(x => (string)x["enemy"]).ToArray());
                foreach (JToken c in layer)
                {
                    Assert.AreEqual(worlds[i], (string)c["world"]);
                    Assert.AreEqual(modes[i], (string)c["viewMode"]);
                    Assert.AreEqual("new", (string)c["status"]);
                }
            }

            Assert.AreEqual("enemy.boss.duan_ge", (string)root["finalBoss"]["enemy"], "裂源终局候选是断格");

            // 主表 run.json 第 3–5 层仍是 WP-02 的临时占位：候选没写进去（类别/模板/viewMode 都没登记）。
            for (int i = 2; i < 5; i++)
            {
                LayerPlanDef layer = Db().Run.Layers[i];
                CollectionAssert.AreEqual(new[] { "enemy.boss.scarecrow" },
                    layer.BossCandidates.Select(c => c.Enemy).ToArray(), "第 " + (i + 1) + " 层仍为占位");
                foreach (string id in expected[i - 2])
                    CollectionAssert.DoesNotContain(layer.BossCandidates.Select(c => c.Enemy).ToArray(), id);
            }

            // 现状前提：世界在 worlds.json 里，但新档位不在允许清单里；类别池、Boss 模板也没有。
            Assert.That(Db().Worlds.Contains("world.papercut"), Is.True);
            Assert.That(Db().Worlds.Contains("world.pixel"), Is.True);
            Assert.That(Db().Worlds.Get("world.papercut").Allows(ViewMode.TopDown3D), Is.False, "现状：剪纸尚未开 H 档");
            Assert.That(Db().Worlds.Get("world.papercut").Allows(ViewMode.SideScroll25D), Is.False, "现状：剪纸尚未开 B 档");
            Assert.That(Db().Worlds.Get("world.pixel").Allows(ViewMode.SideScroll2D), Is.False, "现状：像素尚未开 P 档");
        }

        [Test]
        public void 六位新首领都是两阶段多招不可弹反_档位只开各自的一档()
        {
            string[][] groups = { Layer3, Layer4, Layer5 };
            ViewMode[] modes = { ViewMode.TopDown3D, ViewMode.SideScroll25D, ViewMode.SideScroll2D };
            string[] worlds = { "world.papercut", "world.papercut", "world.pixel" };
            for (int g = 0; g < groups.Length; g++)
            {
                foreach (string id in groups[g])
                {
                    EnemyDef boss = Db().Enemies.Get(id);
                    Assert.IsTrue(boss.IsBoss, id);
                    Assert.AreEqual(2, boss.Boss.PhaseCount, id + " 两阶段");
                    Assert.That(boss.Boss.TransitionDuration, Is.GreaterThan(0f), id + " 转场时长");
                    Assert.That(boss.Attacks.Count, Is.GreaterThanOrEqualTo(2), id + " 多招");
                    Assert.That(boss.Attacks.Any(a => !a.Parryable), Is.True, id + " 含不可弹反招");
                    Assert.That(new HashSet<string>(boss.Boss.Phases[0].Attacks).SetEquals(boss.Boss.Phases[1].Attacks), Is.False,
                        id + " 进入新阶段必须改变攻击集合");
                    foreach (BossPhaseDef phase in boss.Boss.Phases)
                    {
                        Assert.That(phase.Attacks, Is.Not.Empty, id);
                        foreach (string attackId in phase.Attacks)
                        {
                            EnemyAttackDef attack = boss.FindAttack(attackId);
                            Assert.That(attack, Is.Not.Null, id + "/" + attackId);
                            Assert.That(attack.Warning * phase.WindupScale, Is.GreaterThanOrEqualTo(0.4f), id + "/" + attackId);
                        }
                    }

                    CollectionAssert.AreEqual(new[] { modes[g] }, boss.ViewModes, id + " 只开 D02 本层一档");
                    CollectionAssert.AreEqual(new[] { worlds[g] }, boss.Worlds, id + " 只在 D02 本层世界");
                    Assert.IsTrue(boss.AppearsIn(worlds[g], modes[g]), id);
                    Assert.IsFalse(boss.AppearsIn(worlds[g], g == 0 ? ViewMode.SideScroll25D : ViewMode.TopDown3D), id + " 其他档不出现");
                }
            }
        }

        [Test]
        public void 五层首领候选合起来是五档互异_含第一人称与二维()
        {
            // 层1：主表 run.json 的两位候选（田园 S）——WP-12a 已接。
            ViewMode layer1 = Db().Run.Layers[0].BossCandidates[0].ViewMode;
            // 层2：WP-12a 独立数据（水墨 F）。
            JObject wp12a = JObject.Parse(File.ReadAllText(Path.Combine(TestData.DataDirectory, "wp12a", "boss_pool_handoff.json")));
            ViewMode layer2 = ParseMode((string)wp12a["bossCandidates"]["layer2"][0]["viewMode"]);
            JObject root = Handoff();
            ViewMode[] rest = {
                ParseMode((string)root["bossCandidates"]["layer3"][0]["viewMode"]),
                ParseMode((string)root["bossCandidates"]["layer4"][0]["viewMode"]),
                ParseMode((string)root["bossCandidates"]["layer5"][0]["viewMode"]),
            };

            var all = new List<ViewMode> { layer1, layer2 };
            all.AddRange(rest);
            Assert.AreEqual(5, new HashSet<ViewMode>(all).Count, "五层候选的档位必须互异");
            CollectionAssert.AreEquivalent(new[]
            {
                ViewMode.OverShoulder, ViewMode.FirstPerson, ViewMode.TopDown3D, ViewMode.SideScroll25D, ViewMode.SideScroll2D,
            }, all.ToArray());
            Assert.That(all.Contains(ViewMode.FirstPerson), Is.True, "至少一位第一人称 F");
            Assert.That(all.Contains(ViewMode.SideScroll2D), Is.True, "至少一位二维 P");

            var ids = new HashSet<string>();
            foreach (JToken c in (JArray)wp12a["bossCandidates"]["layer1"]) ids.Add((string)c["enemy"]);
            foreach (JToken c in (JArray)wp12a["bossCandidates"]["layer2"]) ids.Add((string)c["enemy"]);
            foreach (string id in All) ids.Add(id);
            Assert.AreEqual(10, ids.Count, "十位独立首领 = 每层 2 候选");
        }

        [Test]
        public void 假设按交接清单登记后_种子实际能进入六位新首领()
        {
            ContentDatabase db = WithHandoffApplied(out ContentLoadResult loaded);
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));

            var seen = new HashSet<string>();
            for (ulong seed = 1; seed <= 60; seed++)
            {
                RunState run = RunState.StartJourney(db, seed, RunFixtures.EmptyBuild(db).Build);
                PlayOut(run);
                Assert.IsTrue(run.IsEnded, "种子 " + seed + " 应走完一局");
                foreach (RoomPlan room in run.History.Where(r => r.Function == RoomFunction.Boss && r.Layer >= 3))
                {
                    string id = room.Encounter.Waves[0].Enemies[0].EnemyId;
                    CollectionAssert.Contains(All, id, "第 " + room.Layer + " 层出了非候选首领 " + id);
                    Assert.AreEqual(new[] { id }.Length, 1);
                    seen.Add(id);
                }
            }

            CollectionAssert.AreEquivalent(All, seen.ToArray(), "六位新首领都要能被种子实际抽到");
        }

        [Test]
        public void 终局候选换成断格缺帧后_终局判定仍按第5层首领房而不是enemy_id()
        {
            ContentDatabase db = WithHandoffApplied(out ContentLoadResult loaded);
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            for (ulong seed = 1; seed <= 12; seed++)
            {
                RunState run = RunState.StartJourney(db, seed, RunFixtures.EmptyBuild(db).Build);
                PlayOut(run);
                Assert.AreEqual(RunOutcome.Victory, run.Outcome, "种子 " + seed);
                Assert.AreEqual(5, run.TotalLayers);
                StorySnapshot snap = StorySnapshotMapper.FromRun(run);
                Assert.AreEqual(5, snap.Layer, "终局节点是第 5 层");
                Assert.AreEqual(StoryRoomKind.Boss, snap.Room, "终局节点是首领房");
                CollectionAssert.Contains(Layer5, snap.BossId, "终局首领 id 来自第 5 层 bossCandidates（断格/缺帧），不写死任何 enemy id");
                Assert.IsEmpty(run.Doors, "终局胜利后不出过层门");
            }
        }

        private static ViewMode ParseMode(string text)
        {
            switch (text)
            {
                case "firstPerson": return ViewMode.FirstPerson;
                case "overShoulder": return ViewMode.OverShoulder;
                case "topDown3D": return ViewMode.TopDown3D;
                case "sideScroll25D": return ViewMode.SideScroll25D;
                case "sideScroll2D": return ViewMode.SideScroll2D;
                default: return ViewMode.TopDown2D;
            }
        }

        /// <summary>把 WP-12b 交接清单“假设已由 WP-16/18/23 登记”后在内存里跑：只用于验证种子可达性，不改磁盘。</summary>
        private static ContentDatabase WithHandoffApplied(out ContentLoadResult loaded)
        {
            InMemoryContentSource source = EncounterTestData.FullSource();

            JArray worlds = JArray.Parse(source.ReadText("worlds.json"));
            foreach (JToken w in worlds)
            {
                if ((string)w["id"] == "world.papercut")
                {
                    ((JArray)w["viewModes"]).Add("topDown3D");
                    ((JArray)w["viewModes"]).Add("sideScroll25D");
                }
                else if ((string)w["id"] == "world.pixel")
                {
                    ((JArray)w["viewModes"]).Add("sideScroll2D");
                }
            }
            source.Set("worlds.json", worlds.ToString());

            JArray templates = JArray.Parse(source.ReadText("room_templates.json"));
            templates.Add(new JObject { ["id"] = "room.papercut.boss.fold-city", ["nameKey"] = "room.papercut.boss.fold-city.name", ["world"] = "world.papercut", ["viewMode"] = "topDown3D", ["functions"] = new JArray("boss") });
            templates.Add(new JObject { ["id"] = "room.papercut.boss.paper-silhouette", ["nameKey"] = "room.papercut.boss.paper-silhouette.name", ["world"] = "world.papercut", ["viewMode"] = "topDown3D", ["functions"] = new JArray("boss") });
            templates.Add(new JObject { ["id"] = "room.papercut.boss.stack-bridge", ["nameKey"] = "room.papercut.boss.stack-bridge.name", ["world"] = "world.papercut", ["viewMode"] = "sideScroll25D", ["functions"] = new JArray("boss") });
            templates.Add(new JObject { ["id"] = "room.papercut.boss.kite-ridge", ["nameKey"] = "room.papercut.boss.kite-ridge.name", ["world"] = "world.papercut", ["viewMode"] = "sideScroll25D", ["functions"] = new JArray("boss") });
            templates.Add(new JObject { ["id"] = "room.pixel.boss.broken-grid", ["nameKey"] = "room.pixel.boss.broken-grid.name", ["world"] = "world.pixel", ["viewMode"] = "sideScroll2D", ["functions"] = new JArray("boss") });
            templates.Add(new JObject { ["id"] = "room.pixel.boss.missing-frame", ["nameKey"] = "room.pixel.boss.missing-frame.name", ["world"] = "world.pixel", ["viewMode"] = "sideScroll2D", ["functions"] = new JArray("boss") });
            source.Set("room_templates.json", templates.ToString());

            JObject run = JObject.Parse(source.ReadText("run.json"));
            JObject h = Handoff();
            for (int i = 0; i < 3; i++)
            {
                string mode = (string)h["bossCandidates"]["layer" + (i + 3)][0]["viewMode"];
                string world = (string)h["bossCandidates"]["layer" + (i + 3)][0]["world"];
                // 各层类别池按层累加：第 i+3 层加的类别，后面每层也要有。
                for (int k = i + 2; k < 5; k++)
                {
                    var cats = (JArray)((JObject)run["layers"][k])["roomCategories"];
                    cats.Add(new JObject { ["world"] = world, ["viewMode"] = mode });
                }
                JObject layer = (JObject)run["layers"][i + 2];
                var arr = new JArray();
                foreach (JToken c in (JArray)h["bossCandidates"]["layer" + (i + 3)])
                    arr.Add(new JObject { ["world"] = (string)c["world"], ["viewMode"] = (string)c["viewMode"], ["enemy"] = (string)c["enemy"] });
                layer["bossCandidates"] = arr;
            }
            source.Set("run.json", run.ToString());

            loaded = ContentLoader.Load(source);
            return loaded.Database;
        }

        private static void PlayOut(RunState run)
        {
            int guard = 0;
            while (!run.IsEnded && guard++ < 300)
            {
                if (run.Reward != null) run.Reward.Skip();
                if (run.CurrentRoom.HasEnemies) run.CompleteRoom();
                if (run.IsEnded) break;
                if (run.Doors.Count > 0) run.EnterDoor(0);
            }
        }
    }
}
