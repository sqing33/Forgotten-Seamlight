using System;
using Shards.Core.Difficulty;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 面积 ×25 后的每房敌人口径：24–32 只、最多 5 波、每波目标 6 只（实际每波人数由编组预算决定）。
    /// 不改磁盘上的核心难度表文件，但在游戏启动装载完内容、确定房间比例大于 1 时，会直接改写运行期这份难度配置
    /// （MinEnemies=24、MaxWaves=5、TargetEnemiesPerWave=6、MaxTotalEnemies=32、各层 BaseBudget ×4）；
    /// 比例关掉（-shardsRoomScale 1）时保持原数据，便于放大前后对照。
    /// </summary>
    public static class RoomScaleEncounters
    {
        /// <summary>每房最少敌人数。</summary>
        public const int MinPerRoom = 24;

        /// <summary>每房最多敌人数（单波上限仍是 7，只增加波次）。</summary>
        public const int MaxPerRoom = 32;

        /// <summary>目标波数上限：4–5 波，配合 24–32 只的总数约束，每波目标约 6 只。</summary>
        public const int MaxWaves = 5;

        /// <summary>每波目标敌人数；这是目标值，不是硬性每波人数，实际每波人数由预算与敌人单价决定。</summary>
        public const int TargetPerWave = 6;

        /// <summary>预算倍率：原口径平均约 6–8 只/房，乘 4 后自然编组靠近 24–32 只，再叠加最少 / 最多人数约束。</summary>
        public const float BudgetScale = 4f;

        public static void Apply(DifficultyConfig config, float roomScale)
        {
            if (config == null || config.Encounter == null || !(roomScale > 1.01f))
            {
                return;
            }

            EncounterConfig encounter = config.Encounter;
            encounter.MinEnemies = Math.Max(encounter.MinEnemies, MinPerRoom);
            encounter.MaxWaves = Math.Max(encounter.MaxWaves, MaxWaves);
            encounter.TargetEnemiesPerWave = Mathf.Clamp(TargetPerWave, 1, encounter.MaxEnemiesPerWave);
            encounter.MaxTotalEnemies = Math.Max(encounter.MaxTotalEnemies, Mathf.Min(MaxPerRoom, encounter.MaxEnemies));
            encounter.MaxTotalEnemies = Math.Max(encounter.MaxTotalEnemies, encounter.MinEnemies);

            if (config.Layers == null)
            {
                return;
            }

            foreach (LayerDifficultyDef layer in config.Layers)
            {
                if (layer?.Rooms == null)
                {
                    continue;
                }

                foreach (RoomDifficultyDef room in layer.Rooms)
                {
                    if (room != null && room.BaseBudget > 0f)
                    {
                        room.BaseBudget = Mathf.Round(room.BaseBudget * BudgetScale);
                    }
                }
            }
        }
    }
}
