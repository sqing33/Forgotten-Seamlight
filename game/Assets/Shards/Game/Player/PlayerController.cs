using System;
using System.Collections.Generic;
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
    /// 玩家的移动控制:读语义输入,用当前视角给的移动基换成世界方向,交给角色马达。
    /// 这里不知道当前是哪个视角档位——方向来自 <see cref="Views.IGameplayView"/>,
    /// 位移经 <see cref="DisplacementEntry"/> 收口(design.md D6)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        private readonly List<MoveSpeedRequest> _speedRequests = new List<MoveSpeedRequest>();
        private PlayerCharacter _character;
        private CharacterMotor _motor;

        /// <summary>这一帧读到的移动输入(x 向右,y 向前),长度不超过 1。</summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>当前生效的移动速度系数:全部请求的系数相乘,没有请求时是 1。</summary>
        public float SpeedScale
        {
            get
            {
                var scale = 1f;
                foreach (var request in _speedRequests)
                {
                    scale *= request.Multiplier;
                }

                return scale;
            }
        }

        /// <summary>当前的目标移动速度(米/秒):基础速度乘以速度系数。</summary>
        public float CurrentMoveSpeed => _character.Config.Movement.MoveSpeed * SpeedScale;

        internal void Initialize(PlayerCharacter character, CharacterMotor motor)
        {
            _character = character;
            _motor = motor;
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
        public MoveSpeedRequest BeginAttackSlowdown()
        {
            return RequestSpeedScale(_character.Config.Movement.AttackMoveSpeedMultiplier, "attack");
        }

        internal void Remove(MoveSpeedRequest request) => _speedRequests.Remove(request);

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
            var wish = Vector3.zero;
            if (view != null)
            {
                var basis = view.MoveBasis;
                if (basis.IsValid)
                {
                    wish = basis.ToWorld(MoveInput);
                }

                TurnTowards(view.Aim.PlanarDirection, deltaTime);
            }

            // 跳跃能不能用由活动空间约束决定(马达去问位移入口),这里不判断档位。
            if (input.Jump.WasPressedThisFrame())
            {
                _motor.TryJump();
            }

            _motor.Simulate(wish * CurrentMoveSpeed, deltaTime);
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
