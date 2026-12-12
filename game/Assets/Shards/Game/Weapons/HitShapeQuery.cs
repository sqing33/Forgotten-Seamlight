using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>判定形状重叠查询的调节数值。</summary>
    public sealed class CombatQueryConfig
    {
        /// <summary>判定查询检测哪些层。</summary>
        public LayerMask HitLayers = Physics.DefaultRaycastLayers;

        /// <summary>判定形状没有写高度时使用的缺省高度(米),从攻击者脚底算起。</summary>
        public float DefaultShapeHeight = 2.2f;

        /// <summary>线形判定的最小粗细(米):数据里写 0 时用它,保证查询体积不退化。</summary>
        public float MinLineRadius = 0.02f;

        /// <summary>一次查询最多处理多少个碰撞体。</summary>
        public int MaxColliders = 64;

        /// <summary>画轮廓时一整圈分成多少段。</summary>
        public int OutlineSegmentsPerCircle = 48;
    }

    /// <summary>
    /// 判定形状摆在哪里(design.md D8:形状以攻击者为原点、朝攻击方向摆放)。
    /// 全部取自攻击者的位置和它当前的 <see cref="Views.AimState"/>,所以这里没有任何与视角档位有关的判断(design.md D6)。
    /// </summary>
    public readonly struct AttackPose
    {
        public AttackPose(Vector3 basePosition, Vector3 origin, Vector3 direction, Vector3 planarDirection)
        {
            BasePosition = basePosition;
            Origin = origin;
            Direction = direction;
            PlanarDirection = planarDirection;
        }

        /// <summary>攻击者的脚底位置:扇形与盒这两种"贴地"的形状从这里算起。</summary>
        public Vector3 BasePosition { get; }

        /// <summary>出手位置(瞄准的起点):球与线这两种"瞄准"的形状从这里算起。</summary>
        public Vector3 Origin { get; }

        /// <summary>瞄准方向(单位向量)。</summary>
        public Vector3 Direction { get; }

        /// <summary>瞄准方向在水平面上的单位向量;瞄准方向竖直时取身体正面。</summary>
        public Vector3 PlanarDirection { get; }

        /// <summary>按一个战斗单位此刻的位置与瞄准结果取摆放。</summary>
        public static AttackPose FromActor(CombatActor actor)
        {
            var aim = actor.Aim;
            var planar = aim.PlanarDirection;
            if (planar.sqrMagnitude < 1e-6f)
            {
                planar = actor.Facing;
            }

            return new AttackPose(actor.Position, aim.Origin, aim.Direction, planar);
        }
    }

    /// <summary>一次判定查询碰到的一个战斗单位。</summary>
    public readonly struct HitCandidate
    {
        public HitCandidate(CombatActor actor, Vector3 point)
        {
            Actor = actor;
            Point = point;
        }

        public CombatActor Actor { get; }

        /// <summary>命中点(世界坐标):目标身上离出手位置最近的地方。</summary>
        public Vector3 Point { get; }
    }

    /// <summary>
    /// 判定形状的物理重叠查询(design.md D8):把时间轴里的形状参数(扇形、盒、球、线)按 <see cref="AttackPose"/> 摆到世界里,
    /// 查出碰到的战斗单位。每个单位在一次查询里最多出现一次;"每个目标每次攻击只结算一次"由规则核心的
    /// <see cref="AttackRunner.TryRegisterHit"/> 保证。
    /// </summary>
    /// <remarks>
    /// 扇形与盒是贴地的范围:以攻击者脚底为准,朝水平的瞄准方向展开,竖直方向取形状的高度(没写时用缺省高度)。
    /// 球与线是瞄准的体积:从出手位置沿完整的瞄准方向摆放。
    /// </remarks>
    public sealed class HitShapeQuery
    {
        private readonly CombatQueryConfig _config;
        private readonly Collider[] _colliders;
        private readonly HashSet<CombatActor> _seen = new HashSet<CombatActor>();

        public HitShapeQuery(CombatQueryConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _colliders = new Collider[Mathf.Max(1, config.MaxColliders)];
        }

        public CombatQueryConfig Config => _config;

        /// <summary>形状在竖直方向的高度(米)。</summary>
        public float HeightOf(HitShapeDef shape) => shape.Height > 0f ? shape.Height : _config.DefaultShapeHeight;

        /// <summary>
        /// 查出判定形状碰到的战斗单位,写进 <paramref name="results"/>(先清空)。<paramref name="exclude"/> 通常是攻击者自己;
        /// 已经死亡的单位不算。
        /// </summary>
        public int Collect(HitShapeDef shape, in AttackPose pose, CombatActor exclude, List<HitCandidate> results)
        {
            if (shape == null)
            {
                throw new ArgumentNullException(nameof(shape));
            }

            results.Clear();
            _seen.Clear();
            var height = HeightOf(shape);
            var up = Vector3.up;
            int count;
            switch (shape.Kind)
            {
                case HitShapeKind.Sector:
                {
                    // 粗查:包住整个扇形的盒;细查在下面按距离与夹角做。
                    var apex = pose.BasePosition + pose.PlanarDirection * shape.Offset;
                    count = Physics.OverlapBoxNonAlloc(
                        apex + up * (height * 0.5f),
                        new Vector3(shape.Radius, height * 0.5f, shape.Radius),
                        _colliders,
                        Quaternion.identity,
                        _config.HitLayers,
                        QueryTriggerInteraction.Ignore);
                    break;
                }

                case HitShapeKind.Box:
                {
                    var center = pose.BasePosition + pose.PlanarDirection * (shape.Offset + shape.Length * 0.5f) + up * (height * 0.5f);
                    count = Physics.OverlapBoxNonAlloc(
                        center,
                        new Vector3(shape.Width * 0.5f, height * 0.5f, shape.Length * 0.5f),
                        _colliders,
                        Quaternion.LookRotation(pose.PlanarDirection, up),
                        _config.HitLayers,
                        QueryTriggerInteraction.Ignore);
                    break;
                }

                case HitShapeKind.Sphere:
                    count = Physics.OverlapSphereNonAlloc(
                        pose.Origin + pose.Direction * shape.Offset,
                        shape.Radius,
                        _colliders,
                        _config.HitLayers,
                        QueryTriggerInteraction.Ignore);
                    break;

                default:
                {
                    var start = pose.Origin + pose.Direction * shape.Offset;
                    count = Physics.OverlapCapsuleNonAlloc(
                        start,
                        start + pose.Direction * shape.Length,
                        Mathf.Max(shape.Radius, _config.MinLineRadius),
                        _colliders,
                        _config.HitLayers,
                        QueryTriggerInteraction.Ignore);
                    break;
                }
            }

            for (var i = 0; i < count; i++)
            {
                var collider = _colliders[i];
                _colliders[i] = null;
                var actor = CombatActor.FromCollider(collider);
                if (actor == null || ReferenceEquals(actor, exclude) || actor.IsDead || _seen.Contains(actor))
                {
                    continue;
                }

                if (shape.Kind == HitShapeKind.Sector && !InsideSector(shape, pose, collider.bounds))
                {
                    continue;
                }

                _seen.Add(actor);
                results.Add(new HitCandidate(actor, collider.bounds.ClosestPoint(pose.Origin)));
            }

            _seen.Clear();
            return results.Count;
        }

        /// <summary>
        /// 形状的轮廓(世界坐标的一圈闭合折线),给调试显示用。扇形与盒画在脚底那一层,球画水平的一圈,线画它的扫掠范围。
        /// </summary>
        public void BuildOutline(HitShapeDef shape, in AttackPose pose, List<Vector3> points)
        {
            points.Clear();
            var up = Vector3.up;
            var forward = pose.PlanarDirection;
            var right = Vector3.Cross(up, forward);
            switch (shape.Kind)
            {
                case HitShapeKind.Sector:
                {
                    var apex = pose.BasePosition + forward * shape.Offset;
                    var full = shape.Angle >= 360f;
                    var steps = Mathf.Max(2, Mathf.CeilToInt(_config.OutlineSegmentsPerCircle * Mathf.Clamp01(shape.Angle / 360f)));
                    if (!full)
                    {
                        points.Add(apex);
                    }

                    for (var i = 0; i <= steps; i++)
                    {
                        if (full && i == steps)
                        {
                            break;
                        }

                        var angle = -shape.Angle * 0.5f + shape.Angle * i / steps;
                        points.Add(apex + Quaternion.AngleAxis(angle, up) * forward * shape.Radius);
                    }

                    break;
                }

                case HitShapeKind.Box:
                {
                    var near = pose.BasePosition + forward * shape.Offset;
                    var far = near + forward * shape.Length;
                    var half = right * (shape.Width * 0.5f);
                    points.Add(near - half);
                    points.Add(far - half);
                    points.Add(far + half);
                    points.Add(near + half);
                    break;
                }

                case HitShapeKind.Sphere:
                {
                    var center = pose.Origin + pose.Direction * shape.Offset;
                    var steps = _config.OutlineSegmentsPerCircle;
                    for (var i = 0; i < steps; i++)
                    {
                        points.Add(center + Quaternion.AngleAxis(360f * i / steps, up) * Vector3.forward * shape.Radius);
                    }

                    break;
                }

                default:
                {
                    var start = pose.Origin + pose.Direction * shape.Offset;
                    var end = start + pose.Direction * shape.Length;
                    var side = Vector3.Cross(up, pose.Direction);
                    side = side.sqrMagnitude > 1e-6f ? side.normalized : right;
                    var half = side * Mathf.Max(shape.Radius, _config.MinLineRadius);
                    points.Add(start - half);
                    points.Add(end - half);
                    points.Add(end + half);
                    points.Add(start + half);
                    break;
                }
            }
        }

        /// <summary>
        /// 一个碰撞体的包围盒是否落在扇形里:水平距离不超过半径,并且方向在张角之内
        /// (按目标的水平尺寸放宽,擦到边的大个头目标也算碰到)。
        /// </summary>
        private static bool InsideSector(HitShapeDef shape, in AttackPose pose, Bounds bounds)
        {
            var apex = pose.BasePosition + pose.PlanarDirection * shape.Offset;
            var closest = bounds.ClosestPoint(new Vector3(apex.x, Mathf.Clamp(apex.y, bounds.min.y, bounds.max.y), apex.z));
            var toClosest = new Vector3(closest.x - apex.x, 0f, closest.z - apex.z);
            var distance = toClosest.magnitude;
            if (distance > shape.Radius)
            {
                return false;
            }

            if (distance < 1e-4f || shape.Angle >= 360f)
            {
                return true;
            }

            var half = shape.Angle * 0.5f;
            if (Vector3.Angle(pose.PlanarDirection, toClosest) <= half)
            {
                return true;
            }

            var toCenter = new Vector3(bounds.center.x - apex.x, 0f, bounds.center.z - apex.z);
            var centerDistance = toCenter.magnitude;
            if (centerDistance < 1e-4f)
            {
                return true;
            }

            var extent = Mathf.Max(bounds.extents.x, bounds.extents.z);
            var slack = Mathf.Asin(Mathf.Clamp01(extent / centerDistance)) * Mathf.Rad2Deg;
            return Vector3.Angle(pose.PlanarDirection, toCenter) <= half + slack;
        }
    }
}
