using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Narrative;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Run;

namespace Shards.Core.Tests.Narrative
{
    public class StoryJournalTests
    {
        private static StoryJournal NewJournal()
        {
            return StoryJournal.Load(TestData.RealSource());
        }

        private static StorySnapshot Snap(int layer, int step, StoryRoomKind room, string world, StoryObservation obs)
        {
            return new StorySnapshot(layer, step, room, world, obs);
        }

        private static List<string> Drain(StoryJournal journal, IReadOnlyList<StoryCue> cues)
        {
            var keys = new List<string>();
            for (int i = 0; i < cues.Count; i++)
            {
                keys.Add(cues[i].Key);
                Assert.IsNotEmpty(cues[i].Text);
                Assert.IsTrue(journal.Dismiss(cues[i].Id));
            }
            return keys;
        }

        private static List<string> Observe(StoryJournal journal, StorySnapshot snapshot)
        {
            return Drain(journal, journal.Observe(snapshot));
        }

        private static List<string> Camp(StoryJournal journal)
        {
            StoryCue cue = journal.VisitCamp();
            return cue == null ? new List<string>() : Drain(journal, new[] { cue });
        }

        private static void FinishOpening(StoryJournal journal, StoryRunMode mode, ulong seed, List<string> log)
        {
            log.Add(journal.BeginRun(mode, seed).Key);
            Assert.IsTrue(journal.Dismiss("open"));
            Assert.IsEmpty(journal.Pending);
        }

