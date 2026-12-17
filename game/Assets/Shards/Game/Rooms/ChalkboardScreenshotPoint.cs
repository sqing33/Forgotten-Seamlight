using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】黑板粉笔世界的截图点:三张战斗房各有放大前基础布局总览、
    /// 放大后(×5)布局总览、真实越肩实拍与房间中段越肩实拍,共 12 个。
    /// 总览走俯瞰布局图(带出生点/出现点/门位/奖励点标记),实拍走真实视角系统与 ChalkboardWorld 布景。
    /// </summary>
    public sealed class ChalkboardScreenshotPoint : IScreenshotPoint
    {
        private enum ShotKind
        {
            OverviewBase,
            OverviewScaled,
            Ots,
            OtsMid,
        }

        private const float PitchDegrees = 56f;
        private const float OverviewFieldOfView = 38f;
        private const float ViewportMargin = 0.04f;
        private const float OtsFieldOfView = 45f;

        // 基础坐标(未放大):实拍站位选在掩体与布景近处,保证 ×5 后 30m 内看得到掩体/涂鸦。
        private static readonly Dictionary<string, Vector3> OtsStands = new Dictionary<string, Vector3>
        {
            // 教室:课桌列间的纵向走道,前方一排课桌边缘约 28m(视野内 30m 左右),身后 5m 即上一排课桌。
            { "classroom", new Vector3(-10f, 0.1f, -7f) },
            // 走廊:南侧走道朝储物柜(约 26m 前的柜列),避开近点敌人生成位。
            { "corridor", new Vector3(-15f, 0.1f, -6f) },
            // 操场:入口内侧朝跨栏一排(约 18m 前)与球筐。
            { "playground", new Vector3(0f, 0.1f, -16.2f) },
        };

        private static readonly Dictionary<string, float> OtsYaws = new Dictionary<string, float>
        {
            { "classroom", 0f },
            { "corridor", 180f },
            { "playground", 0f },
        };

        private static readonly Dictionary<string, Vector3> MidStands = new Dictionary<string, Vector3>
        {
            // 教室:课桌之间朝讲台;走廊:值日台西南侧朝北看长凳与值日台;操场:跨栏与球筐之间朝北看台。
            { "classroom", new Vector3(0f, 0.1f, -6f) },
            { "corridor", new Vector3(-8f, 0.1f, -8f) },
            { "playground", new Vector3(4f, 0.1f, -13f) },
        };

        private static readonly Dictionary<string, float> MidYaws = new Dictionary<string, float>
        {
            { "classroom", 0f },
            { "corridor", 0f },
            { "playground", 0f },
        };

        private readonly string _templateId;
        private readonly string _shortName;
        private readonly string _shotId;
        private readonly ShotKind _kind;

        private ChalkboardScreenshotPoint(string templateId, string shortName, string shotId, ShotKind kind)
        {
            _templateId = templateId;
            _shortName = shortName;
            _shotId = shotId;
            _kind = kind;
        }

        public string Id => _shotId;

        public string Description => _kind == ShotKind.OverviewBase
            ? $"黑板粉笔 {_templateId}:放大前基础尺寸布局总览(带门位/出生点/出现点/奖励点标记)。"
            : _kind == ShotKind.OverviewScaled
                ? $"黑板粉笔 {_templateId}:放大后 ×5 布局总览与板面涂鸦。"
                : _kind == ShotKind.Ots
                    ? $"黑板粉笔 {_templateId}:真实越肩实拍(玩家、敌人、板面布景与粉笔灰天空)。"
                    : $"黑板粉笔 {_templateId}:房间中段越肩实拍(板面涂鸦与掩体近景)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("chalkboard.ots.combat.classroom", "classroom");
            RegisterMap("chalkboard.ots.combat.corridor", "corridor");
            RegisterMap("chalkboard.ots.combat.playground", "playground");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new ChalkboardScreenshotPoint(templateId, shortName,
                "chalkboard." + shortName + ".overview.base", ShotKind.OverviewBase));
            ScreenshotPoints.Register(new ChalkboardScreenshotPoint(templateId, shortName,
                "chalkboard." + shortName + ".overview.scaled", ShotKind.OverviewScaled));
            ScreenshotPoints.Register(new ChalkboardScreenshotPoint(templateId, shortName,
                "chalkboard." + shortName + ".ots", ShotKind.Ots));
            ScreenshotPoints.Register(new ChalkboardScreenshotPoint(templateId, shortName,
                "chalkboard." + shortName + ".ots.mid", ShotKind.OtsMid));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            Time.captureDeltaTime = 1f / 60f;
            var camera = context.Camera;

            if (_kind == ShotKind.OverviewBase)
            {
                yield return BuildOverview(context, boot, baseScale: true);
                yield break;
            }

            if (_kind == ShotKind.OverviewScaled)
            {
                yield return BuildOverview(context, boot, baseScale: false);
                yield break;
            }

            // 越肩实拍:放大后的模板从共享模板目录取(白名单已按 ×5 缩放)。
            var template = boot.RoomTemplates.Find(_templateId)
                ?? throw new InvalidOperationException($"模板来源里没有 {_templateId}。");
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms, Parent = boot.transform });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"黑板房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Input = boot.Input,
                Displacement = boot.Displacement,
                Combat = boot.Combat,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.iron_blade");
            player.Weapons.Give("weapon.rifle");

            _ = new ChalkboardWorld(boot, room, player);
            boot.Enemies.BindRoom(room);

            var spawned = 0;
            foreach (var spawn in room.EnemySpawns)
            {
                if (spawned >= 4 || spawn.HasTag(RoomSpawnTags.Elevated)) continue;
                var enemyId = spawned % 3 == 0 ? "enemy.chaser" : spawned % 3 == 1 ? "enemy.shooter" : "enemy.charger";
                boot.Enemies.Spawn(enemyId, spawn.Position);
                spawned++;
            }

            Vector3 stand;
            float yaw;
            var stands = _kind == ShotKind.OtsMid ? MidStands : OtsStands;
            var yaws = _kind == ShotKind.OtsMid ? MidYaws : OtsYaws;
            if (stands.TryGetValue(_shortName, out var baseStand))
            {
                var scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
                stand = room.Origin + new Vector3(baseStand.x * scale, 0.1f, baseStand.z * scale);
                yaw = yaws.TryGetValue(_shortName, out var standYaw) ? standYaw : room.PlayerSpawnYaw;
            }
            else
            {
                stand = room.PlayerSpawn;
                yaw = room.PlayerSpawnYaw;
            }

            player.Teleport(stand);
            player.SnapFacing(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            boot.Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(player));
            ChalkboardScenery.ConfigureCamera(camera);
            camera.fieldOfView = OtsFieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 600f;
            Debug.Log($"[Shards][Chalkboard][Shot] id={_shotId} mode=ots template={_templateId} scale={room.ScaleFactor} stand={stand} yaw={yaw} spawned={spawned}");

            var settle = Time.time + 1.2f;
            while (Time.time < settle)
            {
                yield return null;
            }
            ChalkboardScenery.ConfigureCamera(camera);
        }

        private IEnumerator BuildOverview(ScreenshotContext context, Shards.Game.Boot.GameBootstrap boot, bool baseScale)
        {
            RoomBuildConfig config;
            Room room;
            if (baseScale)
            {
                // 放大前基础尺寸:直接读布局 JSON,用 Factor=1 的配置(不套模板目录的白名单 ×5)。
                var dataDirectory = boot.DataDirectoryOverride ?? boot.Options.DataDirectory ?? GameContent.DefaultDataDirectory;
                var path = Path.Combine(dataDirectory, RoomLayoutFiles.Folder, _templateId + ".json");
                config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f, Templates = new List<string>() } };
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(_templateId, File.ReadAllText(path), issues);
                if (layout != null) RoomLayoutScale.Apply(layout, config);
                if (layout == null || issues.Count == 0) RoomLayoutValidator.Validate(layout, config, issues);
                if (layout == null || issues.Count > 0)
                {
                    throw new InvalidOperationException($"黑板基础布局 {_templateId} 没有通过数据校验:\n  " + string.Join("\n  ", issues));
                }
                room = RoomBuilder.Build(layout, new RoomBuildContext { Config = config, Parent = boot.transform });
            }
            else
            {
                config = boot.Tuning.Rooms;
                var template = boot.RoomTemplates.Find(_templateId)
                    ?? throw new InvalidOperationException($"模板来源里没有 {_templateId}。");
                room = template.Build(new RoomBuildContext { Config = config, Parent = boot.transform });
            }

            var roomIssues = RoomValidator.Validate(room, config);
            if (roomIssues.Count > 0)
            {
                throw new InvalidOperationException($"黑板房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", roomIssues));
            }

            _ = new ChalkboardScenery(boot, room);
            RoomDebugMarkers.Build(room, config);

            // 从南侧俯瞰:藏起南面围墙,免得挡住墙根与门口标记。
            var southWall = room.Root.Find($"{RoomBuilder.PerimeterName}/{RoomBuilder.PerimeterWallNames[0]}");
            if (southWall != null)
            {
                var renderer = southWall.GetComponent<Renderer>();
                if (renderer != null) renderer.enabled = false;
            }

            var camera = context.Camera;
            camera.orthographic = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ChalkboardScenery.Background;
            camera.fieldOfView = OverviewFieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 600f;
            Frame(camera, room.Bounds, room.FloorHeight);
            Debug.Log($"[Shards][Chalkboard][Shot] id={_shotId} mode=overview base={baseScale} template={_templateId} scale={room.ScaleFactor} bounds={room.Bounds.size}");

            var until = Time.time + 0.3f;
            while (Time.time < until)
            {
                yield return null;
            }
        }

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

            var tanHalfVertical = Mathf.Tan(OverviewFieldOfView * 0.5f * Mathf.Deg2Rad);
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
                if (fits) break;
            }

            camera.transform.SetPositionAndRotation(target - forward * distance, rotation);
        }
    }
}
