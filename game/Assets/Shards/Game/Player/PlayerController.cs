using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Movement;
using UnityEngine;

namespace Shards.Game.Player
{
    /// <summary>
    /// 一次"移动速度乘以某个系数"的请求的句柄,例如执行攻击动作期间的减速。
    /// 发起方在动作结束时调用 <see cref="Release"/>;重复释放无害。
    /// </summary>
    public sealed class MoveSpeedRequest : IDisposable
    {
        private PlayerController _owner;

        internal MoveSpeedRequest(PlayerController owner, float multiplier, string reason)
        {
            _owner = owner;
            Multiplier = multiplier;
            Reason = reason;
        }

        public float Multiplier { get; }

        /// <summary>发起原因,只用于调试输出。</summary>
        public string Reason { get; }

        public bool IsActive => _owner != null;

        public void Release()
        {
            var owner = _owner;
            if (owner == null)
            {
                return;
            }

            _owner = null;
            owner.Remove(this);
        }

        void IDisposable.Dispose() => Release();
    }

    /// <summary>
    /// 一段"在给定时间内沿给定方向走完给定距离"的位移的句柄:闪避、攻击带的突进、被击退都是它。
    /// 发起方每帧用 <see cref="SetProgress"/> 报告进度(0 到 1),玩家的移动控制按进度走出对应的距离;
    /// 期间普通的移动输入不起作用。位移照常经过角色马达和位移入口,所以撞墙会停、活动空间约束照样生效。
    /// </summary>
    public sealed class ForcedMove
    {
        private bool _attached;

        internal ForcedMove(bool attached, Vector3 direction, float distance, string reason)
        {
            _attached = attached;
            Direction = direction;
            Distance = distance;
            Reason = reason;
        }

        /// <summary>位移方向(水平面上的单位向量)。</summary>
        public Vector3 Direction { get; }

        /// <summary>总距离(米)。</summary>
        public float Distance { get; }

        /// <summary>发起原因,只用于调试输出。</summary>
        public string Reason { get; }

        /// <summary>进度,0 到 1;只增不减。</summary>
        public float Progress { get; private set; }

        /// <summary>已经要求马达走出的距离(米)。撞到东西时实际走出的会更短。</summary>
        public float Covered { get; internal set; }

        /// <summary>是否还在生效。走完、被打断或被另一段位移顶掉之后为假。</summary>
        public bool IsActive => _attached;

        internal bool Ending { get; private set; }

        public void SetProgress(float progress)
        {
            Progress = Mathf.Max(Progress, Mathf.Clamp01(progress));
        }

        /// <summary>
        /// 结束这段位移。<paramref name="finishRemaining"/> 为真时先把剩下的距离走完(正常结束),为假时就地停下(被打断)。
        /// </summary>
        public void End(bool finishRemaining)
        {
            if (!_attached)
            {
                return;
            }

            if (finishRemaining)
            {
                Progress = 1f;
            }

            Ending = true;
        }

        internal void Detach() => _attached = false;
    }

    /// <summary>
    /// 玩家的移动控制:读语义输入,用当前视角给的移动基换成世界方向,交给角色马达;闪避的位移与方向也在这里。
    /// 这里不知道当前是哪个视角档位——方向来自 <see cref="Views.IGameplayView"/>,
    /// 位移经 <see cref="DisplacementEntry"/> 收口(design.md D6)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        private readonly List<MoveSpeedRequest> _speedRequests = new List<MoveSpeedRequest>();
        private PlayerCharacter _character;
        private CharacterMotor _motor;
        private ForcedMove _forced;
        private ForcedMove _dodgeMove;
        private ForcedMove _knockbackMove;
        private float _knockbackElapsed;

        /// <summary>闪避开始时触发,参数是闪避的方向(世界坐标,水平面上的单位向量)。</summary>
        public event Action<Vector3> Dodged;

        /// <summary>这一帧读到的移动输入(x 向右,y 向前),长度不超过 1。</summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>是否正在闪避动作中(规则核心的闪避状态):前摇、带无敌的位移、后摇都算。</summary>
        public bool IsDodging => _character != null && _character.Unit.Dodge.IsDodging;

        /// <summary>当前生效的强制位移(闪避、突进、击退);没有时为空。</summary>
        public ForcedMove CurrentForcedMove => _forced;

