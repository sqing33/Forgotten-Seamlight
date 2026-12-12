using Shards.Game.Interaction;
using Shards.Game.Movement;

namespace Shards.Game.Player
{
    /// <summary>
    /// 玩家角色的调节数值。默认值是调优起点:规格给了数字的用规格的,
    /// 没给具体数字的(移动速度、重力等)取能满足规格场景的起始值。
    /// </summary>
    public sealed class PlayerConfig
    {
        public PlayerBodyConfig Body { get; set; } = new PlayerBodyConfig();

        public PlayerMovementConfig Movement { get; set; } = new PlayerMovementConfig();

        public PlayerJumpConfig Jump { get; set; } = new PlayerJumpConfig();

        public InteractionConfig Interaction { get; set; } = new InteractionConfig();

        /// <summary>换算成角色马达用的参数。</summary>
        public CharacterMotorSettings CreateMotorSettings()
        {
            var movement = Movement;
            return new CharacterMotorSettings
            {
                Acceleration = movement.MoveSpeed / movement.AccelerationTime,
                // 匀减速停下的距离是 v²/(2a):按"全速时松手后的滑行距离"反推减速度。
                Deceleration = movement.MoveSpeed * movement.MoveSpeed / (2f * movement.StopDistance),
                Gravity = movement.Gravity,
                GroundStickSpeed = movement.GroundStickSpeed,
                JumpHeight = Jump.JumpHeight,
                AirControl = Jump.AirControl,
            };
        }
    }

    /// <summary>身体尺寸。"一个身位"指身体的宽度,也就是两倍半径。</summary>
    public sealed class PlayerBodyConfig
    {
        public float Height = 1.8f;

        public float Radius = 0.4f;

        /// <summary>眼睛离脚底的高度:第一人称镜头的位置。</summary>
        public float EyeHeight = 1.62f;

        /// <summary>出手位置离脚底的高度:瞄准的起点。</summary>
        public float AimOriginHeight = 1.3f;

        /// <summary>能直接迈上去的台阶高度。</summary>
        public float StepOffset = 0.3f;

        public float SlopeLimit = 50f;

        public float SkinWidth = 0.04f;

        /// <summary>一个身位(米)。</summary>
        public float BodyLength => Radius * 2f;
    }

    public sealed class PlayerMovementConfig
    {
        /// <summary>移动速度(米/秒)。</summary>
        public float MoveSpeed = 6f;

        /// <summary>从静止加速到全速的时间(秒):移动对输入即时响应。</summary>
        public float AccelerationTime = 0.08f;

        /// <summary>全速时松开方向键后的滑行距离(米)。规格要求不到半个身位。</summary>
        public float StopDistance = 0.25f;

        /// <summary>执行攻击动作期间移动速度乘以这个系数。</summary>
        public float AttackMoveSpeedMultiplier = 0.5f;

        /// <summary>身体转向瞄准方向的速度(度/秒)。</summary>
        public float TurnSpeed = 1440f;

        public float Gravity = 25f;

        public float GroundStickSpeed = 2f;
    }

    public sealed class PlayerJumpConfig
    {
        /// <summary>跳跃能达到的高度(米)。能跳上低于这个高度的平台。</summary>
        public float JumpHeight = 1.2f;

        /// <summary>空中的方向控制:空中的水平加减速是地面的多少倍(0 到 1)。</summary>
        public float AirControl = 0.6f;
    }
}
