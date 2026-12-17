using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Enemies;
using Shards.Core.Randomness;

namespace Shards.Core.Difficulty
{
    /// <summary>按房间类别(碎片世界 × 视角档位)筛出允许出现的敌人。</summary>
    public static class EnemyPool
    {
        /// <summary>
        /// 给定世界、给定视角档位的房间里编组器可以使用的敌人:通用敌人加上这个世界的原生敌人,
        /// 不含 Boss,也不含只由召唤出现的敌人(权重为 0)。
        /// </summary>
        public static List<EnemyDef> For(ContentDatabase content, string worldId, ViewMode viewMode)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            var pool = new List<EnemyDef>();
            foreach (EnemyDef def in content.Enemies.Items)
            {
                if (!def.IsBoss && def.SpawnWeight > 0f && def.AppearsIn(worldId, viewMode))
                {
                    pool.Add(def);
                }
            }

            return pool;
        }

        /// <summary>给定世界、给定视角档位的房间里可以出现的 Boss。</summary>
        public static List<EnemyDef> BossesFor(ContentDatabase content, string worldId, ViewMode viewMode)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            var pool = new List<EnemyDef>();
            foreach (EnemyDef def in content.Enemies.Items)
            {
                if (def.IsBoss && def.AppearsIn(worldId, viewMode))
                {
                    pool.Add(def);
                }
            }

            return pool;
        }
    }

    /// <summary>为一个房间定稿敌人编组所需的全部输入。</summary>
    public sealed class EncounterRequest
    {
        /// <summary>生成门时玩家的战力评分。</summary>
        public float PlayerPower { get; set; }

        /// <summary>房间在难度表里的位置。</summary>
        public RoomPosition Position { get; set; }

        /// <summary>房间功能类型:战斗、精英、高难或 Boss。</summary>
        public RoomFunction Function { get; set; }

        /// <summary>房间所属的碎片世界 id。</summary>
        public string WorldId { get; set; }

        /// <summary>房间的视角档位。</summary>
        public ViewMode ViewMode { get; set; }

        /// <summary>
        /// Boss 房间用哪个 Boss(enemies 表里的 id)。不填时,这个世界和档位下恰好只有一个 Boss 就用它,否则报错。
        /// </summary>
        public string BossId { get; set; }

        /// <summary>固定难度模式:房间的实敌倍率锁在基准 1.0,不跟随战力。</summary>
        public bool FixedDifficulty { get; set; }
    }

    /// <summary>
    /// 从"战力评分 + 房间位置 + 功能类型 + 房间类别"到敌人编组的一站式入口:
    /// 先算难度(<see cref="DifficultyCalculator"/>),再筛敌人池(<see cref="EnemyPool"/>),最后编组(<see cref="EncounterBuilder"/>)。
    /// 局编排器在生成门时调用它,结果随门一起定稿。
    /// </summary>
    public static class EncounterPlanner
    {
        /// <param name="content">已通过启动校验的内容数据。</param>
        /// <param name="request">房间的输入。</param>
        /// <param name="rng">这个房间的敌人编组子流(用途 <see cref="SeedPurposes.Enemies"/>)。</param>
        public static EncounterPlan Plan(ContentDatabase content, EncounterRequest request, Rng rng)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            DifficultyConfig config = content.Difficulty;
            if (config == null)
            {
                throw new ArgumentException("内容数据里没有难度参数(difficulty.json 没有加载成功)。", nameof(content));
            }

            if (!RoomFunctions.HasEnemies(request.Function))
            {
                throw new ArgumentException("功能类型为 " + request.Function + " 的房间没有敌人,不需要编组。", nameof(request));
            }

            if ((request.Function == RoomFunction.Boss) != request.Position.IsBoss)
            {
                throw new ArgumentException("房间位置与功能类型不一致:Boss 房间必须用 Boss 位置,其他房间不能用。", nameof(request));
            }

            DifficultyTier tier = RoomFunctions.TierOf(request.Function);
            RoomDifficulty difficulty = request.FixedDifficulty
                ? DifficultyCalculator.EvaluateFixed(config, request.PlayerPower, request.Position, tier)
                : DifficultyCalculator.Evaluate(config, request.PlayerPower, request.Position, tier);
            if (request.Function == RoomFunction.Boss)
            {
                return EncounterBuilder.BuildBoss(config, ResolveBoss(content, request), difficulty.Multiplier);
            }

            List<EnemyDef> pool = EnemyPool.For(content, request.WorldId, request.ViewMode);
            if (pool.Count == 0)
            {
                throw new InvalidOperationException("世界 " + request.WorldId + " 的 " + request.ViewMode + " 档位下没有可以出现的敌人。");
            }

            return EncounterBuilder.Build(config, request.Function, difficulty, rng, pool, content.Affixes.Items);
        }

        private static EnemyDef ResolveBoss(ContentDatabase content, EncounterRequest request)
        {
            if (!string.IsNullOrEmpty(request.BossId))
            {
                EnemyDef named = content.Enemies.Get(request.BossId);
                if (!named.IsBoss)
                {
                    throw new ArgumentException("敌人 " + named.Id + " 不是 Boss。", nameof(request));
                }

                if (!named.AppearsIn(request.WorldId, request.ViewMode))
                {
                    throw new ArgumentException("Boss " + named.Id + " 不能出现在世界 " + request.WorldId + " 的 " + request.ViewMode + " 档位。", nameof(request));
                }

                return named;
            }

            List<EnemyDef> candidates = EnemyPool.BossesFor(content, request.WorldId, request.ViewMode);
            if (candidates.Count != 1)
            {
                throw new InvalidOperationException("世界 " + request.WorldId + " 的 " + request.ViewMode + " 档位下有 " + candidates.Count + " 个可用的 Boss,需要用 BossId 指明。");
            }

            return candidates[0];
        }
    }
}
