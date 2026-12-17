using System;
using System.Collections.Generic;
using Shards.Core.Enemies;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>一个敌人在场景里的轮廓:用基础几何体拼出来的身体与随身部件(design.md D11)。</summary>
    public readonly struct EnemySilhouette
    {
        public EnemySilhouette(Collider bodyCollider, Renderer bodyRenderer, Color bodyColor, Vector3 center)
        {
            BodyCollider = bodyCollider;
            BodyRenderer = bodyRenderer;
            BodyColor = bodyColor;
            Center = center;
        }

        /// <summary>身体上的碰撞体:判定查询靠它找到这个敌人;死亡时关掉。</summary>
        public Collider BodyCollider { get; }

        /// <summary>身体的主要渲染器:受击闪白、倒下时改它。</summary>
        public Renderer BodyRenderer { get; }

        /// <summary>身体的本来颜色,受击闪白之后恢复成它。</summary>
        public Color BodyColor { get; }

        /// <summary>身体中心在根物体本地坐标里的位置(脚底到胸腹)。</summary>
        public Vector3 Center { get; }
    }

    /// <summary>
    /// 在世界风格档案上绑定轮廓部件。身体、亮色部位、精英标识分别取对应材质槽。
    /// </summary>
    public static partial class EnemySilhouettes
    {
        private static readonly Dictionary<string, Func<Transform, EnemySilhouette>> _customBuilders =
            new Dictionary<string, Func<Transform, EnemySilhouette>>(System.StringComparer.Ordinal);

        /// <summary>各画风世界的剪影注册钩子:注册后 Build 优先用它生成该 id 的轮廓。多世界各注册各的 id,互不覆盖。</summary>
        public static void RegisterCustomBuilder(string enemyId, Func<Transform, EnemySilhouette> builder)
        {
            _customBuilders[enemyId] = builder;
        }

        private static readonly Color ChaserBody = new Color(0.62f, 0.18f, 0.20f);
        private static readonly Color ChaserDark = new Color(0.38f, 0.10f, 0.12f);
        private static readonly Color ChaserHorn = new Color(0.86f, 0.80f, 0.68f);
        private static readonly Color ShooterBody = new Color(0.20f, 0.32f, 0.55f);
        private static readonly Color ShooterDark = new Color(0.11f, 0.18f, 0.34f);
        private static readonly Color ShooterMetal = new Color(0.72f, 0.76f, 0.82f);
        private static readonly Color GenericBody = new Color(0.45f, 0.30f, 0.36f);

        /// <summary>按敌人 id 拼出轮廓;未知的敌人给一个普通的胶囊,尺寸按生命粗略放大。</summary>
        public static EnemySilhouette Build(EnemyDef def, Transform parent, bool elite = false)
        {
            if (elite) Crown(parent);
            switch (def.Id)
            {
                case "enemy.ink_shadow":
                    return Body(parent, PrimitiveType.Capsule, Vector3.up * 0.9f, new Vector3(0.84f, 0.9f, 0.84f));
                case "enemy.boss.ink_tide":
                    return Body(parent, PrimitiveType.Capsule, Vector3.up * 1.55f, new Vector3(1.65f, 1.55f, 1.65f), StyleSlot.BossBody);
                case "enemy.charger": return Charger(parent);
                case "enemy.fluff": return Fluff(parent);
                case "enemy.boss.scarecrow": return Scarecrow(parent);
                case "enemy.chaser":
                    return BuildChaser(parent);

                case "enemy.shooter":
                    return BuildShooter(parent);

                default:
                    // 世界专属轮廓经 RegisterCustomBuilder 字典接入,共享 switch 不持有世界 id。
                    if (_customBuilders.TryGetValue(def.Id, out var builder))
                    {
                        return builder(parent);
                    }

                    return BuildGeneric(parent, def);
            }
        }

        /// <summary>追击者:矮壮的身体、前倾的肩、两只角、两条向前的臂刃。</summary>
        private static EnemySilhouette BuildChaser(Transform parent)
        {
            const float height = 1.6f;
            const float radius = 0.48f;
            var body = Part(PrimitiveType.Capsule, "Body", parent, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), ChaserBody, solid: true);
            Part(PrimitiveType.Cube, "Hunch", parent, new Vector3(0f, height - 0.12f, 0.16f),
                new Vector3(0.78f, 0.34f, 0.72f), ChaserDark, solid: false).transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
            Part(PrimitiveType.Cube, "Head", parent, new Vector3(0f, height - 0.02f, 0.42f),
                new Vector3(0.34f, 0.30f, 0.36f), ChaserDark, solid: false);
            for (var side = -1; side <= 1; side += 2)
            {
                var horn = Part(PrimitiveType.Cube, side < 0 ? "Horn L" : "Horn R", parent,
                    new Vector3(0.24f * side, height + 0.26f, 0.44f),
                    new Vector3(0.09f, 0.09f, 0.56f), ChaserHorn, solid: false);
                horn.transform.localRotation = Quaternion.Euler(38f, -14f * side, 14f * side);

                var blade = Part(PrimitiveType.Cube, side < 0 ? "Blade L" : "Blade R", parent,
                    new Vector3(0.58f * side, 0.72f, 0.42f),
                    new Vector3(0.10f, 0.10f, 0.92f), ChaserDark, solid: false);
                blade.transform.localRotation = Quaternion.Euler(-12f, 10f * side, 0f);
            }

            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(), ChaserBody, new Vector3(0f, height * 0.5f, 0f));
        }

        /// <summary>射手:高瘦的身体、胸前的长枪管、背后的箭囊。</summary>
        private static EnemySilhouette BuildShooter(Transform parent)
        {
            const float height = 1.9f;
            const float radius = 0.36f;
            var body = Part(PrimitiveType.Capsule, "Body", parent, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), ShooterBody, solid: true);
            Part(PrimitiveType.Cube, "Head", parent, new Vector3(0f, height + 0.02f, 0.06f),
                new Vector3(0.30f, 0.30f, 0.32f), ShooterDark, solid: false);
            Part(PrimitiveType.Cube, "Barrel", parent, new Vector3(0.20f, 1.30f, 0.86f),
                new Vector3(0.12f, 0.12f, 1.42f), ShooterMetal, solid: false);
            Part(PrimitiveType.Cube, "Barrel brace", parent, new Vector3(0.20f, 1.30f, 0.36f),
                new Vector3(0.20f, 0.20f, 0.34f), ShooterDark, solid: false);
            Part(PrimitiveType.Cube, "Quiver", parent, new Vector3(-0.10f, 1.28f, -0.34f),
                new Vector3(0.42f, 0.72f, 0.30f), ShooterDark, solid: false);

            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(), ShooterBody, new Vector3(0f, height * 0.5f, 0f));
        }

        private static EnemySilhouette BuildGeneric(Transform parent, EnemyDef def)
        {
            var height = Mathf.Clamp(1.4f + def.Health * 0.004f, 1.4f, 2.4f);
            var radius = Mathf.Clamp(0.32f + def.Health * 0.0015f, 0.32f, 0.7f);
            var body = Part(PrimitiveType.Capsule, "Body", parent, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), GenericBody, solid: true);
            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(), GenericBody, new Vector3(0f, height * 0.5f, 0f));
        }

        private static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale, Color color, bool solid)
        {
            var slot = color == ChaserHorn || color == ShooterMetal ? StyleSlot.EnemyAccent : StyleSlot.EnemyBody;
            return Styled(parent, type, name, localPosition, localScale, slot, solid);
        }
    }
}
