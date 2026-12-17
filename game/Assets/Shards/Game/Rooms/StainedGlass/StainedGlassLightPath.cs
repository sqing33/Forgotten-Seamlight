using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>一扇投出光带的彩窗(世界规则的数据,不是场景物体)。</summary>
    public sealed class StainedGlassEmitterDef
    {
        /// <summary>窗在墙面上的位置(房间局部坐标 x, z)。</summary>
        public Vector2 From;

        /// <summary>水平出射方向(单位向量 x, z)。</summary>
        public Vector2 Direction;

        public Color Color = Color.white;
        public float Width = 0.55f;

        /// <summary>窗在墙上画成玫瑰窗而不是尖拱 lancet(仅表现)。</summary>
        public bool Rose;
    }

    /// <summary>一面可转动的棱镜:镜面方向由 yaw 决定,光打到圆判定域上按镜面法线反射。</summary>
    public sealed class StainedGlassMirrorDef
    {
        public Vector2 Position;
        public float YawDegrees;
    }

    /// <summary>会挡光的几何体(布局里的墙、掩体、平台、坡道),以光束高度截一段。</summary>
    public struct StainedGlassObstacle
    {
        public Vector2 Center;
        public Vector2 Size;
        public float Yaw;
        public float Base;
        public float Top;
    }

    /// <summary>解出来的一段光:从 From 到 To,颜色跟随光源。</summary>
    public readonly struct StainedGlassBeamSegment
    {
        public StainedGlassBeamSegment(Vector2 from, Vector2 to, Color color, int emitterIndex)
        {
            From = from;
            To = to;
            Color = color;
            EmitterIndex = emitterIndex;
        }

        public Vector2 From { get; }
        public Vector2 To { get; }
        public Color Color { get; }
        public int EmitterIndex { get; }
    }

    /// <summary>
    /// 光路求解(纯数学,不需要场景):从每扇窗出发直线行进,打到棱镜按镜面法线反射,
    /// 打到布局几何体或场地边界终止。低于光束高度的平台与坡道不挡光(光从上面跨过)。
    /// </summary>
    public static class StainedGlassLightPath
    {
        /// <summary>棱镜的命中半径(米)。</summary>
        public const float MirrorRadius = 0.5f;

        /// <summary>单条光路最多反射次数。</summary>
        public const int MaxBounces = 8;

        /// <summary>单条光路最长总行程(米),防止镜像对望时光束永不终止。</summary>
        public const float MaxLength = 260f;

        /// <summary>出射点从窗面向房间内缩,避免起点贴在墙上。</summary>
        public const float EmitterInset = 0.35f;

        /// <summary>入射方向与镜面法线点积低于这个值视为擦边,光穿过棱镜不反射。</summary>
        public const float GrazingDot = 0.05f;

        private const float Epsilon = 1e-6f;
        private const float Nudge = 0.02f;

        public static List<StainedGlassBeamSegment> Solve(
            IReadOnlyList<StainedGlassEmitterDef> emitters,
            IReadOnlyList<StainedGlassMirrorDef> mirrors,
            IReadOnlyList<StainedGlassObstacle> obstacles,
            float halfX, float halfZ, float beamHeight, float maxLength = MaxLength)
        {
            if (!(maxLength > 0f))
            {
                maxLength = MaxLength;
            }
            var segments = new List<StainedGlassBeamSegment>();
            if (emitters == null)
            {
                return segments;
            }

            var blockers = new List<StainedGlassObstacle>();
            if (obstacles != null)
            {
                foreach (var obstacle in obstacles)
                {
                    // 光束高度穿过这个盒体的竖直范围才会被挡。
                    if (obstacle.Base <= beamHeight && obstacle.Top > beamHeight)
                    {
                        blockers.Add(obstacle);
                    }
                }
            }

            for (var emitterIndex = 0; emitterIndex < emitters.Count; emitterIndex++)
            {
                var emitter = emitters[emitterIndex];
                if (emitter == null)
                {
                    continue;
                }

                var direction = emitter.Direction;
                if (direction.sqrMagnitude < Epsilon)
                {
                    continue;
                }

                direction /= direction.magnitude;
                var origin = emitter.From + direction * EmitterInset;
                var traveled = 0f;

                for (var bounce = 0; ; bounce++)
                {
                    var bestT = float.MaxValue;
                    var bestKind = 0; // 0 = 没有命中,1 = 几何体或边界,2 = 棱镜
                    var bestMirror = -1;

                    var boundsT = BoundsDistance(origin, direction, halfX, halfZ);
                    if (boundsT >= 0f)
                    {
                        bestT = boundsT;
                        bestKind = 1;
                    }

                    for (var i = 0; i < blockers.Count; i++)
                    {
                        var t = RayBox(origin, direction, blockers[i]);
                        if (t >= 0f && t < bestT)
                        {
                            bestT = t;
                            bestKind = 1;
                        }
                    }

                    if (mirrors != null)
                    {
                        for (var i = 0; i < mirrors.Count; i++)
                        {
                            var mirror = mirrors[i];
                            if (mirror == null)
                            {
                                continue;
                            }

                            var normal = MirrorNormal(mirror.YawDegrees);
                            if (Mathf.Abs(Vector2.Dot(direction, normal)) < GrazingDot)
                            {
                                continue; // 擦边:光穿过镜面不反射。
                            }

                            var t = RayCircle(origin, direction, mirror.Position, MirrorRadius);
                            if (t >= 0f && t * 0.999f < bestT)
                            {
                                bestT = t;
                                bestKind = 2;
                                bestMirror = i;
                            }
                        }
                    }

                    if (bestKind == 0 || traveled + bestT > maxLength)
                    {
                        var reach = bestKind == 0 ? Mathf.Max(0f, maxLength - traveled) : bestT;
                        segments.Add(new StainedGlassBeamSegment(origin, origin + direction * reach, emitter.Color, emitterIndex));
                        break;
                    }

                    var hit = origin + direction * bestT;
                    segments.Add(new StainedGlassBeamSegment(origin, hit, emitter.Color, emitterIndex));

                    if (bestKind == 1)
                    {
                        break;
                    }

                    var mirrorNormal = MirrorNormal(mirrors[bestMirror].YawDegrees);
                    var reflected = direction - 2f * Vector2.Dot(direction, mirrorNormal) * mirrorNormal;
                    if (reflected.sqrMagnitude < Epsilon)
                    {
                        break; // 正对镜面原路返回:终止,避免自交。
                    }

                    direction = reflected.normalized;
                    origin = hit + direction * Nudge;
                    traveled += bestT + Nudge;

                    if (bounce >= MaxBounces)
                    {
                        var tailT = BoundsDistance(origin, direction, halfX, halfZ);
                        segments.Add(new StainedGlassBeamSegment(origin, origin + direction * Mathf.Max(tailT, 0f), emitter.Color, emitterIndex));
                        break;
                    }
                }
            }

            return segments;
        }

        /// <summary>镜面法线:yaw 是从上往下看顺时针、0 朝 +Z 的镜面方向角,法线与之垂直。</summary>
        public static Vector2 MirrorNormal(float yawDegrees)
        {
            var radians = yawDegrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
        }

        /// <summary>点是否落在某段光的照射半径内。</summary>
        public static bool IsIlluminated(IReadOnlyList<StainedGlassBeamSegment> segments, Vector2 point, float radius)
        {
            if (segments == null)
            {
                return false;
            }

            for (var i = 0; i < segments.Count; i++)
            {
                if (DistancePointSegment(point, segments[i].From, segments[i].To) <= radius)
                {
                    return true;
                }
            }

            return false;
        }

        public static float DistancePointSegment(Vector2 point, Vector2 from, Vector2 to)
        {
            var axis = to - from;
            var lengthSquared = axis.sqrMagnitude;
            if (lengthSquared < Epsilon)
            {
                return Vector2.Distance(point, from);
            }

            var t = Mathf.Clamp01(Vector2.Dot(point - from, axis) / lengthSquared);
            return Vector2.Distance(point, from + axis * t);
        }

        private static float BoundsDistance(Vector2 origin, Vector2 direction, float halfX, float halfZ)
        {
            var t = float.MaxValue;
            if (direction.x > Epsilon) t = Mathf.Min(t, (halfX - origin.x) / direction.x);
            else if (direction.x < -Epsilon) t = Mathf.Min(t, (-halfX - origin.x) / direction.x);
            if (direction.y > Epsilon) t = Mathf.Min(t, (halfZ - origin.y) / direction.y);
            else if (direction.y < -Epsilon) t = Mathf.Min(t, (-halfZ - origin.y) / direction.y);
            return t < 0f ? -1f : t;
        }

        private static float RayCircle(Vector2 origin, Vector2 direction, Vector2 center, float radius)
        {
            var offset = origin - center;
            var b = Vector2.Dot(offset, direction);
            var c = Vector2.Dot(offset, offset) - radius * radius;
            var discriminant = b * b - c;
            if (discriminant < 0f)
            {
                return -1f;
            }

            var root = Mathf.Sqrt(discriminant);
            var near = -b - root;
            var far = -b + root;
            if (far < 0f)
            {
                return -1f;
            }

            return near >= 0f ? near : far;
        }

        private static float RayBox(Vector2 origin, Vector2 direction, StainedGlassObstacle box)
        {
            // 与 RoomGeometry.ToLocal 同一套旋转:local +Z 在世界里指向 (sin yaw, cos yaw)。
            var radians = box.Yaw * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);
            var relative = origin - box.Center;
            var localOrigin = new Vector2(relative.x * cos - relative.y * sin, relative.x * sin + relative.y * cos);
            var localDirection = new Vector2(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos);

            var tMin = 0f;
            var tMax = float.MaxValue;
            if (!Slab(localOrigin.x, localDirection.x, box.Size.x * 0.5f, ref tMin, ref tMax)) return -1f;
            if (!Slab(localOrigin.y, localDirection.y, box.Size.y * 0.5f, ref tMin, ref tMax)) return -1f;
            if (tMax < 0f)
            {
                return -1f;
            }

            return tMin;
        }

        private static bool Slab(float origin, float direction, float half, ref float tMin, ref float tMax)
        {
            if (Mathf.Abs(direction) < Epsilon)
            {
                return Mathf.Abs(origin) <= half;
            }

            var t1 = (-half - origin) / direction;
            var t2 = (half - origin) / direction;
            if (t1 > t2)
            {
                (t1, t2) = (t2, t1);
            }

            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            return tMin <= tMax;
        }
    }
}
