using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】敦煌世界的截图场景点:搭出房间、套上敦煌 scenery、放出几只飘带灵,
    /// 从南侧上方取景拍全图。id 是 dunhuang.&lt;短名&gt;,与房间模板一一对应。
    /// </summary>
    public sealed class DunhuangScreenshotPoint : IScreenshotPoint
    {
        private const float PitchDegrees = 35f;
        private const float FieldOfView = 42f;
        private const float ViewportMargin = 0.04f;

        private readonly string _templateId;
        private readonly string _shotId;

        public DunhuangScreenshotPoint(string templateId, string shotId)
        {
            _templateId = templateId;
            _shotId = shotId;
        }

        public string Id => _shotId;
        public string Description => $"敦煌壁画房间 {_templateId}:矿物颜料场景与飘带灵的全景。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            ScreenshotPoints.Register(new DunhuangScreenshotPoint("dunhuang.ots.combat.niche-court", "dunhuang.niche-court"));
            ScreenshotPoints.Register(new DunhuangScreenshotPoint("dunhuang.ots.combat.ribbon-corridor", "dunhuang.ribbon-corridor"));
            ScreenshotPoints.Register(new DunhuangScreenshotPoint("dunhuang.ots.combat.cloud-terrace", "dunhuang.cloud-terrace"));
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

            new DunhuangScenery(room, boot.Rendering.PaperNoise);
            boot.Enemies.BindRoom(room);
            var agentTypeId = boot.Tuning.Rooms.Navigation.AgentTypeId;
            var sent = 0;
            foreach (var spawn in room.EnemySpawns)
            {
                if (sent >= 5) break;
                boot.Enemies.Spawn(DunhuangContent.RibbonEnemyId, spawn.Position, agentTypeId);
                sent++;
            }

            // 从南墙外取景:把南面围墙藏起来,免得挡住画面。
            var southWall = room.Root.Find($"{RoomBuilder.PerimeterName}/{RoomBuilder.PerimeterWallNames[0]}");
            if (southWall != null) southWall.GetComponent<Renderer>().enabled = false;

            var camera = context.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.68f, 0.8f);
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;
            Frame(camera, room.Bounds, room.FloorHeight);

            var until = Time.time + 0.4f;
            while (Time.time < until)
            {
                yield return null;
            }
        }

        /// <summary>把镜头沿固定俯角往后拉,直到整个房间都在画面里(与房间模板截图点同一套算法)。</summary>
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
                if (fits) break;
            }

            camera.transform.SetPositionAndRotation(target - forward * distance, rotation);
        }
    }
}
