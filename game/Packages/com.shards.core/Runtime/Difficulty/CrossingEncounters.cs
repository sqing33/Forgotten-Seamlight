using System;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Run;

namespace Shards.Core.Difficulty
{
    /// <summary>固定练习波次，防止随机编组挤掉首领反制的示范。其余田园房沿用预算编组。</summary>
    internal static class CrossingEncounters
    {
        private const string Shadow = "enemy.ink_shadow";
        private const string Tide = "enemy.boss.ink_tide";
        private const string Scarecrow = "enemy.boss.scarecrow";
        private const string Fluff = "enemy.fluff";
        private const string Chaser = "enemy.chaser";
        private const string Shooter = "enemy.shooter";
        private const string Charger = "enemy.charger";
        private const string Shield = "affix.shield";
        private static readonly string[] NoAffixes = Array.Empty<string>();
        private static readonly string[] ShieldAffix = { Shield };

        internal static void Validate(ContentDatabase content)
        {
            if (!content.Enemies.TryGet(Shadow, out var shadow) || shadow.IsBoss || !shadow.IsNative ||
                !shadow.AppearsIn(CrossingRoute.Ink, ViewMode.OverShoulder) ||
                !shadow.AppearsIn(CrossingRoute.Ink, ViewMode.FirstPerson) ||
                shadow.FindAttack("stroke") == null || shadow.FindAttack("retrace") == null)
            {
                throw new InvalidOperationException($"样局 2.1、2.3 和 2.6 需要支持越肩和第一人称的 {Shadow} 预演单划、追划。");
            }

            if (!content.Enemies.TryGet(Tide, out var tide) || !tide.IsBoss ||
                !tide.AppearsIn(CrossingRoute.Ink, ViewMode.FirstPerson) || tide.Boss.PhaseCount < 2 ||
                tide.FindAttack("stroke") == null || tide.FindAttack("retrace") == null)
            {
                throw new InvalidOperationException($"样局 2.8 缺少水墨第一人称双阶段首领 {Tide} 或对应划线招式。");
            }

            if (!content.Enemies.Get(Scarecrow).IsBoss || !content.Enemies.Get(Shooter).CanBeElite ||
                !content.Enemies.Get(Charger).CanBeElite || !content.Enemies.Contains(Chaser) ||
                !content.Enemies.Contains(Fluff) || !content.Affixes.Contains(Shield))
            {
                throw new InvalidOperationException("样局缺少田园首领、絮团、追击者、精英冲锋者、精英射手或护盾词缀。");
            }

            var config = content.Difficulty;
            var first = config?.FindLayer(1);
            if (first?.Rooms == null || first.Rooms.Count < 6 || first.Boss == null || config.Encounter == null ||
                config.Encounter.MaxWaves < 3 || config.Encounter.MaxEnemiesPerWave < 3)
            {
                throw new InvalidOperationException("样局需要首层六个难度位置和首领配置，且可容纳三波、每波三名敌人。");
            }
        }

        internal static EncounterPlan Plan(ContentDatabase content, int layer, int step, RoomCategory category,
            RoomFunction function, float power, Rng rng, out float expected)
        {
            DifficultyConfig config = content.Difficulty;
            bool boss = function == RoomFunction.Boss;
            // P1 表只有一层。样局第二层平移首层的预期战力曲线，从首层首领的预期战力接续。
            var first = config.FindLayer(1);
            expected = boss ? first.Boss.ExpectedPower : first.Rooms[step - 1].ExpectedPower;
            if (layer == 2)
            {
                expected += first.Boss.ExpectedPower - first.Rooms[0].ExpectedPower;
            }

            float follow = DifficultyCalculator.FollowMultiplier(config, power, expected,
                boss ? config.BossFollowCoefficient : config.FollowCoefficient);
            if (boss)
            {
                return EncounterBuilder.BuildBoss(config, content.Enemies.Get(layer == 1 ? Scarecrow : Tide), follow);
            }

            // 教学位按实际编组成本给预算。低压首见只给两个单体，且不随高战力上调。
            EncounterPlan Scripted(params string[][] waves)
            {
                bool intro = layer == 2 && step == 1;
                float scale = intro ? config.MinMultiplier : follow;
                float health = config.StatScaling.HealthMultiplier(scale);
                float damage = config.StatScaling.DamageMultiplier(scale);
                float cost = 0f;
                var result = new EncounterWave[waves.Length];
                for (int w = 0; w < waves.Length; w++)
                {
                    var enemies = new EncounterEnemy[waves[w].Length];
                    for (int i = 0; i < enemies.Length; i++)
                    {
                        var def = content.Enemies.Get(waves[w][i]);
                        bool elite = function == RoomFunction.Elite && w == 0 && i == 0;
                        cost += def.Cost + (elite ? def.Elite.Cost + content.Affixes.Get(Shield).Cost : 0f);
                        enemies[i] = new EncounterEnemy(def.Id, elite, elite ? ShieldAffix : NoAffixes, health, damage, -1);
                    }

                    result[w] = new EncounterWave(enemies);
                }

                return new EncounterPlan(function, cost, cost * scale, cost, health, damage, result);
            }

            if (layer == 1)
            {
                switch (step)
                {
                    case 1:
                        var fluff = content.Enemies.Get(Fluff);
                        return EncounterBuilder.Build(config, function, fluff.Cost * fluff.GroupMin, rng, new[] { fluff }, content.Affixes.Items);
                    case 2: return category.ViewMode == ViewMode.OverShoulder
                        ? Scripted(new[] { Shooter, Chaser }, new[] { Chaser })
                        : Scripted(new[] { Chaser, Chaser }, new[] { Chaser });
                    case 3: return Scripted(new[] { Charger, Chaser }, new[] { Shooter, Chaser });
                    case 4: return Scripted(new[] { Shooter }, new[] { Chaser, Shooter, Chaser });
                    case 6: return Scripted(new[] { Charger, Chaser, Shooter }, new[] { Shooter, Chaser, Charger });
                }
            }
            else if (category.WorldId == CrossingRoute.Ink)
            {
                switch (step)
                {
                    case 1: return Scripted(new[] { Shadow }, new[] { Chaser });
                    case 3: return Scripted(new[] { Shadow }, new[] { Shooter, Chaser });
                    case 4: return Scripted(new[] { Shooter, Chaser }, new[] { Charger, Chaser });
                    case 5: return function == RoomFunction.Elite
                        ? Scripted(new[] { Shooter, Shadow }, new[] { Chaser })
                        : Scripted(new[] { Shadow }, new[] { Shooter }, new[] { Chaser });
                    case 6: return Scripted(new[] { Shadow }, new[] { Shooter, Charger, Chaser });
                }
            }

            float budget = first.Rooms[step - 1].BaseBudget;
            if (layer == 2)
            {
                budget += first.Rooms[5].BaseBudget - first.Rooms[0].BaseBudget;
            }

            return EncounterBuilder.Build(config, function, budget, budget * follow, rng,
                EnemyPool.For(content, category.WorldId, category.ViewMode), content.Affixes.Items);
        }
    }
}