        /// <summary>
        /// 当前生效的移动速度系数:全部请求的系数相乘,再乘上闪避动作给的倍率(后摇期间减速,取自 combat.json);
        /// 都没有时是 1。
        /// </summary>
        public float SpeedScale
        {
            get
            {
                var scale = _character.Unit.Dodge.MoveSpeedScale;
                foreach (var request in _speedRequests)
                {
                    scale *= request.Multiplier;
                }

                return scale;
            }
        }

        /// <summary>
        /// 当前的目标移动速度(米/秒):角色"移动速度"属性的当前值(基础值来自角色配置,物品、共鸣、瞄准等以修正器改变它)
        /// 乘以速度系数。
        /// </summary>
        public float CurrentMoveSpeed => _character.Unit.Stats.Get(StatIds.MoveSpeed) * SpeedScale;

        internal void Initialize(PlayerCharacter character, CharacterMotor motor)
        {
            _character = character;
            _motor = motor;
            _character.Combat.KnockedBack += OnKnockedBack;
        }

        private void OnDestroy()
        {
            if (_character != null && _character.Combat != null)
            {
                _character.Combat.KnockedBack -= OnKnockedBack;
            }
        }

        /// <summary>请求在一段时间内把移动速度乘以 <paramref name="multiplier"/>;结束时释放返回的句柄。</summary>
        public MoveSpeedRequest RequestSpeedScale(float multiplier, string reason)
        {
            if (float.IsNaN(multiplier) || multiplier < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(multiplier), multiplier, "移动速度系数不能为负。");
            }

