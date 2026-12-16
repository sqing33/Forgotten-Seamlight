using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Shards.Core.Data
{
    /// <summary>表名常量。引用另一张表时用这些名字。</summary>
    public static class ContentTables
    {
        public const string Tags = "tags";
        public const string Mods = "mods";
        public const string Relics = "relics";
        public const string Boons = "boons";
        public const string Skills = "skills";
        public const string Statuses = "statuses";

        // 敌人与词缀(任务 4.3)
        public const string Enemies = "enemies";
        public const string Affixes = "affixes";
        // 武器与构筑(任务组 3)
        public const string Weapons = "weapons";

        // 碎片世界与房间模板(任务 4.5)
        public const string Worlds = "worlds";
        public const string RoomTemplates = "roomTemplates";
    }

    /// <summary>一张内容表(不带类型参数的视图,供加载与校验使用)。</summary>
    public interface IContentTable
    {
        /// <summary>表名,见 <see cref="ContentTables"/>。</summary>
        string Name { get; }

        /// <summary>相对数据根目录的文件名。</summary>
        string FileName { get; }

        int Count { get; }

        /// <summary>表里的全部定义,按文件中的顺序,包含 id 重复的条目。</summary>
        IEnumerable<ContentDef> Defs { get; }

        bool Contains(string id);

        /// <summary>从已解析的 JSON 载入。单条出错时记一条问题并继续载入其余条目。</summary>
        void Load(JToken root, JsonSerializer serializer, List<ContentIssue> issues);
    }

    /// <summary>一张内容表。文件内容是定义对象的 JSON 数组。</summary>
    public sealed class ContentTable<T> : IContentTable where T : ContentDef
    {
        private readonly List<T> _items = new List<T>();
        private readonly Dictionary<string, T> _byId = new Dictionary<string, T>(StringComparer.Ordinal);

        public ContentTable(string name, string fileName)
        {
            Name = name;
            FileName = fileName;
        }

        public string Name { get; }

        public string FileName { get; }

        public int Count
        {
            get { return _items.Count; }
        }

        /// <summary>全部定义,按文件中的顺序。</summary>
        public IReadOnlyList<T> Items
        {
            get { return _items; }
        }

        public IEnumerable<ContentDef> Defs
        {
            get { return _items; }
        }

        public bool Contains(string id)
        {
            return id != null && _byId.ContainsKey(id);
        }

        public bool TryGet(string id, out T def)
        {
            if (id == null)
            {
                def = null;
                return false;
            }

            return _byId.TryGetValue(id, out def);
        }

        /// <summary>按 id 取定义;不存在时抛出带表名的异常。</summary>
        public T Get(string id)
        {
            T def;
            if (!TryGet(id, out def))
            {
                throw new KeyNotFoundException("表 " + Name + " 里没有 id 为 " + id + " 的定义");
            }

            return def;
        }

        /// <summary>按 id 移除一条定义(连同 id 索引);移除成功返回 true。</summary>
        public bool Remove(string id)
        {
            if (id == null || !_byId.TryGetValue(id, out var def))
            {
                return false;
            }

            _byId.Remove(id);
            _items.Remove(def);
            return true;
        }

        /// <summary>加入一条定义。id 重复时两条都留在列表里(由校验报错),按 id 查找得到先出现的那条。</summary>
        public void Add(T def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            _items.Add(def);
            if (!string.IsNullOrEmpty(def.Id) && !_byId.ContainsKey(def.Id))
            {
                _byId.Add(def.Id, def);
            }
        }

        public void Load(JToken root, JsonSerializer serializer, List<ContentIssue> issues)
        {
            var array = root as JArray;
            if (array == null)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, FileName, null, null, "文件内容必须是定义对象的数组"));
                return;
            }

            for (int i = 0; i < array.Count; i++)
            {
                var obj = array[i] as JObject;
                if (obj == null)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, FileName, null, "[" + i + "]", "第 " + (i + 1) + " 条不是对象"));
                    continue;
                }

                string idHint = null;
                JToken idToken;
                if (obj.TryGetValue("id", out idToken) && idToken.Type == JTokenType.String)
                {
                    idHint = (string)idToken;
                }

                try
                {
                    T def = obj.ToObject<T>(serializer);
                    if (def == null)
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.ParseError, FileName, idHint, "[" + i + "]", "第 " + (i + 1) + " 条解析结果为空"));
                        continue;
                    }

                    Add(def);
                }
                catch (JsonException e)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, FileName, idHint, "[" + i + "]", "第 " + (i + 1) + " 条解析失败:" + e.Message));
                }
            }
        }
    }
}
