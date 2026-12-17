using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 把读入的房间布局按 <see cref="RoomScaleConfig"/> 放大一次。调用点固定在
    /// <see cref="RoomLayoutReader"/> 读入之后、<see cref="RoomLayoutValidator"/> 校验与 <see cref="RoomBuilder"/> 搭建之前。
    /// </summary>
    public static class RoomLayoutScale
    {
        /// <summary>按配置对布局做水平缩放，返回实际应用的比例；比例为 1 时不改任何字段。</summary>
        public static float Apply(RoomLayout layout, RoomBuildConfig config)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var factor = config.Scale != null ? config.Scale.FactorFor(layout.Id) : 1f;
            if (!(factor > 0f) || Mathf.Approximately(factor, 1f))
            {
                layout.ScaleFactor = 1f;
                return 1f;
            }

            layout.Arena.Size *= factor;
            foreach (var box in layout.Walls)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var box in layout.Cover)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var box in layout.Platforms)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var ramp in layout.Ramps)
            {
                ScaleRamp(ramp, layout.Platforms, factor);
            }

            layout.PlayerSpawn.Position = ScaleXZ(layout.PlayerSpawn.Position, factor);
            foreach (var spawn in layout.EnemySpawns)
            {
                spawn.Position = ScaleXZ(spawn.Position, factor);
            }

            foreach (var door in layout.Doors)
            {
                door.Position *= factor;
            }

            for (var i = 0; i < layout.Props.WindFlags.Count; i++)
            {
                layout.Props.WindFlags[i] = ScaleXZ(layout.Props.WindFlags[i], factor);
            }

            foreach (var patch in layout.Props.GrassPatches)
            {
                patch.Position = ScaleXZ(patch.Position, factor);
                patch.Radius *= factor;
            }

            layout.RewardSpot = ScaleXZ(layout.RewardSpot, factor);
            for (var i = 0; i < layout.ProtectedPoints.Count; i++)
            {
                layout.ProtectedPoints[i] *= factor;
            }

            AddAreaCover(layout, factor);
            if (layout.Function == RoomFunction.Combat && layout.EnemySpawns.Count > 0)
            {
                AddMidfieldSpawns(layout, factor, config.Rules != null ? config.Rules.EnemySpawnMaxDistanceFromPlayer : 40f);
            }

            layout.ScaleFactor = factor;
            return factor;
        }

        /// <summary>
        /// 掩体按面积生成：放大后的场地沿用模板里那几块被拉大的掩体显得单薄，
        /// 这里按面积每约 550 平方米补一块角色尺度的低掩体（矮墙 / 方柱 / 箱体，俯视档位保证高过子弹）。
        /// 通用做法是先在中场（场地中心 58%~72% 范围）按面积撒若干簇中心并记到 <see cref="RoomLayout.MidfieldClusters"/>，
        /// 每簇再围 2–3 块掩体；位置避开既有几何、门与门前主路、出生与出现点、奖励点，确定性种子保证同模板每次结果一致。
        /// 各世界布景可以复用同一批簇中心摆放本世界的装饰簇。
        /// </summary>
        private static void AddAreaCover(RoomLayout layout, float factor)
        {
            // 掩体只对战斗房按面积补中场簇；起始、休整、商店、事件与首领房保持原模板掩体（只随房间缩放）。
            if (!(factor > 1.01f) || layout.Function != RoomFunction.Combat)
            {
                return;
            }

            var area = layout.Arena.Size.x * layout.Arena.Size.y;
            var target = RoomScaleDensity.FromArea(1f / 550f, layout.Arena.Size);
            if (target <= 0)
            {
                return;
            }

            var seed = 2166136261;
            foreach (var c in layout.Id ?? string.Empty)
            {
                seed = unchecked((seed ^ c) * 16777619);
            }

            var random = new System.Random(unchecked((int)seed));
            var halfX = layout.Arena.Size.x * 0.5f;
            var halfZ = layout.Arena.Size.y * 0.5f;
            var planar = layout.ViewMode == Views.ViewModeId.TopDown2D;
            var placed = new List<Vector2>();
            var clusters = new List<Vector2>();
            var targetClusters = Mathf.Max(1, Mathf.RoundToInt(target / 3.5f));
            var spacing = Mathf.Max(13f, Mathf.Min(halfX, halfZ) * 0.22f);
            for (var pass = 0; pass < 2 && clusters.Count < targetClusters; pass++)
            {
                // 只在中场接近中心的区域生成：不占贴墙通道与设计好的侧翼绕行路线。
                var zoneX = halfX * (pass == 0 ? 0.38f : 0.46f);
                var zoneZ = halfZ * (pass == 0 ? 0.38f : 0.46f);
                var needSpacing = pass == 0 ? spacing : spacing * 0.75f;
                for (var attempt = 0; attempt < targetClusters * 180 && clusters.Count < targetClusters; attempt++)
                {
                    var point = new Vector2(
                        (float)(random.NextDouble() * 2.0 - 1.0) * zoneX,
                        (float)(random.NextDouble() * 2.0 - 1.0) * zoneZ);
                    if (ClusterClashes(layout, point))
                    {
                        continue;
                    }

                    var near = false;
                    foreach (var other in clusters)
                    {
                        if (Vector2.Distance(point, other) < needSpacing)
                        {
                            near = true;
                            break;
                        }
                    }

                    if (!near)
                    {
                        clusters.Add(point);
                    }
                }
            }

            var built = 0;
            var offsets = new[]
            {
                Vector2.zero, new Vector2(4.6f, 0f), new Vector2(0f, 4.6f),
                new Vector2(-4.6f, 0f), new Vector2(0f, -4.6f),
                new Vector2(3.4f, 3.4f), new Vector2(-3.4f, 3.4f),
            };
            foreach (var cluster in clusters)
            {
                var rotation = (float)(random.NextDouble() * Mathf.PI * 2.0);
                var cos = Mathf.Cos(rotation);
                var sin = Mathf.Sin(rotation);
                var wanted = 3 + random.Next(0, 2);
                var start = random.Next(0, offsets.Length);
                var inCluster = 0;
                for (var i = 0; i < offsets.Length && inCluster < wanted; i++)
                {
                    var offset = offsets[(start + i) % offsets.Length];
                    var center = cluster + new Vector2(offset.x * cos - offset.y * sin, offset.x * sin + offset.y * cos);
                    var box = NewCoverBox(random, planar, center);
                    if (CoverClashes(layout, box, placed, 4.2f))
                    {
                        continue;
                    }

                    layout.Cover.Add(box);
                    placed.Add(center);
                    built++;
                    inCluster++;
                }

                if (inCluster > 0)
                {
                    layout.MidfieldClusters.Add(cluster);
                }
            }

            var attempts = 0;
            while (built < target && attempts < target * 40)
            {
                attempts++;
                var center = new Vector2(
                    (float)(random.NextDouble() * 2.0 - 1.0) * Mathf.Min(halfX - 5f, halfX * 0.52f),
                    (float)(random.NextDouble() * 2.0 - 1.0) * Mathf.Min(halfZ - 5f, halfZ * 0.52f));
                var box = NewCoverBox(random, planar, center);
                if (CoverClashes(layout, box, placed, 6f))
                {
                    continue;
                }

                layout.Cover.Add(box);
                placed.Add(center);
                built++;
            }
        }

        private static RoomBox NewCoverBox(System.Random random, bool planar, Vector2 center)
        {
            var variant = random.Next(0, 3);
            float width, depth, height;
            if (variant == 0)
            {
                width = 3.2f;
                depth = 1.1f;
                height = planar ? 2.2f : 1.2f;
            }
            else if (variant == 1)
            {
                width = 1.8f;
                depth = 1.8f;
                height = planar ? 2.4f : 2.2f;
            }
            else
            {
                width = 2.3f;
                depth = 1.6f;
                height = planar ? 2.1f : 1.4f;
            }

            var yaw = random.Next(0, 2) == 0 ? 0f : 90f;
            return new RoomBox { Center = center, Size = new Vector2(width, depth), Height = height, Yaw = yaw };
        }

        /// <summary>簇中心本身也要避开主路、门口、关键点与既有几何，且落在地面上。</summary>
        private static bool ClusterClashes(RoomLayout layout, Vector2 point)
        {
            if (RoomGeometry.SupportHeight(layout, point, 0f) > 0.02f) return true;
            foreach (var protectedPoint in layout.ProtectedPoints)
            {
                if (Vector2.Distance(point, protectedPoint) < 5f) return true;
            }

            var player = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
            if (Vector2.Distance(point, player) < 8f) return true;
            if (DistanceToSegment(point, player, Vector2.zero) < 8f) return true;
            if (Vector2.Distance(point, new Vector2(layout.RewardSpot.x, layout.RewardSpot.z)) < 6f) return true;
            foreach (var door in layout.Doors)
            {
                if (Vector2.Distance(point, door.Position) < 8f) return true;
                if (DistanceToSegment(point, door.Position, Vector2.zero) < 8f) return true;
            }

            foreach (var spawn in layout.EnemySpawns)
            {
                var spawnPoint = new Vector2(spawn.Position.x, spawn.Position.z);
                if (Vector2.Distance(point, spawnPoint) < 6f) return true;
                if (DistanceToSegment(point, player, spawnPoint) < 5.5f) return true;
            }

            foreach (var flag in layout.Props.WindFlags)
            {
                if (Vector2.Distance(point, new Vector2(flag.x, flag.z)) < 5f) return true;
            }

            foreach (var patch in layout.Props.GrassPatches)
            {
                if (Vector2.Distance(point, new Vector2(patch.Position.x, patch.Position.z)) < patch.Radius + 4f) return true;
            }

            const float clearance = 4.5f;
            foreach (var box in layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var ramp in layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance) return true;
            }

            return false;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var lengthSquared = ab.sqrMagnitude;
            if (lengthSquared < 1e-5f) return Vector2.Distance(point, a);
            var t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSquared);
            return Vector2.Distance(point, a + ab * t);
        }

        private static bool CoverClashes(RoomLayout layout, RoomBox box, List<Vector2> placed, float minSpacing)
        {
            var point = box.Center;
            if (RoomGeometry.SupportHeight(layout, point, 0f) > 0.02f) return true;
            foreach (var protectedPoint in layout.ProtectedPoints)
            {
                if (Vector2.Distance(point, protectedPoint) < 4f) return true;
            }
            foreach (var door in layout.Doors)
            {
                if (Vector2.Distance(point, door.Position) < 6f) return true;
            }

            if (Vector2.Distance(point, new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z)) < 6f) return true;
            if (Vector2.Distance(point, new Vector2(layout.RewardSpot.x, layout.RewardSpot.z)) < 5f) return true;
            foreach (var spawn in layout.EnemySpawns)
            {
                if (Vector2.Distance(point, new Vector2(spawn.Position.x, spawn.Position.z)) < 5f) return true;
            }

            foreach (var flag in layout.Props.WindFlags)
            {
                if (Vector2.Distance(point, new Vector2(flag.x, flag.z)) < 4f) return true;
            }

            foreach (var patch in layout.Props.GrassPatches)
            {
                if (Vector2.Distance(point, new Vector2(patch.Position.x, patch.Position.z)) < patch.Radius + 3f) return true;
            }

            // 门到场地中心、玩家到中心、玩家到既有出现点的射线留出通道：新增掩体不挡主路与首波视线。
            foreach (var door in layout.Doors)
            {
                if (DistanceToSegment(point, door.Position, Vector2.zero) < 8f) return true;
            }

            var playerPoint = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
            if (DistanceToSegment(point, playerPoint, Vector2.zero) < 8f) return true;
            foreach (var spawn in layout.EnemySpawns)
            {
                if (DistanceToSegment(point, playerPoint, new Vector2(spawn.Position.x, spawn.Position.z)) < 5.5f) return true;
            }

            const float clearance = 3.0f;
            foreach (var other in layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(other.Center, other.Size, other.Yaw, point) < clearance) return true;
            }

            foreach (var other in layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(other.Center, other.Size, other.Yaw, point) < clearance + 0.4f) return true;
            }

            foreach (var other in layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(other.Center, other.Size, other.Yaw, point) < clearance) return true;
            }

            foreach (var ramp in layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance) return true;
            }

            foreach (var other in placed)
            {
                if (Vector2.Distance(point, other) < minSpacing) return true;
            }

            // 侧面也要留出角色能绕过的通道。
            var half = box.Size * 0.5f;
            if (Mathf.Abs(point.x) + Mathf.Max(half.x, half.y) > layout.Arena.Size.x * 0.5f - 3f
                || Mathf.Abs(point.y) + Mathf.Max(half.x, half.y) > layout.Arena.Size.y * 0.5f - 3f)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 面积放大后旧的 9 个出现点散在 180 米场地的四角，追怪要横穿全场。这里在玩家半场与中场之间补一组落点簇：
        /// 位置按固定角序采样并避开几何体、门、奖励点与既有出现点，全部落在地面且彼此间隔，保证校验与导航可达。
        /// </summary>
        private static void AddMidfieldSpawns(RoomLayout layout, float factor, float maxDistance)
        {
            if (!(factor > 1f))
            {
                return;
            }

            var halfX = layout.Arena.Size.x * 0.5f;
            var halfZ = layout.Arena.Size.y * 0.5f;
            var player = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
            var midfield = player * 0.45f;
            var minSide = Mathf.Min(layout.Arena.Size.x, layout.Arena.Size.y);
            var taken = new List<Vector2>();
            foreach (var spawn in layout.EnemySpawns)
            {
                taken.Add(new Vector2(spawn.Position.x, spawn.Position.z));
            }

            var candidates = new List<Vector2>();
            AddCandidates(candidates, midfield, minSide * 0.07f, 8, 12);
            AddCandidates(candidates, midfield, minSide * 0.13f, 12, 12);
            AddCandidates(candidates, player, Mathf.Clamp(minSide * 0.16f, 10f, 26f), 12, 12);
            AddCandidates(candidates, player, Mathf.Clamp(minSide * 0.26f, 16f, 34f), 12, 12);
            candidates.Sort((a, b) => (a - midfield).sqrMagnitude.CompareTo((b - midfield).sqrMagnitude));

            var added = 0;
            const float clearance = 2.5f;
            foreach (var point in candidates)
            {
                if (added >= 8)
                {
                    break;
                }

                if (Mathf.Abs(point.x) > halfX - 3f || Mathf.Abs(point.y) > halfZ - 3f)
                {
                    continue;
                }

                var toPlayer = Vector2.Distance(point, player);
                if (toPlayer < 9f || toPlayer > maxDistance)
                {
                    continue;
                }

                if (Clashes(layout, point, clearance))
                {
                    continue;
                }

                var tooClose = false;
                foreach (var other in taken)
                {
                    if (Vector2.Distance(point, other) < 4.5f)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose)
                {
                    continue;
                }

                layout.EnemySpawns.Add(new RoomEnemySpawn
                {
                    Position = new Vector3(point.x, 0f, point.y),
                    Tags = { RoomSpawnTags.Ground },
                });
                taken.Add(point);
                added++;
            }
        }

        private static void AddCandidates(List<Vector2> candidates, Vector2 center, float radius, int angles, int phase)
        {
            for (var i = 0; i < angles; i++)
            {
                var angle = (i + phase * 0.37f) * Mathf.PI * 2f / angles;
                candidates.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }

        private static bool Clashes(RoomLayout layout, Vector2 point, float clearance)
        {
            if (RoomGeometry.SupportHeight(layout, point, 0f) > 0.02f)
            {
                return true;
            }

            foreach (var door in layout.Doors)
            {
                if (Vector2.Distance(point, door.Position) < 3f)
                {
                    return true;
                }
            }

            if (Vector2.Distance(point, new Vector2(layout.RewardSpot.x, layout.RewardSpot.z)) < 2.5f)
            {
                return true;
            }

            foreach (var box in layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var ramp in layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance) return true;
            }

            return false;
        }

        /// <summary>
        /// 坡道坡度补偿：水平方向放大后如果坡道跑长也乘比例，坡度会从约 14° 掉到约 3°，走上去像贴着地面的缓坡。
        /// 这里只放大坡道宽度，跑长与升高保持原值，因此坡度回到放大前；同时把坡道平面整体移到放大后的高端位置，
        /// 让高端仍贴着放大后的平台，低端落在地面或下层平台上。
        /// </summary>
        private static void ScaleRamp(RoomRamp ramp, System.Collections.Generic.List<RoomBox> platforms, float factor)
        {
            var originalLength = ramp.Size.y;
            var half = new Vector2(Mathf.Sin(ramp.Yaw * Mathf.Deg2Rad), Mathf.Cos(ramp.Yaw * Mathf.Deg2Rad)) * (ramp.Size.y * 0.5f);
            var head = (ramp.Center + half) * factor;

            // 坡道高端对应的平台顶面高度是 Base + Rise；把高端吸附到最近的同高平台边缘，避免原模板里本来就有的小缝隙被放大。
            var top = ramp.Base + ramp.Rise;
            var snapped = false;
            var bestDistance = float.MaxValue;
            Vector2 bestHead = head;
            foreach (var platform in platforms)
            {
                if (Mathf.Abs(platform.Top - top) > 0.02f)
                {
                    continue;
                }

                var local = RoomGeometry.ToLocal(platform.Center, platform.Yaw, head);
                var clamped = new Vector2(
                    Mathf.Clamp(local.x, -platform.Size.x * 0.5f, platform.Size.x * 0.5f),
                    Mathf.Clamp(local.y, -platform.Size.y * 0.5f, platform.Size.y * 0.5f));
                var radians = platform.Yaw * Mathf.Deg2Rad;
                var cos = Mathf.Cos(radians);
                var sin = Mathf.Sin(radians);
                var projected = platform.Center + new Vector2(clamped.x * cos + clamped.y * sin, -clamped.x * sin + clamped.y * cos);
                var distance = (projected - head).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestHead = projected;
                    snapped = true;
                }
            }

            if (snapped)
            {
                head = bestHead;
            }

            ramp.Size = new Vector2(ramp.Size.x * factor, originalLength);
            var direction = new Vector2(Mathf.Sin(ramp.Yaw * Mathf.Deg2Rad), Mathf.Cos(ramp.Yaw * Mathf.Deg2Rad));
            ramp.Center = head - direction * (ramp.Size.y * 0.5f);
        }

        private static Vector3 ScaleXZ(Vector3 value, float factor) =>
            new Vector3(value.x * factor, value.y, value.z * factor);
    }
}
