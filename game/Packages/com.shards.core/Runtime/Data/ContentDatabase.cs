using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Localization;
using Shards.Core.Run;

namespace Shards.Core.Data
{
    /// <summary>
    /// 全部内容表的集合。新增一张表:加一个 <see cref="ContentTable{T}"/> 属性,并在构造函数里登记。
    /// </summary>
    public sealed class ContentDatabase
    {
        private readonly List<IContentTable> _tables = new List<IContentTable>();

        public ContentDatabase()
        {
            Tags = Register(new ContentTable<TagDef>(ContentTables.Tags, "tags.json"));
            Mods = Register(new ContentTable<ModDef>(ContentTables.Mods, "mods.json"));
            Relics = Register(new ContentTable<RelicDef>(ContentTables.Relics, "relics.json"));
            Boons = Register(new ContentTable<BoonDef>(ContentTables.Boons, "boons.json"));
            Skills = Register(new ContentTable<SkillDef>(ContentTables.Skills, "skills.json"));
            Statuses = Register(new ContentTable<StatusDef>(ContentTables.Statuses, "statuses.json"));
            Combinations = Register(new ContentTable<CombinationDef>(ContentTables.Combinations, "combinations.json"));

            // 敌人与词缀(任务 4.3)
            Enemies = Register(new ContentTable<EnemyDef>(ContentTables.Enemies, "enemies.json"));
            Affixes = Register(new ContentTable<AffixDef>(ContentTables.Affixes, "affixes.json"));
            // 武器与构筑(任务组 3)
            Weapons = Register(new ContentTable<WeaponDef>(ContentTables.Weapons, "weapons.json"));

            // 碎片世界与房间模板(任务 4.5)
            Worlds = Register(new ContentTable<WorldDef>(ContentTables.Worlds, "worlds.json"));
            RoomTemplates = Register(new ContentTable<RoomTemplateDef>(ContentTables.RoomTemplates, "room_templates.json"));
            // 可选角色(WP-13)
            Characters = Register(new ContentTable<CharacterDef>(ContentTables.Characters, "characters.json"));
        }

        public ContentTable<TagDef> Tags { get; }

        public ContentTable<ModDef> Mods { get; }

        public ContentTable<RelicDef> Relics { get; }

        public ContentTable<BoonDef> Boons { get; }

        public ContentTable<SkillDef> Skills { get; }

        /// <summary>状态效果。</summary>
        public ContentTable<StatusDef> Statuses { get; }

        /// <summary>指定组合(两到三件模组或遗物)。</summary>
        public ContentTable<CombinationDef> Combinations { get; }

        /// <summary>敌人(含 Boss)。</summary>
        public ContentTable<EnemyDef> Enemies { get; }

        /// <summary>精英词缀。</summary>
        public ContentTable<AffixDef> Affixes { get; }

        /// <summary>战斗调优参数(combat.json)。文件缺失或损坏时为 null,此时加载结果里有对应的问题。</summary>
        public CombatConfig Combat { get; internal set; }

        /// <summary>动态难度参数(difficulty.json)。文件缺失或损坏时为 null,此时加载结果里有对应的问题。</summary>
        public DifficultyConfig Difficulty { get; internal set; }
        // 武器与构筑(任务组 3)

        /// <summary>武器。</summary>
        public ContentTable<WeaponDef> Weapons { get; }

        /// <summary>武器与构筑的规则参数(build.json)。文件缺失或损坏时为 null,此时加载结果里有对应的问题。</summary>
        public BuildConfig Build { get; internal set; }

        /// <summary>碎片世界。</summary>
        public ContentTable<WorldDef> Worlds { get; }

        /// <summary>房间模板的登记项(id、房间类别、功能类型);布局由游戏层按同一个 id 提供。</summary>
        public ContentTable<RoomTemplateDef> RoomTemplates { get; }

        /// <summary>局编排参数(run.json)。文件缺失或损坏时为 null,此时加载结果里有对应的问题。</summary>
        public RunConfig Run { get; internal set; }

        /// <summary>可选角色数据表(characters.json,WP-13)。</summary>
        public ContentTable<CharacterDef> Characters { get; }

        /// <summary>全部表,按登记顺序。</summary>
        public IReadOnlyList<IContentTable> Tables
        {
            get { return _tables; }
        }

        /// <summary>按表名取表;不存在时返回 null。</summary>
        public IContentTable FindTable(string name)
        {
            for (int i = 0; i < _tables.Count; i++)
            {
                if (string.Equals(_tables[i].Name, name, StringComparison.Ordinal))
                {
                    return _tables[i];
                }
            }

            return null;
        }

        /// <summary>在全部表里按 id 找一条定义;不存在时返回 null。</summary>
        public ContentDef Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < _tables.Count; i++)
            {
                foreach (ContentDef def in _tables[i].Defs)
                {
                    if (string.Equals(def.Id, id, StringComparison.Ordinal))
                    {
                        return def;
                    }
                }
            }

            return null;
        }

        private ContentTable<T> Register<T>(ContentTable<T> table) where T : ContentDef
        {
            _tables.Add(table);
            return table;
        }
    }

    /// <summary>一次加载与校验的结果。</summary>
    public sealed class ContentLoadResult
    {
        public ContentLoadResult(ContentDatabase database, LocalizationTable localization, List<ContentIssue> issues)
        {
            Database = database;
            Localization = localization;
            Issues = issues;
        }

        public ContentDatabase Database { get; }

        /// <summary>简体中文文本表(校验本地化键时使用的那一份)。文件缺失或损坏时是一张空表。</summary>
        public LocalizationTable Localization { get; }

        /// <summary>加载与校验发现的全部问题。为空表示数据可用。</summary>
        public IReadOnlyList<ContentIssue> Issues { get; }

        public bool Ok
        {
            get { return Issues.Count == 0; }
        }

        /// <summary>有任何问题时抛出列出全部问题的异常。启动时调用。</summary>
        public ContentLoadResult ThrowIfInvalid()
        {
            if (!Ok)
            {
                throw new ContentValidationException(Issues);
            }

            return this;
        }
    }
}
