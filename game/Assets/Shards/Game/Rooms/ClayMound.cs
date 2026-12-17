using Shards.Core.Combat;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 泥团上的标记组件:第一段(RoomBuilder 装配、烘焙导航之前)写入未形变的尺寸,
    /// 第二段(ClayScenery)按形变层数驱动动画。网格与 MeshCollider 在同一个物体上,
    /// 形变整体缩放 Transform,所以视觉与可通行边界始终一致。
    /// </summary>
    public sealed class ClayMound : MonoBehaviour
    {
        /// <summary>每层形变压低的高度比例。</summary>
        public const float HeightPerLevel = 0.13f;

        /// <summary>每层形变挤出的半径比例。</summary>
        public const float RadiusPerLevel = 0.05f;

        /// <summary>未形变半径(米)。</summary>
        public float Radius;

        /// <summary>未形变高度(米)。</summary>
        public float Height;

        /// <summary>当前形变等级(0..ClayWorld.Limit,动画中间值)。</summary>
        public float Level;

        /// <summary>目标形变等级。</summary>
        public float TargetLevel;

        /// <summary>当前绑定的单位;回弹归零后释放。</summary>
        public CombatUnit Bound;

        /// <summary>被拍时的瞬时过冲:命中后从 1 衰减到 0,让回弹读起来像"拍了一下"。</summary>
        public float Pulse;

        /// <summary>按当前等级与过冲刷新缩放。支点在泥团底部,压低时贴地。</summary>
        public void ApplyTransform()
        {
            var radius = (1f + RadiusPerLevel * Level) * (1f + 0.05f * Pulse);
            var height = (1f - HeightPerLevel * Level) * (1f - 0.12f * Pulse);
            transform.localScale = new Vector3(radius, Mathf.Max(0.05f, height), radius);
        }
    }
}
