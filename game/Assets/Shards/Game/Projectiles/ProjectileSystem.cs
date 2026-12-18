using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Combat;
using Shards.Game.Movement;
using Shards.Game.Presentation;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Readability;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Projectiles
{
    /// <summary>
    /// 对象池化的投射物系统(任务 8.2,design.md D8):投射物是运动学物体,每帧用射线(带半径时是球形扫掠)步进检测,不用刚体。
    /// <list type="bullet">
    /// <item>每一步的位移都经过统一的位移入口(design.md D6):活动空间是平面时投射物锁在平面上方的飞行高度上,
    /// 世界规则(例如风场)挂在入口上的修正对它同样生效。这里没有任何与视角档位有关的判断。</item>
    /// <item>碰到单位时用那一发的 <see cref="ProjectileState.CreateHit"/> 交给命中结算:目标无敌或友伤规则不允许时穿过去、
    /// 不计入穿透也不消失;被弹反时阵营已经由规则核心改掉,这里让它掉头飞回原来的发射者;
    /// 其余情况按穿透数决定继续飞还是消失。同一个目标在一趟里最多结算一次。</item>
    /// <item>订阅规则核心发到战斗总线上的 <see cref="SpawnProjectileRequest"/>(开枪、蓄能弹、剑气、分裂小弹、飞刃……)
    /// 和 <see cref="AreaEffectRequest"/>(冲击波、爆炸……),把它们变成场景里的东西。</item>
    /// <item><see cref="ClearAll"/> 在清房时把场上的投射物全部收回对象池。</item>
    /// </list>
    /// 敌人的投射物不经请求事件,直接调用 <see cref="Launch"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProjectileSystem : MonoBehaviour, ICombatTickable
    {
        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private readonly List<Projectile> _active = new List<Projectile>();
        private readonly List<Projectile> _stepBuffer = new List<Projectile>();
        private readonly Stack<Projectile> _pool = new Stack<Projectile>();
        private readonly Dictionary<Projectile, HashSet<CombatUnit>> _touched = new Dictionary<Projectile, HashSet<CombatUnit>>();
        private readonly HashSet<string> _reportedVisuals = new HashSet<string>();
        private readonly List<HitCandidate> _areaCandidates = new List<HitCandidate>();
        private readonly HitDistanceComparer _byDistance = new HitDistanceComparer();
        private readonly Material[] _materials = new Material[3];
        private readonly Dictionary<string, Material> _visualMaterials = new Dictionary<string, Material>();
        private readonly Dictionary<long, ActiveAreaField> _areaFields = new Dictionary<long, ActiveAreaField>();
        private RaycastHit[] _hits;
        private CombatWorld _world;
        private DisplacementEntry _displacement;
        private ProjectileConfig _config;
        private EffectScope _subscriptions;

        /// <summary>一发投射物开始飞行。</summary>
        public event Action<Projectile> Spawned;

        /// <summary>一发投射物碰到单位并完成了结算(造成伤害、被弹反、因无敌穿过)。</summary>
        public event Action<Projectile, HitDelivery> Hit;

        /// <summary>一发投射物结束飞行、回到对象池。</summary>
        public event Action<Projectile, ProjectileEndReason> Despawned;

        /// <summary>一次范围效果完成了结算:圆心、半径,以及碰到了多少个单位。</summary>
        public event Action<AreaEffectRequest, Vector3, int> AreaEffectApplied;

        /// <summary>场上正在飞的投射物。</summary>
        public IReadOnlyList<Projectile> Active => _active;

        /// <summary>对象池里闲着的个数。</summary>
        public int PooledCount => _pool.Count;

        /// <summary>到目前为止一共创建过多少个投射物物体(池里的加上在飞的)。</summary>
        public int CreatedCount { get; private set; }

        /// <summary>一共放过几圈范围效果的外观(冲击波等,任务 8.8)。</summary>
        public int AreaVisualCount { get; private set; }

        public void Initialize(CombatWorld world, DisplacementEntry displacement, ProjectileConfig config)
        {
            _world = world ? world : throw new ArgumentNullException(nameof(world));
            _displacement = displacement ?? throw new ArgumentNullException(nameof(displacement));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _hits = new RaycastHit[Mathf.Max(1, config.MaxHitsPerStep)];

            // 按缺省优先级订阅:物品在更靠前的优先级上修改请求,这里拿到的是改完之后的。
            _subscriptions = new EffectScope(this, world.Bus);
            _subscriptions.Subscribe<SpawnProjectileRequest>(OnSpawnRequest);
            _subscriptions.Subscribe<AreaEffectRequest>(OnAreaEffectRequest);
            _subscriptions.Subscribe<PointAreaRequest>(OnPointAreaRequest);
            _subscriptions.Subscribe<AreaFieldStartedEvent>(OnAreaFieldStarted);
            _subscriptions.Subscribe<AreaFieldTickRequest>(OnAreaFieldTick);
            _subscriptions.Subscribe<AreaFieldEndedEvent>(OnAreaFieldEnded);
            world.AddTickable(this);

            for (var i = 0; i < config.PrewarmCount; i++)
            {
                _pool.Push(CreatePooled());
            }
        }

        /// <summary>
        /// 发射一发投射物。<paramref name="direction"/> 会先按当前的活动空间收口(平面空间里去掉竖直分量),
        /// 在活动空间里没有方向可飞时返回空。
        /// </summary>
        /// <param name="state">规则部分:归属、阵营、伤害参数。</param>
        /// <param name="spec">飞行参数。</param>
        /// <param name="ignore">这发投射物不与它碰撞的单位;发射者自己不用填,本来就不会打到。</param>
        public Projectile Launch(ProjectileState state, ProjectileSpec spec, Vector3 origin, Vector3 direction, CombatUnit ignore = null)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            origin = _displacement.ResolvePosition(origin, _config.PlaneFlightHeight);
            direction = ConstrainDirection(origin, direction);
            if (direction == Vector3.zero)
            {
                return null;
            }

            var projectile = _pool.Count > 0 ? _pool.Pop() : CreatePooled();
            projectile.State = state;
            projectile.Spec = spec;
            projectile.Direction = direction;
            projectile.Travelled = 0f;
            projectile.PierceLeft = spec.Pierce;
            projectile.IsReturning = false;
            projectile.IgnoredUnit = ignore;
            projectile.IsFlying = true;
            projectile.transform.position = origin;

            var touched = _touched[projectile];
            touched.Clear();
            touched.Add(state.Owner);

            ApplyVisual(projectile);
            projectile.gameObject.SetActive(true);
            _active.Add(projectile);
            Spawned?.Invoke(projectile);
            return projectile;
        }

        /// <summary>规则部分对应的那发正在飞的投射物;没有时为空。</summary>
        public Projectile Find(ProjectileState state)
        {
            for (var i = 0; i < _active.Count; i++)
            {
                if (ReferenceEquals(_active[i].State, state))
                {
                    return _active[i];
                }
            }

            return null;
        }

        /// <summary>把场上的投射物全部清掉(清房、离开房间)。它们不再造成任何效果。</summary>
        public void ClearAll()
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                End(_active[i], ProjectileEndReason.Cleared);
            }

            foreach (var field in _areaFields.Values)
            {
                if (field.Visual != null) Destroy(field.Visual.gameObject);
            }

            _areaFields.Clear();
        }

        void ICombatTickable.CombatTick(float deltaTime)
        {
            // 推进过程中会有投射物消失或新生成(分裂的小弹),所以遍历的是这一帧开始时的快照。
            _stepBuffer.Clear();
            _stepBuffer.AddRange(_active);
            for (var i = 0; i < _stepBuffer.Count; i++)
            {
                var projectile = _stepBuffer[i];
                if (projectile.IsFlying)
                {
                    Step(projectile, deltaTime);
                }
            }

            _stepBuffer.Clear();
        }

        private void Step(Projectile projectile, float deltaTime)
        {
            var spec = projectile.Spec;
            var position = projectile.transform.position;

            if (projectile.IsReturning && !SteerHome(projectile, position))
            {
                return;
            }

            if (spec.HomingTurnRate > 0f && !projectile.IsReturning)
            {
                projectile.Direction = SteerHoming(projectile, position, deltaTime);
            }

            // 这一趟还能飞多远;射程按"飞行速度乘时间"计,所以被风吹慢的投射物也会按时消失。
            if (projectile.SpinDegreesPerSecond != 0f)
            {
                projectile.transform.Rotate(Vector3.up, projectile.SpinDegreesPerSecond * deltaTime, Space.World);
            }

            var budget = (projectile.IsReturning ? spec.Range * _config.ReturnRangeFactor : spec.Range) - projectile.Travelled;
            var nominal = Mathf.Min(spec.Speed * deltaTime, Mathf.Max(0f, budget));
            var wanted = projectile.Direction * nominal;
            var allowed = _displacement.Resolve(new DisplacementRequest(DisplacementKind.Projectile, position, wanted, deltaTime, projectile));
            var distance = allowed.magnitude;
            if (distance > 1e-6f)
            {
                var heading = allowed / distance;
                if (!Sweep(projectile, position, heading, distance))
                {
                    return;
                }

                position += allowed;
            }

            projectile.transform.position = _displacement.ResolvePosition(position, _config.PlaneFlightHeight);
            projectile.Travelled += nominal;
            if (projectile.Travelled < (projectile.IsReturning ? spec.Range * _config.ReturnRangeFactor : spec.Range) - 1e-4f)
            {
                return;
            }

            if (spec.Motion == ProjectileMotion.Returning && !projectile.IsReturning)
            {
                // 去程飞到头:折返。去程和回程各算一趟,同一个目标每一趟最多命中一次。
                projectile.IsReturning = true;
                projectile.Travelled = 0f;
                ResetTouched(projectile);
                return;
            }

            End(projectile, ProjectileEndReason.OutOfRange);
        }

        /// <summary>回程:朝发起者飞。飞到身边或找不到发起者时结束,返回假。</summary>
        private bool SteerHome(Projectile projectile, Vector3 position)
        {
            var owner = CombatWorld.ActorOf(projectile.State.Owner);
            if (owner == null || owner.IsDead)
            {
                End(projectile, ProjectileEndReason.OwnerGone);
                return false;
            }

            var home = _displacement.ResolvePosition(owner.Aim.Origin, _config.PlaneFlightHeight);
            var toHome = home - position;
            if (toHome.magnitude <= _config.ReturnArriveDistance)
            {
                End(projectile, ProjectileEndReason.Returned);
                return false;
            }

            var direction = ConstrainDirection(position, toHome);
            if (direction != Vector3.zero)
            {
                projectile.Direction = direction;
            }

            return true;
        }

        /// <summary>
        /// 轻追踪(WP-07 法杖元素弹):朝最近的敌方单位缓慢转向,每秒最多转 spec.HomingTurnRate 度。
        /// 转向只基于世界位置,并仍经过活动空间的收口,所以六个视角档位下的跟踪方式一致。
        /// </summary>
        private Vector3 SteerHoming(Projectile projectile, Vector3 position, float deltaTime)
        {
            var spec = projectile.Spec;
            if (!(spec.HomingTurnRate > 0f) || !(deltaTime > 0f))
            {
                return projectile.Direction;
            }

            CombatActor best = null;
            var bestDistance = float.MaxValue;
            var actors = _world.Actors;
            for (var i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                if (actor == null || actor.IsDead || actor.Unit == projectile.State.Owner || actor.Unit.Faction == projectile.State.Faction
                    || ReferenceEquals(actor.Unit, projectile.IgnoredUnit))
                {
                    continue;
                }

                var to = actor.Center - position;
                var distance = to.magnitude;
                if (distance < 1e-4f || distance > spec.Range || distance >= bestDistance)
                {
                    continue;
                }

                best = actor;
                bestDistance = distance;
            }

            if (best == null)
            {
                return projectile.Direction;
            }

            var desired = ConstrainDirection(position, best.Center - position);
            if (desired == Vector3.zero)
            {
                return projectile.Direction;
            }

            var rotated = Vector3.RotateTowards(projectile.Direction, desired, spec.HomingTurnRate * Mathf.Deg2Rad * deltaTime, 0f);
            var constrained = ConstrainDirection(position, rotated);
            return constrained != Vector3.zero ? constrained : projectile.Direction;
        }

        /// <summary>
        /// 沿这一步的路径扫一遍,按先后处理碰到的东西。投射物在这一步里结束(或被弹反)时返回假,路径后面的东西不再处理。
        /// </summary>
        private bool Sweep(Projectile projectile, Vector3 position, Vector3 heading, float distance)
        {
            var radius = projectile.Spec.Radius;
            var count = radius > 0f
                ? Physics.SphereCastNonAlloc(position, radius, heading, _hits, distance, _config.HitLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(position, heading, _hits, distance, _config.HitLayers, QueryTriggerInteraction.Ignore);
            if (count == 0)
            {
                return true;
            }

            Array.Sort(_hits, 0, count, _byDistance);
            var touched = _touched[projectile];
            for (var i = 0; i < count; i++)
            {
                var hit = _hits[i];

                // 扫掠一开始就已经重叠的碰撞体:距离是 0,给出的碰撞点是零向量,这里改用投射物此刻的位置。
                var point = hit.distance <= 0f && hit.point == Vector3.zero ? position : hit.point;
                var actor = CombatActor.FromCollider(hit.collider);
                if (actor == null)
                {
                    projectile.transform.position = position + heading * hit.distance;
                    End(projectile, ProjectileEndReason.HitScenery);
                    return false;
                }

                var unit = actor.Unit;
                if (actor.IsDead || ReferenceEquals(unit, projectile.IgnoredUnit) || !touched.Add(unit))
                {
                    continue;
                }

                var result = _world.ResolveHit(projectile.State.CreateHit(unit), point, heading);
                if (result.Outcome != HitOutcome.IgnoredFriendly && result.Outcome != HitOutcome.NoEffect)
                {
                    Hit?.Invoke(projectile, new HitDelivery(result, point, heading, actor, CombatWorld.ActorOf(result.Hit.Attacker)));
                }

                if (!projectile.IsFlying)
                {
                    // 结算的后果(例如清房)已经把它收回去了。
                    return false;
                }

                if (result.AttackContinues)
                {
                    // 目标无敌,或友伤规则不允许:穿过去,不计入穿透,也不消失。
                    continue;
                }

                if (result.ProjectileReflected)
                {
                    Reflect(projectile, position + heading * hit.distance, heading);
                    return false;
                }

                if (projectile.Spec.Pierce == ProjectileSpec.PierceAll)
                {
                    continue;
                }

                if (projectile.PierceLeft > 0)
                {
                    projectile.PierceLeft--;
                    continue;
                }

                projectile.transform.position = position + heading * hit.distance;
                End(projectile, ProjectileEndReason.HitTarget);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 被弹反:归属与阵营已经由规则核心改成弹反者,这里让它掉头——原来的发射者还在场时朝它飞回去,否则原路返回——
        /// 并重新给足射程。
        /// </summary>
        private void Reflect(Projectile projectile, Vector3 position, Vector3 heading)
        {
            var direction = -heading;
            var shooter = CombatWorld.ActorOf(projectile.State.OriginalOwner);
            if (shooter != null && !shooter.IsDead)
            {
                var toShooter = ConstrainDirection(position, shooter.Center - position);
                if (toShooter != Vector3.zero)
                {
                    direction = toShooter;
                }
            }

            projectile.transform.position = _displacement.ResolvePosition(position, _config.PlaneFlightHeight);
            projectile.Direction = direction;
            projectile.Travelled = 0f;
            projectile.IsReturning = false;
            projectile.PierceLeft = projectile.Spec.Pierce;
            ResetTouched(projectile);
            ApplyVisual(projectile);
        }

        private void ResetTouched(Projectile projectile)
        {
            var touched = _touched[projectile];
            touched.Clear();
            touched.Add(projectile.State.Owner);
        }

        /// <summary>按当前的活动空间把一个方向收口成单位向量;活动空间里没有这个方向时返回零向量。</summary>
        private Vector3 ConstrainDirection(Vector3 position, Vector3 direction)
        {
            if (direction.sqrMagnitude < 1e-8f)
            {
                return Vector3.zero;
            }

            var constrained = _displacement.Space.ConstrainDisplacement(position, direction.normalized);
            return constrained.sqrMagnitude > 1e-8f ? constrained.normalized : Vector3.zero;
        }

        private void End(Projectile projectile, ProjectileEndReason reason)
        {
            if (!projectile.IsFlying)
            {
                return;
            }

            projectile.IsFlying = false;
            _active.Remove(projectile);
            Despawned?.Invoke(projectile, reason);
            projectile.gameObject.SetActive(false);
            projectile.IgnoredUnit = null;
            _touched[projectile].Clear();
            _pool.Push(projectile);
        }

        /// <summary>
        /// 规则核心请求生成投射物:每个元素一发,从请求说明的位置出发,基准方向上按序号展开成扇形,再加上精度带来的随机偏移。
        /// 扇形与偏移都绕竖直轴展开,所以在每个视角档位下都一样。
        /// </summary>
        private void OnSpawnRequest(SpawnProjectileRequest request)
        {
            var owner = CombatWorld.ActorOf(request.Owner);
            var anchor = request.Anchor == EffectAnchor.Unit ? CombatWorld.ActorOf(request.AnchorUnit) : owner;
            if (owner == null || anchor == null)
            {
                // 发起者或出发点所在的单位已经不在场景里:没有地方可以生成。
                return;
            }

            var ownerAim = owner.Aim;
            var origin = request.Anchor == EffectAnchor.Unit ? anchor.Center : ownerAim.Origin;
            var baseDirection = ownerAim.Direction;
            if (request.AlongProjectile != null)
            {
                var source = Find(request.AlongProjectile);
                if (source != null)
                {
                    baseDirection = source.Direction;
                }
            }

            ReportVisual(request.Spec.Visual);
            for (var i = 0; i < request.Count; i++)
            {
                var angle = request.GetAngleOffset(i);
                if (request.Deviation > 0f)
                {
                    angle += _world.Context.Rng.NextFloat(-request.Deviation, request.Deviation);
                }

                var direction = Quaternion.AngleAxis(angle, Vector3.up) * baseDirection;
                Launch(request.Projectiles[i], request.Spec, origin, direction, request.IgnoreUnit);
            }
        }

        /// <summary>
        /// 规则核心请求一次范围效果:查出圆内的单位,各结算一次(伤害、状态、友伤规则都在规则核心),
        /// 击退方向取"从圆心指向目标"。
        /// </summary>
        private void OnAreaEffectRequest(AreaEffectRequest request)
        {
            var anchor = CombatWorld.ActorOf(request.Anchor == EffectAnchor.Unit ? request.AnchorUnit : request.Owner);
            if (anchor == null)
            {
                return;
            }

            // 圆是贴在活动平面上的范围:借用判定查询的"张角 360 度的扇形",竖直方向取缺省的判定高度。
            var center = anchor.Position;
            var circle = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = request.Radius, Angle = 360f };
            var pose = new AttackPose(center, anchor.Center, Vector3.forward, Vector3.forward);
            _world.HitQuery.Collect(circle, pose, null, _areaCandidates);
            var applied = 0;
            for (var i = 0; i < _areaCandidates.Count; i++)
            {
                var target = _areaCandidates[i].Actor;
                if (target == null || target.IsDead)
                {
                    continue;
                }

                var result = request.ApplyTo(target.Unit);
                if (result == null)
                {
                    continue;
                }

                var direction = target.Position - center;
                direction.y = 0f;
                _world.Deliver(result, target.Center, direction);
                if (result.Outcome != HitOutcome.IgnoredFriendly && result.Outcome != HitOutcome.NoEffect)
                {
                    applied++;
                }
            }

            _areaCandidates.Clear();

            // 范围效果的外观:一圈扩散的环。颜色按表现标识(冲击波、火焰、冰霜),没有登记时不分种类。
            var preset = ProjectileVisuals.FindArea(request.Visual);
            var color = preset != null ? preset.Color : new Color(0.9f, 0.9f, 0.9f);
            if (preset == null && !string.IsNullOrEmpty(request.Visual) && _reportedVisuals.Add("area:" + request.Visual))
            {
                Debug.Log($"[Shards] 范围效果的表现标识 \"{request.Visual}\" 还没有绑定外观,先用占位表现。");
            }
            AreaEffectVisual.Create(transform, center, request.Radius, ProjectileVisuals.Tint(color, request.Owner), "Area Effect " + (string.IsNullOrEmpty(request.Visual) ? "generic" : request.Visual));
            AreaVisualCount++;
            ReportVisual(request.Visual);
            AreaEffectApplied?.Invoke(request, center, applied);
        }

        /// <summary>
        /// 规则核心请求一次落在瞄准处的范围效果(WP-07 法杖蓄力松开):圆心取发起者当前视角档位的瞄准落点。
        /// </summary>
        private void OnPointAreaRequest(PointAreaRequest request)
        {
            var owner = CombatWorld.ActorOf(request.Owner);
            if (owner == null)
            {
                return;
            }

            var center = new Vector3(owner.Aim.TargetPoint.x, owner.Position.y, owner.Aim.TargetPoint.z);
            ApplyCircle(request, center, request.Radius, request.Owner, request.Visual);
        }

        private void ApplyCircle(PointAreaRequest request, Vector3 center, float radius, CombatUnit source, string visual)
        {
            var circle = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = radius, Angle = 360f };
            var pose = new AttackPose(center, center + Vector3.up * 0.1f, Vector3.forward, Vector3.forward);
            _world.HitQuery.Collect(circle, pose, null, _areaCandidates);
            for (var i = 0; i < _areaCandidates.Count; i++)
            {
                var target = _areaCandidates[i].Actor;
                if (target == null || target.IsDead)
                {
                    continue;
                }

                var result = request.ApplyTo(target.Unit);
                if (result == null)
                {
                    continue;
                }

                var direction = target.Position - center;
                direction.y = 0f;
                _world.Deliver(result, target.Center, direction);
            }

            _areaCandidates.Clear();
            SpawnAreaVisual(center, radius, visual, source);
        }

        private void OnAreaFieldStarted(AreaFieldStartedEvent evt)
        {
            var owner = CombatWorld.ActorOf(evt.Owner);
            if (owner == null || evt.Radius <= 0f)
            {
                return;
            }

            Vector3 point = evt.PlaceAtAim ? owner.Aim.TargetPoint : owner.Position;
            var center = new Vector3(point.x, owner.Position.y, point.z);
            var preset = ProjectileVisuals.FindArea(evt.Visual);
            var color = preset != null ? preset.Color : new Color(0.72f, 0.55f, 1f);
            var visual = AreaFieldVisual.Create(transform, center, evt.Radius, ProjectileVisuals.Tint(color, evt.Owner),
                "Area Field " + (string.IsNullOrEmpty(evt.Visual) ? "generic" : evt.Visual));
            if (_areaFields.TryGetValue(evt.FieldId, out var existing))
            {
                if (existing.Visual != null) Destroy(existing.Visual.gameObject);
            }

            _areaFields[evt.FieldId] = new ActiveAreaField { Center = center, Radius = evt.Radius, Owner = evt.Owner, Visual = visual };
            ReportVisual(evt.Visual);
        }

        private void OnAreaFieldTick(AreaFieldTickRequest request)
        {
            if (!_areaFields.TryGetValue(request.FieldId, out var field))
            {
                return;
            }

            var circle = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = request.Radius > 0f ? request.Radius : field.Radius, Angle = 360f };
            var pose = new AttackPose(field.Center, field.Center + Vector3.up * 0.1f, Vector3.forward, Vector3.forward);
            _world.HitQuery.Collect(circle, pose, null, _areaCandidates);
            for (var i = 0; i < _areaCandidates.Count; i++)
            {
                var target = _areaCandidates[i].Actor;
                if (target == null || target.IsDead)
                {
                    continue;
                }

                var result = request.ApplyTo(target.Unit);
                if (result == null)
                {
                    continue;
                }

                var direction = target.Position - field.Center;
                direction.y = 0f;
                _world.Deliver(result, target.Center, direction);
            }

            _areaCandidates.Clear();

            // 每一跳给一圈扩散提示,让法阵的持续伤害有可读的节拍。
            var preset = ProjectileVisuals.FindArea(request.Visual);
            var color = preset != null ? preset.Color : new Color(0.72f, 0.55f, 1f);
            AreaEffectVisual.Create(transform, field.Center, circle.Radius, ProjectileVisuals.Tint(color, field.Owner), "Area Field Tick");
            AreaVisualCount++;
        }

        private void OnAreaFieldEnded(AreaFieldEndedEvent evt)
        {
            if (_areaFields.TryGetValue(evt.FieldId, out var field))
            {
                if (field.Visual != null) Destroy(field.Visual.gameObject);
                _areaFields.Remove(evt.FieldId);
            }
        }

        private void SpawnAreaVisual(Vector3 center, float radius, string visual, CombatUnit source)
        {
            var preset = ProjectileVisuals.FindArea(visual);
            var color = preset != null ? preset.Color : new Color(0.9f, 0.9f, 0.9f);
            if (preset == null && !string.IsNullOrEmpty(visual) && _reportedVisuals.Add("area:" + visual))
            {
                Debug.Log($"[Shards] 范围效果的表现标识 \"{visual}\" 还没有绑定外观,先用占位表现。");
            }

            AreaEffectVisual.Create(transform, center, radius, ProjectileVisuals.Tint(color, source),
                "Area Effect " + (string.IsNullOrEmpty(visual) ? "generic" : visual));
            AreaVisualCount++;
        }

        private sealed class ActiveAreaField
        {
            public Vector3 Center;
            public float Radius;
            public CombatUnit Owner;
            public AreaFieldVisual Visual;
        }

        private Projectile CreatePooled()
        {
            var body = PrimitiveKit.Create(PrimitiveType.Sphere, $"Projectile {CreatedCount + 1}", transform, Vector3.zero, Vector3.one, _config.NeutralColor, solid: false);
            var projectile = body.AddComponent<Projectile>();
            projectile.Visual = body.GetComponent<Renderer>();
            projectile.Visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            body.SetActive(false);
            _touched.Add(projectile, new HashSet<CombatUnit>());
            CreatedCount++;
            return projectile;
        }

        /// <summary>
        /// 按 <see cref="ProjectileSpec.Visual"/> 换成对应的外观(任务 8.8):剑气是横着的斩击、飞刃是细长的刃、蓄能弹是粗弹,
        /// 颜色还会被玩家当前的附魔染成火焰或冰霜色。没有登记的外观退回占位表现——按阵营上色的小球,大小跟着判定半径。
        /// </summary>
        private void ApplyVisual(Projectile projectile)
        {
            var radius = Mathf.Max(projectile.Spec.Radius, _config.VisualMinRadius);
            var visual = projectile.Spec.Visual;
            var preset = ProjectileVisuals.Find(visual);
            if (preset == null)
            {
                projectile.transform.localScale = Vector3.one * (radius * 2f);
                projectile.SpinDegreesPerSecond = 0f;
                var slot = (int)projectile.Faction;
                if (slot < 0 || slot >= _materials.Length)
                {
                    slot = (int)Faction.Neutral;
                }

                if (_materials[slot] == null)
                {
                    // 与展示场景共用色表，材质由本池独占并在 OnDestroy 中释放。弹反后重新按阵营绑定。
                    if (projectile.Faction == Faction.Enemy)
                    {
                        var hostile = new Material(ShardsShaders.ReadabilitySolid) { name = "Hostile projectile" };
                        hostile.SetFloat(ReadabilityKit.RoleId, (int)ReadabilityRole.HostileProjectile);
                        // 小弹丸的深色外壳在暗地面上会吞掉轮廓，保留亮色本体到边缘。
                        hostile.SetFloat("_OutlineWidth", 1.5f);
                        _materials[slot] = hostile;
                    }
                    else _materials[slot] = PrimitiveKit.CreateMaterial(ColorOf((Faction)slot));
                }

                projectile.Visual.sharedMaterial = _materials[slot];
                return;
            }

            // 外观尺寸跟着判定半径与表现标识一起缩放:半径大的蓄能弹看起来就是粗的一发。
            projectile.transform.localScale = Vector3.Scale(Vector3.one * (radius * 2f), preset.Scale);
            projectile.SpinDegreesPerSecond = preset.SpinDegreesPerSecond;
            projectile.Visual.sharedMaterial = VisualMaterial(visual, preset.Color, projectile.State.Owner);
        }

        /// <summary>一种表现标识一份材质;附魔会染玩家打出的那些,所以按"标识 + 元素"分开存。</summary>
        private Material VisualMaterial(string visual, Color color, CombatUnit owner)
        {
            var tinted = ProjectileVisuals.Tint(color, owner);
            var key = visual + "|" + ColorUtility.ToHtmlStringRGB(tinted);
            if (_visualMaterials.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }

            var material = CombatMaterialFor(tinted);
            _visualMaterials[key] = material;
            return material;
        }

        private static Material CombatMaterialFor(Color color)
        {
            return Shards.Game.Weapons.CombatVisualKit.CreateMaterial(color);
        }

        private Color ColorOf(Faction faction)
        {
            switch (faction)
            {
                case Faction.Player: return _config.PlayerColor;
                case Faction.Enemy: return _config.EnemyColor;
                default: return _config.NeutralColor;
            }
        }

        /// <summary>表现绑定缺失时用占位表现并打一次日志,不报错(design.md D4)。</summary>
        private void ReportVisual(string visual)
        {
            if (string.IsNullOrEmpty(visual) || ProjectileVisuals.Find(visual) != null)
            {
                return;
            }

            if (_reportedVisuals.Add(visual))
            {
                Debug.Log($"[Shards] 表现标识 \"{visual}\" 还没有绑定外观,先用占位表现。");
            }
        }

        private void OnDestroy()
        {
            _subscriptions?.Revoke();
            if (_world != null)
            {
                _world.RemoveTickable(this);
            }

            foreach (var material in _materials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            foreach (var material in _visualMaterials.Values)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            _visualMaterials.Clear();
        }
    }
}
