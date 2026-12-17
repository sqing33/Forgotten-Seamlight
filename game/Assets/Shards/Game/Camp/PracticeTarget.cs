using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.Camp
{
    /// <summary>
    /// 练习场里的靶子:会挨打、不还手、不会倒下。带一个规则核心里的战斗单位,
    /// 玩家的近战与射击都按正式规则结算到它身上;材质是它自己复制的实例,销毁时释放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PracticeTarget : MonoBehaviour
    {
        public const float Height = 1.8f;
        public const float Radius = 0.42f;
        public const float MaxHealth = 100000f;

        private readonly List<Material> _materials = new List<Material>();

        public CombatActor Actor { get; private set; }

        public CombatUnit Unit => Actor.Unit;

        public static PracticeTarget Create(CombatWorld world, Vector3 position, string id)
        {
            var root = new GameObject("Practice Target " + id);
            root.transform.position = position;
            var target = root.AddComponent<PracticeTarget>();

            // 胶囊原始体高 2、半径 0.5:按靶子的尺寸缩放。只有身体有碰撞体,横木和底座只是外观。
            PrimitiveKit.Create(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0f, Height * 0.5f, 0f),
                new Vector3(Radius * 2f, Height * 0.5f, Radius * 2f), new Color(0.83f, 0.7f, 0.45f), solid: true);
            PrimitiveKit.Create(PrimitiveType.Cube, "Crossbar", root.transform, new Vector3(0f, 1.28f, 0f),
                new Vector3(1.3f, 0.12f, 0.12f), new Color(0.5f, 0.36f, 0.22f), solid: false);
            PrimitiveKit.Create(PrimitiveType.Cylinder, "Base", root.transform, new Vector3(0f, 0.04f, 0f),
                new Vector3(1.1f, 0.04f, 1.1f), new Color(0.4f, 0.3f, 0.2f), solid: false);

            target.Actor = world.Attach(root, world.Context.CreateUnit(id, Faction.Enemy, MaxHealth), new Vector3(0f, Height * 0.5f, 0f));
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.sharedMaterial != null && !target._materials.Contains(renderer.sharedMaterial))
                    target._materials.Add(renderer.sharedMaterial);
            }

            // 刚创建的碰撞体要同步后才能被判定查询碰到。
            Physics.SyncTransforms();
            return target;
        }

        public void Dispose()
        {
            foreach (var material in _materials)
            {
                if (material != null) Destroy(material);
            }

            _materials.Clear();
            if (this != null) Destroy(gameObject);
        }
    }
}
