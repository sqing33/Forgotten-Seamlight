using System;
using UnityEngine;

namespace Shards.Game.Movement
{
    /// <summary>角色马达的调节参数。数值由各自的配置对象换算而来,逻辑里不写字面量。</summary>
    public sealed class CharacterMotorSettings
    {
        /// <summary>水平加速度(米/秒²)。</summary>
        public float Acceleration = 75f;

        /// <summary>没有输入时的水平减速度(米/秒²)。</summary>
        public float Deceleration = 72f;

        /// <summary>重力加速度(米/秒²)。</summary>
        public float Gravity = 25f;

        /// <summary>站在地面上时保持的向下速度(米/秒),让角色贴住地面和斜坡。</summary>
        public float GroundStickSpeed = 2f;

        /// <summary>跳跃能达到的高度(米)。</summary>
        public float JumpHeight = 1.2f;

        /// <summary>空中的方向控制:空中的加减速是地面的多少倍(0 到 1)。</summary>
        public float AirControl = 0.6f;

        /// <summary>原点相对活动平面的高度(角色的原点在脚底,是 0)。</summary>
        public float HeightAbovePlane;
    }

    /// <summary>
    /// 角色马达:把"想要的水平速度"变成每帧的位移,加上重力与跳跃,
    /// 再交给统一的位移入口(<see cref="DisplacementEntry"/>)收口后才真正移动。
    /// 玩家用它,以后的敌人把导航代理算出的速度也交给它,所以谁都绕不开活动空间约束。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class CharacterMotor : MonoBehaviour
    {
        private const float PlaneSnapTolerance = 1e-4f;

        private CharacterController _controller;
        private DisplacementEntry _entry;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;

        /// <summary>起跳时触发。</summary>
        public event Action Jumped;

        /// <summary>从空中落回地面时触发。</summary>
        public event Action Landed;

        public CharacterMotorSettings Settings { get; private set; }

        public bool IsGrounded { get; private set; }

        /// <summary>马达想要达到的水平速度(加减速之后的当前值)。</summary>
        public Vector3 PlanarVelocity => _planarVelocity;

        public float VerticalVelocity => _verticalVelocity;

        /// <summary>上一次模拟实际发生的速度(位移除以时间),撞墙时会小于想要的速度。</summary>
        public Vector3 Velocity { get; private set; }

        public void Initialize(CharacterController controller, DisplacementEntry entry, CharacterMotorSettings settings)
        {
            _controller = controller ? controller : throw new ArgumentNullException(nameof(controller));
            _entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            // 默认的最小移动距离会吞掉高帧率下的小位移。
            _controller.minMoveDistance = 0f;
        }

        /// <summary>
        /// 起跳。只有站在地面上、并且活动空间包含高度时才会跳;否则什么都不发生。
        /// </summary>
        public bool TryJump()
        {
            if (!_entry.AllowsVerticalMotion || !IsGrounded)
            {
                return false;
            }

            _verticalVelocity = Mathf.Sqrt(2f * Settings.Gravity * Settings.JumpHeight);
            IsGrounded = false;
            Jumped?.Invoke();
            return true;
        }

        /// <summary>推进一帧:朝 <paramref name="desiredPlanarVelocity"/> 加减速,结算重力,经位移入口后移动。</summary>
        public void Simulate(Vector3 desiredPlanarVelocity, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            var settings = Settings;
            var vertical = _entry.AllowsVerticalMotion;
            desiredPlanarVelocity.y = 0f;

            var airborne = vertical && !IsGrounded;
            var rate = desiredPlanarVelocity.sqrMagnitude > 1e-6f ? settings.Acceleration : settings.Deceleration;
            if (airborne)
            {
                rate *= Mathf.Clamp01(settings.AirControl);
            }

            _planarVelocity = Vector3.MoveTowards(_planarVelocity, desiredPlanarVelocity, rate * deltaTime);

            var rise = 0f;
            if (vertical)
            {
                if (IsGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -settings.GroundStickSpeed;
                }

                // 匀加速运动的精确积分,跳跃高度不随帧率变化。
                rise = _verticalVelocity * deltaTime - 0.5f * settings.Gravity * deltaTime * deltaTime;
                _verticalVelocity -= settings.Gravity * deltaTime;
            }
            else
            {
                _verticalVelocity = 0f;
            }

            var before = transform.position;
            var wanted = _planarVelocity * deltaTime + Vector3.up * rise;
            var allowed = _entry.Resolve(new DisplacementRequest(DisplacementKind.Unit, before, wanted, deltaTime, this));
            var flags = _controller.Move(allowed);

            var wasGrounded = IsGrounded;
            IsGrounded = !vertical || _controller.isGrounded;
            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }

            // 被碰撞挤出活动平面时拉回去。
            var constrained = _entry.ResolvePosition(transform.position, settings.HeightAbovePlane);
            if ((constrained - transform.position).sqrMagnitude > PlaneSnapTolerance * PlaneSnapTolerance)
            {
                SetPosition(constrained);
            }

            Velocity = (transform.position - before) / deltaTime;
            if (IsGrounded && !wasGrounded && vertical)
            {
                Landed?.Invoke();
            }
        }

        /// <summary>
        /// 直接设定水平速度,跳过加减速。闪避、突进、击退这类"在给定时间内走完给定距离"的位移用它,
        /// 之后照常调用 <see cref="Simulate"/>,位移仍然经过位移入口。
        /// </summary>
        public void SetPlanarVelocity(Vector3 planarVelocity)
        {
            planarVelocity.y = 0f;
            _planarVelocity = planarVelocity;
        }

        /// <summary>直接放到某个位置(经活动空间约束),并清空速度。</summary>
        public void Teleport(Vector3 position)
        {
            SetPosition(_entry.ResolvePosition(position, Settings.HeightAbovePlane));
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            Velocity = Vector3.zero;
            IsGrounded = !_entry.AllowsVerticalMotion;
        }

        private void SetPosition(Vector3 position)
        {
            // 角色控制器启用时直接改位置会被它覆盖回去。
            var wasEnabled = _controller.enabled;
            _controller.enabled = false;
            transform.position = position;
            _controller.enabled = wasEnabled;
        }
    }
}
