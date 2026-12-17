using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;

namespace Shards.Core.Run
{
    /// <summary>
    /// 局编排数据的跨表校验:房间类别都在世界的可用档位清单里,每一层编排需要的模板、难度表位置和敌人都齐全。
    /// 启动校验调用,问题在启动时报出,而不是等到一局中途生成门时才暴露。
    /// </summary>
    public static class RunDataRules
    {
        private static readonly RoomFunction[] CombatFunctions = { RoomFunction.Combat, RoomFunction.Elite, RoomFunction.Hard };

        public static void Validate(ContentDatabase database, List<ContentIssue> issues)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (issues == null)
            {
                throw new ArgumentNullException(nameof(issues));
            }

            CheckTemplates(database, issues);
            CheckEnemyWorlds(database, issues);

            RunConfig run = database.Run;
            if (run == null || run.Layers == null)
            {
                // 文件缺失或解析失败,加载阶段已经报过。
                return;
            }

            CheckStartingWeapons(database, run, issues);

            for (int i = 0; i < run.Layers.Count; i++)
            {
                if (run.Layers[i] != null && run.Layers[i].RoomCategories != null)
                {
                    CheckLayer(database, run.Layers[i], "layers[" + i + "]", issues);
                    CheckBossCandidates(database, run.Layers[i], "layers[" + i + "]", issues);
                }
            }
        }

