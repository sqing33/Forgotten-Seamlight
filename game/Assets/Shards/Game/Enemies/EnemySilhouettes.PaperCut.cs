using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public static partial class EnemySilhouettes
    {
        private static readonly Color PaperShuttleInk = new Color(0.52f, 0.15f, 0.17f);

        /// <summary>
        /// 纸梭(shard-worlds"剪纸世界"原生敌人):一张立起来的薄片纸,身体是薄板,两端斜切收尖成梭形,
        /// 胸口一枚镂空的金色纸芯,背后飘两条纸尾。侧面极薄,正对时才吃得住挥砍——呼应"异层挥砍落空"的读数。
        /// </summary>
        /// <summary>场景加载前把纸梭登记进共享剪影注册表;未登记的 id 交回共享默认轮廓。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPaperCutBuilder()
        {
            RegisterCustomBuilder("enemy.paper_shuttle", PaperShuttle);
        }

        private static EnemySilhouette PaperShuttle(Transform parent)
        {
            const float height = 1.7f;
            var body = Styled(parent, PrimitiveType.Cube, "Body", new Vector3(0f, height * 0.55f, 0f),
                new Vector3(0.92f, height * 0.88f, 0.16f), StyleSlot.EnemyBody, solid: true);

            for (var side = -1; side <= 1; side += 2)
            {
                var wing = Styled(parent, PrimitiveType.Cube, side < 0 ? "Wing L" : "Wing R",
                    new Vector3(side * 0.62f, height * 0.58f, 0f), new Vector3(0.44f, height * 0.7f, 0.12f),
                    StyleSlot.EnemyBody);
                wing.transform.localRotation = Quaternion.Euler(0f, side * -18f, side * 14f);
            }

            var core = Styled(parent, PrimitiveType.Cube, "Core", new Vector3(0f, height * 0.62f, 0.02f),
                new Vector3(0.3f, 0.3f, 0.2f), StyleSlot.EnemyAccent);
            core.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            Styled(parent, PrimitiveType.Cube, "Notch", new Vector3(0f, height * 1.02f, 0f),
                new Vector3(0.34f, 0.2f, 0.14f), StyleSlot.EnemyBody);

            for (var side = -1; side <= 1; side += 2)
            {
                var ribbon = Styled(parent, PrimitiveType.Cube, side < 0 ? "Ribbon L" : "Ribbon R",
                    new Vector3(side * 0.2f, height * 0.3f, -0.22f), new Vector3(0.09f, 0.62f, 0.04f),
                    StyleSlot.EnemyAccent);
                ribbon.transform.localRotation = Quaternion.Euler(24f, 0f, side * 10f);
            }

            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(),
                PaperShuttleInk, new Vector3(0f, height * 0.55f, 0f));
        }
    }
}
