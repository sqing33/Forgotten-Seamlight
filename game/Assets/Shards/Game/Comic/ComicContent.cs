using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Run;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界自己的内容入口:房间目录、专属敌人与世界定义都在 <c>StreamingAssets/Comic</c> 下,
    /// 不碰共享的 Data 目录。正式局接入时由整合任务把同名条目并进共享表;
    /// 独立试玩与测试用 <see cref="EnsureContent"/> 在运行时把定义注入正在用的内容库(幂等)。
    /// </summary>
    public static class ComicContent
    {
        /// <summary>世界 id。</summary>
        public const string WorldId = "world.comic";

        /// <summary>招牌敌人:重拳怪。</summary>
        public const string HeavyPuncherId = "enemy.comic_heavypunch";

        /// <summary>本世界数据目录(房间清单、布局、敌人定义都在这下面)。</summary>
        public static string ComicDirectory => Path.Combine(Application.streamingAssetsPath, "Comic");

        private static LayoutRoomTemplateSource _catalog;

        /// <summary>美漫房间目录:清单里的每个模板都过同一套布局校验。</summary>
        public static LayoutRoomTemplateSource Catalog =>
            _catalog ??= LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(ComicDirectory), new RoomBuildConfig());

        /// <summary>按 id 取一份布局数据(每次都是新对象);没有时返回 null。</summary>
        public static RoomLayout GetLayout(string templateId) => Catalog.FindLayoutTemplate(templateId)?.Layout;

        /// <summary>把美漫的世界定义与专属敌人注入内容库;已经注入过就什么都不做。</summary>
        public static void EnsureContent(ContentDatabase db)
        {
            if (db == null)
            {
                throw new System.ArgumentNullException(nameof(db));
            }

            if (!db.Worlds.TryGet(WorldId, out _))
            {
                db.Worlds.Add(new WorldDef
                {
                    Id = WorldId,
                    NameKey = "world.comic.name",
                    RuleNameKey = "world.comic.rule.name",
                    RuleDescKey = "world.comic.rule.desc",
                    ViewModes = new List<ViewMode> { ViewMode.OverShoulder, ViewMode.FirstPerson, ViewMode.TopDown2D },
                });
            }

            if (!db.Enemies.TryGet(HeavyPuncherId, out _))
            {
                foreach (var def in LoadEnemyDefs())
                {
                    if (!db.Enemies.TryGet(def.Id, out _))
                    {
                        db.Enemies.Add(def);
                    }
                }
            }
        }

        /// <summary>读本世界的敌人定义表(重拳怪等)。</summary>
        private static List<EnemyDef> LoadEnemyDefs()
        {
            var file = Path.Combine(ComicDirectory, "enemies.json");
            if (!File.Exists(file))
            {
                throw new FileNotFoundException($"找不到美漫敌人定义 {file}。", file);
            }

            return JsonConvert.DeserializeObject<List<EnemyDef>>(File.ReadAllText(file))
                   ?? new List<EnemyDef>();
        }
    }
}
