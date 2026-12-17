using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Core.Enemies;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 赛博朋克世界的数据入口:布局模板已并入共享 Data/rooms,这里只读取共享目录并筛出 world.cyberpunk;
    /// 机关布置 devices.json 仍留在包内专属根 StreamingAssets/Cyberpunk,是唯一数据来源。
    /// </summary>
    public static class CyberpunkContent
    {
        /// <summary>世界 id(与 worlds.json 的登记一致)。</summary>
        public const string WorldId = "world.cyberpunk";

        /// <summary>原生敌人:过载蜂。</summary>
        public const string WaspId = "enemy.overload_wasp";

        /// <summary>×1 原尺寸房间的雨幕滴数;放大后由 RoomScaleDensity.AreaCount 按面积换算。</summary>
        public const int RainDropsAtBase = 90;

        /// <summary>正式共享数据目录名。</summary>
        public const string DataFolderName = "Data";

        public static string RootDirectory => Path.Combine(Application.streamingAssetsPath, "Cyberpunk");

        public static string DevicesFile => Path.Combine(RootDirectory, "devices.json");

        public static string DefaultDataDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>从共享模板清单筛出赛博模板 id(供截图场景点登记用)。</summary>
        public static IReadOnlyList<string> ReadTemplateIds()
        {
            var ids = new List<string>();
            var issues = new List<ContentIssue>();
            try
            {
                foreach (var id in LayoutRoomTemplateSource.ReadIndex(new DirectoryContentSource(DefaultDataDirectory), issues))
                {
                    if (id.StartsWith("cyberpunk.", StringComparison.Ordinal)) ids.Add(id);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Shards][Cyber] 读取模板清单失败:" + error.Message);
            }

            return ids;
        }

        /// <summary>从共享 Data/rooms 读出赛博朋克布局并筛出 world.cyberpunk。</summary>
        public static IRoomTemplateSource LoadTemplates(RoomBuildConfig config, List<ContentIssue> issues)
        {
            var source = LayoutRoomTemplateSource.Load(new DirectoryContentSource(DefaultDataDirectory), config, issues);
            return RoomTemplateSources.FilterWorld(source, WorldId);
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

        /// <summary>
        /// 机关布置按房间水平比例缩放：电闸 / 炮塔位置与闸门面板宽度跟场地一起放大，高度、朝向和角色尺度的机关本体不变。
        /// 返回新列表，不改传入的原始规格。
        /// </summary>
        public static List<CyberDeviceSpec> ScaleDeviceSpecs(List<CyberDeviceSpec> specs, float factor)
        {
            var scaled = new List<CyberDeviceSpec>();
            if (specs == null)
            {
                return scaled;
            }

            var use = factor > 0f && !Mathf.Approximately(factor, 1f) ? factor : 1f;
            foreach (var spec in specs)
            {
                // 闸门面板只放大横跨通道的宽度,厚/薄方向保持角色尺度;否则 ×5 后 0.8 米厚的闸门会变成 4 米厚。
                var thin = Mathf.Min(spec.Size.x, spec.Size.y);
                var wide = Mathf.Max(spec.Size.x, spec.Size.y) * use;
                var size = spec.Size.x >= spec.Size.y ? new Vector2(wide, thin) : new Vector2(thin, wide);
                scaled.Add(new CyberDeviceSpec
                {
                    Kind = spec.Kind,
                    Zone = spec.Zone,
                    Position = new Vector3(spec.Position.x * use, spec.Position.y, spec.Position.z * use),
                    Yaw = spec.Yaw,
                    Size = size,
                    Height = spec.Height,
                    Faction = spec.Faction,
                });
            }

            return scaled;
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

        /// <summary>从共享敌人表读出过载蜂的定义。</summary>
        public static EnemyDef LoadWaspDef()
        {
            var file = Path.Combine(DefaultDataDirectory, "enemies.json");
            var root = JArray.Parse(File.ReadAllText(file));
            foreach (var token in root)
            {
                if ((string)token["id"] != WaspId) continue;
                var def = token.ToObject<EnemyDef>(ContentJson.CreateSerializer());
                if (def != null) return def;
            }

            throw new InvalidDataException($"共享 enemies.json 里没有 {WaspId} 的定义。");
        }

        /// <summary>把过载蜂注入内容库(没有时);沙盒、截图场景点和测试都用它。</summary>
        public static bool EnsureWasp(ContentDatabase database)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (database.Enemies.Contains(WaspId)) return false;
            database.Enemies.Add(LoadWaspDef());
            return true;
        }
    }
}
