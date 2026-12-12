using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 统一的瞄准结果(design.md D6):起点、方向、目标点。
    /// 武器、技能、角色朝向只读它,不知道当前档位是用准星还是用鼠标落点瞄准。
    /// </summary>
    public readonly struct AimState
    {
        public AimState(Vector3 origin, Vector3 direction, Vector3 targetPoint)
        {
            Origin = origin;
            Direction = direction;
            TargetPoint = targetPoint;
        }

        /// <summary>瞄准的起点(角色身上的出手位置)。</summary>
        public Vector3 Origin { get; }

        /// <summary>从起点指向目标点的单位向量。</summary>
        public Vector3 Direction { get; }

        /// <summary>瞄准的目标点:准星射线与场景的交点,或鼠标在活动平面上的落点。</summary>
        public Vector3 TargetPoint { get; }

        public bool IsValid => Direction.sqrMagnitude > 0.5f;

        /// <summary>瞄准方向在水平面上的单位向量;方向竖直或无效时为零向量。角色按它转身。</summary>
        public Vector3 PlanarDirection
        {
            get
            {
                var planar = new Vector3(Direction.x, 0f, Direction.z);
                return planar.sqrMagnitude > 1e-6f ? planar.normalized : Vector3.zero;
            }
        }
    }
}
