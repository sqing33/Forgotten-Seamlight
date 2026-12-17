using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using JsonException = Newtonsoft.Json.JsonException;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>彩色玻璃世界的夹具数据:窗的光路与棱镜的位置(StreamingAssets/StainedGlass/fixtures/&lt;布局 id&gt;.json)。</summary>
    public sealed class StainedGlassFixture
    {
        public string Layout;
        public float BeamHeight = 1.3f;
        public List<StainedGlassEmitterDef> Emitters = new List<StainedGlassEmitterDef>();
        public List<StainedGlassMirrorDef> Mirrors = new List<StainedGlassMirrorDef>();
    }

    /// <summary>
    /// 本世界专属的模板与夹具来源:布局放 StreamingAssets/StainedGlass/rooms,夹具放 fixtures。
    /// 不注册进共享的田园模板池,也不改共享清单;玻璃六图只保留这一份,共享 Crossing/rooms 不携带副本,
    /// BindCrossing 与样局测试经本类的 Source 读取。
    /// </summary>
    public static class StainedGlassLayouts
    {
        /// <summary>StreamingAssets 下的专属目录名。</summary>
        public const string Folder = "StainedGlass";

        public const string WorldId = "world.stainedglass";

        public const string IndexFile = "rooms/index.json";

        private const string FixtureFolder = "fixtures";

        private static IRoomTemplateSource _source;
        private static IContentSource _fixtureSource;
        private static RoomBuildConfig _config = new RoomBuildConfig();
        private static readonly Dictionary<string, StainedGlassFixture> Fixtures = new Dictionary<string, StainedGlassFixture>(StringComparer.Ordinal);

        /// <summary>
        /// 设置本世界模板读取时使用的房间配置(含 <see cref="RoomBuildConfig.Scale"/>)。
        /// 专享池不走 bootstrap 的共享模板加载,启动与截图参数 <c>-shardsRoomScale</c> 需要显式同步到这里;
        /// 配置对象变化时清空已读模板与夹具缓存,让布局与夹具按同一比例重新换算。
        /// </summary>
        public static void Configure(RoomBuildConfig config)
        {
            var next = config ?? new RoomBuildConfig();
            if (ReferenceEquals(_config, next))
            {
                return;
            }

            _config = next;
            _source = null;
            Fixtures.Clear();
        }

        /// <summary>全部彩色玻璃布局模板(读取并校验,有问题就抛)。</summary>
        public static IRoomTemplateSource Source
        {
            get
            {
                _source ??= LoadSource(new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, Folder)));
                return _source;
            }
        }

        public static IRoomTemplate Resolve(string id)
        {
            return Source.Find(id) ?? throw new InvalidOperationException($"未找到彩色玻璃房间模板 {id}。");
        }

        /// <summary>某个布局的完整数据(挡光几何体要从这里读)。</summary>
        public static RoomLayout LayoutOf(string id)
        {
            return Source.Find(id) is LayoutRoomTemplate template ? template.Layout : null;
        }

        /// <summary>读一个布局的夹具;文件不存在或解析失败时抛。</summary>
        public static StainedGlassFixture FixtureOf(string layoutId)
        {
            if (Fixtures.TryGetValue(layoutId, out var cached))
            {
                return cached;
            }

            _fixtureSource ??= new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, Folder));
            var file = FixtureFolder + "/" + layoutId + ".json";
            if (!_fixtureSource.Exists(file))
            {
                throw new FileNotFoundException($"彩色玻璃布局 {layoutId} 没有光路夹具 {_fixtureSource.Describe(file)}。");
            }

            var fixture = ParseFixture(layoutId, _fixtureSource.ReadText(file));
            // 布局按房间比例放大后，窗与棱镜的水平坐标跟着同一比例走；高度、方向、光束宽度与棱镜命中半径保持角色尺度不变。
            var factor = LayoutOf(layoutId)?.ScaleFactor ?? 1f;
            if (factor > 0f && !Mathf.Approximately(factor, 1f))
            {
                foreach (var emitter in fixture.Emitters)
                {
                    emitter.From *= factor;
                }

                foreach (var mirror in fixture.Mirrors)
                {
                    mirror.Position *= factor;
                }
            }

            Fixtures[layoutId] = fixture;
            return fixture;
        }

        /// <summary>测试用:注入夹具,不走文件。</summary>
        public static void InjectFixture(string layoutId, StainedGlassFixture fixture)
        {
            Fixtures[layoutId] = fixture ?? throw new ArgumentNullException(nameof(fixture));
        }

        /// <summary>测试用:丢掉注入的夹具,重新从文件读回真夹具,避免串测。</summary>
        public static StainedGlassFixture ReloadFixture(string layoutId)
        {
            Fixtures.Remove(layoutId);
            return FixtureOf(layoutId);
        }

        private static IRoomTemplateSource LoadSource(IContentSource source)
        {
            var issues = new List<ContentIssue>();
            var ids = ReadIndex(source, issues);
            var templates = new List<IRoomTemplate>();
            var byId = new Dictionary<string, LayoutRoomTemplate>(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                var file = RoomLayoutFiles.FileOf(id);
                if (!source.Exists(file))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, id, null, $"模板清单里有 \"{id}\",但找不到它的文件。"));
                    continue;
                }

                var before = issues.Count;
                var layout = RoomLayoutReader.Read(id, source.ReadText(file), issues);
                if (layout == null)
                {
                    continue;
                }

                // 彩色玻璃的窗与棱镜是解谜关键点：读入时标成受保护点位，按面积补掩体时避开它们。
                var fixtureFile = FixtureFolder + "/" + id + ".json";
                if (source.Exists(fixtureFile))
                {
                    try
                    {
                        var rawFixture = ParseFixture(id, source.ReadText(fixtureFile));
                        foreach (var mirror in rawFixture.Mirrors)
                        {
                            layout.ProtectedPoints.Add(mirror.Position);
                        }

                        foreach (var emitter in rawFixture.Emitters)
                        {
                            layout.ProtectedPoints.Add(emitter.From);
                        }
                    }
                    catch (InvalidDataException)
                    {
                        // 夹具格式问题交给 FixtureOf 报错；布局校验仍按原流程走。
                    }
                }

                var config = _config ?? new RoomBuildConfig();
                RoomLayoutScale.Apply(layout, config);
                RoomLayoutValidator.Validate(layout, config, issues);
                if (issues.Count == before)
                {
                    var template = new LayoutRoomTemplate(layout);
                    templates.Add(template);
                    byId.Add(id, template);
                }
            }

            if (issues.Count > 0)
            {
                throw new ContentValidationException(issues);
            }

            return new EmbeddedSource(templates, byId);
        }

        private static IReadOnlyList<string> ReadIndex(IContentSource source, List<ContentIssue> issues)
        {
            const string file = IndexFile;
            var ids = new List<string>();
            if (!source.Exists(file))
            {
                issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, null, null, $"找不到彩色玻璃房间模板清单 {source.Describe(file)}。"));
                return ids;
            }

            JToken root;
            try
            {
                root = ContentJson.Parse(source.ReadText(file));
            }
            catch (JsonException exception)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, null, "不是合法的 JSON:" + exception.Message));
                return ids;
            }

            if (!(root is JObject document) || !(document["templates"] is JArray list))
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, "templates", "清单要写成 { \"templates\": [ \"<模板 id>\", … ] }。"));
                return ids;
            }

            foreach (var item in list)
            {
                if (item.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)item))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, "templates", "模板 id 要写成非空的字符串。"));
                    continue;
                }

                ids.Add((string)item);
            }

            return ids;
        }

        private static StainedGlassFixture ParseFixture(string layoutId, string text)
        {
            JToken root;
            try
            {
                root = ContentJson.Parse(text);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 不是合法的 JSON:{exception.Message}");
            }

            if (!(root is JObject document))
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 要写成 JSON 对象。");
            }

            var fixture = new StainedGlassFixture { Layout = layoutId };
            if (document["beamHeight"] != null)
            {
                fixture.BeamHeight = (float)document["beamHeight"];
            }

            if (!(fixture.BeamHeight > 0.2f))
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 的 beamHeight 要在 0.2 米以上。");
            }

            foreach (var token in document["emitters"] as JArray ?? new JArray())
            {
                fixture.Emitters.Add(ParseEmitter(layoutId, (JObject)token));
            }

            foreach (var token in document["mirrors"] as JArray ?? new JArray())
            {
                var mirrorToken = (JObject)token;
                var position = ReadPair(mirrorToken, "position", layoutId);
                fixture.Mirrors.Add(new StainedGlassMirrorDef
                {
                    Position = position,
                    YawDegrees = mirrorToken["yaw"] != null ? (float)mirrorToken["yaw"] : 0f,
                });
            }

            if (fixture.Emitters.Count == 0)
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 至少要有一扇窗。");
            }

            return fixture;
        }

        private static StainedGlassEmitterDef ParseEmitter(string layoutId, JObject token)
        {
            var position = ReadTriple(token, "position", layoutId);
            var direction = ReadTriple(token, "direction", layoutId);
            direction.y = 0f;
            // 夹具方向按世界 XZ 写([x, 0, z]);Vector3→Vector2 隐式转换只保留 (x, y),
            // 必须显式取 x 与 z,否则纯 ±Z 与对角方向会被清零或退化成纯 ±X。
            var flat = new Vector2(direction.x, direction.z);
            if (flat.sqrMagnitude < 1e-6f)
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 的窗 {position} 方向是零向量。");
            }

            var colorName = token["color"] != null ? (string)token["color"] : "clear";
            return new StainedGlassEmitterDef
            {
                From = new Vector2(position.x, position.z),
                Direction = flat.normalized,
                Color = ColorOf(colorName),
                Rose = token["rose"] != null && (bool)token["rose"],
            };
        }

        private static Vector2 ReadPair(JObject token, string key, string layoutId)
        {
            if (!(token[key] is JArray pair) || pair.Count != 2)
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 的 {key} 要写成两个数的数组。");
            }

            return new Vector2((float)pair[0], (float)pair[1]);
        }

        private static Vector3 ReadTriple(JObject token, string key, string layoutId)
        {
            if (!(token[key] is JArray triple) || triple.Count != 3)
            {
                throw new InvalidDataException($"彩色玻璃夹具 {layoutId} 的 {key} 要写成三个数的数组。");
            }

            return new Vector3((float)triple[0], (float)triple[1], (float)triple[2]);
        }

        /// <summary>彩窗色名 → 颜色。光带、光池与玻璃分格共用这套色。</summary>
        public static Color ColorOf(string name) => name switch
        {
            "ruby" => Rgb(198, 34, 54),
            "azure" => Rgb(36, 92, 208),
            "emerald" => Rgb(32, 168, 92),
            "amber" => Rgb(236, 166, 62),
            "violet" => Rgb(128, 64, 208),
            "gold" => Rgb(240, 202, 92),
            "clear" => Rgb(126, 176, 214),
            _ => Color.white,
        };

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        /// <summary>内存里的模板清单(专属目录自己校验,不走共享目录规则)。</summary>
        private sealed class EmbeddedSource : IRoomTemplateSource
        {
            private readonly List<IRoomTemplate> _templates;
            private readonly Dictionary<string, LayoutRoomTemplate> _byId;

            public EmbeddedSource(List<IRoomTemplate> templates, Dictionary<string, LayoutRoomTemplate> byId)
            {
                _templates = templates;
                _byId = byId;
            }

            public IReadOnlyList<IRoomTemplate> Templates => _templates;

            public IRoomTemplate Find(string id) => id != null && _byId.TryGetValue(id, out var template) ? template : null;
        }
    }
}
