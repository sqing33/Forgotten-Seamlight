using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Enemies;
using Shards.Game.Combat;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Projectiles;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>敌人在行为状态机里的位置(design.md D11)。</summary>
    public enum EnemyState
    {
        /// <summary>刚出现:会移动,但出现保护时间内不发动攻击。</summary>
        Spawn = 0,

        /// <summary>接近玩家。</summary>
        Approach = 1,

        /// <summary>就位:在出手距离或想要保持的距离上等待。</summary>
        Hold = 2,

        /// <summary>起手:预警正在显示,攻击还没生效。拿着出手令牌。</summary>
        Windup = 3,

        /// <summary>生效窗口:攻击正在结算。</summary>
        Attacking = 4,

        /// <summary>收招。</summary>
        Recovery = 5,

        /// <summary>出招后的间隙:可以被打,不会再次出手。</summary>
        Gap = 6,

        /// <summary>硬直或被冻结。</summary>
        Staggered = 7,

        /// <summary>已被击败。</summary>
        Dead = 8,
        PhaseChange = 9,
    }

    /// <summary>
    /// 一个敌人在场景里的行为(任务 9.3、9.5,design.md D11):生命、韧性与硬直、受伤后的生命条事件、
    /// 接在位移入口上的移动、以及固定的状态机骨架。
    /// <list type="bullet">
    /// <item>状态机的固定环节由这里负责,敌人数据绕不过去:出现后 1 秒内不攻击、出招后的一段间隙、
    /// 起手前必须拿到出手令牌、攻击的起手时长不短于预警下限。</item>
    /// <item>起手时显示 <see cref="EnemyWarningSystem"/> 的贴地预警,生效窗口里按时间轴的判定形状结算近战,
    /// 或按数据发射投射物。</item>
    /// <item>被硬直、冻结或死亡时当前的预警与令牌立即收回;被击败后关掉碰撞体、倒下并移除。</item>
    /// </list>
    /// 由 <see cref="EnemyCombatDirector"/> 在受缩放的游戏时间里推进(暂停时整个房间停住)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class EnemyActor : MonoBehaviour
    {
        private readonly List<HitCandidate> _candidates = new List<HitCandidate>();
        private EnemyContext _context;
        private AttackRunner _attack;
        private EnemyAttackDef _currentAttack;
        private EnemyWarning _warning;
        private EnemySilhouette _silhouette;
        private EnemyNavigator _navigator;
        private BossVisual _bossVisual;
        private Vector3 _attackPlanarDirection;
        private Vector3 _attackAimDirection;
        private Vector3 _groundTarget;
        private float _gapRemaining;
        private float _flashUntil;
        private float _deathTimer;
        private Vector3 _deathPosition;
        private Quaternion _deathRotation;
        private EffectScope _subscriptions;
        private bool _staggered;
        private bool _fired;
        private float _age;
        private bool _activeEntered;

        /// <summary>一次攻击开始(起手),已经拿到令牌并显示预警。</summary>
        public event Action<EnemyActor, EnemyAttackDef> AttackBegan;

        /// <summary>一次攻击结束(收招走完、被打断或取消),间隙从这里开始计算。</summary>
        public event Action<EnemyActor, EnemyAttackDef> AttackFinished;

        /// <summary>生命因受伤而变化;第一次受伤时 <see cref="HealthBarVisible"/> 变成真(生命条由任务 12.4 画)。</summary>
        public event Action<EnemyActor, float> HealthChanged;

        /// <summary>被击败;之后倒下的表现由自己完成。</summary>
        public event Action<EnemyActor> Defeated;

        public EnemyDef Def { get; private set; }

        public CombatActor Actor { get; private set; }

        public CombatUnit Unit => Actor != null ? Actor.Unit : null;

        public EnemyNavigator Navigator => _navigator;

        public EnemyState State { get; private set; }

        /// <summary>当前这一次攻击的状态机;还没开始过攻击时也已经存在。</summary>
        public AttackRunner Attack => _attack;

        /// <summary>当前选中的攻击数据;不在攻击时为上一次的攻击。</summary>
        public EnemyAttackDef CurrentAttack => _currentAttack;

        /// <summary>正在显示的预警;不在起手或攻击时为上一次的(已经结束)。</summary>
        public EnemyWarning CurrentWarning => _warning;

        /// <summary>出现时的墙上时间(诊断与日志用;不参与规则计时)。</summary>
        public float SpawnedAt { get; private set; }

        /// <summary>出现之后经过的受缩放游戏时间(秒);暂停时不会前进,出现保护按它计时。</summary>
        public float Age => _age;

        /// <summary>受伤之后为真:敌人需要显示生命条(任务 12.4)。</summary>
        public bool HealthBarVisible { get; private set; }

        public float HealthFraction => Unit != null && Unit.MaxHealth > 0f ? Mathf.Clamp01(Unit.Health / Unit.MaxHealth) : 0f;

        /// <summary>是否正处在"起手或攻击"里:这两个状态占着一个出手令牌。</summary>
        public bool IsCommitted => State == EnemyState.Windup || State == EnemyState.Attacking;

        public bool IsDead => State == EnemyState.Dead;

        /// <summary>脚底位置。</summary>
        public Vector3 Position => transform.position;

        /// <summary>身体中心(瞄准与命中点用它)。</summary>
        public Vector3 Center => Actor != null ? Actor.Center : transform.position;

        public float DistanceToPlayer
        {
            get
            {
                var player = _context?.Player;
                if (player == null)
                {
                    return float.PositiveInfinity;
                }

                var toPlayer = player.Position - transform.position;
                toPlayer.y = 0f;
                return toPlayer.magnitude;
            }
        }

        /// <summary>出手位置(远程攻击从这里发射)。</summary>
        public Vector3 AimOrigin => transform.position + Vector3.up * (_context != null ? _context.Config.AimHeight : 1.2f);

        internal void Initialize(EnemyContext context, EnemyDef def, CombatActor actor, EnemySilhouette silhouette, EnemyNavigator navigator,
            EnemyStats stats, int packId, EnemyActor summoner)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            Def = def ?? throw new ArgumentNullException(nameof(def));
            Actor = actor ?? throw new ArgumentNullException(nameof(actor));
            _silhouette = silhouette;
            _navigator = navigator;
            _attack = new AttackRunner(actor.Unit);
            _subscriptions = new EffectScope(this, context.World.Bus);
            _subscriptions.Subscribe<AttackPhaseChangedEvent>(OnAttackPhaseChanged);
            InitializeTraits(stats, packId, summoner);
            if (IsBoss) _bossVisual = GetComponentInChildren<BossVisual>();
            InitializeInk();
            Actor.AimSource = ProvideAim;
            Actor.Damaged += OnDamaged;
            Actor.Died += OnDied;
            SpawnedAt = Time.time;
            _age = 0f;
            State = EnemyState.Spawn;
        }

        /// <summary>按受缩放的游戏时间推进一步。由房间的敌人调度器调用。</summary>
        public void Tick(float deltaTime)
        {
            if (State == EnemyState.Dead)
            {
                TickDeath(deltaTime);
                return;
            }

            if (!(deltaTime > 0f) || Unit == null)
            {
                return;
            }

            // 出现保护、硬直恢复等按这个受缩放的游戏时间算,不读 Time.time,暂停不会消耗它们。
            _age += deltaTime;

            if (Unit.IsDead)
            {
                Die();
                return;
            }

            TickBehaviour(deltaTime);
            _ink?.Pose(this);
            _bossVisual?.Pose(this, _transitionRemaining);
        }

        private void TickBehaviour(float deltaTime)
        {
            if (TickTraits(deltaTime)) return;

            // 硬直、冻结:动作已经被规则核心打断,这里收回预警和令牌,等恢复。
            if (!Unit.CanAct)
            {
                if (!_staggered)
                {
                    EnterStagger();
                }

                return;
            }

            if (_staggered)
            {
                // 硬直结束后先缓一小段再考虑出手,不接着贴脸打。
                _staggered = false;
                _gapRemaining = Mathf.Max(_gapRemaining, 0.2f);
                State = EnemyState.Gap;
            }

            if (_attack.IsRunning)
            {
                TickAttack(deltaTime);
                return;
            }

            if (_currentAttack != null)
            {
                FinishAttack();
            }

            if (_gapRemaining > 0f)
            {
                _gapRemaining = Mathf.Max(0f, _gapRemaining - deltaTime);
            }

            MoveTowardPlayer(deltaTime);
            if (CanStartAttack())
            {
                StartAttack();
            }
        }

        /// <summary>立刻移除(清房、换房间)。</summary>
        public void Despawn()
        {
            if (this != null && gameObject != null)
            {
                ReleaseTraits();
                AbandonAttack();
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
        }

        private void TickAttack(float deltaTime)
        {
            var wasActive = _attack.IsActiveWindow;
            _attack.Tick(deltaTime);

            // 生效窗口可能短于一帧(射手是瞬时的):进入过就要结算一次,不能只看推进之后还在不在。
            var activeNow = _activeEntered || wasActive || _attack.Phase == AttackPhase.Active;
            if (_activeEntered && _chainStroke && _context.Player != null)
                _oldPosition = _context.Player.Center;
            _activeEntered = false;
            if (activeNow)
            {
                State = EnemyState.Attacking;
                if (EnemyAttackGeometry.DeliveryOf(_currentAttack) == EnemyWarningDelivery.Ranged)
                {
                    if (!_fired)
                    {
                        FireProjectiles();
                        _fired = true;
                    }
                }
                else if (_currentAttack.Delivery == EnemyAttackDelivery.Charge)
                {
                    TickCharge(deltaTime);
                }
                else
                {
                    if (!_fired && _currentAttack.Aim == EnemyAttackAim.Wind)
                    {
                        _fired = true;
                        _context.Director.RequestGust();
                    }
                    QueryMeleeHits();
                }
            }

            switch (_attack.Phase)
            {
                case AttackPhase.None:
                    FinishAttack();
                    break;

                case AttackPhase.Windup:
                    State = EnemyState.Windup;
                    break;

                case AttackPhase.Active:
                    State = EnemyState.Attacking;
                    break;

                case AttackPhase.Recovery:
                    // 生效窗口结束:令牌还回去,别的敌人可以开始起手。
                    if (State != EnemyState.Recovery)
                    {
                        State = EnemyState.Recovery;
                        _context.Tokens.Release(this);
                    }

                    break;
            }
        }

        /// <summary>起手开始:拿令牌、锁朝向、显示预警、启动时间轴。任何一步不成立都完整回滚。</summary>
        private void StartAttack(Vector3? oldPosition = null)
        {
            var player = _context.Player;
            if (player == null)
            {
                return;
            }

            var attack = oldPosition.HasValue ? Def.FindAttack("retrace") : SelectAttack(DistanceToPlayer);
            if (attack == null)
            {
                return;
            }

            var aimOrigin = AimOrigin;
            var toPlayer = (oldPosition ?? player.Center) - aimOrigin;
            var aimDirection = toPlayer.sqrMagnitude > 1e-6f ? toPlayer.normalized : transform.forward;
            var planar = new Vector3(aimDirection.x, 0f, aimDirection.z);
            if (planar.sqrMagnitude < 1e-4f)
            {
                planar = transform.forward;
            }

            planar.Normalize();

            if (attack.Aim == EnemyAttackAim.Wind)
            {
                var wind = _context.Director.WindDirection?.Invoke() ?? Vector3.zero;
                wind.y = 0f;
                if (wind.sqrMagnitude > 1e-6f) planar = wind.normalized;
                aimDirection = planar;
            }

            Vector3? groundTarget = null;
            if (attack.Aim == EnemyAttackAim.Ground)
            {
                // 抛射范围攻击落在起手时玩家所在的地面点,玩家走开就能躲开。
                var foot = player.Position;
                groundTarget = new Vector3(foot.x, Position.y, foot.z);
            }

            // 越肩与第一人称下,画面外的近战敌人用更小的令牌池。
            var offscreenMelee = EnemyAttackGeometry.DeliveryOf(attack) != EnemyWarningDelivery.Ranged
                                 && _context.Warnings.IsOffscreen(Actor.Center);
            if (!_context.Tokens.TryAcquire(this, offscreenMelee))
            {
                return;
            }

            _navigator.Stop();
            transform.rotation = Quaternion.LookRotation(planar, Vector3.up);

            // 起手时长抬到系统的预警下限;预警显示的时长与实际起手是同一个值。
            var windup = Mathf.Max(attack.Timeline.Windup * (Phase?.WindupScale ?? 1f) * SwiftWindupScale, _context.Warnings.MinimumDuration);
            var request = EnemyAttackGeometry.BuildWarning(attack, Actor, Position, planar, _context.Config.AimHeight, windup, groundTarget);
            if (IsBoss) request.MarkerPosition = Position + Vector3.up * 4.15f;
            var timeline = EnemyAttackGeometry.WithWindup(attack.Timeline, windup);
            if (_ink != null) PrepareInk(attack, timeline, aimDirection, ref request);
            _warning = _context.Warnings.Show(request);
            if (_ink != null && request.Shape == EnemyWarningShape.Line) _ink.DrawEdges(_warning);

            if (!_attack.Start(timeline))
            {
                _warning.Cancel();
                _warning = null;
                _context.Tokens.Release(this);
                return;
            }

            _currentAttack = attack;
            _chargeDistance = 0f;
            if (IsBoss) _nextAttack = (Phase.Attacks.IndexOf(attack.Id) + 1) % Phase.Attacks.Count;
            _attackPlanarDirection = planar;
            _attackAimDirection = aimDirection;
            if (groundTarget.HasValue) _groundTarget = groundTarget.Value;
            _fired = false;
            _activeEntered = false;
            State = EnemyState.Windup;
            AttackBegan?.Invoke(this, attack);
        }

        private void FinishAttack()
        {
            var attack = _currentAttack;
            _currentAttack = null;
            _fired = false;
            if (_warning != null)
            {
                _warning.Cancel();
                _warning = null;
            }

            _context.Tokens.Release(this);
            _gapRemaining = attack != null ? Mathf.Max(0f, attack.Gap * (Phase?.GapScale ?? 1f) * SwiftGapScale) : 0f;
            State = EnemyState.Gap;
            if (attack != null)
            {
                var oldPosition = _oldPosition;
                _oldPosition = null;
                AttackFinished?.Invoke(this, attack);
                if (oldPosition.HasValue && isActiveAndEnabled && _attack.LastEndReason == AttackEndReason.Completed
                    && State == EnemyState.Gap && Unit.CanAct && _context.Player != null && !_context.Player.IsDead)
                    StartAttack(oldPosition);
            }
        }

        /// <summary>打断当前攻击:收回预警与令牌,不算出招完成,所以不留间隙。</summary>
        private void AbandonAttack()
        {
            if (_warning != null)
            {
                _warning.Cancel();
                _warning = null;
            }

            _oldPosition = null;
            _attack?.Interrupt(IsDead ? InterruptReason.Death : InterruptReason.Stagger);
            _currentAttack = null;
            _fired = false;
            if (_context != null)
            {
                _context.Tokens.Release(this);
            }
        }

        private void QueryMeleeHits(HitShapeDef swept = null, Vector3? from = null)
        {
            var shape = swept ?? (_ink != null ? _attack.Def.Shape : _currentAttack.Timeline.Shape);
            var pose = _currentAttack.Aim == EnemyAttackAim.Ground
                ? new AttackPose(_groundTarget, _groundTarget + Vector3.up * 0.1f, Vector3.forward, Vector3.forward)
                : new AttackPose(from ?? Position, AimOrigin, _attackAimDirection, _attackPlanarDirection);
            _context.World.HitQuery.Collect(shape, pose, Actor, _candidates);
            for (var i = 0; i < _candidates.Count; i++)
            {
                var target = _candidates[i].Actor;
                if (target == null || target.IsDead || !_attack.TryRegisterHit(target.Unit))
                {
                    continue;
                }

                var direction = _currentAttack.Aim == EnemyAttackAim.Wind || swept != null
                    ? _attackPlanarDirection : target.Position - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude < 1e-6f)
                {
                    direction = _attackPlanarDirection;
                }

                var hit = _attack.CreateHit(target.Unit, _currentAttack.Damage, AttackKind.Melee, AttackAction.None);
                _context.World.ResolveHit(hit, _candidates[i].Point, direction);
            }

            _candidates.Clear();
        }

        private void FireProjectiles()
        {
            var data = _currentAttack.Projectile;
            if (data == null)
            {
                return;
            }

            var count = Mathf.Max(1, data.Count);
            var spec = new ProjectileSpec
            {
                Speed = data.Speed,
                Range = data.Speed * data.Lifetime,
                Radius = data.Radius,
                Pierce = 0,
                Motion = ProjectileMotion.Straight,
            };

            for (var i = 0; i < count; i++)
            {
                var offset = count > 1 ? Mathf.Lerp(-data.Spread * 0.5f, data.Spread * 0.5f, i / (float)(count - 1)) : 0f;
                var direction = Quaternion.AngleAxis(offset, Vector3.up) * _attackAimDirection;
                var state = new ProjectileState(Unit, _attack.AttackId)
                {
                    BaseDamage = _currentAttack.Damage * _currentAttack.Timeline.DamageScale,
                    Stagger = _currentAttack.Timeline.Stagger,
                    Knockback = _currentAttack.Timeline.Knockback,
                    Parryable = _currentAttack.Timeline.Parryable,
                    Kind = AttackKind.Ranged,
                    Action = AttackAction.None,
                    CanCrit = false,
                };
                _context.Projectiles.Launch(state, spec, AimOrigin, direction, Unit);
            }
        }

        private void MoveTowardPlayer(float deltaTime)
        {
            var player = _context.Player;
            if (player == null || player.IsDead)
            {
                _navigator.Stop();
                State = EnemyState.Hold;
                return;
            }

            var toPlayer = player.Position - transform.position;
            toPlayer.y = 0f;
            var distance = toPlayer.magnitude;
            var direction = distance > 1e-4f ? toPlayer / distance : transform.forward;
            FaceTowards(direction, deltaTime);

            var preferred = Def.Movement.PreferredRange;
            if (Def.Attacks[0].Delivery == EnemyAttackDelivery.Charge) preferred = Def.Attacks[0].Range;
            float wantedDistance;
            if (preferred != null)
            {
                // 射手:太近就后退,太远就接近,在想要的距离里站住。
                var maximum = preferred.Max;
                // 墨势只让墨影追得更近，不缩短预警和停笔。
                if (_ink != null && !IsBoss) maximum /= 1f + player.Unit.Stats.Get("world.ink.damageBonus");
                wantedDistance = Mathf.Clamp(distance, preferred.Min, maximum);
                if (Def.Attacks[0].Delivery == EnemyAttackDelivery.Charge && !preferred.Contains(distance))
                    wantedDistance = (preferred.Min + preferred.Max) * 0.5f;
            }
            else
            {
                wantedDistance = StopDistance();
            }

            if (Mathf.Abs(distance - wantedDistance) > _context.Config.StopSlack)
            {
                _navigator.MoveTowards(player.Position - direction * wantedDistance, deltaTime);
                State = EnemyState.Approach;
            }
            else
            {
                _navigator.Stop();
                State = EnemyState.Hold;
            }
        }

        /// <summary>
        /// 不带 preferredRange 的敌人(追击者)停在出手距离以内:取判定形状够得到的距离与攻击距离下限的较小者,
        /// 再留两成余量,避免停在范围边缘而永远选不到攻击。
        /// </summary>
        private float StopDistance()
        {
            var reach = float.MaxValue;
            if (Def.Attacks != null)
            {
                for (var i = 0; i < Def.Attacks.Count; i++)
                {
                    var attack = Def.Attacks[i];
                    var shape = attack.Timeline.Shape;
                    if (shape != null)
                    {
                        reach = Mathf.Min(reach, shape.Reach);
                    }

                    if (attack.Range != null)
                    {
                        reach = Mathf.Min(reach, attack.Range.Max);
                    }
                }
            }

            if (reach == float.MaxValue)
            {
                reach = 2f;
            }

            return Mathf.Max(0.8f, reach * 0.8f);
        }

        private void FaceTowards(Vector3 direction, float deltaTime)
        {
            var planar = new Vector3(direction.x, 0f, direction.z);
            if (planar.sqrMagnitude < 1e-6f)
            {
                return;
            }

            var target = Quaternion.LookRotation(planar.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, _context.Config.TurnSpeed * deltaTime);
        }

        private bool CanStartAttack()
        {
            if (_gapRemaining > 0f)
            {
                return false;
            }

            if (_age < _context.Config.SpawnProtection)
            {
                return false;
            }

            var player = _context.Player;
            if (player == null || player.IsDead)
            {
                return false;
            }

            return true;
        }

        /// <summary>按距离与权重挑一种攻击;都不在距离内时为 null。</summary>
        private EnemyAttackDef SelectAttack(float distance)
        {
            if (IsBoss)
            {
                // 按阶段表轮换,跳过当前距离不可用的招式。只有成功起手才消耗顺序。
                for (var i = 0; i < Phase.Attacks.Count; i++)
                {
                    var candidate = Def.FindAttack(Phase.Attacks[(_nextAttack + i) % Phase.Attacks.Count]);
                    if (_ink != null && candidate.Id == "retrace") continue; // 只在直划完成后接续。
                    if (candidate.Range == null || candidate.Range.Contains(distance)) return candidate;
                }
                return null;
            }

            var attacks = Def.Attacks;
            if (attacks == null || attacks.Count == 0)
            {
                return null;
            }

            var total = 0f;
            for (var i = 0; i < attacks.Count; i++)
            {
                if (attacks[i] != null && (attacks[i].Range == null || attacks[i].Range.Contains(distance)))
                {
                    total += Mathf.Max(0f, attacks[i].Weight);
                }
            }

            if (total <= 0f)
            {
                return null;
            }

            var roll = _context.World.Context.Rng.NextFloat(0f, total);
            EnemyAttackDef last = null;
            for (var i = 0; i < attacks.Count; i++)
            {
                var attack = attacks[i];
                if (attack == null || (attack.Range != null && !attack.Range.Contains(distance)))
                {
                    continue;
                }

                last = attack;
                roll -= Mathf.Max(0f, attack.Weight);
                if (roll <= 0f)
                {
                    return attack;
                }
            }

            return last;
        }

        private void EnterStagger()
        {
            _staggered = true;
            State = EnemyState.Staggered;
            AbandonAttack();
            _navigator.Stop();
        }

        private void OnDamaged(HitResult result)
        {
            if (State == EnemyState.Dead)
            {
                return;
            }

            if (IsBoss && !Unit.IsDead) CheckPhase();
            _ink?.Reveal();
            HealthBarVisible = true;
            HealthChanged?.Invoke(this, HealthFraction);
            if (_silhouette.BodyRenderer != null)
            {
                if (_bossVisual != null) _bossVisual.SetFlash(true);
                else _silhouette.BodyRenderer.SetPropertyBlock(_flash);
                _flashUntil = Time.time + _context.Config.HitFlash;
            }
        }

        private void OnDied(CombatActor actor) => Die();

        private void Die()
        {
            if (State == EnemyState.Dead)
            {
                return;
            }

            State = EnemyState.Dead;
            ReleaseTraits();
            AbandonAttack();
            _navigator.Stop();
            HealthBarVisible = false;
            if (_silhouette.BodyCollider != null)
            {
                _silhouette.BodyCollider.enabled = false;
            }

            _bossVisual?.HideBoundary();
            if (IsBoss) _ink?.Pose(this);
            _deathPosition = transform.position;
            _deathRotation = transform.rotation;
            _deathTimer = 0f;
            Defeated?.Invoke(this);
        }

        private void TickDeath(float deltaTime)
        {
            _deathTimer += Mathf.Max(0f, deltaTime);
            var duration = Mathf.Max(0.01f, _context.Config.DeathDuration);
            var t = Mathf.Clamp01(_deathTimer / duration);
            transform.position = _context.Displacement.ResolvePosition(_deathPosition + Vector3.down * (_context.Config.DeathSink * t));
            transform.rotation = _deathRotation * Quaternion.Euler(-78f * t, 0f, 0f);
            if (_deathTimer >= duration + _context.Config.DeathLinger)
            {
                Destroy(gameObject);
            }
        }

        private AimState ProvideAim()
        {
            var origin = AimOrigin;
            var player = _context.Player;
            var target = player != null ? player.Center : origin + transform.forward * 5f;
            var direction = target - origin;
            if (direction.sqrMagnitude < 1e-6f)
            {
                direction = transform.forward;
            }

            direction.Normalize();
            return new AimState(origin, direction, origin + direction * 5f);
        }

        private void OnAttackPhaseChanged(AttackPhaseChangedEvent evt)
        {
            if (ReferenceEquals(evt.Attack, _attack) && evt.Current == AttackPhase.Active)
            {
                _activeEntered = true;
            }
        }

        private void Update()
        {
            if (_flashUntil > 0f && Time.time >= _flashUntil)
            {
                _flashUntil = 0f;
                if (_silhouette.BodyRenderer != null)
                {
                    if (_bossVisual != null) _bossVisual.SetFlash(false);
                    else if (_ink != null) _ink.RestoreInk();
                    else _silhouette.BodyRenderer.SetPropertyBlock(null);
                }
            }
        }

        private void OnDestroy()
        {
            ReleaseTraits();
            if (Actor != null)
            {
                Actor.Damaged -= OnDamaged;
                Actor.Died -= OnDied;
            }

            _navigator?.Stop();
            if (_context != null)
            {
                _context.Tokens.Release(this);
            }
        }
    }
}
