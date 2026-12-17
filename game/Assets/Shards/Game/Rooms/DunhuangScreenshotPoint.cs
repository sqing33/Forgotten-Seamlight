using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】敦煌截图点。主点走真实越肩视角:放玩家、建 DunhuangWorld
    /// (飘带灵挂上专属外观、敦煌天空接管),机位按无遮挡视线检测选在出口门内并朝门站,
    /// 等一只在画面内、不被房间几何遮挡的飘带灵起手,把贴地预警带进画面,再用游戏内相机出图;
    /// 不覆盖 clearFlags,天空盒如实入画。入口侧点用手动吊臂机位选在入口门内,保证朱砂柱与金梁三条视线无遮挡;
    /// cloudseats 点用低角度近景对准最高的起跳云座,让云座与飘带在画面里占主体。
    /// id 是 dunhuang.&lt;短名&gt;[.cloudseats|.entry]。
    /// </summary>
    public sealed class DunhuangScreenshotPoint : IScreenshotPoint
    {
        private const float FieldOfView = 45f;

        // 主视角优先站 18m 净视线位,被平台/掩体挡住时依次试侧移、缩短距离并换出口门位。
        // 这里的数值是 ×1 基准，实际机位按 room.ScaleFactor 换算（×5 时拉到 90m 量级）。
        private static readonly float[] MainStandDistances = { 18f, 17f, 16f, 15f, 14f, 13f, 12f, 11f, 10f };
        private static readonly float[] MainLaterals = { 0f, 1f, -1f, 1.5f, -1.5f, 2f, -2f };

        // 入口侧机位以固定尺寸的门标记为基准:先按视场角算出让 3.55m 高柱梁占画面约 70% 的贴合距离，
        // 再按该距离的倍率试远近、按门柱半距的倍率试侧移、按高度试抬升。门标记不随房间放大，机位也不随房间拉远。
        private static readonly float[] EntryDistanceScales = { 1f, 0.92f, 0.83f, 1.08f, 1.17f, 0.75f, 1.33f, 1.67f, 2f };
        private static readonly float[] EntryLateralScales = { 0f, 0.7f, -0.7f, 1.3f, -1.3f, 1.8f, -1.8f };
        private static readonly float[] EntryHeights = { 2.8f, 3.2f, 2.4f, 3.6f };

        private readonly string _templateId;
        private readonly string _shotId;
        private readonly bool _cloudSeats;
        private readonly bool _entry;

        public DunhuangScreenshotPoint(string templateId, string shotId, bool cloudSeats = false, bool entry = false)
        {
            _templateId = templateId;
            _shotId = shotId;
            _cloudSeats = cloudSeats;
            _entry = entry;
        }

        public string Id => _shotId;

        public string Description => _cloudSeats
            ? $"敦煌 {_templateId}:起跳云座与飘带的低角度近景。"
            : _entry
                ? $"敦煌 {_templateId}:入口侧机位(入口朱砂柱与金梁入画、敦煌天空)。"
                : $"敦煌 {_templateId}:真实越肩视角(玩家、起手预警、出口门标记与敦煌天空)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("dunhuang.ots.combat.niche-court", "niche-court");
            RegisterMap("dunhuang.ots.combat.ribbon-corridor", "ribbon-corridor");
            RegisterMap("dunhuang.ots.combat.cloud-terrace", "cloud-terrace");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new DunhuangScreenshotPoint(templateId, "dunhuang." + shortName));
            ScreenshotPoints.Register(new DunhuangScreenshotPoint(templateId, "dunhuang." + shortName + ".cloudseats", cloudSeats: true));
            ScreenshotPoints.Register(new DunhuangScreenshotPoint(templateId, "dunhuang." + shortName + ".entry", entry: true));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            DunhuangContent.LoadEnemiesInto(boot.Combat.Content);
            var template = DunhuangLayouts.Resolve(_templateId);
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"敦煌房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, Vector3.zero, 0f);
            player.Weapons.Give("weapon.iron_blade");
            player.Weapons.Give("weapon.rifle");

            // 建世界:scenery 与天空接管,飘带灵在 director.Spawned 里挂上专属外观。
            _ = new DunhuangWorld(boot, room, player, template.Layout);
            player.Teleport(room.PlayerSpawn);
            player.SnapFacing(Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward);
            boot.Enemies.BindRoom(room);
            var agentTypeId = boot.Tuning.Rooms.Navigation.AgentTypeId;
            var actors = new List<EnemyActor>();
            foreach (var spawn in room.EnemySpawns)
            {
                actors.Add(boot.Enemies.Spawn(DunhuangContent.RibbonEnemyId, spawn.Position, agentTypeId));
            }

            // 出入口标记与试玩入口同一套:入口朱砂金梁、出口石青白梁,实拍里可辨。
            DunhuangPlaytest.BuildDoorMarkers(room, new List<Material>());

            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;
            // 不覆盖 clearFlags:让 scenery 接管的敦煌天空盒如实入画。

            if (!_cloudSeats)
            {
                if (_entry)
                {
                    if (!PickEntryCamera(room, player, out var entryDoor, out var entryInward, out var entryCamera, out var entryStand))
                    {
                        throw new InvalidOperationException($"敦煌 {_templateId}: 找不到能同时看清入口双柱与金梁的无遮挡机位。");
                    }

                    camera.transform.SetPositionAndRotation(entryCamera, Quaternion.LookRotation(entryDoor + Vector3.up * 1.9f - entryCamera));
                    Debug.Log($"[Shards][Dunhuang][Shot] id={_shotId} mode=entry door={entryDoor} inward={entryInward} stand={entryStand} camera={entryCamera}");
                }
                else
                {
                    boot.Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(player));
                    if (!PickMainSpot(boot, room, out var exitDoor, out var exitInward, out var stand))
                    {
                        throw new InvalidOperationException($"敦煌 {_templateId}: 找不到同时让玩家、预警与出口门标记都无遮挡的主视角站位。");
                    }

                    player.Teleport(stand);
                    player.SnapFacing(-exitInward);
                    Debug.Log($"[Shards][Dunhuang][Shot] id={_shotId} mode=main door={exitDoor} inward={exitInward} stand={stand}");
                }

                var settle = Time.time + 1.2f;
                while (Time.time < settle)
                {
                    yield return null;
                }

                if (_entry)
                {
                    yield break;
                }

                // 等一只在画面内且未被掩体挡住的飘带灵起手,贴地预警入画后再等半拍,取起手中段。
                var deadline = Time.time + 20f;
                var found = false;
                while (Time.time < deadline)
                {
                    if (actors.Any(actor => HasVisibleWarning(camera, room, actor)))
                    {
                        found = true;
                        var midWindup = Time.time + 0.3f;
                        while (Time.time < midWindup)
                        {
                            yield return null;
                        }

                        break;
                    }

                    yield return null;
                }

                Debug.Log($"[Shards][Dunhuang][Shot] id={_shotId} warning_found={found} camera_after_settle={camera.transform.position} forward={camera.transform.forward}");
                yield break;
            }

            // 低角度近景:对准最高的一块平台(起跳云座),飘带从云座之间穿过。
            var pad = template.Layout.Platforms.OrderByDescending(platform => platform.Top).FirstOrDefault();
            var target = pad != null
                ? new Vector3(pad.Center.x, pad.Top, pad.Center.y)
                : room.Bounds.center;
            var toCenter = room.Bounds.center - target;
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude < 0.01f)
            {
                toCenter = Vector3.forward;
            }

            // 机位向心距离按云座自身边长换算（×1 的 10m 台座为 7.5m），放大后仍贴着台顶取景。
            var padRadius = pad != null ? Mathf.Max(2f, Mathf.Max(pad.Size.x, pad.Size.y) * 0.75f) : 7.5f;
            var position = target + toCenter.normalized * padRadius + Vector3.up * 3.2f;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target + Vector3.up * 0.9f - position));
            var hold = Time.time + 0.4f;
            while (Time.time < hold)
            {
                yield return null;
            }
        }

        private static bool PickMainSpot(GameBootstrap boot, Room room, out Vector3 doorPosition, out Vector3 inward, out Vector3 stand)
        {
            var scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            foreach (var door in room.Doors)
            {
                if (door.Role == RoomDoorRole.Entry) continue;
                var dir = InwardOf(room, door);
                if (dir == Vector3.zero) continue;
                var lateralDir = Vector3.Cross(Vector3.up, dir).normalized;
                foreach (var baseDistance in MainStandDistances)
                {
                    var distance = baseDistance * scale;
                    foreach (var baseLateral in MainLaterals)
                    {
                        var lateral = baseLateral * scale;
                        var candidate = door.Position + dir * distance + lateralDir * lateral + Vector3.up * 0.1f;
                        if (!HorizontallyInside(room.Bounds, candidate)) continue;
                        if (OverlapsRoom(room, candidate + Vector3.up * 0.6f, 0.15f)) continue;

                        var facing = -dir;
                        var yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
                        var cameraPosition = ApproxShoulderCamera(boot, candidate, yaw);
                        if (!HorizontallyInside(room.Bounds, cameraPosition)) continue;
                        if (OverlapsRoom(room, cameraPosition, 0.2f)) continue;

                        // 玩家躯干与头部、出口双柱与白梁都要从机位看得见。
                        if (BlockedByRoom(room, cameraPosition, candidate + Vector3.up * 1.4f)) continue;
                        if (BlockedByRoom(room, cameraPosition, candidate + Vector3.up * 2.0f)) continue;
                        if (DoorMarkerPoints(door, dir).Any(point => BlockedByRoom(room, cameraPosition, point))) continue;

                        doorPosition = door.Position;
                        inward = dir;
                        stand = candidate;
                        return true;
                    }
                }
            }

            doorPosition = Vector3.zero;
            inward = Vector3.right;
            stand = Vector3.zero;
            return false;
        }

        private static bool PickEntryCamera(Room room, PlayerCharacter player, out Vector3 doorPosition, out Vector3 inward,
            out Vector3 cameraPosition, out Vector3 stand)
        {
            // 门标记是角色尺度的固定几何:按视场角与梁高算出能看全门标记的基准距离，再按倍率试机位。
            var fitDistance = DunhuangPlaytest.DoorBeamHeight * 1.4f / (2f * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad));
            foreach (var door in room.Doors)
            {
                if (door.Role != RoomDoorRole.Entry) continue;
                var dir = InwardOf(room, door);
                if (dir == Vector3.zero) continue;
                var side = Vector3.Cross(dir, Vector3.up).normalized;
                var markerPoints = DoorMarkerPoints(door, dir).ToList();
                var lookAt = door.Position + Vector3.up * 1.9f;

                foreach (var lateralScale in EntryLateralScales)
                {
                    var lateral = lateralScale * DunhuangPlaytest.DoorPostLateral;
                    foreach (var distanceScale in EntryDistanceScales)
                    {
                        var distance = fitDistance * distanceScale;
                        foreach (var height in EntryHeights)
                        {
                            var camera = door.Position + dir * distance + side * lateral + Vector3.up * height;
                            if (!HorizontallyInside(room.Bounds, camera)) continue;
                            if (OverlapsRoom(room, camera, 0.2f)) continue;
                            if (BlockedByRoom(room, camera, lookAt)) continue;
                            if (markerPoints.Any(point => BlockedByRoom(room, camera, point))) continue;

                            doorPosition = door.Position;
                            inward = dir;
                            cameraPosition = camera;
                            stand = door.Position + dir * (distance + fitDistance * 0.83f) + side * lateral + Vector3.up * 0.1f;
                            player.Teleport(stand);
                            player.SnapFacing(-dir);
                            return true;
                        }
                    }
                }
            }

            doorPosition = Vector3.zero;
            inward = Vector3.right;
            cameraPosition = Vector3.zero;
            stand = Vector3.zero;
            return false;
        }

        private static Vector3 InwardOf(Room room, RoomDoorSocket door)
        {
            var inward = door.Inward;
            inward.y = 0f;
            if (inward.sqrMagnitude < 0.01f)
            {
                inward = room.Bounds.center - door.Position;
                inward.y = 0f;
            }

            return inward.sqrMagnitude < 0.01f ? Vector3.zero : inward.normalized;
        }

        private static Vector3 ApproxShoulderCamera(GameBootstrap boot, Vector3 stand, float yawDegrees)
        {
            var config = boot.Tuning.Views.OverShoulder;
            var pivot = stand + Vector3.up * config.PivotHeight;
            var heading = Quaternion.Euler(0f, yawDegrees, 0f);
            var shoulder = config.ShoulderOffset;
            shoulder.x = Mathf.Lerp(-shoulder.x, shoulder.x, config.CameraSide);
            var rotation = Quaternion.Euler(config.DefaultPitch, yawDegrees, 0f);
            return pivot + heading * shoulder + rotation * new Vector3(0f, config.VerticalArmLength, 0f)
                - rotation * Vector3.forward * config.CameraDistance;
        }

        private static IEnumerable<Vector3> DoorMarkerPoints(RoomDoorSocket door, Vector3 inward)
        {
            var side = Vector3.Cross(inward, Vector3.up).normalized;
            var lateral = DunhuangPlaytest.DoorPostLateral;
            var beam = DunhuangPlaytest.DoorBeamHeight;
            yield return door.Position + side * lateral + Vector3.up * lateral;
            yield return door.Position - side * lateral + Vector3.up * lateral;
            yield return door.Position + Vector3.up * beam;
            yield return door.Position + side * lateral + Vector3.up * beam;
            yield return door.Position - side * lateral + Vector3.up * beam;
        }

        private static bool HorizontallyInside(Bounds bounds, Vector3 point)
        {
            var flat = new Vector3(point.x, bounds.center.y, point.z);
            return bounds.Contains(flat);
        }

        private static bool BlockedByRoom(Room room, Vector3 from, Vector3 to)
        {
            var delta = to - from;
            // 门标记贴在围墙内侧面上,视线终点离墙留 0.3m,避免把目标本身的墙面当成遮挡。
            var distance = delta.magnitude - 0.3f;
            if (distance < 0.01f) return false;
            var hits = Physics.RaycastAll(from, delta.normalized, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit.collider != null && BelongsToRoom(room, hit.collider)) return true;
            }

            return false;
        }

        private static bool OverlapsRoom(Room room, Vector3 center, float radius)
        {
            var hits = Physics.OverlapSphere(center, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit != null && BelongsToRoom(room, hit)) return true;
            }

            return false;
        }

        private static bool BelongsToRoom(Room room, Collider collider)
        {
            var root = room.Root;
            return root != null && (collider.transform == root || collider.transform.IsChildOf(root));
        }

        private static bool HasVisibleWarning(Camera camera, Room room, EnemyActor actor)
        {
            if (actor == null || actor.IsDead || actor.CurrentWarning == null || actor.CurrentWarning.IsFinished) return false;
            var center = actor.Center;
            var view = camera.WorldToViewportPoint(center);
            if (view.z <= 0.5f || view.x < 0.08f || view.x > 0.92f || view.y < 0.05f || view.y > 0.9f) return false;
            if (BlockedByRoom(room, camera.transform.position, center)) return false;
            var mark = actor.CurrentWarning.Mark;
            if (mark != null)
            {
                var markView = camera.WorldToViewportPoint(mark.transform.position);
                if (markView.z <= 0.5f || markView.x < -0.05f || markView.x > 1.05f || markView.y < -0.05f || markView.y > 1.05f) return false;
            }

            return true;
        }
    }
}
