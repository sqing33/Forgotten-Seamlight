using Shards.Game.Movement;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 把动画驱动接到玩家角色上:移动状态来自角色马达,事件来自玩家所在的战斗环境,
    /// 闪避方向来自移动控制,手持武器的类别变了就让外观换模型。
    /// </summary>
    public static class PlayerAnimationBinding
    {
        /// <summary>
        /// 给玩家角色挂上动画驱动。角色用的是占位外观(没有生成过绑定数据)时什么都不做,返回空。
        /// </summary>
        public static CharacterAnimationDriver Attach(PlayerCharacter character)
        {
            var avatar = character.Avatar;
            if (avatar == null || avatar.Model == null)
            {
                return null;
            }

            var unit = character.Unit;
            var driver = character.gameObject.AddComponent<CharacterAnimationDriver>();
            driver.HeldWeaponChanged += avatar.SetHeldWeapon;
            driver.Initialize(
                avatar.Model,
                unit,
                character.Combat.World.Bus,
                new MotorMotionSource(character.Motor, character.transform),
                () => DodgeProgress(character));
            character.Controller.Dodged += driver.NotifyDodgeDirection;
            return driver;
        }

        /// <summary>
        /// 闪避动作的进度(0 到 1):每次都从规则核心现读,这里不保存时长。
        /// 闪避的规则改动时(任务 2.9 把它改成"前摇 + 无敌位移 + 后摇")只需要改这一处的读法。
        /// </summary>
        private static float DodgeProgress(PlayerCharacter character)
        {
            var dodge = character.Unit.Dodge;
            var duration = dodge != null ? dodge.TotalDuration : 0f;
            if (duration <= 0f)
            {
                return 1f;
            }

            return Mathf.Clamp01(dodge.Elapsed / duration);
        }

        private sealed class MotorMotionSource : ICharacterMotionSource
        {
            private readonly CharacterMotor _motor;
            private readonly Transform _root;

            public MotorMotionSource(CharacterMotor motor, Transform root)
            {
                _motor = motor;
                _root = root;
            }

            /// <summary>实际走出来的速度(顶着墙跑时是零),不是想要的速度。</summary>
            public Vector3 PlanarVelocity
            {
                get
                {
                    var velocity = _motor.Velocity;
                    velocity.y = 0f;
                    return velocity;
                }
            }

            public float VerticalVelocity => _motor.VerticalVelocity;

            public bool IsGrounded => _motor.IsGrounded;

            public Vector3 Facing
            {
                get
                {
                    var forward = _root.forward;
                    forward.y = 0f;
                    return forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
                }
            }
        }
    }
}