        private static List<StorySnapshot> SampleScript()
        {
            var script = new List<StorySnapshot>();
            script.Add(Snap(1, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared));
            for (int step = 1; step <= 6; step++)
            {
                script.Add(Snap(1, step, StoryRoomKind.Combat, step == 2 ? "world.ink" : "world.pastoral", StoryObservation.Entered));
                script.Add(Snap(1, step, StoryRoomKind.Combat, step == 2 ? "world.ink" : "world.pastoral", StoryObservation.Cleared));
            }
            script.Add(Snap(1, 7, StoryRoomKind.Rest, "world.pastoral", StoryObservation.Cleared));
            script.Add(Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Entered));
            script.Add(Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Cleared));
            script.Add(Snap(2, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared));
            script.Add(Snap(2, 1, StoryRoomKind.Combat, "world.ink", StoryObservation.Entered));
            script.Add(Snap(2, 1, StoryRoomKind.Combat, "world.ink", StoryObservation.Cleared));
            for (int step = 2; step <= 6; step++)
            {
                script.Add(Snap(2, step, StoryRoomKind.Combat, "world.ink", StoryObservation.Entered));
                script.Add(Snap(2, step, StoryRoomKind.Combat, "world.ink", StoryObservation.Cleared));
            }
            script.Add(Snap(2, 7, StoryRoomKind.Rest, "world.ink", StoryObservation.Cleared));
            script.Add(Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Entered));
            script.Add(Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Victory));
            return script;
        }

        private static List<string> RunScript(StoryJournal journal, IReadOnlyList<StorySnapshot> script)
        {
            var log = new List<string>();
            for (int i = 0; i < script.Count; i++) log.AddRange(Observe(journal, script[i]));
            return log;
        }

        private static List<string> FinishSample(StoryJournal journal, ulong seed, out List<string> all)
        {
            all = new List<string>();
            FinishOpening(journal, StoryRunMode.CrossingSample, seed, all);
            all.AddRange(RunScript(journal, SampleScript()));
            return all;
        }

        [Test]
        public void 独立目录_读到全部中文条目且开头的结束字样不会抢跑()
        {
            StoryJournal journal = NewJournal();
            StoryCue cue = journal.BeginRun(StoryRunMode.Prototype, 17);
            Assert.AreEqual("story.open.first", cue.Key);
            StringAssert.Contains("裂源", cue.Text);
            StringAssert.Contains("阿禾", cue.Text);
            Assert.IsFalse(cue.Text.Contains("合拢"));
            Assert.AreEqual(48, StoryKeys.All.Length);
            journal.Dismiss(cue.Id);
            FinishPrototypeFromSnapshots(journal);
            Assert.AreEqual(6, journal.Archive.Count);
            for (int i = 0; i < journal.Archive.Count; i++) StringAssert.DoesNotContain("终于合拢", journal.Archive[i].Text);
        }

        private static void FinishPrototypeFromSnapshots(StoryJournal journal)
        {
            Observe(journal, Snap(1, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared));
            Observe(journal, Snap(1, 7, StoryRoomKind.Rest, "world.pastoral", StoryObservation.Cleared));
            Observe(journal, Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Entered));
            Observe(journal, Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Victory));
        }

        [Test]
        public void 真实单层RunState_开场至唯一原型收束_重复观察与首领后进房不多发()
        {
            ContentDatabase content = RunFixtures.Db();
            var build = RunFixtures.EmptyBuild(content);
            RunState run = RunState.Start(content, new RunRandom(41), build.Build);
            StoryJournal journal = NewJournal();
            var log = new List<string>();
            FinishOpening(journal, StoryRunMode.Prototype, 41, log);
            Assert.AreEqual(0, run.CurrentRoom.RoomIndex);
            log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
            while (run.CurrentRoom.RoomIndex < 8)
            {
                if (run.Phase == RunPhase.InRoom)
                {
                    run.CompleteRoom();
                    log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
                }
                if (run.CurrentRoom.RoomIndex == 7 && run.CanUseRestPoint) run.UseRestPoint();
                run.EnterDoor(0);
                log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
                log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
            }
            Assert.AreEqual(RunPhase.InRoom, run.Phase, "前提:确实进入首领战");
            Assert.AreEqual("room.pastoral.boss", run.CurrentRoom.TemplateId);
            run.CompleteRoom();
            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
            log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
            Assert.AreEqual(new[]
            {
                "story.open.first", "story.field.rice", "story.field.knock", "story.field.before",
                "story.clue.crack", "story.prototype.return",
            }, log);
            Assert.AreEqual(StoryRunResult.PrototypeReturned, journal.ActiveResult);
            Assert.IsTrue(journal.IsRunEnded);
            Assert.IsEmpty(Observe(journal, StorySnapshotMapper.FromRun(run)));
            Assert.IsEmpty(journal.Pending);
            StringAssert.Contains("裂源还在远处", journal.Archive.FindLiteral("story.prototype.return"));
            Assert.AreEqual(new[] { "story.camp.prototype" }, Camp(journal));
            Assert.IsNull(journal.VisitCamp());
            Assert.IsEmpty(Observe(journal, StorySnapshotMapper.FromRun(run)));
        }

        [Test]
        public void 两层样局_乱序重复观察仍依必经位置触发双线索且只出样局收束()
        {
            StoryJournal journal = NewJournal();
            var log = new List<string>();
            FinishOpening(journal, StoryRunMode.CrossingSample, 5, log);
            List<StorySnapshot> script = SampleScript();
            for (int i = 0; i < script.Count; i++)
            {
                log.AddRange(Observe(journal, script[i]));
                log.AddRange(Observe(journal, script[i]));
            }
            Assert.AreEqual(new[]
            {
                "story.open.first", "story.field.rice", "story.field.knock", "story.field.before", "story.clue.crack",
                "story.crossing.yard", "story.ink.ferry", "story.ink.door", "story.ink.well", "story.ink.before",
                "story.clue.link", "story.sample.return",
            }, log);
            Assert.AreEqual(log.Count, journal.Archive.Count);
            Assert.AreEqual(StoryRunResult.SampleReturned, journal.ActiveResult);
            Assert.IsEmpty(Observe(journal, Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Victory)));
            Assert.IsEmpty(Observe(journal, Snap(3, 0, StoryRoomKind.Start, "world.paper", StoryObservation.Cleared)));
            Assert.IsEmpty(journal.Pending);
            Assert.AreEqual(new[] { "story.camp.sample" }, Camp(journal));
            Assert.IsNull(journal.VisitCamp());
            for (int i = 0; i < journal.Archive.Count; i++)
                StringAssert.DoesNotContain("终于合拢", journal.Archive[i].Text);
        }

        [Test]
        public void 旁证_真正到达水墨后才记一次_不改变必须线索和结果()
        {
            StoryJournal journal = NewJournal();
            FinishOpening(journal, StoryRunMode.CrossingSample, 8, new List<string>());
            Assert.IsNull(journal.RecordWitness(StoryWitness.InkBackReflection));
            List<StorySnapshot> script = SampleScript();
            var required = new List<string>();
            StoryCue witness = null;
            bool beforeInk = true;
            for (int i = 0; i < script.Count; i++)
            {
                required.AddRange(Observe(journal, script[i]));
                if (beforeInk && journal.HasActiveRun && !journal.IsRunEnded && journal.Archive.Count > 0 &&
                    journal.Archive[journal.Archive.Count - 1].Key == "story.ink.door")
                {
                    witness = journal.RecordWitness(StoryWitness.InkBackReflection);
                    Assert.IsNotNull(witness);
                    Assert.AreEqual("story.ink.witness", witness.Key);
                    Assert.IsNull(journal.RecordWitness(StoryWitness.InkBackReflection));
                    journal.Dismiss(witness.Id);
                    beforeInk = false;
                }
                Assert.IsNotNull(journal);
            }
            Assert.AreEqual("story.sample.return", required[required.Count - 1]);
            Assert.AreEqual(StoryRunResult.SampleReturned, journal.ActiveResult);
            StringAssert.Contains("风车", witness.Text);
            CollectionAssert.DoesNotContain(required, witness.Key);
            CollectionAssert.Contains(required, "story.clue.crack");
            CollectionAssert.Contains(required, "story.clue.link");
        }

        [Test]
        public void 跳过支线与不进入支线_同样得到保底线索_回看不被跳过删除()
        {
            StoryJournal baseline = NewJournal();
            FinishOpening(baseline, StoryRunMode.CrossingSample, 1, new List<string>());
            List<string> required = RunScript(baseline, SampleScript());
            StoryJournal skipped = NewJournal();
            FinishOpening(skipped, StoryRunMode.CrossingSample, 1, new List<string>());
            List<string> skippedLog = RunScript(skipped, SampleScript());
            Assert.AreEqual(required, skippedLog);
            Assert.AreEqual(baseline.Archive.Count, skipped.Archive.Count);
            Assert.AreEqual(StoryRunResult.SampleReturned, skipped.ActiveResult);
            Assert.IsEmpty(skipped.Pending);
            StringAssert.Contains("修这头会扯破那头", skipped.Archive.FindLiteral("story.clue.link"));
            CollectionAssert.DoesNotContain(skippedLog, "story.ink.witness");
        }

        [Test]
        public void 中断恢复_排队未读保留且重放旧房态不会重开或重发()
        {
            StoryJournal original = NewJournal();
            original.BeginRun(StoryRunMode.CrossingSample, 11);
            List<StorySnapshot> script = SampleScript();
            var expected = new List<string> { original.Pending[0].Key };
            original.Dismiss("open");
            StoryJournal resumed = NewJournal();
            for (int i = 0; i < script.Count; i++)
            {
                IReadOnlyList<StoryCue> cues = original.Observe(script[i]);
                for (int c = 0; c < cues.Count; c++) expected.Add(cues[c].Key);
                resumed.ImportState(original.ExportState());
                Assert.AreEqual(original.Pending.Count, resumed.Pending.Count);
                for (int p = 0; p < original.Pending.Count; p++)
                {
                    Assert.AreEqual(original.Pending[p].Id, resumed.Pending[p].Id);
                    Assert.AreEqual(original.Pending[p].Key, resumed.Pending[p].Key);
                    Assert.AreEqual(original.Pending[p].Text, resumed.Pending[p].Text);
                }
                if (!resumed.IsRunEnded) Assert.Throws<InvalidOperationException>(() => resumed.BeginRun(StoryRunMode.CrossingSample, 11));
                Assert.IsEmpty(resumed.Observe(script[i]), "同房态恢复不得重发");
                if (i > 0) Assert.IsEmpty(resumed.Observe(script[i - 1]), "上一节点不得重发");
                for (int p = resumed.Pending.Count - 1; p >= 0; p--) Assert.IsTrue(resumed.Dismiss(resumed.Pending[p].Id));
                original.ImportState(resumed.ExportState());
            }
            CollectionAssert.AreEqual(expected, Keys(original.Archive));
            CollectionAssert.AreEqual(Keys(original.Archive), Keys(resumed.Archive));
            Assert.AreEqual(StoryRunResult.SampleReturned, resumed.ActiveResult);
            resumed.ImportState(resumed.ExportState());
            Assert.IsEmpty(resumed.Observe(script[script.Count - 1]));
            resumed.Dismiss("sample.return");
            Assert.AreEqual(new[] { "story.camp.sample" }, Camp(resumed));
            resumed.ImportState(resumed.ExportState());
            Assert.IsNull(resumed.VisitCamp());
            Assert.IsEmpty(resumed.Observe(script[script.Count - 1]));
        }

        private static List<string> Keys(IReadOnlyList<StoryArchiveEntry> entries)
        {
            var keys = new List<string>();
            for (int i = 0; i < entries.Count; i++) keys.Add(entries[i].Key);
            return keys;
        }

        [Test]
        public void 重玩变体_首局失败复活续记原型两层后重开各用对应开场()
        {
            StoryJournal j = NewJournal();
            var log = new List<string>();
            FinishOpening(j, StoryRunMode.Prototype, 1, log);
            Observe(j, Snap(1, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared));
            Assert.IsEmpty(Observe(j, Snap(1, 4, StoryRoomKind.Combat, "world.pastoral", StoryObservation.Defeat)));
            Assert.AreEqual(StoryRunResult.Failed, j.ActiveResult);
            Assert.AreEqual(new[] { "story.camp.field" }, Camp(j));

            FinishOpening(j, StoryRunMode.Prototype, 2, log);
            Assert.AreEqual("story.open.turnback", log[log.Count - 1]);
            Assert.AreEqual(2, j.Attempts);
            Assert.IsTrue(j.Archive.ContainsKey("story.open.first"));
            Assert.IsTrue(j.Archive.ContainsKey("story.open.turnback"));
            FinishPrototypeFromSnapshots(j);
            Assert.AreEqual(StoryRunResult.PrototypeReturned, j.ActiveResult);
            Assert.AreEqual(new[] { "story.camp.prototype" }, Camp(j));

            var completedProtoThenSample = FinishSample(j, 3, out _);
            Assert.AreEqual("story.open.field", completedProtoThenSample[0]);
            Assert.AreEqual(new[] { "story.camp.sample" }, Camp(j));

            var completedSampleAgain = FinishSample(j, 4, out _);
            Assert.AreEqual("story.open.loop", completedSampleAgain[0]);
            Assert.AreEqual(new[] { "story.camp.sample" }, Camp(j));
            Assert.IsNull(j.VisitCamp());

            j.Dismiss("sample.return");
            FinishOpening(j, StoryRunMode.Prototype, 5, log);
            Assert.AreEqual("story.open.turnback", log[log.Count - 1]);
            Observe(j, Snap(1, 2, StoryRoomKind.Combat, "world.pastoral", StoryObservation.Abandoned));
            Assert.AreEqual(StoryRunResult.Abandoned, j.ActiveResult);
            Assert.AreEqual(new[] { "story.camp.turnback" }, Camp(j));

            FinishOpening(j, StoryRunMode.CrossingSample, 6, log);
            Assert.AreEqual("story.open.turnback", log[log.Count - 1]);
            Observe(j, Snap(1, 7, StoryRoomKind.Rest, "world.pastoral", StoryObservation.Cleared));
            Observe(j, Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Cleared));
            Observe(j, Snap(2, 1, StoryRoomKind.Combat, "world.ink", StoryObservation.Entered));
            Assert.IsEmpty(Observe(j, Snap(2, 4, StoryRoomKind.Combat, "world.ink", StoryObservation.Defeat)));
            Assert.AreEqual(new[] { "story.camp.ink" }, Camp(j));
            FinishOpening(j, StoryRunMode.CrossingSample, 7, log);
            Assert.AreEqual("story.open.ink", log[log.Count - 1]);
        }

        [Test]
        public void 单层重玩_保留酱印开场且首层收束只产生原型结果()
        {
            StoryJournal j = NewJournal();
            var log = new List<string>();
            FinishOpening(j, StoryRunMode.Prototype, 1, log);
            FinishPrototypeFromSnapshots(j);
            Assert.AreEqual(StoryRunResult.PrototypeReturned, j.ActiveResult);
            Assert.AreEqual(new[] { "story.camp.prototype" }, Camp(j));
            FinishOpening(j, StoryRunMode.Prototype, 2, log);
            Assert.AreEqual("story.open.trail", log[log.Count - 1]);
            StringAssert.Contains("酱印", j.Archive.FindLiteral("story.open.trail"));
            FinishPrototypeFromSnapshots(j);
            Assert.AreEqual(StoryRunResult.PrototypeReturned, j.ActiveResult);
            Assert.AreEqual(2, j.Attempts);
            CollectionAssert.Contains(Keys(j.Archive), "story.open.trail");
            CollectionAssert.DoesNotContain(Keys(j.Archive), "story.sample.return");
            CollectionAssert.Contains(Keys(j.Archive), "story.clue.crack");
        }

        [Test]
        public void 终局与跨层边界_二层战败不给结论_一层胜利不提前结束跨层且无第六层()
        {
            StoryJournal j = NewJournal();
            FinishOpening(j, StoryRunMode.CrossingSample, 9, new List<string>());
            Observe(j, Snap(1, 8, StoryRoomKind.Boss, "world.pastoral", StoryObservation.Victory));
            Assert.IsFalse(j.IsRunEnded);
            CollectionAssert.Contains(Keys(j.Archive), "story.clue.crack");
            CollectionAssert.DoesNotContain(Keys(j.Archive), "story.sample.return");
            Observe(j, Snap(2, 7, StoryRoomKind.Rest, "world.ink", StoryObservation.Cleared));
            Assert.AreEqual(new[] { "story.ink.before" }, Observe(j, Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Entered)));
            Assert.IsEmpty(j.Pending);
            Assert.IsEmpty(Observe(j, Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Defeat)));
            Assert.AreEqual(StoryRunResult.Failed, j.ActiveResult);
            CollectionAssert.DoesNotContain(Keys(j.Archive), "story.sample.return");
            CollectionAssert.DoesNotContain(Keys(j.Archive), "story.clue.link");

            StoryJournal proto = NewJournal();
            proto.BeginRun(StoryRunMode.Prototype, 2);
            proto.Dismiss("open");
            Assert.IsEmpty(Observe(proto, Snap(2, 1, StoryRoomKind.Combat, "world.ink", StoryObservation.Entered)));
            Assert.IsEmpty(Observe(proto, Snap(2, 8, StoryRoomKind.Boss, "world.ink", StoryObservation.Victory)));
            Assert.IsFalse(proto.IsRunEnded);
            Assert.AreEqual(new[] { "story.open.first" }, Keys(proto.Archive));
            Assert.IsEmpty(Camp(proto));

            StoryJournal futureLayer = NewJournal();
            FinishOpening(futureLayer, StoryRunMode.CrossingSample, 10, new List<string>());
            Assert.IsEmpty(Observe(futureLayer, Snap(3, 8, StoryRoomKind.Boss, "world.paper", StoryObservation.Defeat)));
            Assert.IsEmpty(Observe(futureLayer, Snap(3, 8, StoryRoomKind.Boss, "world.paper", StoryObservation.Abandoned)));
            Assert.IsFalse(futureLayer.IsRunEnded);
            StoryJournal restored = NewJournal();
            Assert.DoesNotThrow(() => restored.ImportState(futureLayer.ExportState()));
            Assert.IsFalse(restored.IsRunEnded);
        }


        private static List<StorySnapshot> FullJourneyScript(bool victory, bool varyWorlds)
        {
            var script = new List<StorySnapshot>();
            string[] layerWorlds = { "world.papercut", "world.pastoral", "world.pixel", "world.glass", "world.ukiyo" };
            for (int layer = 1; layer <= 5; layer++)
            {
                string world = varyWorlds ? layerWorlds[(layer + 1) % layerWorlds.Length] : "world.pastoral";
                script.Add(Snap(layer, 0, StoryRoomKind.Start, world, StoryObservation.Cleared));
                for (int step = 1; step <= 6; step++)
                {
                    string roomWorld = varyWorlds ? "world.variant." + ((layer + step) % 4) : world;
                    script.Add(Snap(layer, step, StoryRoomKind.Combat, roomWorld, StoryObservation.Entered));
                    script.Add(Snap(layer, step, StoryRoomKind.Combat, roomWorld, StoryObservation.Cleared));
                }
                script.Add(Snap(layer, 7, StoryRoomKind.Rest, world, StoryObservation.Cleared));
                script.Add(Snap(layer, 8, StoryRoomKind.Boss, world, StoryObservation.Entered));
                if (layer < 5 || victory)
                    script.Add(Snap(layer, 8, StoryRoomKind.Boss, world,
                        victory && layer == 5 ? StoryObservation.Victory : StoryObservation.Cleared));
                else
                    script.Add(Snap(layer, 8, StoryRoomKind.Boss, world, StoryObservation.Defeat));
            }
            return script;
        }

        private static readonly string[] FullJourneyWinLog =
        {
            "story.open.journey",
            "story.field.rice", "story.field.knock", "story.field.before", "story.clue.crack", "story.field.continue",
            "story.crossing.yard", "story.ink.ferry", "story.ink.door", "story.ink.well", "story.ink.before",
            "story.clue.link", "story.ink.continue",
            "story.paper.start", "story.paper.rest", "story.paper.before", "story.clue.path",
            "story.glass.start", "story.glass.rest", "story.glass.before", "story.clue.cost", "story.glass.end",
            "story.pixel.start", "story.pixel.rest", "story.pixel.before", "story.clue.rift",
            "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
        };

        [Test]
        public void 五层叙事表_全部键齐全且无多余()
        {
            string text = TestData.RealSource().ReadText("narrative/seamlight.zh-Hans.json");
            var json = JObject.Parse(text);
            var actual = json.Properties().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            var expected = StoryKeys.All.OrderBy(name => name, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(expected, actual);
            Assert.AreEqual(48, StoryKeys.All.Length);
            Assert.AreEqual(5, StoryKeys.Clues.Length);
            Assert.AreEqual(4, StoryKeys.Ending.Length);
            foreach (string key in StoryKeys.All)
                Assert.IsFalse(string.IsNullOrWhiteSpace((string)json[key]), "叙事键缺文字:" + key);
        }

        [Test]
        public void 五层全程拒绝支线_五条保底线索与尾声不依赖随机世界且只触发一次()
        {
            StoryJournal first = NewJournal();
            var log = new List<string> { first.BeginRun(StoryRunMode.FullJourney, 21).Key };
            Assert.IsTrue(first.Dismiss("open"));
            log.AddRange(RunScript(first, FullJourneyScript(true, true)));
            CollectionAssert.AreEqual(FullJourneyWinLog, log);
            Assert.AreEqual(StoryRunResult.JourneyCompleted, first.ActiveResult);
            Assert.IsTrue(first.IsRunEnded);
            Assert.AreEqual(log.Count, first.Archive.Count);
            foreach (string clue in StoryKeys.Clues)
                CollectionAssert.Contains(Keys(first.Archive), clue);
            foreach (string ending in StoryKeys.Ending)
                Assert.AreEqual(1, Keys(first.Archive).Count(key => key == ending), "结局段落只能入档一次:" + ending);
            Assert.IsTrue(first.HasEnding);
            Assert.AreEqual(4, first.Ending.Count);
            CollectionAssert.DoesNotContain(log, "story.ink.witness", "拒绝所有支线不应需要旁证");
            StringAssert.Contains("裂源", first.Archive.FindLiteral("story.clue.rift"));
            Assert.IsEmpty(Observe(first, Snap(5, 8, StoryRoomKind.Boss, "world.pixel", StoryObservation.Victory)));
            Assert.IsEmpty(Observe(first, Snap(6, 0, StoryRoomKind.Start, "world.pixel", StoryObservation.Cleared)));
            Assert.AreEqual(new[] { "story.camp.journey" }, Camp(first));
            Assert.IsNull(first.VisitCamp());

            // 换成完全不同的随机世界，必经序列仍一模一样。
            StoryJournal second = NewJournal();
            var secondLog = new List<string> { second.BeginRun(StoryRunMode.FullJourney, 22).Key };
            second.Dismiss("open");
            secondLog.AddRange(RunScript(second, FullJourneyScript(true, false)));
            CollectionAssert.AreEqual(log, secondLog);

            // 未到终局的五层局同样忽略第 6 层。
            StoryJournal early = NewJournal();
            early.BeginRun(StoryRunMode.FullJourney, 23);
            early.Dismiss("open");
            Assert.IsEmpty(Observe(early, Snap(6, 8, StoryRoomKind.Boss, "world.pixel", StoryObservation.Victory)));
            Assert.IsFalse(early.IsRunEnded);
        }

        [Test]
        public void 裂源战败_失败结算保留已见线索且不授予结局()
        {
            StoryJournal journal = NewJournal();
            var log = new List<string> { journal.BeginRun(StoryRunMode.FullJourney, 31).Key };
            journal.Dismiss("open");
            log.AddRange(RunScript(journal, FullJourneyScript(false, true)));
            Assert.AreEqual(StoryRunResult.Failed, journal.ActiveResult);
            Assert.IsTrue(journal.IsRunEnded);
            Assert.IsFalse(journal.HasEnding);
            Assert.IsEmpty(journal.Ending);
            foreach (string clue in new[] { "story.clue.crack", "story.clue.link", "story.clue.path", "story.clue.cost" })
                Assert.AreEqual(1, Keys(journal.Archive).Count(key => key == clue), "战败仍应保留已见线索:" + clue);
            foreach (string ending in StoryKeys.Ending)
                CollectionAssert.DoesNotContain(Keys(journal.Archive), ending);
            CollectionAssert.DoesNotContain(Keys(journal.Archive), "story.clue.rift");
            Assert.IsEmpty(log.Where(key => key.StartsWith("story.ending.", StringComparison.Ordinal)));
            Assert.AreEqual(new[] { "story.camp.rift" }, Camp(journal));
            Assert.IsEmpty(Observe(journal, Snap(5, 8, StoryRoomKind.Boss, "world.pixel", StoryObservation.Victory)));

            var next = new List<string> { journal.BeginRun(StoryRunMode.FullJourney, 32).Key };
            Assert.AreEqual("story.open.rift", next[0]);
            journal.Dismiss("open");
            log.AddRange(RunScript(journal, FullJourneyScript(true, false)));
            Assert.AreEqual(StoryRunResult.JourneyCompleted, journal.ActiveResult);
            Assert.AreEqual(new[] { "story.camp.journey" }, Camp(journal));
        }

        [Test]
        public void 结局播放中退出再继续_排队保留跳过只移除排队项且不重复入账()
        {
            StoryJournal journal = NewJournal();
            journal.BeginRun(StoryRunMode.FullJourney, 41);
            journal.Dismiss("open");
            List<StorySnapshot> script = FullJourneyScript(true, true);
            for (int i = 0; i < script.Count - 1; i++) Observe(journal, script[i]);
            IReadOnlyList<StoryCue> endingCues = journal.Observe(script[script.Count - 1]);
            CollectionAssert.AreEqual(new[]
            {
                "story.clue.rift", "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
            }, endingCues.Select(cue => cue.Key).ToArray());
            Assert.IsTrue(journal.IsRunEnded);
            Assert.AreEqual(StoryRunResult.JourneyCompleted, journal.ActiveResult);
            Assert.AreEqual(5, journal.Pending.Count, "结局段落排队等待播放");

            // 播放中退出：导出后在另一个日志里恢复，排队段落原样保留，重复观察不会重发。
            string midPlayback = journal.ExportState();
            Assert.IsTrue(midPlayback.Contains("\"version\":2"));
            StoryJournal resumed = NewJournal();
            resumed.ImportState(midPlayback);
            CollectionAssert.AreEqual(journal.Pending.Select(cue => cue.Key).ToArray(),
                resumed.Pending.Select(cue => cue.Key).ToArray());
            Assert.IsEmpty(resumed.Observe(script[script.Count - 1]));
            Assert.IsTrue(resumed.Dismiss("ending.untie"), "跳过只移除排队项");
            StoryJournal skipped = NewJournal();
            skipped.ImportState(resumed.ExportState());
            Assert.AreEqual(4, skipped.Pending.Count);
            Assert.AreEqual(4, skipped.Ending.Count, "跳过不会删除已见结局");
            for (int i = skipped.Pending.Count - 1; i >= 0; i--) Assert.IsTrue(skipped.Dismiss(skipped.Pending[i].Id));
            Assert.IsEmpty(skipped.Pending);
            Assert.IsTrue(skipped.HasEnding);
            StringAssert.Contains("修补者", skipped.Ending[3].Text);
            Assert.IsEmpty(Observe(skipped, script[script.Count - 1]));

            // 结局后再开新局：换用重走当夜路线的开场，旧结局仍在回看里。
            var replayLog = new List<string> { skipped.BeginRun(StoryRunMode.FullJourney, 42).Key };
            Assert.AreEqual("story.open.revisit", replayLog[0]);
            Assert.IsTrue(skipped.Archive.ContainsKey("story.ending.road"));
        }

        [Test]
        public void 故事存档_v1旧档可迁移到v2_未来版本拒读()
        {
            string v1 = "{\"version\":1,\"attempts\":1,\"lastResult\":2,\"lastReachedLayer\":2," +
                "\"seenKeys\":[\"story.open.first\",\"story.clue.link\"],\"run\":{\"mode\":1,\"seed\":5," +
                "\"attempt\":1,\"openingKey\":\"story.open.first\",\"triggered\":[\"open\"],\"pending\":[]," +
                "\"witnesses\":[],\"sawInk\":true,\"ended\":true,\"result\":2,\"campEmitted\":true}}";
            StoryJournal journal = NewJournal();
            journal.ImportState(v1);
            Assert.AreEqual(StoryRunResult.SampleReturned, journal.ActiveResult);
            Assert.AreEqual(2, journal.Archive.Count);
            Assert.IsTrue(journal.IsRunEnded);
            JObject exported = JObject.Parse(journal.ExportState());
            Assert.AreEqual(2, (int)exported["version"], "旧档读到后在内存里升级到 v2");
            Assert.AreEqual("story.clue.link", (string)exported["seenKeys"][1]);

            Assert.Throws<InvalidOperationException>(() => journal.ImportState("{\"version\":3}"));
            Assert.Throws<InvalidOperationException>(() => journal.ImportState(v1.Replace("\"mode\":1", "\"mode\":2")));
            Assert.Throws<InvalidOperationException>(() => journal.ImportState(
                v1.Replace("\"version\":1", "\"version\":1").Replace("\"lastReachedLayer\":2", "\"lastReachedLayer\":5")));
        }

        [Test]
        public void 真实五层RunState_终战胜利只触发一次结局且不生成第六层()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var build = RunFixtures.EmptyBuild(content);
            RunState run = RunState.StartJourney(content, 77UL, build.Build);
            StoryJournal journal = NewJournal();
            var log = new List<string> { journal.BeginRun(StoryRunMode.FullJourney, run.Seed).Key };
            Assert.IsTrue(journal.Dismiss("open"));
            string firstBossId = null;
            int guard = 0;
            while (!run.IsEnded && guard++ < 200)
            {
                log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
                if (run.Phase == RunPhase.InRoom)
                {
                    if (run.CurrentRoom.Layer == run.TotalLayers && run.CurrentRoom.Function == RoomFunction.Boss && firstBossId == null)
                        firstBossId = StorySnapshotMapper.FromRun(run).BossId;
                    run.CompleteRoom();
                    log.AddRange(Observe(journal, StorySnapshotMapper.FromRun(run)));
                    if (run.IsEnded) break;
                }
                Assert.That(run.Doors.Count, Is.GreaterThan(0), "非终局房间应仍有下一扇门");
                run.EnterDoor(0);
            }
            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
            Assert.AreEqual(run.TotalLayers, run.CurrentRoom.Layer);
            Assert.AreEqual(5, run.TotalLayers);
            Assert.IsEmpty(run.Doors, "终局胜利后不生成过层门，也没有第六层");
            CollectionAssert.AreEqual(FullJourneyWinLog, log);
            Assert.AreEqual(StoryRunResult.JourneyCompleted, journal.ActiveResult);
            Assert.IsTrue(journal.HasEnding);
            Assert.IsFalse(string.IsNullOrEmpty(firstBossId), "终局首领节点应带出 run.json bossCandidates 的敌人 id");
            Assert.That(content.Run.Layers[content.Run.Layers.Count - 1].BossCandidates.Select(c => c.Enemy),
                Does.Contain(firstBossId), "终局首领节点 id 与末层 bossCandidates[].enemy 对齐");
            Assert.That(log.Count(key => key == "story.clue.rift"), Is.EqualTo(1));
            Assert.That(log.Count(key => key == "story.ending.untie"), Is.EqualTo(1));
            Assert.IsEmpty(Observe(journal, StorySnapshotMapper.FromRun(run)));
            Assert.IsEmpty(Observe(journal, Snap(6, 8, StoryRoomKind.Boss, run.CurrentRoom.WorldId, StoryObservation.Victory)));
        }

        [Test]
        public void 真实五层RunState_裂源战败保留已见线索且不给结局与营地重试开场()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var build = RunFixtures.EmptyBuild(content);
            RunState run = RunState.StartJourney(content, 78UL, build.Build);
            StoryJournal journal = NewJournal();
            journal.BeginRun(StoryRunMode.FullJourney, run.Seed);
            journal.Dismiss("open");
            int guard = 0;
            while (!run.IsEnded && guard++ < 200)
            {
                Observe(journal, StorySnapshotMapper.FromRun(run));
                if (run.CurrentRoom.Layer == run.TotalLayers && run.CurrentRoom.Function == RoomFunction.Boss && run.Phase == RunPhase.InRoom)
                {
                    var finalSnap = StorySnapshotMapper.FromRun(run);
                    Assert.IsFalse(string.IsNullOrEmpty(finalSnap.BossId), "终局首领节点 id 取自当前首领候选");
                    Assert.That(content.Run.Layers[content.Run.Layers.Count - 1].BossCandidates.Select(c => c.Enemy),
                        Does.Contain(finalSnap.BossId), "终局首领节点 id 与末层 bossCandidates[].enemy 对齐");
                    run.PlayerDied();
                    Assert.IsEmpty(Observe(journal, StorySnapshotMapper.FromRun(run)));
                    break;
                }
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                Observe(journal, StorySnapshotMapper.FromRun(run));
                if (run.IsEnded) break;
                run.EnterDoor(0);
            }
            Assert.AreEqual(RunOutcome.Death, run.Outcome);
            Assert.AreEqual(StoryRunResult.Failed, journal.ActiveResult);
            Assert.IsFalse(journal.HasEnding);
            foreach (string clue in new[] { "story.clue.crack", "story.clue.link", "story.clue.path", "story.clue.cost" })
                CollectionAssert.Contains(Keys(journal.Archive), clue);
            CollectionAssert.DoesNotContain(Keys(journal.Archive), "story.clue.rift");
            foreach (string ending in StoryKeys.Ending)
                CollectionAssert.DoesNotContain(Keys(journal.Archive), ending);
            Assert.AreEqual(new[] { "story.camp.rift" }, Camp(journal));
            var next = new List<string> { journal.BeginRun(StoryRunMode.FullJourney, 79).Key };
            Assert.AreEqual("story.open.rift", next[0]);
        }

        [Test]
        public void 独立数据_缺英文条目回退中文且坏存储不改写当前进度()
        {
            string zh = TestData.RealSource().ReadText("narrative/seamlight.zh-Hans.json");
            var source = new InMemoryContentSource();
            source.Set("narrative/seamlight.zh-Hans.json", zh);
            source.Set("narrative/seamlight.en.json", "{\"story.open.first\":\"Opening (EN)\"}");
            StoryJournal en = StoryJournal.Load(source, "en");
            StoryCue first = en.BeginRun(StoryRunMode.Prototype, 1);
            Assert.AreEqual("Opening (EN)", first.Text);
            Assert.AreEqual("story.field.rice", en.Observe(Snap(1, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Cleared))[0].Key);
            string good = en.ExportState();
            Assert.Throws<Newtonsoft.Json.JsonReaderException>(() => en.ImportState("{not-json"));
            Assert.Throws<InvalidOperationException>(() => en.ImportState("{\"version\":99}"));
            Assert.Throws<InvalidOperationException>(() => en.ImportState(good.Replace("story.open.first", "story.not.a.key")));
            Assert.AreEqual(good, en.ExportState());
            Assert.IsTrue(en.Dismiss(first.Id));
        }
    }

    internal static class StoryArchiveTestExtensions
    {
        public static string FindLiteral(this IReadOnlyList<StoryArchiveEntry> entries, string key)
        {
            for (int i = 0; i < entries.Count; i++) if (entries[i].Key == key) return entries[i].Text;
            Assert.Fail("回看中没有键:" + key);
            return null;
        }

        public static StoryCue FindById(this IReadOnlyList<StoryCue> cues, string id)
        {
            for (int i = 0; i < cues.Count; i++) if (cues[i].Id == id) return cues[i];
            Assert.Fail("排队中没有 id:" + id);
            return null;
        }

        public static bool ContainsKey(this IReadOnlyList<StoryArchiveEntry> entries, string key)
        {
            for (int i = 0; i < entries.Count; i++) if (entries[i].Key == key) return true;
            return false;
        }
    }
}
