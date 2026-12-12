using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 在搭好的房间上做的校验(design.md D12、"运行时烘焙导航网格可能出现不可达区域"这条风险的对策):
    /// 玩家出生点与每个敌人出现点都在导航网格上并且互相可达,门位在边界上并且走得到,奖励点走得到,
    /// 没有东西出现在几何体里面,2D 档位的房间一切都在同一个高度上。
    /// 它只看 <see cref="Room"/>,所以以后用预制体做的房间也用同一套校验。
    /// </summary>
    public static class RoomValidator
    {
        /// <summary>检查"有没有埋在几何体里"时,把探测体从脚底抬高一点,免得与脚下的表面相碰。</summary>
        private const float ProbeSkin = 0.05f;

        public static List<ContentIssue> Validate(Room room, RoomBuildConfig config)
        {
            if (room == null)
            {
                throw new ArgumentNullException(nameof(room));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var run = new Run(room, config);
            run.Execute();
            return run.Issues;
        }

        private sealed class Run
        {
            private readonly Room _room;
            private readonly RoomBuildConfig _config;
            private readonly float _agentRadius;
            private readonly float _agentHeight;
            private readonly Collider[] _overlaps = new Collider[32];

            public Run(Room room, RoomBuildConfig config)
            {
                _room = room;
                _config = config;
                var agent = NavMesh.GetSettingsByID(config.Navigation.AgentTypeId);
                _agentRadius = agent.agentRadius;
                _agentHeight = agent.agentHeight;
            }

            public List<ContentIssue> Issues { get; } = new List<ContentIssue>();

            public void Execute()
            {
                var planar = ViewModeCatalog.Get(_room.ViewMode).Space == MovementSpaceKind.HorizontalPlane;

                var playerOk = CheckStandingPoint("playerSpawn", "玩家出生点", _room.PlayerSpawn, planar);

                for (var i = 0; i < _room.EnemySpawns.Count; i++)
                {
                    var field = $"enemySpawns[{i}]";
                    var what = $"敌人出现点 {i}";
                    var position = _room.EnemySpawns[i].Position;
                    if (CheckStandingPoint(field, what, position, planar) && playerOk)
                    {
                        CheckMutuallyReachable(field, what, position);
                    }
                }

                var tolerance = _config.Rules.PositionTolerance;
                for (var i = 0; i < _room.Doors.Count; i++)
                {
                    var door = _room.Doors[i];
                    var field = $"doors[{RoomLayoutReader.EnumName(door.Role)} {door.Index}]";
                    var what = door.Role == RoomDoorRole.Entry ? "入口" : $"出口 {door.Index}";
                    if (!IsOnBoundary(door.Position, tolerance))
                    {
                        Error(field, $"{what}不在可活动范围的边界上。");
                    }

                    if (CheckStandingPoint(field, what + "前的站立点", door.StandPosition, planar) && playerOk)
                    {
                        CheckMutuallyReachable(field, what + "前的站立点", door.StandPosition);
                    }
                }

                if (CheckStandingPoint("rewardSpot", "奖励点", _room.RewardSpot, planar) && playerOk)
                {
                    CheckMutuallyReachable("rewardSpot", "奖励点", _room.RewardSpot);
                }

                for (var i = 0; i < _room.WindFlags.Count; i++)
                {
                    CheckProp($"props.windFlags[{i}]", $"旗帜 {i}", _room.WindFlags[i], planar);
                }

                for (var i = 0; i < _room.GrassPatches.Count; i++)
                {
                    CheckProp($"props.grassPatches[{i}]", $"草丛 {i}", _room.GrassPatches[i].Position, planar);
                }
            }

            private void Error(string field, string message)
            {
                Issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, RoomLayoutFiles.FileOf(_room.TemplateId), _room.TemplateId, field, message));
            }

            /// <summary>一个要站角色的位置:在范围内、在导航网格上、周围没有几何体;2D 档位下还要在活动平面上。</summary>
            private bool CheckStandingPoint(string field, string what, Vector3 position, bool planar)
            {
                if (!CheckInsideBounds(field, what, position) || !CheckOnPlane(field, what, position, planar))
                {
                    return false;
                }

                if (!_room.TryProjectToNavMesh(position, out _))
                {
                    Error(field, $"{what}不在导航网格上(离可行走的区域超过了容差)。它可能贴着墙、掩体或平台的边缘,或者落在一块太小的孤立区域里。");
                    return false;
                }

                // 一个导航代理大小的胶囊体放在这里,不能碰到房间的任何几何体。
                var bottom = position + Vector3.up * (_agentRadius + ProbeSkin);
                var top = position + Vector3.up * Mathf.Max(_agentHeight - _agentRadius, _agentRadius + ProbeSkin);
                var count = Physics.OverlapCapsuleNonAlloc(bottom, top, _agentRadius, _overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    if (_room.Owns(_overlaps[i]))
                    {
                        Error(field, $"{what}在几何体 \"{_overlaps[i].name}\" 里面,或离它太近:一个角色大小的胶囊体放不下。");
                        return false;
                    }
                }

                return true;
            }

            private void CheckMutuallyReachable(string field, string what, Vector3 position)
            {
                if (!_room.IsReachable(_room.PlayerSpawn, position))
                {
                    Error(field, $"从玩家出生点走不到{what}(导航网格上没有完整的路径)。");
                }
                else if (!_room.IsReachable(position, _room.PlayerSpawn))
                {
                    Error(field, $"从{what}走不到玩家出生点(导航网格上没有完整的路径)。");
                }
            }

            private void CheckProp(string field, string what, Vector3 position, bool planar)
            {
                if (!CheckInsideBounds(field, what, position) || !CheckOnPlane(field, what, position, planar))
                {
                    return;
                }

                var count = Physics.OverlapSphereNonAlloc(
                    position + Vector3.up * (ProbeSkin * 2f), ProbeSkin, _overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    if (_room.Owns(_overlaps[i]))
                    {
                        Error(field, $"{what}埋在几何体 \"{_overlaps[i].name}\" 里面。");
                        return;
                    }
                }
            }

            private bool CheckInsideBounds(string field, string what, Vector3 position)
            {
                var bounds = _room.Bounds;
                var tolerance = _config.Rules.PositionTolerance;
                if (position.x < bounds.min.x - tolerance || position.x > bounds.max.x + tolerance
                    || position.z < bounds.min.z - tolerance || position.z > bounds.max.z + tolerance
                    || position.y < bounds.min.y - tolerance || position.y > bounds.max.y + tolerance)
                {
                    Error(field, $"{what}在可活动范围之外。");
                    return false;
                }

                return true;
            }

            private bool CheckOnPlane(string field, string what, Vector3 position, bool planar)
            {
                if (planar && Mathf.Abs(position.y - _room.FloorHeight) > _config.Rules.PositionTolerance)
                {
                    Error(field, $"{what}的高度是 {position.y - _room.FloorHeight}(相对地面);这个档位的活动空间是单一水平面,一切都要在地面这个高度上。");
                    return false;
                }

                return true;
            }

            private bool IsOnBoundary(Vector3 position, float tolerance)
            {
                var bounds = _room.Bounds;
                var onX = Mathf.Abs(position.x - bounds.min.x) <= tolerance || Mathf.Abs(position.x - bounds.max.x) <= tolerance;
                var onZ = Mathf.Abs(position.z - bounds.min.z) <= tolerance || Mathf.Abs(position.z - bounds.max.z) <= tolerance;
                var insideX = position.x >= bounds.min.x - tolerance && position.x <= bounds.max.x + tolerance;
                var insideZ = position.z >= bounds.min.z - tolerance && position.z <= bounds.max.z + tolerance;
                return insideX && insideZ && (onX || onZ) && Mathf.Abs(position.y - _room.FloorHeight) <= tolerance;
            }
        }
    }
}