        /// <summary>只有碎片世界的可用视角档位清单允许的组合才能成为房间类别:模板也不能例外。</summary>
        private static void CheckTemplates(ContentDatabase database, List<ContentIssue> issues)
        {
            foreach (RoomTemplateDef template in database.RoomTemplates.Items)
            {
                WorldDef world;
                if (database.Worlds.TryGet(template.World, out world) && !world.Allows(template.ViewMode))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, ContentTables.RoomTemplates, template.Id, "viewMode",
                        "世界 " + world.Id + " 的可用视角档位清单里没有 " + template.ViewMode));
                }
            }
        }

        /// <summary>敌人的 worlds 字段指向的世界必须存在。</summary>
        private static void CheckEnemyWorlds(ContentDatabase database, List<ContentIssue> issues)
        {
            foreach (EnemyDef enemy in database.Enemies.Items)
            {
                if (enemy.Worlds == null)
                {
                    continue;
                }

                for (int i = 0; i < enemy.Worlds.Count; i++)
                {
                    if (!string.IsNullOrEmpty(enemy.Worlds[i]) && !database.Worlds.Contains(enemy.Worlds[i]))
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, ContentTables.Enemies, enemy.Id, "worlds[" + i + "]",
                            "引用的 " + enemy.Worlds[i] + " 在表 " + ContentTables.Worlds + " 里不存在"));
                    }
                }
            }
        }

        /// <summary>开局武器放得进武器栏位,品质在 build.json 里配置过。</summary>
        private static void CheckStartingWeapons(ContentDatabase database, RunConfig run, List<ContentIssue> issues)
        {
            if (run.StartingWeapons == null || database.Build == null || database.Build.Weapons == null)
            {
                return;
            }

            WeaponRulesConfig rules = database.Build.Weapons;
            if (run.StartingWeapons.Count > rules.CarryLimit)
            {
                Report(issues, "startingWeapons", "开局武器有 " + run.StartingWeapons.Count + " 把,超过了武器携带上限 " + rules.CarryLimit);
            }

            for (int i = 0; i < run.StartingWeapons.Count; i++)
            {
                StartingWeaponDef weapon = run.StartingWeapons[i];
                if (weapon != null && rules.Qualities != null && rules.Qualities.Get(weapon.Quality) == null)
                {
                    Report(issues, "startingWeapons[" + i + "].quality", "build.json 里没有配置品质 " + weapon.Quality);
                }
            }
        }

        private static void CheckLayer(ContentDatabase database, LayerPlanDef layer, string prefix, List<ContentIssue> issues)
        {
            var categories = new List<RoomCategory>();
            for (int i = 0; i < layer.RoomCategories.Count; i++)
            {
                RoomCategoryDef def = layer.RoomCategories[i];
                if (def == null)
                {
                    continue;
                }

                string field = prefix + ".roomCategories[" + i + "]";
                RoomCategory category = def.ToCategory();
                categories.Add(category);

                WorldDef world;
                if (database.Worlds.TryGet(def.World, out world) && !world.Allows(def.ViewMode))
                {
                    Report(issues, field + ".viewMode", "世界 " + world.Id + " 的可用视角档位清单里没有 " + def.ViewMode);
                }

                bool anyTemplate = false;
                foreach (RoomTemplateDef template in database.RoomTemplates.Items)
                {
                    anyTemplate |= template.Category.Equals(category);
                }

                if (!anyTemplate)
                {
                    Report(issues, field, "房间类别 " + category + " 没有任何房间模板");
                }
            }

            // 起始、战斗、精英、高难、休整、Boss:每种功能类型在这一层的房间类别里都要有模板。
            for (int i = 0; i < RoomFunctions.All.Length; i++)
            {
                RoomFunction function = RoomFunctions.All[i];
                bool any = false;
                for (int c = 0; c < categories.Count; c++)
                {
                    any |= RoomTemplates.Any(database, categories[c], function);
                }

                if (!any)
                {
                    Report(issues, prefix + ".roomCategories", "这一层的房间类别里没有可用于 " + function + " 房间的模板");
                }
            }

            CheckDifficultyTable(database, layer, prefix, issues);
            CheckEnemies(database, layer, categories, prefix, issues);
        }

        /// <summary>难度表里要有这一层,并且房间位置够这一层的战斗类房间用。</summary>
        private static void CheckDifficultyTable(ContentDatabase database, LayerPlanDef layer, string prefix, List<ContentIssue> issues)
        {
            DifficultyConfig difficulty = database.Difficulty;
            if (difficulty == null || difficulty.Layers == null)
            {
                return;
            }

            LayerDifficultyDef table = difficulty.FindLayer(layer.Layer);
            if (table == null)
            {
                Report(issues, prefix + ".layer", "difficulty.json 的难度表里没有第 " + layer.Layer + " 层");
            }
            else if (table.Rooms == null || table.Rooms.Count < layer.CombatRooms)
            {
                int have = table.Rooms == null ? 0 : table.Rooms.Count;
                Report(issues, prefix + ".combatRooms", "这一层有 " + layer.CombatRooms + " 个战斗类房间,但 difficulty.json 的难度表里这一层只有 " + have + " 个房间位置");
            }
        }

        /// <summary>
        /// 能出战斗类房间的类别要有可以出现的敌人,能出 Boss 房间的类别要恰好有一个 Boss。
        /// 敌人表是空的时候不检查(只有物品的测试数据)。
        /// </summary>
        private static void CheckEnemies(ContentDatabase database, LayerPlanDef layer, List<RoomCategory> categories, string prefix, List<ContentIssue> issues)
        {
            if (database.Enemies.Count == 0)
            {
                return;
            }

            for (int c = 0; c < categories.Count; c++)
            {
                RoomCategory category = categories[c];
                bool combat = false;
                for (int f = 0; f < CombatFunctions.Length; f++)
                {
                    combat |= RoomTemplates.Any(database, category, CombatFunctions[f]);
                }

                if (combat && EnemyPool.For(database, category.WorldId, category.ViewMode).Count == 0)
                {
                    Report(issues, prefix + ".roomCategories[" + c + "]", "房间类别 " + category + " 有战斗模板,但没有可以出现的敌人");
                }

                if (RoomTemplates.Any(database, category, RoomFunction.Boss) && (layer.BossCandidates == null || layer.BossCandidates.Count == 0))
                {
                    int bosses = EnemyPool.BossesFor(database, category.WorldId, category.ViewMode).Count;
                    if (bosses != 1)
                    {
                        Report(issues, prefix + ".roomCategories[" + c + "]", "房间类别 " + category + " 有 Boss 模板,它应当恰好有一个可以出现的 Boss,实际有 " + bosses + " 个");
                    }
                }
            }
        }

        /// <summary>显式配置的首领候选必须落在本层类别池里、有 Boss 模板,且敌人确实是该世界档位可用的 Boss。</summary>
        private static void CheckBossCandidates(ContentDatabase database, LayerPlanDef layer, string prefix, List<ContentIssue> issues)
        {
            if (layer.BossCandidates == null || layer.BossCandidates.Count == 0)
            {
                return;
            }

            for (int i = 0; i < layer.BossCandidates.Count; i++)
            {
                BossCandidateDef candidate = layer.BossCandidates[i];
                if (candidate == null) continue;
                string field = prefix + ".bossCandidates[" + i + "]";
                RoomCategory category = candidate.ToCategory();
                bool inPool = false;
                if (layer.RoomCategories != null)
                {
                    for (int c = 0; c < layer.RoomCategories.Count; c++)
                    {
                        if (layer.RoomCategories[c] != null && layer.RoomCategories[c].ToCategory().Equals(category)) inPool = true;
                    }
                }

                if (!inPool)
                {
                    Report(issues, field, "首领候选类别 " + category + " 不在这一层的房间类别池里");
                }

                if (!RoomTemplates.Any(database, category, RoomFunction.Boss))
                {
                    Report(issues, field, "首领候选类别 " + category + " 没有可用于 Boss 房间的模板");
                }

                if (!database.Worlds.TryGet(candidate.World, out WorldDef world) || !world.Allows(candidate.ViewMode))
                {
                    Report(issues, field + ".viewMode", "世界 " + candidate.World + " 的可用视角档位清单里没有 " + candidate.ViewMode);
                }

                if (database.Enemies.Count > 0)
                {
                    if (!database.Enemies.TryGet(candidate.Enemy, out EnemyDef enemy) || !enemy.IsBoss)
                    {
                        Report(issues, field + ".enemy", "首领候选引用的 " + candidate.Enemy + " 不是存在的 Boss");
                    }
                    else if (!enemy.AppearsIn(candidate.World, candidate.ViewMode))
                    {
                        Report(issues, field + ".enemy", "Boss " + candidate.Enemy + " 不能出现在世界 " + candidate.World + " 的 " + candidate.ViewMode + " 档位");
                    }
                }
            }
        }

        private static void Report(List<ContentIssue> issues, string field, string message)
        {
            issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, RunConfig.FileName, null, field, message));
        }
    }
}
