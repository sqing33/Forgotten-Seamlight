using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 把一个房间模板的 JSON 文本读成 <see cref="RoomLayout"/>。只管格式:必填字段、类型、枚举取值、未知字段;
    /// 取值是否合规由 <see cref="RoomLayoutValidator"/> 检查。每个问题都写明模板文件和字段。
    /// </summary>
    public static class RoomLayoutReader
    {
        /// <summary>
        /// 解析 <paramref name="json"/>。格式有问题时把问题加进 <paramref name="issues"/> 并返回空。
        /// </summary>
        /// <param name="expectedId">清单里登记的 id;文件里的 <c>id</c> 必须与它相同。</param>
        public static RoomLayout Read(string expectedId, string json, List<ContentIssue> issues)
        {
            if (issues == null)
            {
                throw new ArgumentNullException(nameof(issues));
            }

            var context = new Context(expectedId, issues);
            var before = issues.Count;

            JToken root;
            try
            {
                root = ContentJson.Parse(json);
            }
            catch (JsonException exception)
            {
                context.Error(null, "不是合法的 JSON:" + exception.Message);
                return null;
            }

            var document = context.AsObject(root, null);
            if (document == null)
            {
                return null;
            }

            context.CheckKeys(document, null,
                "id", "description", "world", "viewMode", "function", "arena", "walls", "cover", "platforms", "ramps",
                "playerSpawn", "enemySpawns", "doors", "props", "rewardSpot");

            var layout = new RoomLayout
            {
                Id = context.Text(document, null, "id"),
                World = context.Text(document, null, "world"),
                ViewMode = context.EnumValue<ViewModeId>(document, null, "viewMode"),
                Function = context.EnumValue<RoomFunction>(document, null, "function"),
            };

            if (document["description"] != null)
            {
                layout.Description = context.Text(document, null, "description");
            }

            if (layout.Id != null && !string.Equals(layout.Id, expectedId, StringComparison.Ordinal))
            {
                context.Error("id", $"文件里的 id 是 \"{layout.Id}\",但模板清单和文件名用的是 \"{expectedId}\"。", ContentIssueCode.InvalidValue);
            }

            var arena = context.Child(document, null, "arena");
            if (arena != null)
            {
                context.CheckKeys(arena, "arena", "size", "wallHeight");
                layout.Arena.Size = context.Vec2(arena, "arena", "size");
                layout.Arena.WallHeight = context.Number(arena, "arena", "wallHeight");
            }

            ReadBoxes(context, document, "walls", layout.Walls);
            ReadBoxes(context, document, "cover", layout.Cover);
            ReadBoxes(context, document, "platforms", layout.Platforms);

            foreach (var (item, path) in context.Items(document, "ramps", required: false))
            {
                context.CheckKeys(item, path, "center", "size", "base", "rise", "yaw");
                layout.Ramps.Add(new RoomRamp
                {
                    Center = context.Vec2(item, path, "center"),
                    Size = context.Vec2(item, path, "size"),
                    Base = context.Number(item, path, "base", 0f),
                    Rise = context.Number(item, path, "rise"),
                    Yaw = context.Number(item, path, "yaw", 0f),
                });
            }

            var playerSpawn = context.Child(document, null, "playerSpawn");
            if (playerSpawn != null)
            {
                context.CheckKeys(playerSpawn, "playerSpawn", "position", "yaw");
                layout.PlayerSpawn.Position = context.Vec3(playerSpawn, "playerSpawn", "position");
                layout.PlayerSpawn.Yaw = context.Number(playerSpawn, "playerSpawn", "yaw", 0f);
            }

            foreach (var (item, path) in context.Items(document, "enemySpawns", required: true))
            {
                context.CheckKeys(item, path, "position", "tags");
                var spawn = new RoomEnemySpawn { Position = context.Vec3(item, path, "position") };
                var tags = context.List(item, path, "tags", required: true);
                if (tags != null)
                {
                    for (var i = 0; i < tags.Count; i++)
                    {
                        if (tags[i].Type == JTokenType.String)
                        {
                            spawn.Tags.Add((string)tags[i]);
                        }
                        else
                        {
                            context.Error($"{path}.tags[{i}]", "标签要写成字符串。");
                        }
                    }
                }

                layout.EnemySpawns.Add(spawn);
            }

            foreach (var (item, path) in context.Items(document, "doors", required: true))
            {
                context.CheckKeys(item, path, "role", "position");
                layout.Doors.Add(new RoomDoor
                {
                    Role = context.EnumValue<RoomDoorRole>(item, path, "role"),
                    Position = context.Vec2(item, path, "position"),
                });
            }

            var props = context.Child(document, null, "props");
            if (props != null)
            {
                context.CheckKeys(props, "props", "windFlags", "grassPatches");
                var flags = context.List(props, "props", "windFlags", required: false);
                if (flags != null)
                {
                    for (var i = 0; i < flags.Count; i++)
                    {
                        layout.Props.WindFlags.Add(context.ToVec3(flags[i], $"props.windFlags[{i}]"));
                    }
                }

                foreach (var (item, path) in context.Items(props, "grassPatches", required: false, parentPath: "props"))
                {
                    context.CheckKeys(item, path, "position", "radius");
                    layout.Props.GrassPatches.Add(new RoomGrassPatch
                    {
                        Position = context.Vec3(item, path, "position"),
                        Radius = context.Number(item, path, "radius"),
                    });
                }
            }

            layout.RewardSpot = context.Vec3(document, null, "rewardSpot");

            return issues.Count == before ? layout : null;
        }

        private static void ReadBoxes(Context context, JObject document, string key, List<RoomBox> target)
        {
            foreach (var (item, path) in context.Items(document, key, required: false))
            {
                context.CheckKeys(item, path, "center", "size", "base", "height", "yaw");
                target.Add(new RoomBox
                {
                    Center = context.Vec2(item, path, "center"),
                    Size = context.Vec2(item, path, "size"),
                    Base = context.Number(item, path, "base", 0f),
                    Height = context.Number(item, path, "height"),
                    Yaw = context.Number(item, path, "yaw", 0f),
                });
            }
        }

        /// <summary>枚举在数据文件里的写法:成员名的首字母小写(与其余数据表的约定相同)。</summary>
        public static string EnumName<TEnum>(TEnum value)
            where TEnum : struct, Enum
        {
            var name = value.ToString();
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        private sealed class Context
        {
            private readonly string _templateId;
            private readonly string _file;
            private readonly List<ContentIssue> _issues;

            public Context(string templateId, List<ContentIssue> issues)
            {
                _templateId = templateId;
                _file = RoomLayoutFiles.FileOf(templateId);
                _issues = issues;
            }

            public void Error(string field, string message, ContentIssueCode code = ContentIssueCode.ParseError)
            {
                _issues.Add(new ContentIssue(code, _file, _templateId, field, message));
            }

            public JObject AsObject(JToken token, string path)
            {
                if (token is JObject value)
                {
                    return value;
                }

                Error(path, "这里要写成一个对象({ … })。");
                return null;
            }

            public void CheckKeys(JObject item, string path, params string[] allowed)
            {
                foreach (var property in item.Properties())
                {
                    if (Array.IndexOf(allowed, property.Name) < 0)
                    {
                        Error(Join(path, property.Name), $"未知字段。这里可以写的字段:{string.Join("、", allowed)}。");
                    }
                }
            }

            public JObject Child(JObject parent, string path, string key)
            {
                var token = parent[key];
                if (token == null || token.Type == JTokenType.Null)
                {
                    Error(Join(path, key), "缺少必填字段。");
                    return null;
                }

                return AsObject(token, Join(path, key));
            }

            public JArray List(JObject parent, string path, string key, bool required)
            {
                var token = parent[key];
                if (token == null || token.Type == JTokenType.Null)
                {
                    if (required)
                    {
                        Error(Join(path, key), "缺少必填字段(没有内容时写成空数组 [])。");
                    }

                    return null;
                }

                if (token is JArray array)
                {
                    return array;
                }

                Error(Join(path, key), "这里要写成一个数组([ … ])。");
                return null;
            }

            /// <summary>逐个取出一个对象数组的元素及其字段路径。</summary>
            public IEnumerable<(JObject Item, string Path)> Items(JObject parent, string key, bool required, string parentPath = null)
            {
                var array = List(parent, parentPath, key, required);
                if (array == null)
                {
                    yield break;
                }

                for (var i = 0; i < array.Count; i++)
                {
                    var path = $"{Join(parentPath, key)}[{i}]";
                    var item = AsObject(array[i], path);
                    if (item != null)
                    {
                        yield return (item, path);
                    }
                }
            }

            public string Text(JObject parent, string path, string key)
            {
                var token = parent[key];
                if (token == null || token.Type == JTokenType.Null)
                {
                    Error(Join(path, key), "缺少必填字段。");
                    return null;
                }

                if (token.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)token))
                {
                    Error(Join(path, key), "这里要写成非空的字符串。");
                    return null;
                }

                return (string)token;
            }

            public TEnum EnumValue<TEnum>(JObject parent, string path, string key)
                where TEnum : struct, Enum
            {
                var text = Text(parent, path, key);
                if (text == null)
                {
                    return default;
                }

                var values = (TEnum[])System.Enum.GetValues(typeof(TEnum));
                foreach (var value in values)
                {
                    if (string.Equals(EnumName(value), text, StringComparison.Ordinal))
                    {
                        return value;
                    }
                }

                Error(Join(path, key), $"\"{text}\" 不是可用的取值。可用的取值:{string.Join("、", values.Select(EnumName))}。");
                return default;
            }

            public float Number(JObject parent, string path, string key, float? fallback = null)
            {
                var token = parent[key];
                if (token == null || token.Type == JTokenType.Null)
                {
                    if (fallback.HasValue)
                    {
                        return fallback.Value;
                    }

                    Error(Join(path, key), "缺少必填字段。");
                    return 0f;
                }

                return ToNumber(token, Join(path, key));
            }

            public Vector2 Vec2(JObject parent, string path, string key)
            {
                var values = Numbers(parent, path, key, 2, "[x, z]");
                return values == null ? default : new Vector2(values[0], values[1]);
            }

            public Vector3 Vec3(JObject parent, string path, string key)
            {
                var values = Numbers(parent, path, key, 3, "[x, y, z]");
                return values == null ? default : new Vector3(values[0], values[1], values[2]);
            }

            public Vector3 ToVec3(JToken token, string path)
            {
                var values = ToNumbers(token, path, 3, "[x, y, z]");
                return values == null ? default : new Vector3(values[0], values[1], values[2]);
            }

            private float[] Numbers(JObject parent, string path, string key, int count, string shape)
            {
                var token = parent[key];
                if (token == null || token.Type == JTokenType.Null)
                {
                    Error(Join(path, key), "缺少必填字段。");
                    return null;
                }

                return ToNumbers(token, Join(path, key), count, shape);
            }

            private float[] ToNumbers(JToken token, string path, int count, string shape)
            {
                if (!(token is JArray array) || array.Count != count)
                {
                    Error(path, $"这里要写成 {count} 个数字的数组 {shape}。");
                    return null;
                }

                var before = _issues.Count;
                var values = new float[count];
                for (var i = 0; i < count; i++)
                {
                    values[i] = ToNumber(array[i], $"{path}[{i}]");
                }

                return _issues.Count == before ? values : null;
            }

            private float ToNumber(JToken token, string path)
            {
                if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                {
                    var value = token.Value<double>();
                    if (!double.IsNaN(value) && !double.IsInfinity(value))
                    {
                        return (float)value;
                    }
                }

                Error(path, $"这里要写成数字,收到的是 {token.ToString(Formatting.None).ToString(CultureInfo.InvariantCulture)}。");
                return 0f;
            }

            private static string Join(string path, string key) => string.IsNullOrEmpty(path) ? key : path + "." + key;
        }
    }
}
