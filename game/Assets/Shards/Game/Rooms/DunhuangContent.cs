using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>敦煌内容包的敌人表与世界表:按需装载进内容库,不依赖共享注册入口。</summary>
    public static class DunhuangContent
    {
        /// <summary>敦煌世界的 id。</summary>
        public const string WorldId = "world.dunhuang";

        /// <summary>本世界独占敌人:飘带灵。</summary>
        public const string RibbonEnemyId = "enemy.dunhuang_ribbon";

        private static string PathOf(string file) => Path.Combine(DunhuangLayouts.PackDirectory, file);

        /// <summary>把包里的 enemies.json 读出来、逐条校验后加进目标库(已存在的 id 跳过)。返回全部校验问题。</summary>
        public static List<ContentIssue> LoadEnemiesInto(ContentDatabase target)
        {
            var issues = new List<ContentIssue>();
            var data = new ContentDatabase();
            data.Enemies.Load(ContentJson.Parse(File.ReadAllText(PathOf("enemies.json"))), ContentJson.CreateSerializer(), issues);
            foreach (var def in data.Enemies.Items)
            {
                def.Validate(new ContentIssueReporter(issues, "enemies", def.Id));
                if (!target.Enemies.Contains(def.Id)) target.Enemies.Add(def);
            }
            return issues;
        }

        /// <summary>确保飘带灵定义在目标库里;返回是否由这次调用加入(离房还原时用)。</summary>
        public static bool EnsureEnemyDef(ContentDatabase target)
        {
            if (target.Enemies.Contains(RibbonEnemyId))
            {
                return false;
            }

            var issues = new List<ContentIssue>();
            var data = new ContentDatabase();
            data.Enemies.Load(ContentJson.Parse(File.ReadAllText(PathOf("enemies.json"))), ContentJson.CreateSerializer(), issues);
            foreach (var def in data.Enemies.Items)
            {
                if (def.Id == RibbonEnemyId)
                {
                    target.Enemies.Add(def);
                    return true;
                }
            }

            return false;
        }

        /// <summary>读包里的世界定义(world.dunhuang);整合合并 worlds.json 时用。没有时返回 null。</summary>
        public static JObject ReadWorldDefinition()
        {
            var list = (JArray)ContentJson.Parse(File.ReadAllText(PathOf("worlds.json")));
            foreach (var item in list)
            {
                if ((string)item["id"] == WorldId) return (JObject)item;
            }
            return null;
        }
    }
}
