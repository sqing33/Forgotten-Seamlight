using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 美漫世界专属敌人的轮廓(本世界的 partial 部分)。
    /// 重拳怪:矮壮的深蓝色练拳服身体、两只过分的黄色大拳套、小头扁帽——
    /// 一眼读出"会打出拟声字的重拳"。
    /// </summary>
    public static partial class EnemySilhouettes
    {
        static EnemySilhouettes()
        {
            // 委托注册:别的世界再加自己的 partial 方法不会与这里撞签名。
            WorldSilhouetteHook = ComicSilhouette;
        }

        /// <summary>本世界专属轮廓:重拳怪走拳手,网点射手复用共享射手。</summary>
        private static EnemySilhouette? ComicSilhouette(string id, Transform parent)
        {
            switch (id)
            {
                case "enemy.comic_heavypunch":
                    return ComicBoxer(parent);
                case "enemy.comic_halftone":
                    return BuildShooter(parent);
                default:
                    return null;
            }
        }

        /// <summary>重拳怪:拳套比头还大,预警和命中都更好认。</summary>
        internal static EnemySilhouette ComicBoxer(Transform parent)
        {
            var body = Body(parent, PrimitiveType.Capsule, Vector3.up * 0.85f, new Vector3(1.0f, 0.85f, 1.0f));

            // 小头与帽檐:帽子压得很低,美漫打手的经典剪影。
            Styled(parent, PrimitiveType.Cube, "Head", new Vector3(0f, 1.78f, 0.1f), new Vector3(0.36f, 0.32f, 0.36f), StyleSlot.EnemyBody, false);
            Styled(parent, PrimitiveType.Cube, "Cap", new Vector3(0f, 1.96f, 0.18f), new Vector3(0.44f, 0.1f, 0.52f), StyleSlot.EnemyBody, false);

            for (var side = -1; side <= 1; side += 2)
            {
                var tag = side < 0 ? "L" : "R";
                Styled(parent, PrimitiveType.Cube, "Arm " + tag, new Vector3(0.52f * side, 1.14f, 0.32f),
                    new Vector3(0.2f, 0.2f, 0.6f), StyleSlot.EnemyBody, false);
                // 大拳套:亮色部位,在任何档位都是最先被读到的形状。
                Styled(parent, PrimitiveType.Cube, "Fist " + tag, new Vector3(0.64f * side, 1.06f, 0.72f),
                    new Vector3(0.56f, 0.56f, 0.56f), StyleSlot.EnemyAccent, false);
            }

            return body;
        }
    }
}
