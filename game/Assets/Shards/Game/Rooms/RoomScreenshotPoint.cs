using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】把一个房间里"看不见的数据"画成标记:玩家出生点、敌人出现点、门位、旗帜与草丛的位置、奖励点。
    /// 截图场景点用它让模板的布局图读得出来;标记都没有碰撞体。
    /// </summary>
    public sealed class RoomDebugMarkers : IDisposable
    {
        private static readonly Color PlayerColor = new Color(0.20f, 0.45f, 0.95f);
        private static readonly Color GroundSpawnColor = new Color(0.88f, 0.16f, 0.14f);
        private static readonly Color ElevatedSpawnColor = new Color(0.98f, 0.55f, 0.10f);
        private static readonly Color BossSpawnColor = new Color(0.50f, 0.05f, 0.20f);
        private static readonly Color EntryColor = new Color(0.62f, 0.30f, 0.90f);
        private static readonly Color ExitColor = new Color(0.10f, 0.80f, 0.85f);
        private static readonly Color FlagPoleColor = new Color(0.96f, 0.96f, 0.96f);
        private static readonly Color FlagClothColor = new Color(0.95f, 0.30f, 0.45f);
        private static readonly Color GrassColor = new Color(0.16f, 0.42f, 0.18f);
        private static readonly Color RewardColor = new Color(1.00f, 0.86f, 0.10f);

        private readonly Dictionary<Color, Material> _materials = new Dictionary<Color, Material>();
        private Material _template;

        private RoomDebugMarkers()
        {
        }

        public Transform Root { get; private set; }

        public static RoomDebugMarkers Build(Room room, RoomBuildConfig config)
        {
            var markers = new RoomDebugMarkers { Root = new GameObject($"Room Markers {room.TemplateId} (dev)").transform };
            markers.Populate(room, config);
            return markers;
        }

        public void Dispose()
        {
            if (Root != null)
            {
                RoomObjects.Destroy(Root.gameObject);
                Root = null;
            }

            foreach (var material in _materials.Values)
            {
                RoomObjects.Destroy(material);
            }

            _materials.Clear();
        }

        private void Populate(Room room, RoomBuildConfig config)
        {
            // 玩家:一个角色大小的胶囊体,前面的小方块指出朝向。
            var facing = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f);
            Add(PrimitiveType.Capsule, "Player Spawn", room.PlayerSpawn + Vector3.up * 0.9f, facing, new Vector3(0.8f, 0.9f, 0.8f), PlayerColor);
            Add(PrimitiveType.Cube, "Player Facing", room.PlayerSpawn + Vector3.up * 1.3f + facing * Vector3.forward * 0.7f, facing, new Vector3(0.25f, 0.25f, 0.8f), PlayerColor);

            foreach (var spawn in room.EnemySpawns)
            {
                if (spawn.HasTag(RoomSpawnTags.Boss))
                {
                    var radius = config.Rules.BossClearanceRadius;
                    Disc("Boss Spawn", spawn.Position, radius, BossSpawnColor);
                    Post("Boss Spawn Post", spawn.Position, 4f, 0.5f, BossSpawnColor);
                    continue;
                }

                var color = spawn.HasTag(RoomSpawnTags.Elevated) ? ElevatedSpawnColor : GroundSpawnColor;
                Disc("Enemy Spawn", spawn.Position, 0.6f, color);
                Post("Enemy Spawn Post", spawn.Position, 1.6f, 0.18f, color);
            }

            foreach (var door in room.Doors)
            {
                var color = door.Role == RoomDoorRole.Entry ? EntryColor : ExitColor;
                var rotation = Quaternion.LookRotation(door.Inward, Vector3.up);
                Add(PrimitiveType.Cube, $"Door {door.Role} {door.Index}", door.Position + door.Inward * 0.2f + Vector3.up * 1.6f, rotation, new Vector3(3f, 3.2f, 0.3f), color);
                Disc($"Door Stand {door.Role} {door.Index}", door.StandPosition, 0.5f, color);
            }

            foreach (var flag in room.WindFlags)
            {
                Post("Wind Flag Pole", flag, 3.2f, 0.12f, FlagPoleColor);
                Add(PrimitiveType.Cube, "Wind Flag Cloth", flag + new Vector3(0.6f, 2.8f, 0f), Quaternion.identity, new Vector3(1.1f, 0.65f, 0.06f), FlagClothColor);
            }

            foreach (var patch in room.GrassPatches)
            {
                Disc("Grass Patch", patch.Position, patch.Radius, GrassColor, thickness: 0.03f);
            }

            Add(PrimitiveType.Cube, "Reward Spot", room.RewardSpot + Vector3.up * 0.7f, Quaternion.Euler(45f, 45f, 0f), Vector3.one * 0.7f, RewardColor);
            Disc("Reward Spot Base", room.RewardSpot, 0.8f, RewardColor);
        }

        private void Disc(string name, Vector3 position, float radius, Color color, float thickness = 0.1f)
        {
            // 草丛的圆片比别的标记薄:别的标记落在草丛里时盖在它上面,不会闪烁。
            Add(PrimitiveType.Cylinder, name, position + Vector3.up * (thickness * 0.5f + 0.01f), Quaternion.identity, new Vector3(radius * 2f, thickness * 0.5f, radius * 2f), color);
        }

        private void Post(string name, Vector3 position, float height, float width, Color color)
        {
            Add(PrimitiveType.Cube, name, position + Vector3.up * (height * 0.5f), Quaternion.identity, new Vector3(width, height, width), color);
        }

        private void Add(PrimitiveType type, string name, Vector3 position, Quaternion rotation, Vector3 scale, Color color)
        {
            var item = GameObject.CreatePrimitive(type);
            item.name = name;
            UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
            item.transform.SetParent(Root, false);
            item.transform.SetPositionAndRotation(position, rotation);
            item.transform.localScale = scale;

            var renderer = item.GetComponent<Renderer>();
            if (_template == null)
            {
                _template = renderer.sharedMaterial;
            }

            if (!_materials.TryGetValue(color, out var material))
            {
                material = new Material(_template) { name = $"Room Marker {ColorUtility.ToHtmlStringRGB(color)}", color = color };
                _materials.Add(color, material);
            }

            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    /// <summary>
    /// 【开发工具】房间模板的截图场景点(design.md D21):每个模板一个,id 是 <c>room-&lt;模板 id&gt;</c>。
    /// 搭出模板、画上标记,从南侧上方斜着俯瞰整个房间,用来读图确认布局对它的视角档位是否合理(任务 10.2)。
    /// </summary>
    public sealed class RoomScreenshotPoint : IScreenshotPoint
    {
        public const string IdPrefix = "room-";

        private static readonly Color Sky = new Color(0.62f, 0.78f, 0.92f);

        /// <summary>镜头的俯角、视场角,以及画面四周留的边(视口比例)。</summary>
        private const float PitchDegrees = 56f;
        private const float FieldOfView = 38f;
        private const float ViewportMargin = 0.04f;

        private readonly string _templateId;

        public RoomScreenshotPoint(string templateId)
        {
            _templateId = templateId;
        }

        public string Id => IdPrefix + _templateId;

        public string Description => $"房间模板 {_templateId}:从南侧上方俯瞰的布局图,带出生点、出现点、门位、道具位置的标记。";

        /// <summary>为来源里的每个模板登记一个场景点。启动对象在读完模板之后、开始截图之前调用。</summary>
        public static void RegisterAll(IRoomTemplateSource source)
        {
            foreach (var template in source.Templates)
            {
                ScreenshotPoints.Register(new RoomScreenshotPoint(template.Id));
            }
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var bootstrap = context.Bootstrap;
            var config = bootstrap.Tuning.Rooms;
            var template = bootstrap.RoomTemplates.Find(_templateId)
                ?? StainedGlassLayouts.Source.Find(_templateId)
                ?? throw new InvalidOperationException($"模板来源里没有 {_templateId}。");

            var room = template.Build(new RoomBuildContext { Config = config });
            var issues = RoomValidator.Validate(room, config);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"房间模板 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            // 布局调试图从南墙外取景。隐藏合批的墙顶、远景和装饰,避免挡住布局标记。
            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null) scenery.gameObject.SetActive(false);
            RoomDebugMarkers.Build(room, config);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52f, -30f, 0f);

            // 镜头在南侧:把南面的围墙藏起来,免得它挡住墙根下的东西。
            var southWall = room.Root.Find($"{RoomBuilder.PerimeterName}/{RoomBuilder.PerimeterWallNames[0]}");
            if (southWall != null)
            {
                southWall.GetComponent<Renderer>().enabled = false;
            }

            var camera = context.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Sky;
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;
            Frame(camera, room.Bounds, room.FloorHeight);

            var until = Time.time + 0.2f;
            while (Time.time < until)
            {
                yield return null;
            }
        }

        /// <summary>把镜头沿固定的俯角往后拉,直到整个房间(地面的四角与墙顶的四角)都在画面里。</summary>
        private static void Frame(Camera camera, Bounds bounds, float floorHeight)
        {
            var aspect = ScreenshotRunner.Width / (float)ScreenshotRunner.Height;
            var rotation = Quaternion.Euler(PitchDegrees, 0f, 0f);
            var forward = rotation * Vector3.forward;
            var target = new Vector3(bounds.center.x, floorHeight, bounds.center.z);

            var corners = new List<Vector3>();
            for (var x = -1; x <= 1; x += 2)
            {
                for (var z = -1; z <= 1; z += 2)
                {
                    corners.Add(new Vector3(bounds.center.x + x * bounds.extents.x, floorHeight, bounds.center.z + z * bounds.extents.z));
                    corners.Add(new Vector3(bounds.center.x + x * bounds.extents.x, bounds.max.y, bounds.center.z + z * bounds.extents.z));
                }
            }

            var tanHalfVertical = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            var tanHalfHorizontal = tanHalfVertical * aspect;
            var limit = 1f - ViewportMargin * 2f;
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;

            var distance = 5f;
            for (var step = 0; step < 400; step++, distance += 0.5f)
            {
                var position = target - forward * distance;
                var fits = true;
                foreach (var corner in corners)
                {
                    var offset = corner - position;
                    var depth = Vector3.Dot(offset, forward);
                    if (depth <= camera.nearClipPlane
                        || Mathf.Abs(Vector3.Dot(offset, right)) > depth * tanHalfHorizontal * limit
                        || Mathf.Abs(Vector3.Dot(offset, up)) > depth * tanHalfVertical * limit)
                    {
                        fits = false;
                        break;
                    }
                }

                if (fits)
                {
                    break;
                }
            }

            camera.transform.SetPositionAndRotation(target - forward * distance, rotation);
        }
    }
}
