using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Core.Enemies;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 赛博朋克世界的专属数据入口。布局、机关布置与原生敌人都在
    /// <c>StreamingAssets/Cyberpunk</c> 下,不进共享清单;整合时再把它们并入主数据表。
    /// </summary>
    public static class CyberpunkContent
    {
        /// <summary>世界 id(与 worlds.json 的登记一致)。</summary>
        public const string WorldId = "world.cyberpunk";

        /// <summary>原生敌人:过载蜂。</summary>
        public const string WaspId = "enemy.overload_wasp";

        public static string RootDirectory => Path.Combine(Application.streamingAssetsPath, "Cyberpunk");

        public static string RoomsDirectory => Path.Combine(RootDirectory, "rooms");

        public static string DevicesFile => Path.Combine(RootDirectory, "devices.json");

        public static string EnemiesFile => Path.Combine(RootDirectory, "enemies.json");

        /// <summary>只读模板清单(不需要调节数值),供截图场景点登记用。</summary>
        public static IReadOnlyList<string> ReadTemplateIds()
        {
            var ids = new List<string>();
            try
            {
                var path = Path.Combine(RoomsDirectory, "index.json");
                if (!File.Exists(path)) return ids;
                var document = JObject.Parse(File.ReadAllText(path));
                if (!(document["templates"] is JArray list)) return ids;
                foreach (var item in list)
                {
                    if (item.Type == JTokenType.String) ids.Add((string)item);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Shards][Cyber] 读取模板清单失败:" + error.Message);
            }

            return ids;
        }

        /// <summary>读出全部赛博朋克布局并逐张校验。不跑跨模板的目录规则(起始/休整/Boss 由主清单提供)。</summary>
        public static IRoomTemplateSource LoadTemplates(RoomBuildConfig config, List<ContentIssue> issues)
        {
            var source = new DirectoryContentSource(RootDirectory);
            var templates = new List<IRoomTemplate>();
            var byId = new Dictionary<string, LayoutRoomTemplate>(StringComparer.Ordinal);
            foreach (var id in LayoutRoomTemplateSource.ReadIndex(source, issues))
            {
                var file = "rooms/" + id + ".json";
                if (!source.Exists(file))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.MissingFile, "Cyberpunk/" + file, id, null,
                        $"模板清单里有 \"{id}\",但找不到它的文件。"));
                    continue;
                }

                var before = issues.Count;
                var layout = RoomLayoutReader.Read(id, source.ReadText(file), issues);
                if (layout == null) continue;
                RoomLayoutValidator.Validate(layout, config, issues);
                if (issues.Count == before)
                {
                    var template = new LayoutRoomTemplate(layout);
                    templates.Add(template);
                    byId[id] = template;
                }
            }

            return new CyberpunkTemplateSource(templates, byId);
        }

        private sealed class CyberpunkTemplateSource : IRoomTemplateSource
        {
            private readonly IReadOnlyList<IRoomTemplate> _templates;
            private readonly Dictionary<string, LayoutRoomTemplate> _byId;

            public CyberpunkTemplateSource(List<IRoomTemplate> templates, Dictionary<string, LayoutRoomTemplate> byId)
            {
                _templates = templates;
                _byId = byId;
            }

            public IReadOnlyList<IRoomTemplate> Templates => _templates;

            public IRoomTemplate Find(string id) => id != null && _byId.TryGetValue(id, out var template) ? template : null;
        }

        /// <summary>一个机关的布置数据(devices.json)。</summary>
        public sealed class CyberDeviceSpec
        {
            public string Kind;
            public string Zone = "default";
            public Vector3 Position;
            public float Yaw;
            public Vector2 Size;
            public float Height;
            public string Faction = "enemy";
        }

        /// <summary>读一张模板的机关布置;没有配置时返回空列表(世界规则会用保守的默认布置)。</summary>
        public static List<CyberDeviceSpec> LoadDeviceSpecs(string templateId)
        {
            var specs = new List<CyberDeviceSpec>();
            try
            {
                if (!File.Exists(DevicesFile)) return specs;
                var root = JObject.Parse(File.ReadAllText(DevicesFile));
                var entry = root[templateId] as JObject;
                if (entry == null) return specs;
                ReadArray(entry, "breakers", "breaker", specs);
                ReadArray(entry, "shutters", "shutter", specs);
                ReadArray(entry, "turrets", "turret", specs);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards][Cyber] 读取 {templateId} 的机关布置失败:" + error.Message);
            }

            return specs;
        }

        private static void ReadArray(JObject entry, string property, string kind, List<CyberDeviceSpec> specs)
        {
            if (!(entry[property] is JArray list)) return;
            foreach (var item in list)
            {
                if (!(item is JObject obj)) continue;
                var spec = new CyberDeviceSpec { Kind = kind };
                var zone = obj["zone"];
                if (zone != null) spec.Zone = (string)zone;
                var position = obj["position"] as JArray;
                if (position != null && position.Count >= 3)
                {
                    spec.Position = new Vector3((float)position[0], (float)position[1], (float)position[2]);
                }

                var yaw = obj["yaw"];
                if (yaw != null) spec.Yaw = (float)yaw;
                var size = obj["size"] as JArray;
                if (size != null && size.Count >= 2) spec.Size = new Vector2((float)size[0], (float)size[1]);
                var height = obj["height"];
                if (height != null) spec.Height = (float)height;
                var faction = obj["faction"];
                if (faction != null) spec.Faction = (string)faction;
                specs.Add(spec);
            }
        }

        /// <summary>从专属表读出过载蜂的定义。</summary>
        public static EnemyDef LoadWaspDef()
        {
            var text = File.ReadAllText(EnemiesFile);
            var root = JArray.Parse(text);
            var token = root.Count > 0 ? root[0] : throw new InvalidDataException("Cyberpunk/enemies.json 里没有定义。");
            var def = token.ToObject<EnemyDef>(ContentJson.CreateSerializer());
            if (def == null || def.Id != WaspId)
            {
                throw new InvalidDataException($"Cyberpunk/enemies.json 的第一条不是 {WaspId}。");
            }

            return def;
        }

        /// <summary>把过载蜂注入内容库(没有时);沙盒、截图场景点和测试都用它,免改共享 enemies.json。</summary>
        public static bool EnsureWasp(ContentDatabase database)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (database.Enemies.Contains(WaspId)) return false;
            database.Enemies.Add(LoadWaspDef());
            return true;
        }
    }
}
