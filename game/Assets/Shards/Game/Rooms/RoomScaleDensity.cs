using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 面积 ×25 后布景 / 掩体的密度口径：按面积或周长换算数量，不设会吃掉放大后密度的硬上限。
    /// 新画风世界的装饰生成器应使用这里的换算，而不是把算出的数量再 Mathf.Min 到一个固定上限。
    /// </summary>
    public static class RoomScaleDensity
    {
        /// <summary>按房间左右 / 前后比例换算面积数量：数量 = baseCount × scale²。</summary>
        public static int AreaCount(int baseCount, float roomScale)
        {
            var scale = roomScale > 1f ? roomScale : 1f;
            return Mathf.Max(0, Mathf.RoundToInt(baseCount * scale * scale));
        }

        /// <summary>按周长换算数量：数量 = baseCount × scale。</summary>
        public static int PerimeterCount(int baseCount, float roomScale)
        {
            var scale = roomScale > 1f ? roomScale : 1f;
            return Mathf.Max(0, Mathf.RoundToInt(baseCount * scale));
        }

        /// <summary>按场地面积密度换算数量：density 是每平方米的基础数量。</summary>
        public static int FromArea(float densityPerSquareMetre, Vector2 arenaSize)
        {
            return Mathf.Max(0, Mathf.RoundToInt(densityPerSquareMetre * arenaSize.x * arenaSize.y));
        }

        /// <summary>地面等平面贴图的基础平铺次数按房间水平比例放大，避免放大后贴图被拉粗。</summary>
        public static float TextureTiles(float baseTiles, float roomScale)
        {
            return baseTiles * (roomScale > 1f ? roomScale : 1f);
        }
    }
}
