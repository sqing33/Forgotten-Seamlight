using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 像素世界的轮廓:格跳虫——用方块拼出来的低分辨率甲虫,身体是暖棕大块,
    /// 眼睛与触须是全身仅有的亮色像素,突进方向一眼可读。
    /// </summary>
    public static partial class EnemySilhouettes
    {
        /// <summary>场景加载前登记像素格跳虫,统一走共享自定义轮廓注册表。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPixelBuilder()
        {
            RegisterCustomBuilder("enemy.pixel_gridhopper", GridHopper);
        }

        private static EnemySilhouette GridHopper(Transform parent)
        {
            // 主体是唯一带碰撞的部件(命中判定),也是受击闪白改的主渲染器。
            var body = Body(parent, PrimitiveType.Cube, new Vector3(0f, 0.44f, 0f),
                new Vector3(0.95f, 0.66f, 1.15f), StyleSlot.BossBody);
            // 头:身前的小方块。
            Styled(parent, PrimitiveType.Cube, "Head", new Vector3(0f, 0.52f, 0.72f),
                new Vector3(0.56f, 0.46f, 0.44f), StyleSlot.BossBody);
            // 眼睛:两颗亮像素。
            for (var side = -1; side <= 1; side += 2)
            {
                Styled(parent, PrimitiveType.Cube, side < 0 ? "Eye L" : "Eye R",
                    new Vector3(0.15f * side, 0.6f, 0.95f), new Vector3(0.12f, 0.12f, 0.05f), StyleSlot.EnemyAccent);
            }

            // 腿:每侧两个小方块,像像素图稿的脚。
            for (var side = -1; side <= 1; side += 2)
            {
                for (var row = 0; row < 2; row++)
                {
                    Styled(parent, PrimitiveType.Cube, $"Leg {(side < 0 ? "L" : "R")}{row}",
                        new Vector3(0.55f * side, 0.1f, 0.3f - row * 0.6f),
                        new Vector3(0.18f, 0.2f, 0.18f), StyleSlot.BossBody);
                }
            }

            // 触须:头顶竖起的一格亮像素,读作"量格子"的天线。
            Styled(parent, PrimitiveType.Cube, "Antenna", new Vector3(0f, 0.95f, 0.6f),
                new Vector3(0.08f, 0.42f, 0.08f), StyleSlot.EnemyAccent);
            return body;
        }
    }
}