            var request = new MoveSpeedRequest(this, multiplier, reason);
            _speedRequests.Add(request);
            return request;
        }

        /// <summary>
        /// 执行攻击动作期间的减速(player-character 规格"移动"):攻击开始时调用,攻击结束时释放返回的句柄。
        /// 武器运行时(任务 8.1)按攻击时间轴的阶段调用它。
        /// </summary>
        /// <param name="timelineScale">
        /// 这次攻击的时间轴给的移动速度倍率(<c>AttackTimelineDef.MoveSpeedScale</c>)。时间轴写了减速(小于 1)时就用它的值——
        /// 武器数据是这个数字的出处;时间轴没有写(等于 1)时用角色配置里的缺省攻击减速系数,
        /// 这样规格要求的"攻击时减速"始终成立,两处也不会相乘叠加。
        /// </param>
        public MoveSpeedRequest BeginAttackSlowdown(float timelineScale = 1f)
        {
            var multiplier = timelineScale < 1f
                ? Mathf.Max(0f, timelineScale)
                : _character.Config.Movement.AttackMoveSpeedMultiplier;
            return RequestSpeedScale(multiplier, "attack");
        }

        internal void Remove(MoveSpeedRequest request) => _speedRequests.Remove(request);

        /// <summary>
        /// 开始一段强制位移,顶掉正在进行的那一段。方向取水平分量;距离为零或方向无效时返回一段已经结束的位移。
        /// </summary>
        public ForcedMove BeginForcedMove(Vector3 direction, float distance, string reason)
        {
            if (float.IsNaN(distance) || distance < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(distance), distance, "位移距离不能为负。");
            }

            direction.y = 0f;
            var valid = direction.sqrMagnitude > 1e-6f && distance > 0f;
            var move = new ForcedMove(valid, valid ? direction.normalized : Vector3.zero, distance, reason);
            if (!valid)
            {
                return move;
            }

            _forced?.Detach();
            _forced = move;
            return move;
        }

        /// <summary>
        /// 闪避(player-character 规格"闪避"):能不能闪由规则核心决定——上一次闪避的动作是否已经结束、
        /// 当前动作此刻能否被闪避取消、是否失去控制;闪避没有冷却。闪得成时前摇、带无敌的位移、后摇也由它计时。
        /// 这里只负责位移:有移动输入朝输入方向,没有就朝角色背后;前摇期间站定,位移在"带无敌的位移"那一段里走完,
        /// 后摇期间恢复普通移动(按数据减速)。
        /// </summary>
        public DodgeResult TryDodge()
        {
            var result = _character.Unit.Dodge.TryStart();
            if (result != DodgeResult.Started)
            {
                return result;
            }

            var wish = WishDirection();
            var direction = wish.sqrMagnitude > 1e-6f ? wish.normalized : -_character.Facing;
            _dodgeMove = BeginForcedMove(direction, _character.Config.Dodge.Distance, "dodge");
            Dodged?.Invoke(_dodgeMove.Direction);
            return result;
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            if (_character == null || deltaTime <= 0f)
            {
                return;
            }

            var input = _character.Input;
            var view = _character.View;

            MoveInput = Vector2.ClampMagnitude(input.Move.ReadValue<Vector2>(), 1f);

            // 硬直、冻结、死亡时失去控制:不移动、不转身、不跳、不闪避。
            var canAct = _character.Unit.CanAct;
            var wish = canAct ? WishDirection() : Vector3.zero;
            if (canAct && view != null)
            {
                TurnTowards(view.Aim.PlanarDirection, deltaTime);
            }

            if (canAct && input.Dodge.WasPressedThisFrame())
            {
                TryDodge();
            }

            UpdateDodgeMove();
            UpdateKnockbackMove(deltaTime);

            if (_forced != null)
            {
                MoveForced(wish, deltaTime);
                return;
            }

            // 跳跃能不能用由活动空间约束决定(马达去问位移入口),这里不判断档位。
            if (canAct && input.Jump.WasPressedThisFrame())
            {
                _motor.TryJump();
            }

            _motor.Simulate(wish * CurrentMoveSpeed, deltaTime);
        }

        /// <summary>这一帧的移动输入对应的世界方向(长度不超过 1);没有视角时为零。</summary>
        private Vector3 WishDirection()
        {
            var view = _character.View;
            if (view == null)
            {
                return Vector3.zero;
            }

            var basis = view.MoveBasis;
            return basis.IsValid ? basis.ToWorld(MoveInput) : Vector3.zero;
        }

        /// <summary>闪避位移的进度跟着规则核心的闪避阶段走:前摇时站定,位移阶段按它的进度走,进入后摇时位移结束。</summary>
        private void UpdateDodgeMove()
        {
            if (_dodgeMove == null)
            {
                return;
            }

            if (!_dodgeMove.IsActive)
            {
                _dodgeMove = null;
                return;
            }

            var dodge = _character.Unit.Dodge;
            switch (dodge.Phase)
            {
                case DodgePhase.Windup:
                    return;
                case DodgePhase.Active:
                    _dodgeMove.SetProgress(dodge.PhaseProgress);
                    return;
                case DodgePhase.Recovery:
                    // 位移阶段走完了:把剩下的距离补齐。
                    _dodgeMove.End(true);
                    break;
                default:
                    // 整个动作已经结束。正常走完时补齐距离;被硬直、冻结或死亡打断时就地停下。
                    _dodgeMove.End(_character.Unit.CanAct);
                    break;
            }

            _dodgeMove = null;
        }

        private void OnKnockedBack(Vector3 direction, float distance)
        {
            _knockbackMove = BeginForcedMove(direction, distance, "knockback");
            _knockbackElapsed = 0f;
        }

        private void UpdateKnockbackMove(float deltaTime)
        {
            if (_knockbackMove == null)
            {
                return;
            }

            if (!_knockbackMove.IsActive)
            {
                _knockbackMove = null;
                return;
            }

            _knockbackElapsed += deltaTime;
            var duration = _character.Config.Knockback.Duration;
            if (duration <= 0f || _knockbackElapsed >= duration)
            {
                _knockbackMove.End(true);
                _knockbackMove = null;
                return;
            }

            _knockbackMove.SetProgress(_knockbackElapsed / duration);
        }

        private void MoveForced(Vector3 wish, float deltaTime)
        {
            var move = _forced;
            var target = move.Distance * move.Progress;
            var step = Mathf.Max(0f, target - move.Covered);
            move.Covered = target;

            var velocity = move.Direction * (step / deltaTime);
            _motor.SetPlanarVelocity(velocity);
            _motor.Simulate(velocity, deltaTime);

            if (move.Ending)
            {
                move.Detach();
                _forced = null;

                // 位移结束后不带着它的速度滑出去:按着方向键就直接接上跑动,没按就停下。
                _motor.SetPlanarVelocity(wish * CurrentMoveSpeed);
            }
        }

        private void TurnTowards(Vector3 planarDirection, float deltaTime)
        {
            if (planarDirection.sqrMagnitude < 1e-6f)
            {
                return;
            }

            var target = Quaternion.LookRotation(planarDirection, Vector3.up);
            var step = _character.Config.Movement.TurnSpeed * deltaTime;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, step);
        }
    }
}
