using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Shards.Core.Data;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间模板的数据校验(不需要场景):取值范围、位置是否在场地内、是否埋在几何体里、门位是否在边界上,
    /// 以及模板对其视角档位的承诺——2D 档位在单一水平面内可玩、三维档位有掩体与够得着的高低差
    /// (room-system 规格"房间模板")。需要导航网格才能回答的问题(互相可达)由 <see cref="RoomValidator"/> 在搭好的房间上检查。
    /// </summary>
    public static class RoomLayoutValidator
    {
        private static readonly Regex IdPattern = new Regex("^[a-z0-9]+([._-][a-z0-9]+)*$", RegexOptions.CultureInvariant);

        /// <summary>坡道高端与平台、平台与平台之间算作"挨着"的最大缝隙。</summary>
        private const float AdjacencyGap = 0.15f;

        /// <summary>检查坡道低端落在哪个表面时,向坡道外探出的距离。</summary>
        private const float RampFootProbe = 0.3f;

        public static void Validate(RoomLayout layout, RoomBuildConfig config, List<ContentIssue> issues)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            new Run(layout, config, issues ?? throw new ArgumentNullException(nameof(issues))).Execute();
        }

        private sealed class Run
        {
            private readonly RoomLayout _layout;
            private readonly RoomBuildConfig _config;
            private readonly RoomRuleConfig _rules;
            private readonly List<ContentIssue> _issues;
            private readonly float _halfX;
            private readonly float _halfZ;
            private readonly float _tolerance;
            private readonly float _scale;
            private readonly float _minArenaSide;
            private readonly float _maxArenaSide;
            private readonly float _minBossArenaSide;

            public Run(RoomLayout layout, RoomBuildConfig config, List<ContentIssue> issues)
            {
                _layout = layout;
                _config = config;
                _rules = config.Rules;
                _issues = issues;
                _halfX = layout.Arena.Size.x * 0.5f;
                _halfZ = layout.Arena.Size.y * 0.5f;
                _tolerance = _rules.PositionTolerance;
                _scale = layout.ScaleFactor > 0f ? layout.ScaleFactor : 1f;
                _minArenaSide = _rules.MinArenaSide * _scale;
                _maxArenaSide = _rules.MaxArenaSide * _scale;
                _minBossArenaSide = _rules.MinBossArenaSide * _scale;
            }

            public void Execute()
            {
                CheckIdentity();
                if (!CheckArena())
                {
                    // 场地尺寸不对时,后面所有"在不在场地内"的判断都没有意义。
                    return;
                }

                CheckBoxes("walls", _layout.Walls);
                CheckBoxes("cover", _layout.Cover);
                CheckBoxes("platforms", _layout.Platforms);
                CheckRamps();
                CheckPlayerSpawn();
                CheckEnemySpawns();
                CheckDoors();
                CheckProps();
                CheckStandingPoint("rewardSpot", _layout.RewardSpot, _rules.ClearanceRadius);
                CheckViewModePromise();
            }

            private void Error(string field, string message)
            {
                _issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, _layout.SourceName, _layout.Id, field, message));
            }

            private void CheckIdentity()
            {
                if (string.IsNullOrEmpty(_layout.Id) || !IdPattern.IsMatch(_layout.Id))
                {
                    Error("id", "id 只能由小写字母、数字组成,段与段之间用点、下划线或连字符分隔。");
                }

                if (string.IsNullOrWhiteSpace(_layout.World))
                {
                    Error("world", "要写明所属的碎片世界。");
                }

                if (!ViewModeCatalog.Get(_layout.ViewMode).IsImplemented)
                {
                    Error("viewMode", $"视角档位 {RoomLayoutReader.EnumName(_layout.ViewMode)} 还没有实现,不能作为房间模板的档位。");
                }
            }

            private bool CheckArena()
            {
                var ok = true;
                var size = _layout.Arena.Size;
                var minSide = _layout.Function == RoomFunction.Boss ? _minBossArenaSide : _minArenaSide;
                if (size.x < minSide || size.y < minSide || size.x > _maxArenaSide || size.y > _maxArenaSide)
                {
                    Error("arena.size", $"场地每条边要在 {minSide} 到 {_maxArenaSide} 米之间(这是 {RoomLayoutReader.EnumName(_layout.Function)} 模板),现在是 {size.x} × {size.y}。");
                    ok = false;
                }

                if (_layout.Arena.WallHeight < _rules.MinWallHeight)
                {
                    Error("arena.wallHeight", $"围墙至少要高 {_rules.MinWallHeight} 米,现在是 {_layout.Arena.WallHeight}。");
                    ok = false;
                }

                return ok;
            }

            private void CheckBoxes(string list, List<RoomBox> boxes)
            {
                for (var i = 0; i < boxes.Count; i++)
                {
                    var box = boxes[i];
                    var path = $"{list}[{i}]";
                    if (box.Size.x <= 0f || box.Size.y <= 0f)
                    {
                        Error(path + ".size", "两个方向的尺寸都要大于 0。");
                        continue;
                    }

                    if (box.Height <= 0f)
                    {
                        Error(path + ".height", "高度要大于 0。");
                    }

                    if (box.Base < 0f)
                    {
                        Error(path + ".base", "底面不能低于地面。");
                    }

                    if (box.Top > _layout.Arena.WallHeight + _tolerance)
                    {
                        Error(path + ".height", $"顶面({box.Top} 米)高出了围墙({_layout.Arena.WallHeight} 米)。");
                    }

                    if (!FootprintInsideArena(box.Center, box.Size, box.Yaw))
                    {
                        Error(path + ".center", "盒体的底面有一部分在场地之外。");
                    }
                }
            }

            private void CheckRamps()
            {
                for (var i = 0; i < _layout.Ramps.Count; i++)
                {
                    var ramp = _layout.Ramps[i];
                    var path = $"ramps[{i}]";
                    if (ramp.Size.x <= 0f || ramp.Size.y <= 0f)
                    {
                        Error(path + ".size", "宽度和水平长度都要大于 0。");
                        continue;
                    }

                    if (ramp.Rise <= 0f)
                    {
                        Error(path + ".rise", "升高的高度要大于 0。");
                        continue;
                    }

                    if (ramp.Base < 0f)
                    {
                        Error(path + ".base", "低端不能低于地面。");
                    }

                    if (ramp.Size.x < _rules.MinRampWidth)
                    {
                        Error(path + ".size", $"坡道至少要宽 {_rules.MinRampWidth} 米,现在是 {ramp.Size.x}。");
                    }

                    if (ramp.SlopeDegrees > _rules.MaxRampSlopeDegrees)
                    {
                        Error(path + ".rise", $"坡面倾角 {ramp.SlopeDegrees:0.#}° 超过了上限 {_rules.MaxRampSlopeDegrees}°;把坡道加长或把高度降低。");
                    }

                    if (!FootprintInsideArena(ramp.Center, ramp.Size, ramp.Yaw))
                    {
                        Error(path + ".center", "坡道的底面有一部分在场地之外。");
                    }

                    // 低端要落在一个表面上:地面,或者一块平台的顶面。
                    var foot = RampEnd(ramp, -1f, RampFootProbe);
                    var support = SupportWithout(ramp, foot);
                    if (Mathf.Abs(support - ramp.Base) > _tolerance)
                    {
                        Error(path + ".base", $"坡道低端的高度是 {ramp.Base},但它脚下的表面在 {support};低端会悬空或埋进几何体里。");
                    }
                }
            }

            private void CheckPlayerSpawn()
            {
                CheckStandingPoint("playerSpawn.position", _layout.PlayerSpawn.Position, _rules.ClearanceRadius);
            }

            private void CheckEnemySpawns()
            {
                var spawns = _layout.EnemySpawns;
                switch (_layout.Function)
                {
                    case RoomFunction.Start:
                    case RoomFunction.Rest:
                    case RoomFunction.Shop:
                    case RoomFunction.Event:
                        if (spawns.Count > 0)
                        {
                            Error("enemySpawns", $"{RoomLayoutReader.EnumName(_layout.Function)} 房间里没有敌人,不能有敌人出现点。");
                        }

                        break;
                    case RoomFunction.Combat:
                        if (spawns.Count < _rules.MinEnemySpawnsCombat)
                        {
                            Error("enemySpawns", $"战斗模板至少要有 {_rules.MinEnemySpawnsCombat} 个敌人出现点,现在是 {spawns.Count} 个。");
                        }

                        break;
                    case RoomFunction.Boss:
                        if (spawns.Count < _rules.MinEnemySpawnsBoss)
                        {
                            Error("enemySpawns", $"Boss 模板至少要有 {_rules.MinEnemySpawnsBoss} 个敌人出现点(含 Boss 的出现点),现在是 {spawns.Count} 个。");
                        }

                        break;
                }

                var bossPoints = 0;
                var playerSpawn = Flat(_layout.PlayerSpawn.Position);
                for (var i = 0; i < spawns.Count; i++)
                {
                    var spawn = spawns[i];
                    var path = $"enemySpawns[{i}]";
                    var isBoss = spawn.Tags.Contains(RoomSpawnTags.Boss);
                    var isGround = spawn.Tags.Contains(RoomSpawnTags.Ground);
                    var isElevated = spawn.Tags.Contains(RoomSpawnTags.Elevated);
                    bossPoints += isBoss ? 1 : 0;

                    for (var t = 0; t < spawn.Tags.Count; t++)
                    {
                        if (!Contains(RoomSpawnTags.All, spawn.Tags[t]))
                        {
                            Error($"{path}.tags[{t}]", $"\"{spawn.Tags[t]}\" 不是已知的标签。已知的标签:{string.Join("、", RoomSpawnTags.All)}。");
                        }
                    }

                    if (isGround == isElevated)
                    {
                        Error(path + ".tags", $"每个出现点要带 \"{RoomSpawnTags.Ground}\" 和 \"{RoomSpawnTags.Elevated}\" 其中恰好一个。");
                    }
                    else if (isGround && spawn.Position.y > _tolerance)
                    {
                        Error(path + ".tags", $"标着 \"{RoomSpawnTags.Ground}\",但位置的高度是 {spawn.Position.y}。");
                    }
                    else if (isElevated && spawn.Position.y <= _tolerance)
                    {
                        Error(path + ".tags", $"标着 \"{RoomSpawnTags.Elevated}\",但位置在地面上。");
                    }

                    CheckStandingPoint(path + ".position", spawn.Position, isBoss ? _rules.BossClearanceRadius : _rules.ClearanceRadius);

                    var distance = Vector2.Distance(Flat(spawn.Position), playerSpawn);
                    if (distance < _rules.EnemySpawnMinDistanceFromPlayer)
                    {
                        Error(path + ".position", $"离玩家出生点只有 {distance:0.##} 米,至少要 {_rules.EnemySpawnMinDistanceFromPlayer} 米:敌人不能出现在玩家身上。");
                    }
                }

                if (_layout.Function == RoomFunction.Boss && bossPoints != 1)
                {
                    Error("enemySpawns", $"Boss 模板要有恰好一个带 \"{RoomSpawnTags.Boss}\" 标签的出现点,现在是 {bossPoints} 个。");
                }
                else if (_layout.Function != RoomFunction.Boss && bossPoints > 0)
                {
                    Error("enemySpawns", $"只有 Boss 模板可以有带 \"{RoomSpawnTags.Boss}\" 标签的出现点。");
                }
            }

            private void CheckDoors()
            {
                var doors = _layout.Doors;
                var entries = 0;
                var exits = 0;
                foreach (var door in doors)
                {
                    if (door.Role == RoomDoorRole.Entry)
                    {
                        entries++;
                    }
                    else
                    {
                        exits++;
                    }
                }

                if (entries != 1)
                {
                    Error("doors", $"要有恰好一个入口(role = entry),现在是 {entries} 个。");
                }

                var minExits = _layout.Function == RoomFunction.Combat ? _rules.MinExitsCombat : _rules.MinExitsOther;
                if (exits < minExits || exits > _rules.MaxExits)
                {
                    Error("doors", $"{RoomLayoutReader.EnumName(_layout.Function)} 模板的出口(role = exit)要有 {minExits} 到 {_rules.MaxExits} 个,现在是 {exits} 个。");
                }

                for (var i = 0; i < doors.Count; i++)
                {
                    var path = $"doors[{i}].position";
                    var position = doors[i].Position;
                    if (!RoomDoorGeometry.TryInward(position, _layout.Arena.Size, _tolerance, out var inward))
                    {
                        Error(path, $"门位不在场地的边界上。边界是 x = ±{_halfX} 或 z = ±{_halfZ}(且不能在拐角上)。");
                        continue;
                    }

                    // 沿着所在的那条边,离两端的拐角要有一段距离。
                    var along = Mathf.Abs(inward.x) > 0.5f ? position.y : position.x;
                    var halfSide = Mathf.Abs(inward.x) > 0.5f ? _halfZ : _halfX;
                    if (Mathf.Abs(along) > halfSide - _rules.DoorCornerMargin)
                    {
                        Error(path, $"门位离场地拐角不到 {_rules.DoorCornerMargin} 米。");
                    }

                    for (var j = 0; j < i; j++)
                    {
                        var distance = Vector2.Distance(position, doors[j].Position);
                        if (distance < _rules.DoorMinSpacing)
                        {
                            Error(path, $"与 doors[{j}] 只隔 {distance:0.##} 米,门位之间至少要隔 {_rules.DoorMinSpacing} 米。");
                        }
                    }

                    // 门前的站立点:玩家进房后出现在这里,走向出口时也到这里,它必须是一块空地面。
                    var stand = position + inward * _config.DoorStandOff;
                    var support = RoomGeometry.SupportHeight(_layout, stand, _tolerance);
                    if (support > _tolerance)
                    {
                        Error(path, $"门前 {_config.DoorStandOff} 米处被平台或坡道占着(那里的表面高 {support} 米);门前要是平地。");
                    }
                    else
                    {
                        CheckClearOfGeometry(path, new Vector3(stand.x, 0f, stand.y), _rules.ClearanceRadius, "门前的站立点");
                    }
                }
            }

            private void CheckProps()
            {
                var flags = _layout.Props.WindFlags;
                var patches = _layout.Props.GrassPatches;
                if (_layout.World != null && _rules.PropRequirements.TryGetValue(_layout.World, out var requirement))
                {
                    if (flags.Count < requirement.MinWindFlags)
                    {
                        Error("props.windFlags", $"{_layout.World} 的房间至少要有 {requirement.MinWindFlags} 面旗帜,现在是 {flags.Count} 面。");
                    }

                    if (patches.Count < requirement.MinGrassPatches)
                    {
                        Error("props.grassPatches", $"{_layout.World} 的房间至少要有 {requirement.MinGrassPatches} 片草丛,现在是 {patches.Count} 片。");
                    }
                }

                for (var i = 0; i < flags.Count; i++)
                {
                    // 旗杆很细:只要求它立在一个表面上,并且不在墙和掩体里面。
                    CheckStandingPoint($"props.windFlags[{i}]", flags[i], 0f, rampsAllowed: true);
                }

                for (var i = 0; i < patches.Count; i++)
                {
                    var path = $"props.grassPatches[{i}]";
                    if (patches[i].Radius <= 0f)
                    {
                        Error(path + ".radius", "半径要大于 0。");
                    }

                    CheckStandingPoint(path + ".position", patches[i].Position, 0f, rampsAllowed: true);
                }
            }

            /// <summary>模板对其视角档位的承诺(room-system 规格"房间模板")。</summary>
            private void CheckViewModePromise()
            {
                var profile = ViewModeCatalog.Get(_layout.ViewMode);
                if (profile.Space == MovementSpaceKind.HorizontalPlane)
                {
                    CheckPlanarPromise();
                }
                else if (profile.Space == MovementSpaceKind.Full3D)
                {
                    CheckFull3DPromise();
                }
            }

            /// <summary>单一水平面的档位(2D 俯视):没有高度差,不需要跳跃,一切都在地面这一个高度上。</summary>
            private void CheckPlanarPromise()
            {
                if (_layout.Platforms.Count > 0)
                {
                    Error("platforms", "这个档位的活动空间是单一水平面,不能有平台(上不去,也不能跳)。");
                }

                if (_layout.Ramps.Count > 0)
                {
                    Error("ramps", "这个档位的活动空间是单一水平面,不能有坡道。");
                }

                CheckGrounded("walls", _layout.Walls);
                CheckGrounded("cover", _layout.Cover);

                CheckOnPlane("playerSpawn.position", _layout.PlayerSpawn.Position);
                for (var i = 0; i < _layout.EnemySpawns.Count; i++)
                {
                    CheckOnPlane($"enemySpawns[{i}].position", _layout.EnemySpawns[i].Position);
                }

                for (var i = 0; i < _layout.Props.WindFlags.Count; i++)
                {
                    CheckOnPlane($"props.windFlags[{i}]", _layout.Props.WindFlags[i]);
                }

                for (var i = 0; i < _layout.Props.GrassPatches.Count; i++)
                {
                    CheckOnPlane($"props.grassPatches[{i}].position", _layout.Props.GrassPatches[i].Position);
                }

                CheckOnPlane("rewardSpot", _layout.RewardSpot);
            }

            private void CheckGrounded(string list, List<RoomBox> boxes)
            {
                for (var i = 0; i < boxes.Count; i++)
                {
                    if (boxes[i].Base > _tolerance)
                    {
                        Error($"{list}[{i}].base", "这个档位的活动空间是单一水平面:盒体要立在地面上,不能悬在半空(从正上方看不出它挡不挡路)。");
                    }

                    if (boxes[i].Height < _rules.MinPlanarObstacleHeight)
                    {
                        Error($"{list}[{i}].height", $"这个档位从正上方看不出高矮:障碍至少要高 {_rules.MinPlanarObstacleHeight} 米,保证挡得住子弹,现在是 {boxes[i].Height}。");
                    }
                }
            }

            private void CheckOnPlane(string field, Vector3 position)
            {
                if (Mathf.Abs(position.y) > _tolerance)
                {
                    Error(field, $"这个档位的活动空间是单一水平面:高度必须是 0,现在是 {position.y}。");
                }
            }

            /// <summary>完整三维的档位(越肩、第一人称):有掩体,并且有玩家够得着的高低差。</summary>
            private void CheckFull3DPromise()
            {
                var coverCount = 0;
                foreach (var cover in _layout.Cover)
                {
                    if (cover.Height >= _rules.MinCoverHeight)
                    {
                        coverCount++;
                    }
                }

                if (coverCount < _rules.MinCoverIn3D)
                {
                    Error("cover", $"三维档位的模板至少要有 {_rules.MinCoverIn3D} 个高度不低于 {_rules.MinCoverHeight} 米的掩体,现在是 {coverCount} 个。");
                }

                var reachable = ReachablePlatforms();
                var usable = 0;
                for (var i = 0; i < _layout.Platforms.Count; i++)
                {
                    if (!reachable[i])
                    {
                        Error($"platforms[{i}]", $"这块平台(顶面 {_layout.Platforms[i].Top} 米)既没有坡道通上去,也没有高度差不超过 {_rules.MaxJumpStep} 米、可以跳上去的相邻表面。");
                    }
                    else if (_layout.Platforms[i].Top >= _rules.MinPlatformHeight)
                    {
                        usable++;
                    }
                }

                if (usable < _rules.MinPlatformsIn3D)
                {
                    Error("platforms", $"三维档位的模板至少要有 {_rules.MinPlatformsIn3D} 块顶面不低于 {_rules.MinPlatformHeight} 米、能走上去或跳上去的平台,现在是 {usable} 块。");
                }
            }

            /// <summary>
            /// 哪些平台是玩家到得了的:从地面出发,经坡道走上去,或者从相邻的、高度差在跳跃范围内的表面跳上去。
            /// </summary>
            private bool[] ReachablePlatforms()
            {
                var platforms = _layout.Platforms;
                var reachable = new bool[platforms.Count];
                bool changed;
                do
                {
                    changed = false;
                    for (var i = 0; i < platforms.Count; i++)
                    {
                        if (reachable[i])
                        {
                            continue;
                        }

                        if (IsReachableNow(i, reachable))
                        {
                            reachable[i] = true;
                            changed = true;
                        }
                    }
                }
                while (changed);

                return reachable;
            }

            private bool IsReachableNow(int index, bool[] reachable)
            {
                var platform = _layout.Platforms[index];

                // 从地面直接跳上去。
                if (platform.Base <= _tolerance && platform.Top <= _rules.MaxJumpStep + _tolerance)
                {
                    return true;
                }

                // 有坡道的高端搭在它上面,并且坡道的低端在地面或一块到得了的平台上。
                foreach (var ramp in _layout.Ramps)
                {
                    if (Mathf.Abs(ramp.Top - platform.Top) > _tolerance)
                    {
                        continue;
                    }

                    var head = RampEnd(ramp, 1f, 0f);
                    if (RoomGeometry.DistanceToFootprint(platform.Center, platform.Size, platform.Yaw, head) > AdjacencyGap)
                    {
                        continue;
                    }

                    if (ramp.Base <= _tolerance || StandsOnReachablePlatform(RampEnd(ramp, -1f, RampFootProbe), ramp.Base, reachable))
                    {
                        return true;
                    }
                }

                // 从一块相邻的、到得了的平台跳过来。
                for (var other = 0; other < _layout.Platforms.Count; other++)
                {
                    if (other == index || !reachable[other])
                    {
                        continue;
                    }

                    var neighbour = _layout.Platforms[other];
                    if (platform.Top - neighbour.Top <= _rules.MaxJumpStep + _tolerance && AreAdjacent(platform, neighbour))
                    {
                        return true;
                    }
                }

                return false;
            }

            private bool StandsOnReachablePlatform(Vector2 point, float height, bool[] reachable)
            {
                for (var i = 0; i < _layout.Platforms.Count; i++)
                {
                    var platform = _layout.Platforms[i];
                    if (reachable[i]
                        && Mathf.Abs(platform.Top - height) <= _tolerance
                        && RoomGeometry.FootprintContains(platform.Center, platform.Size, platform.Yaw, point, _tolerance))
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>两块平台的底面是否挨着:沿一块的边缘取点,看它们离另一块有多远。</summary>
            private static bool AreAdjacent(RoomBox a, RoomBox b)
            {
                const int steps = 8;
                for (var i = 0; i < steps; i++)
                {
                    var t = (i + 0.5f) / steps - 0.5f;
                    if (EdgePointNear(a, b, new Vector2(t * a.Size.x, a.Size.y * 0.5f))
                        || EdgePointNear(a, b, new Vector2(t * a.Size.x, -a.Size.y * 0.5f))
                        || EdgePointNear(a, b, new Vector2(a.Size.x * 0.5f, t * a.Size.y))
                        || EdgePointNear(a, b, new Vector2(-a.Size.x * 0.5f, t * a.Size.y)))
                    {
                        return true;
                    }
                }

                return false;
            }

            private static bool EdgePointNear(RoomBox from, RoomBox to, Vector2 local)
            {
                return RoomGeometry.DistanceToFootprint(to.Center, to.Size, to.Yaw, ToWorld(from.Center, from.Yaw, local)) <= AdjacencyGap;
            }

            /// <summary>
            /// 一个要站东西的位置:在场地内、落在一个表面上(地面或平台顶面)、周围没有几何体。
            /// </summary>
            private void CheckStandingPoint(string field, Vector3 position, float clearance, bool rampsAllowed = false)
            {
                var flat = Flat(position);
                if (Mathf.Abs(flat.x) > _halfX - clearance + _tolerance || Mathf.Abs(flat.y) > _halfZ - clearance + _tolerance)
                {
                    Error(field, clearance > 0f
                        ? $"位置在场地之外,或离围墙不到 {clearance} 米。"
                        : "位置在场地之外。");
                    return;
                }

                if (!rampsAllowed)
                {
                    for (var i = 0; i < _layout.Ramps.Count; i++)
                    {
                        var ramp = _layout.Ramps[i];
                        if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, flat) < clearance)
                        {
                            Error(field, $"位置在坡道 ramps[{i}] 上或紧挨着它;坡道上不放出生点、出现点和奖励。");
                            return;
                        }
                    }
                }

                var support = RoomGeometry.SupportHeight(_layout, flat, 0f);
                if (Mathf.Abs(position.y - support) > _tolerance)
                {
                    Error(field, $"高度是 {position.y},但这个位置能站立的表面在 {support}(地面是 0,平台是它的顶面);位置会悬空或埋进几何体里。");
                    return;
                }

                CheckClearOfGeometry(field, position, clearance, "位置");
            }

            /// <summary>以 <paramref name="position"/> 为脚底、半径 <paramref name="clearance"/> 的一根柱子不能碰到任何盒体。</summary>
            private void CheckClearOfGeometry(string field, Vector3 position, float clearance, string what)
            {
                var flat = Flat(position);
                var bottom = position.y + _tolerance;
                var top = position.y + _rules.ClearanceHeight;

                bool Blocks(RoomBox box) =>
                    bottom < box.Top && top > box.Base
                    && RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, flat) <= clearance;

                for (var i = 0; i < _layout.Walls.Count; i++)
                {
                    if (Blocks(_layout.Walls[i]))
                    {
                        Error(field, $"{what}在墙 walls[{i}] 里面,或离它不到 {clearance} 米。");
                        return;
                    }
                }

                for (var i = 0; i < _layout.Cover.Count; i++)
                {
                    if (Blocks(_layout.Cover[i]))
                    {
                        Error(field, $"{what}在掩体 cover[{i}] 里面,或离它不到 {clearance} 米。");
                        return;
                    }
                }

                for (var i = 0; i < _layout.Platforms.Count; i++)
                {
                    // 站在平台顶面上不算碰到它。
                    if (Blocks(_layout.Platforms[i]))
                    {
                        Error(field, $"{what}埋在平台 platforms[{i}] 的侧面里,或离它的侧面不到 {clearance} 米。");
                        return;
                    }
                }
            }

            private bool FootprintInsideArena(Vector2 center, Vector2 size, float yaw)
            {
                for (var sx = -1; sx <= 1; sx += 2)
                {
                    for (var sz = -1; sz <= 1; sz += 2)
                    {
                        var corner = ToWorld(center, yaw, new Vector2(sx * size.x * 0.5f, sz * size.y * 0.5f));
                        if (Mathf.Abs(corner.x) > _halfX + _tolerance || Mathf.Abs(corner.y) > _halfZ + _tolerance)
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            /// <summary>坡道沿升高方向的一端(<paramref name="end"/> 为 1 是高端,-1 是低端),再向外探出一段。</summary>
            private static Vector2 RampEnd(RoomRamp ramp, float end, float beyond)
            {
                return ToWorld(ramp.Center, ramp.Yaw, new Vector2(0f, end * (ramp.Size.y * 0.5f + beyond)));
            }

            /// <summary>某个位置上能站立的最高表面,不算 <paramref name="except"/> 这条坡道自己。</summary>
            private float SupportWithout(RoomRamp except, Vector2 point)
            {
                var best = 0f;
                foreach (var platform in _layout.Platforms)
                {
                    if (RoomGeometry.FootprintContains(platform.Center, platform.Size, platform.Yaw, point))
                    {
                        best = Mathf.Max(best, platform.Top);
                    }
                }

                foreach (var ramp in _layout.Ramps)
                {
                    if (!ReferenceEquals(ramp, except) && RoomGeometry.TryRampHeight(ramp, point, 0f, out var height))
                    {
                        best = Mathf.Max(best, height);
                    }
                }

                return best;
            }

            private static Vector2 ToWorld(Vector2 center, float yawDegrees, Vector2 local)
            {
                var radians = yawDegrees * Mathf.Deg2Rad;
                var cos = Mathf.Cos(radians);
                var sin = Mathf.Sin(radians);
                return center + new Vector2(local.x * cos + local.y * sin, -local.x * sin + local.y * cos);
            }

            private static Vector2 Flat(Vector3 position) => new Vector2(position.x, position.z);

            private static bool Contains(IReadOnlyList<string> values, string value)
            {
                for (var i = 0; i < values.Count; i++)
                {
                    if (string.Equals(values[i], value, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>门位与场地边界的几何关系。</summary>
    public static class RoomDoorGeometry
    {
        /// <summary>
        /// 门位是否在场地的边界上;在的话给出指向场地内部的方向(<c>[x, z]</c>)。拐角不算在边界上。
        /// </summary>
        public static bool TryInward(Vector2 position, Vector2 arenaSize, float tolerance, out Vector2 inward)
        {
            var halfX = arenaSize.x * 0.5f;
            var halfZ = arenaSize.y * 0.5f;
            var onX = Mathf.Abs(Mathf.Abs(position.x) - halfX) <= tolerance && Mathf.Abs(position.y) < halfZ - tolerance;
            var onZ = Mathf.Abs(Mathf.Abs(position.y) - halfZ) <= tolerance && Mathf.Abs(position.x) < halfX - tolerance;
            if (onX == onZ)
            {
                inward = default;
                return false;
            }

            inward = onX
                ? new Vector2(-Mathf.Sign(position.x), 0f)
                : new Vector2(0f, -Mathf.Sign(position.y));
            return true;
        }
    }
}
