using System;
using Newtonsoft.Json.Linq;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Build;
using Shards.Core.Tests.Difficulty;

namespace Shards.Core.Tests.Run
{
    /// <summary>任务组 4(局编排)的测试共用的构造:都建立在仓库里的正式数据表上。</summary>
    internal static class RunFixtures
    {
        public const string IronBlade = "weapon.iron_blade";
        public const string Rifle = "weapon.rifle";
        public const string Rapier = "weapon.rapier";
        public const string HandCannon = "weapon.hand_cannon";

        public static ContentDatabase Db()
        {
            return TestData.RealContent().Database;
        }

        public static Localizer NewLocalizer()
        {
            return new Localizer(TestData.RealContent().Localization);
        }

        /// <summary>一份空的构筑(正式数据)。</summary>
        public static BuildHarness EmptyBuild()
        {
            return EmptyBuild(Db());
        }

        public static BuildHarness EmptyBuild(ContentDatabase content)
        {
            return new BuildHarness(content, CoreBehaviors.CreateRegistry(), 20261212UL);
        }

        /// <summary>开局的携带:普通品质的铁刃和步枪,别的什么都没有。</summary>
        public static BuildHarness StartingBuild()
        {
            return StartingBuild(Db());
        }

        public static BuildHarness StartingBuild(ContentDatabase content)
        {
            BuildHarness run = EmptyBuild(content);
            run.Give(IronBlade, Rarity.Common);
            run.Give(Rifle, Rarity.Common);
            return run;
        }

        /// <summary>某个房间的奖励子流,和局编排器的用法一样。</summary>
        public static Rng RewardStream(ulong seed, int room)
        {
            return new RunRandom(seed).CreateStream(SeedPurposes.Rewards, room);
        }

        /// <summary>改动 run.json 后加载(其余文件是正式数据)。</summary>
        public static ContentLoadResult LoadWithRun(Action<JObject> edit)
        {
            InMemoryContentSource source = EncounterTestData.FullSource();
            JObject root = JObject.Parse(source.ReadText(RunConfig.FileName));
            edit(root);
            return ContentLoader.Load(source.Set(RunConfig.FileName, root.ToString()));
        }

        /// <summary>改动 difficulty.json 后加载(其余文件是正式数据)。</summary>
        public static ContentLoadResult LoadWithDifficulty(Action<JObject> edit)
        {
            return EncounterTestData.LoadWithDifficulty(edit);
        }

        public static string Describe(ContentLoadResult result)
        {
            return EncounterTestData.Describe(result);
        }
    }
}
