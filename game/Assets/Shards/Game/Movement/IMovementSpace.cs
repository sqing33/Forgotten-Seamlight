using UnityEngine;

namespace Shards.Game.Movement
{
    /// <summary>
    /// 活动空间约束(design.md D6):视角档位的三个部件之一。
    /// 三维档位不约束;2D 俯视把一切锁在同一个水平面上并禁用跳跃。
    /// 它只通过 <see cref="DisplacementEntry"/> 生效,角色、敌人、投射物都从那里过。
    /// </summary>
    public interface IMovementSpace
    {
        /// <summary>活动空间是否包含高度。为假时没有重力、下落和跳跃。</summary>
        bool AllowsVerticalMotion { get; }

        /// <summary>把一次位移限制在活动空间内。</summary>
        Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement);

        /// <summary>
        /// 把一个位置拉回活动空间。<paramref name="heightAbovePlane"/> 是这个物体的原点相对活动平面的高度
        /// (角色的原点在脚底,是 0;投射物是它的飞行高度),只对有活动平面的空间有意义。
        /// </summary>
        Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane);
    }

    /// <summary>完整三维的活动空间:不做任何约束。越肩和第一人称用它。</summary>
    public sealed class FreeMovementSpace : IMovementSpace
    {
        public static readonly FreeMovementSpace Instance = new FreeMovementSpace();

        private FreeMovementSpace()
        {
        }

        public bool AllowsVerticalMotion => true;

        public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement) => displacement;

        public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane) => position;
    }
}
