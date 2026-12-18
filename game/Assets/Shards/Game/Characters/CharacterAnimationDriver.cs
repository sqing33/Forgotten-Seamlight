using System;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Weapons;
using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>动画驱动读的移动状态。玩家的来自角色马达;以后有骨骼动画的敌人给出自己的实现即可。</summary>
    public interface ICharacterMotionSource
    {
        /// <summary>水平速度(世界坐标,米/秒)。</summary>
        Vector3 PlanarVelocity { get; }

        /// <summary>竖直速度(米/秒,向上为正)。</summary>
        float VerticalVelocity { get; }

        bool IsGrounded { get; }

        /// <summary>身体正面的水平方向(世界坐标)。</summary>
        Vector3 Facing { get; }
    }

    /// <summary>
    /// 角色的动画驱动(design.md D8):动画只是表现,跟着代码走。
    /// 它听两样东西——移动状态(<see cref="ICharacterMotionSource"/>)和规则核心在事件总线上发出的事件
    /// (攻击的开始、阶段与结束,连击段,开枪,武器技能,闪避,硬直,死亡,格挡与弹反,瞄准,换武)——
    /// 据此决定每一层播哪个动作、播到哪一刻。跟着攻击时间轴的动作不按自己的速度播:剪辑里"出手开始""出手结束"
    /// 两个标记被对齐到时间轴的起手、生效窗口、收招(<see cref="MapAttackTime"/>),所以时间轴调快调慢,动作跟着变,
    /// 而判定与时序从不读动画。
    /// </summary>
    /// <remarks>
    /// 驱动不依赖武器运行时:只要有人在总线上发出这些事件(测试里直接发,任务组 8 的武器运行时到位后由它发),
    /// 对应的动作就会播出来。事件只改这里记着的状态;姿势每帧由状态算出,所以同一帧里先后到达的事件
    /// (例如"攻击开始"之后紧跟"连击第 2 段")不会让画面闪一下。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class CharacterAnimationDriver : MonoBehaviour
    {
        /// <summary>动作之间的过渡时间(秒)。只影响观感,不影响任何判定。</summary>
        private const float ActionFadeIn = 0.06f;
        private const float ActionFadeOut = 0.15f;
        private const float InterruptFade = 0.08f;
        private const float StanceFade = 0.15f;
        private const float LocomotionSmoothing = 12f;

        /// <summary>水平速度低于这个值算站着不动,高于 <see cref="RunFullSpeed"/> 算完全进入跑动。</summary>
        private const float RunStartSpeed = 0.3f;
        private const float RunFullSpeed = 2.5f;

        /// <summary>离地不到这么久就落回地面(下台阶、走过小坎)不播落地动作。</summary>
        private const float MinAirTimeForLanding = 0.15f;

        private static readonly CharacterMotion[] LocomotionMotions =
        {
            CharacterMotion.Idle, CharacterMotion.RunForward, CharacterMotion.RunBackward,
            CharacterMotion.StrafeLeft, CharacterMotion.StrafeRight,
            CharacterMotion.JumpStart, CharacterMotion.Airborne, CharacterMotion.Land,
        };

        private readonly float[] _locomotionWeights = new float[LocomotionMotions.Length];
        private readonly float[] _locomotionTargets = new float[LocomotionMotions.Length];

        private CharacterModel _model;
        private CharacterAnimationGraph _graph;
        private CombatUnit _unit;
        private CombatEventBus _bus;
        private ICharacterMotionSource _motion;
        private Func<float> _dodgeProgress;

        // 移动层。
        private float _idleTime;
        private float _runPhase;
        private float _airTime;
        private float _jumpStartTime;
        private float _landTime;
        private bool _wasGrounded = true;
        private bool _jumpedOff;
        private bool _landing;

        // 动作层:事件写进来的状态。
        private AttackRunner _attack;
        private long _attackId;
        private CharacterMotion _attackMotion;
        private bool _dodging;
        private bool _dodgeDirectionKnown;
        private CharacterMotion _dodgeMotion = CharacterMotion.DodgeBackward;
        private bool _staggered;
        private float _staggerElapsed;
        private float _staggerDuration;
        private bool _dead;
        private float _deathTime;
        private bool _aiming;
        private bool _specialCharging;
        private CharacterMotion _oneShot;
        private float _oneShotElapsed;
        private float _oneShotDuration;
        private float _guardTime;
        private float _stanceTime;

        /// <summary>手持武器的类别变了(换武完成、拾取、替换)。外观据此更换手里的模型。</summary>
        public event Action<HeldWeaponKind> HeldWeaponChanged;

        /// <summary>当前的持握方式:决定待机时上半身的姿势,以及没有更具体的事件时一次攻击默认播哪种动作。</summary>
        public HeldWeaponKind Stance { get; private set; } = HeldWeaponKind.Sword;

        /// <summary>动作层此刻在播的动作(全身层优先);只有移动时为 <see cref="CharacterMotion.None"/>。</summary>
        public CharacterMotion ActionMotion { get; private set; }

        /// <summary>动作层的剪辑此刻播到哪里(秒)。</summary>
        public float ActionClipTime { get; private set; }

        /// <summary>移动层里权重最大的动作。</summary>
        public CharacterMotion LocomotionMotion { get; private set; } = CharacterMotion.Idle;

        public CharacterAnimationGraph Graph => _graph;

        public CharacterModel Model => _model;

        /// <param name="unit">这个角色在规则核心里的战斗单位:只处理属于它的事件。</param>
        /// <param name="bus">规则核心的事件总线。</param>
        /// <param name="dodgeProgress">
        /// 闪避动作的进度(0 到 1)。时长属于规则,由调用方每次从规则核心现读,这里不保存任何时长。
        /// </param>
        public void Initialize(CharacterModel model, CombatUnit unit, CombatEventBus bus, ICharacterMotionSource motion, Func<float> dodgeProgress)
        {
            _model = model ? model : throw new ArgumentNullException(nameof(model));
            _graph = model.Graph;
            _unit = unit ?? throw new ArgumentNullException(nameof(unit));
            _bus = bus ?? throw new ArgumentNullException(nameof(bus));
            _motion = motion ?? throw new ArgumentNullException(nameof(motion));
            _dodgeProgress = dodgeProgress;

            _bus.Subscribe<AttackStartedEvent>(OnAttackStarted, this);
            _bus.Subscribe<AttackEndedEvent>(OnAttackEnded, this);
            _bus.Subscribe<ComboStageStartedEvent>(OnComboStageStarted, this);
            _bus.Subscribe<ShotFiredEvent>(OnShotFired, this);
            _bus.Subscribe<WeaponSkillUsedEvent>(OnWeaponSkillUsed, this);
            _bus.Subscribe<DodgeStartedEvent>(OnDodgeStarted, this);
            _bus.Subscribe<DodgeEndedEvent>(OnDodgeEnded, this);
            _bus.Subscribe<UnitStaggeredEvent>(OnStaggered, this);
            _bus.Subscribe<UnitRecoveredEvent>(OnRecovered, this);
            _bus.Subscribe<UnitKilledEvent>(OnKilled, this);
            _bus.Subscribe<UnitRevivedEvent>(OnRevived, this);
            _bus.Subscribe<AfterHitEvent>(OnAfterHit, this);
            _bus.Subscribe<GuardBlockedEvent>(OnGuardBlocked, this);
            _bus.Subscribe<ParrySucceededEvent>(OnParrySucceeded, this);
            _bus.Subscribe<AimChangedEvent>(OnAimChanged, this);
            _bus.Subscribe<WeaponSpecialChargeStartedEvent>(OnSpecialChargeStarted, this);
            _bus.Subscribe<WeaponSpecialChargeReleasedEvent>(OnSpecialChargeReleased, this);
            _bus.Subscribe<WeaponSpecialChargeCancelledEvent>(OnSpecialChargeCancelled, this);
            _bus.Subscribe<WeaponSwapStartedEvent>(OnSwapStarted, this);
            _bus.Subscribe<WeaponSwapCompletedEvent>(OnSwapCompleted, this);
            _bus.Subscribe<WeaponSwapCancelledEvent>(OnSwapCancelled, this);
            _bus.Subscribe<HeldWeaponChangedEvent>(OnHeldWeaponChanged, this);

            _dead = unit.IsDead;
            _locomotionWeights[0] = 1f;
            Apply(0f);
        }

        /// <summary>直接设置持握方式(开局发武器、测试)。之后规则核心的"手持武器变了"事件会继续更新它。</summary>
        public void SetStance(HeldWeaponKind kind)
        {
            if (Stance == kind)
            {
                return;
            }

            Stance = kind;
            _stanceTime = 0f;
            HeldWeaponChanged?.Invoke(kind);
        }

        /// <summary>告诉驱动这次闪避朝哪个方向(世界坐标)。方向是空间上的事,由移动控制给出。</summary>
        public void NotifyDodgeDirection(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 1e-6f)
            {
                return;
            }

            _dodgeMotion = DodgeMotionFor(worldDirection.normalized, _motion.Facing);
            _dodgeDirectionKnown = true;
        }

        /// <summary>
        /// 把攻击时间轴此刻的状态换算成剪辑里的时刻(秒):起手对应剪辑开头到"出手开始",生效窗口对应
        /// "出手开始"到"出手结束",收招对应"出手结束"到剪辑末尾。
        /// 时间轴没有起手(例如连射的一枪)时剪辑的起手部分被跳过;生效窗口是瞬时的,出手那一小段就并入收招一起播。
        /// 剪辑没有标记时按整条时间轴的进度等比播放。
        /// </summary>
        public static float MapAttackTime(CharacterMotionClip clip, AttackTimelineDef timeline, AttackPhase phase, float phaseProgress, float recoveryScale = 1f)
        {
            if (clip == null || timeline == null)
            {
                return 0f;
            }

            var length = clip.Length;
            var progress = Mathf.Clamp01(phaseProgress);
            var strikeStart = Mathf.Clamp(clip.StrikeStart, 0f, length);
            var strikeEnd = Mathf.Clamp(clip.StrikeEnd, strikeStart, length);
            if (strikeEnd <= 0f)
            {
                var recovery = timeline.Recovery * Mathf.Max(0f, recoveryScale);
                var total = timeline.Windup + timeline.Active + recovery;
                var elapsed = phase switch
                {
                    AttackPhase.Windup => timeline.Windup * progress,
                    AttackPhase.Active => timeline.Windup + timeline.Active * progress,
                    AttackPhase.Recovery => timeline.Windup + timeline.Active + recovery * progress,
                    _ => 0f,
                };
                return total > 0f ? length * Mathf.Clamp01(elapsed / total) : 0f;
            }

            switch (phase)
            {
                case AttackPhase.Windup:
                    return Mathf.Lerp(0f, strikeStart, progress);
                case AttackPhase.Active:
                    return Mathf.Lerp(strikeStart, strikeEnd, progress);
                case AttackPhase.Recovery:
                    return Mathf.Lerp(timeline.Active > 0f ? strikeEnd : strikeStart, length, progress);
                default:
                    return 0f;
            }
        }

        /// <summary>连击的第几段用哪个动作:终结段单独一个,普通段轮流用三个挥砍。</summary>
        public static CharacterMotion MeleeMotionFor(int stage, bool isFinisher)
        {
            if (isFinisher)
            {
                return CharacterMotion.MeleeFinisher;
            }

            switch (((stage % 3) + 3) % 3)
            {
                case 0: return CharacterMotion.MeleeSwing1;
                case 1: return CharacterMotion.MeleeSwing2;
                default: return CharacterMotion.MeleeSwing3;
            }
        }

        /// <summary>闪避方向(世界坐标)相对身体正面,对应哪个方向的闪避动作。</summary>
        public static CharacterMotion DodgeMotionFor(Vector3 direction, Vector3 facing)
        {
            var forward = Vector3.Dot(direction, facing);
            var right = Vector3.Dot(direction, Vector3.Cross(Vector3.up, facing));
            if (Mathf.Abs(forward) >= Mathf.Abs(right))
            {
                return forward >= 0f ? CharacterMotion.DodgeForward : CharacterMotion.DodgeBackward;
            }

            return right >= 0f ? CharacterMotion.DodgeRight : CharacterMotion.DodgeLeft;
        }

        private void LateUpdate()
        {
            if (_graph == null)
            {
                return;
            }

            Apply(Time.deltaTime);
        }

        private void OnDestroy()
        {
            _bus?.UnsubscribeSource(this);
        }

        /// <summary>按当前状态算出这一帧的姿势。<paramref name="deltaTime"/> 是受缩放的游戏时间:暂停时为零,姿势不动。</summary>
        private void Apply(float deltaTime)
        {
            // 被冻结时整个人定住:动作不前进。
            var dt = _unit.IsFrozen ? 0f : Mathf.Max(0f, deltaTime);

            UpdateLocomotion(dt);
            UpdateAction(dt);
            _graph.Evaluate(dt);
        }

        // ---------------------------------------------------------------- 移动层

        private void UpdateLocomotion(float dt)
        {
            var rig = _model.Rig;
            var velocity = _motion.PlanarVelocity;
            var speed = velocity.magnitude;
            var grounded = _motion.IsGrounded;

            if (grounded)
            {
                if (!_wasGrounded && _airTime >= MinAirTimeForLanding)
                {
                    _landing = true;
                    _landTime = 0f;
                }

                _airTime = 0f;
                _jumpedOff = false;
            }
            else
            {
                if (_wasGrounded)
                {
                    // 离地的那一刻在往上走,就是起跳;否则是走下了边缘,直接进入下落。
                    _jumpedOff = _motion.VerticalVelocity > 0.5f;
                    _jumpStartTime = 0f;
                    _landing = false;
                }

                _airTime += dt;
                _jumpStartTime += dt;
            }

            _wasGrounded = grounded;

            for (var i = 0; i < _locomotionTargets.Length; i++)
            {
                _locomotionTargets[i] = 0f;
            }

            var landSpec = _graph.SpecOf(CharacterMotion.Land);
            if (_landing)
            {
                _landTime += dt;
                if (landSpec == null || _landTime >= landSpec.Length || !grounded)
                {
                    _landing = false;
                }
            }

            if (!grounded)
            {
                var startSpec = _graph.SpecOf(CharacterMotion.JumpStart);
                var starting = _jumpedOff && startSpec != null && _jumpStartTime < startSpec.Length;
                _locomotionTargets[IndexOf(starting ? CharacterMotion.JumpStart : CharacterMotion.Airborne)] = 1f;
            }
            else
            {
                var run = Mathf.InverseLerp(RunStartSpeed, RunFullSpeed, speed);
                if (run > 0f)
                {
                    var direction = velocity / Mathf.Max(speed, 1e-5f);
                    var facing = _motion.Facing;
                    var forward = Vector3.Dot(direction, facing);
                    var right = Vector3.Dot(direction, Vector3.Cross(Vector3.up, facing));
                    var total = Mathf.Abs(forward) + Mathf.Abs(right);
                    if (total > 1e-5f)
                    {
                        _locomotionTargets[IndexOf(CharacterMotion.RunForward)] = run * Mathf.Max(0f, forward) / total;
                        _locomotionTargets[IndexOf(CharacterMotion.RunBackward)] = run * Mathf.Max(0f, -forward) / total;
                        _locomotionTargets[IndexOf(CharacterMotion.StrafeRight)] = run * Mathf.Max(0f, right) / total;
                        _locomotionTargets[IndexOf(CharacterMotion.StrafeLeft)] = run * Mathf.Max(0f, -right) / total;
                    }
                }

                _locomotionTargets[IndexOf(CharacterMotion.Idle)] = 1f - run;

                if (_landing && landSpec != null)
                {
                    // 落地动作压在站立或跑动之上,越到后面占得越少;落地后马上跑起来时它很快让位。
                    var land = (1f - Mathf.Clamp01(_landTime / landSpec.Length)) * (1f - run * 0.7f);
                    for (var i = 0; i < _locomotionTargets.Length; i++)
                    {
                        _locomotionTargets[i] *= 1f - land;
                    }

                    _locomotionTargets[IndexOf(CharacterMotion.Land)] = land;
                }
            }

            // 跑动剪辑的播放速度跟着实际移动速度走,几个方向的剪辑共用一个步态相位,混合时脚步是齐的。
            var rate = rig.RunCycleSpeed > 0f ? Mathf.Clamp(speed / rig.RunCycleSpeed, 0.5f, 1.6f) : 1f;
            _idleTime += dt;
            _runPhase = Mathf.Repeat(_runPhase + dt * rate / CycleLength(CharacterMotion.RunForward), 1f);

            var blend = 1f - Mathf.Exp(-LocomotionSmoothing * dt);
            var best = 0;
            for (var i = 0; i < LocomotionMotions.Length; i++)
            {
                _locomotionWeights[i] = dt > 0f ? Mathf.Lerp(_locomotionWeights[i], _locomotionTargets[i], blend) : _locomotionWeights[i];
                _graph.SetLocomotionWeight(LocomotionMotions[i], _locomotionWeights[i]);
                if (_locomotionWeights[i] > _locomotionWeights[best])
                {
                    best = i;
                }
            }

            LocomotionMotion = LocomotionMotions[best];

            _graph.SetTime(CharacterMotion.Idle, _idleTime);
            _graph.SetTime(CharacterMotion.RunForward, _runPhase * CycleLength(CharacterMotion.RunForward));
            _graph.SetTime(CharacterMotion.RunBackward, _runPhase * CycleLength(CharacterMotion.RunBackward));
            _graph.SetTime(CharacterMotion.StrafeLeft, _runPhase * CycleLength(CharacterMotion.StrafeLeft));
            _graph.SetTime(CharacterMotion.StrafeRight, _runPhase * CycleLength(CharacterMotion.StrafeRight));
            _graph.SetTime(CharacterMotion.JumpStart, _jumpStartTime);
            _graph.SetTime(CharacterMotion.Airborne, _airTime);
            _graph.SetTime(CharacterMotion.Land, _landTime);
        }

        private float CycleLength(CharacterMotion motion)
        {
            var spec = _graph.SpecOf(motion);
            return spec != null && spec.Length > 0f ? spec.Length : 1f;
        }

        private static int IndexOf(CharacterMotion motion) => Array.IndexOf(LocomotionMotions, motion);

        // ---------------------------------------------------------------- 动作层

        private void UpdateAction(float dt)
        {
            var guarding = _unit.Guard != null && _unit.Guard.IsGuarding;
            _guardTime = guarding ? _guardTime + dt : 0f;
            _stanceTime += dt;

            if (_oneShot != CharacterMotion.None)
            {
                _oneShotElapsed += dt;
                if (_oneShotElapsed >= _oneShotDuration)
                {
                    _oneShot = CharacterMotion.None;
                }
            }

            CharacterMotion motion;
            float time;
            float fade;

            if (_dead)
            {
                _deathTime += dt;
                motion = CharacterMotion.Death;
                time = _deathTime;
                fade = InterruptFade;
            }
            else if (_staggered)
            {
                _staggerElapsed += dt;
                motion = CharacterMotion.Stagger;
                time = Scaled(motion, _staggerDuration > 0f ? _staggerElapsed / _staggerDuration : 1f);
                fade = InterruptFade;
            }
            else if (_dodging)
            {
                if (!_dodgeDirectionKnown)
                {
                    // 没有人告诉方向时按此刻的移动方向猜;站着不动就当作后撤。
                    var velocity = _motion.PlanarVelocity;
                    _dodgeMotion = velocity.sqrMagnitude > 0.01f
                        ? DodgeMotionFor(velocity.normalized, _motion.Facing)
                        : CharacterMotion.DodgeBackward;
                }

                motion = _dodgeMotion;
                time = Scaled(motion, _dodgeProgress != null ? _dodgeProgress() : 1f);
                fade = ActionFadeIn;
            }
            else if (_attack != null && _attack.IsRunning && _attack.AttackId == _attackId)
            {
                motion = _attackMotion;
                time = MapAttackTime(_graph.SpecOf(motion), _attack.Def, _attack.Phase, _attack.PhaseProgress, _attack.RecoveryScale);
                fade = ActionFadeIn;
            }
            else if (_oneShot != CharacterMotion.None)
            {
                motion = _oneShot;
                time = Scaled(motion, _oneShotDuration > 0f ? _oneShotElapsed / _oneShotDuration : 1f);
                fade = ActionFadeIn;
            }
            else if (guarding)
            {
                motion = CharacterMotion.GuardHold;
                time = _guardTime;
                fade = ActionFadeIn;
            }
            else if (_specialCharging)
            {
                motion = Stance == HeldWeaponKind.Gun ? CharacterMotion.GunAim : CharacterMotion.GuardHold;
                time = _stanceTime;
                fade = InterruptFade;
            }
            else if (_aiming)
            {
                motion = CharacterMotion.GunAim;
                time = _stanceTime;
                fade = InterruptFade;
            }
            else if (Stance == HeldWeaponKind.Gun)
            {
                motion = CharacterMotion.GunHold;
                time = _stanceTime;
                fade = StanceFade;
            }
            else
            {
                motion = CharacterMotion.None;
                time = 0f;
                fade = ActionFadeOut;
            }

            if (motion != CharacterMotion.None && !_graph.Has(motion))
            {
                motion = CharacterMotion.None;
            }

            var spec = _graph.SpecOf(motion);
            var layer = spec != null ? spec.Layer : CharacterMotionLayer.Locomotion;
            _graph.SetAction(CharacterMotionLayer.UpperBody, layer == CharacterMotionLayer.UpperBody ? motion : CharacterMotion.None, layer == CharacterMotionLayer.UpperBody ? fade : ActionFadeOut);
            _graph.SetAction(CharacterMotionLayer.FullBody, layer == CharacterMotionLayer.FullBody ? motion : CharacterMotion.None, layer == CharacterMotionLayer.FullBody ? fade : ActionFadeOut);
            if (motion != CharacterMotion.None)
            {
                _graph.SetTime(motion, time);
            }

            ActionMotion = motion;
            ActionClipTime = motion != CharacterMotion.None ? _graph.TimeOf(motion) : 0f;
        }

        /// <summary>按进度(0 到 1)取一个动作剪辑里的时刻。</summary>
        private float Scaled(CharacterMotion motion, float progress)
        {
            var spec = _graph.SpecOf(motion);
            return spec != null ? spec.Length * Mathf.Clamp01(progress) : 0f;
        }

        private void PlayOneShot(CharacterMotion motion, float duration)
        {
            var spec = _graph.SpecOf(motion);
            if (spec == null)
            {
                return;
            }

            _oneShot = motion;
            _oneShotElapsed = 0f;
            _oneShotDuration = duration > 0f ? duration : spec.Length;
        }

        // ---------------------------------------------------------------- 规则核心的事件

        private void OnAttackStarted(AttackStartedEvent evt)
        {
            var attack = evt.Attack;
            if (attack == null || !ReferenceEquals(attack.Owner, _unit))
            {
                return;
            }

            _attack = attack;
            _attackId = attack.AttackId;

            // 先按能看到的信息给一个默认动作;紧随其后的"连击段""开枪""武器技能"事件会把它改成更具体的。
            if (attack.Def != null && attack.Def.Lunge > 0f)
            {
                _attackMotion = CharacterMotion.DashAttack;
            }
            else
            {
                _attackMotion = Stance == HeldWeaponKind.Gun ? CharacterMotion.GunFire : CharacterMotion.MeleeSwing1;
            }

            _oneShot = CharacterMotion.None;
        }

        private void OnAttackEnded(AttackEndedEvent evt)
        {
            if (_attack != null && ReferenceEquals(evt.Attack, _attack))
            {
                _attack = null;
            }
        }

        private void OnComboStageStarted(ComboStageStartedEvent evt)
        {
            if (evt.Combo == null || !ReferenceEquals(evt.Combo.Owner, _unit))
            {
                return;
            }

            if (ReferenceEquals(evt.Combo.Runner, _attack))
            {
                _attackMotion = MeleeMotionFor(evt.Stage, evt.IsFinisher);
            }
        }

        private void OnShotFired(ShotFiredEvent evt)
        {
            if (evt.Gun == null || !ReferenceEquals(evt.Gun.Owner, _unit))
            {
                return;
            }

            if (ReferenceEquals(evt.Gun.Runner, _attack))
            {
                _attackMotion = CharacterMotion.GunFire;
            }
        }

        private void OnWeaponSkillUsed(WeaponSkillUsedEvent evt)
        {
            var weapon = evt.Weapon;
            if (!IsMine(weapon) || !ReferenceEquals(weapon.SkillRunner, _attack))
            {
                return;
            }

            if (weapon.Type == WeaponType.Gun || weapon.Type == WeaponType.Staff)
            {
                _attackMotion = CharacterMotion.GunChargedShot;
            }
            else if (weapon.Type == WeaponType.Club)
            {
                _attackMotion = weapon.Def.Skill.Timeline.Lunge > 0f ? CharacterMotion.DashAttack : CharacterMotion.MeleeFinisher;
            }
            else
            {
                _attackMotion = CharacterMotion.DashAttack;
            }
        }

        private void OnDodgeStarted(DodgeStartedEvent evt)
        {
            if (!ReferenceEquals(evt.Unit, _unit))
            {
                return;
            }

            _dodging = true;
            _dodgeDirectionKnown = false;
            _oneShot = CharacterMotion.None;
        }

        private void OnDodgeEnded(DodgeEndedEvent evt)
        {
            if (ReferenceEquals(evt.Unit, _unit))
            {
                _dodging = false;
            }
        }

        private void OnStaggered(UnitStaggeredEvent evt)
        {
            if (!ReferenceEquals(evt.Unit, _unit))
            {
                return;
            }

            _staggered = true;
            _staggerElapsed = 0f;
            _staggerDuration = evt.Duration;
            _oneShot = CharacterMotion.None;
        }

        private void OnRecovered(UnitRecoveredEvent evt)
        {
            if (ReferenceEquals(evt.Unit, _unit))
            {
                _staggered = false;
            }
        }

        private void OnKilled(UnitKilledEvent evt)
        {
            if (!ReferenceEquals(evt.Unit, _unit) || _dead)
            {
                return;
            }

            _dead = true;
            _deathTime = 0f;
            _staggered = false;
            _dodging = false;
            _attack = null;
            _oneShot = CharacterMotion.None;
        }

        /// <summary>消耗复活次数后站起来:退出死亡姿态,继续受控(WP-05)。</summary>
        private void OnRevived(UnitRevivedEvent evt)
        {
            if (!ReferenceEquals(evt.Unit, _unit)) return;
            _dead = false;
            _deathTime = 0f;
        }

        private void OnAfterHit(AfterHitEvent evt)
        {
            var result = evt.Result;
            if (result == null || result.Hit == null || !ReferenceEquals(result.Hit.Target, _unit))
            {
                return;
            }

            // 受了伤但没有被打出硬直:上半身缩一下。正在出招、闪避或格挡时不打断那些动作。
            var busy = _attack != null || _dodging || _staggered || result.Staggered || result.Killed || result.Blocked;
            if (result.HealthLost > 0f && !busy && !_unit.IsDead)
            {
                PlayOneShot(CharacterMotion.Flinch, 0f);
            }
        }

        private void OnGuardBlocked(GuardBlockedEvent evt)
        {
            if (ReferenceEquals(evt.Defender, _unit))
            {
                PlayOneShot(CharacterMotion.GuardHit, 0f);
            }
        }

        private void OnParrySucceeded(ParrySucceededEvent evt)
        {
            if (ReferenceEquals(evt.Defender, _unit))
            {
                PlayOneShot(CharacterMotion.Parry, 0f);
            }
        }

        private void OnAimChanged(AimChangedEvent evt)
        {
            if (IsMine(evt.Weapon))
            {
                _aiming = evt.IsAiming;
                _stanceTime = 0f;
            }
        }

        private void OnSwapStarted(WeaponSwapStartedEvent evt)
        {
            if (IsMine(evt.To) || IsMine(evt.From))
            {
                // 换武的时长是规则给的:动作正好在换武完成时播完。
                PlayOneShot(CharacterMotion.WeaponSwap, evt.Duration);
            }
        }

        private void OnSwapCompleted(WeaponSwapCompletedEvent evt)
        {
            if (IsMine(evt.Held) && _oneShot == CharacterMotion.WeaponSwap)
            {
                _oneShot = CharacterMotion.None;
            }
        }

        private void OnSwapCancelled(WeaponSwapCancelledEvent evt)
        {
            if (IsMine(evt.Held) && _oneShot == CharacterMotion.WeaponSwap)
            {
                _oneShot = CharacterMotion.None;
            }
        }

        private void OnHeldWeaponChanged(HeldWeaponChangedEvent evt)
        {
            if (!IsMine(evt.Current))
            {
                return;
            }

            _aiming = evt.Current.IsAiming;
            SetStance(evt.Current.Type == WeaponType.Gun || evt.Current.Type == WeaponType.Staff
                ? HeldWeaponKind.Gun
                : HeldWeaponKind.Sword);
        }

        private void OnSpecialChargeStarted(WeaponSpecialChargeStartedEvent evt)
        {
            if (IsMine(evt.Weapon))
            {
                _specialCharging = true;
            }
        }

        private void OnSpecialChargeReleased(WeaponSpecialChargeReleasedEvent evt)
        {
            if (!IsMine(evt.Weapon))
            {
                return;
            }

            _specialCharging = false;
            PlayOneShot(Stance == HeldWeaponKind.Gun ? CharacterMotion.GunChargedShot : CharacterMotion.MeleeFinisher, 0.35f);
        }

        private void OnSpecialChargeCancelled(WeaponSpecialChargeCancelledEvent evt)
        {
            if (IsMine(evt.Weapon))
            {
                _specialCharging = false;
            }
        }

        private bool IsMine(WeaponInstance weapon)
        {
            return weapon != null && weapon.Build != null && ReferenceEquals(weapon.Build.Player, _unit);
        }
    }
}
