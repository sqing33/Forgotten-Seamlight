using System;
using Shards.Core.Difficulty;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 面积 ×25 后的每房敌人口径：24–32 只、4–5 波、每波 6–7 只。
    /// 不改核心难度表与波次上限，只在游戏启动装载完内容、确定房间比例大于 1 时把同一份难度配置调到放大口径；
    /// 比例关掉（-shardsRoomScale 1）时保持原数据，便于放大前后对照。
    /// </summary>
    public static class RoomScaleEncounters
    {
        /// <summary>每房最少敌人数。</summary>
        public const int MinPerRoom = 24;

        /// <summary>每房最多敌人数（单波上限仍是 7，只增加波次）。</summary>
        public const int MaxPerRoom = 32;

        /// <summary>目标波数上限：4 波 × 6–7 只 = 24–28，5 波 × 6–7 只 = 30–32。</summary>
        public const int MaxWaves = 5;

        /// <summary>每波目标敌人数，保证 24–32 只分成 4–5 波时每波 6–7 只。</summary>
        public const int TargetPerWave = 6;

        /// <summary>预算倍率：原口径平均约 6–8 只/房，乘 4 后自然编组落在 24–32 只区间，再叠加最少 / 最多人数约束。</summary>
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
