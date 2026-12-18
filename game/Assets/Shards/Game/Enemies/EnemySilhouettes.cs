using System;
using System.Collections.Generic;
using Shards.Core.Enemies;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>一个敌人在场景里的轮廓:判定身体与可见部件(design.md D11)。</summary>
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
        private static readonly Color ChaserBody = new Color(0.62f, 0.18f, 0.20f);
        private static readonly Color ChaserDark = new Color(0.38f, 0.10f, 0.12f);
        private static readonly Color ChaserHorn = new Color(0.86f, 0.80f, 0.68f);
        private static readonly Color ShooterBody = new Color(0.20f, 0.32f, 0.55f);
        private static readonly Color ShooterDark = new Color(0.11f, 0.18f, 0.34f);
        private static readonly Color ShooterMetal = new Color(0.72f, 0.76f, 0.82f);
        private static readonly Color GenericBody = new Color(0.45f, 0.30f, 0.36f);

        private static readonly Dictionary<string, Func<Transform, EnemySilhouette>> _customBuilders =
            new Dictionary<string, Func<Transform, EnemySilhouette>>(System.StringComparer.Ordinal);

        /// <summary>各画风世界的剪影注册钩子:注册后 Build 优先用它生成该 id 的轮廓。</summary>
        public static void RegisterCustomBuilder(string enemyId, Func<Transform, EnemySilhouette> builder)
        {
            _customBuilders[enemyId] = builder;
        }

        /// <summary>按敌人 id 拼出轮廓;未知的敌人给一个普通的胶囊,尺寸按生命粗略放大。</summary>
        public static EnemySilhouette Build(EnemyDef def, Transform parent, bool elite = false)
        {
            if (elite) Crown(parent);
            if (_customBuilders.TryGetValue(def.Id, out var customBuilder))
            {
                return customBuilder(parent);
            }
            switch (def.Id)
            {
                case "enemy.ink_shadow":
                    return Body(parent, PrimitiveType.Capsule, Vector3.up * 0.9f, new Vector3(0.84f, 0.9f, 0.84f));
                case "enemy.boss.ink_tide":
                    return BossVisual.Build(parent, "Inktide", 1.55f, 0.825f, 0.62f);
                case "enemy.boss.liu_bai":
                    return BossVisual.Build(parent, "LiuBai", 1.55f, 0.8f, 0.64f);
                case "enemy.charger": return Charger(parent);
                case "enemy.fluff": return Fluff(parent);
                case "enemy.boss.scarecrow": return BossVisual.Build(parent, "RiftHarvester", 1.6f, 0.71f, 0.74f);
                case "enemy.boss.mu_zhong": return BossVisual.Build(parent, "MuZhong", 1.7f, 0.8f, 0.72f);
                case "enemy.boss.zhe_cheng": return BossVisual.Build(parent, "ZheCheng", 1.75f, 0.85f, 0.72f);
                case "enemy.boss.jian_ying": return BossVisual.Build(parent, "JianYing", 1.65f, 0.75f, 0.70f);
                case "enemy.boss.die_qiao": return BossVisual.Build(parent, "DieQiao", 1.8f, 0.9f, 0.72f);
                case "enemy.boss.zhi_yuan": return BossVisual.Build(parent, "ZhiYuan", 1.6f, 0.72f, 0.68f);
                case "enemy.boss.duan_ge": return BossVisual.Build(parent, "DuanGe", 1.85f, 0.88f, 0.74f);
                case "enemy.boss.que_zhen": return BossVisual.Build(parent, "QueZhen", 1.7f, 0.8f, 0.70f);
                case "enemy.chaser":
                    return BuildChaser(parent);

                case "enemy.shooter":
                    return BuildShooter(parent);

                case "enemy.shield_guard": return BuildShieldGuard(parent);
                case "enemy.bomber": return BuildBomber(parent);
                case "enemy.supporter": return BuildSupporter(parent);
                case "enemy.flyer": return BuildFlyer(parent);

                default:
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

        /// <summary>盾卫:厚实的身板、举在身前的盾牌与背后的晶核弱点。</summary>
        private static EnemySilhouette BuildShieldGuard(Transform parent)
        {
            const float height = 1.9f;
            var body = Part(PrimitiveType.Capsule, "Body", parent, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(0.96f, height * 0.5f, 0.96f), GenericBody, solid: true);
            Styled(parent, PrimitiveType.Cube, "Shield", new Vector3(0f, 1.05f, 0.66f),
                new Vector3(0.98f, 1.18f, 0.14f), StyleSlot.EnemyAccent);
            Styled(parent, PrimitiveType.Cube, "Helmet", new Vector3(0f, height + 0.02f, 0.04f),
                new Vector3(0.5f, 0.3f, 0.5f), StyleSlot.EnemyBody);
            Styled(parent, PrimitiveType.Cube, "Back weak point", new Vector3(0f, 1.3f, -0.64f),
                new Vector3(0.5f, 0.5f, 0.24f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(40f, 0f, 45f);
            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(), GenericBody, new Vector3(0f, height * 0.5f, 0f));
        }

        /// <summary>投弹手:鼓起的圆身、背囊与举起的投弹臂。</summary>
        private static EnemySilhouette BuildBomber(Transform parent)
        {
            var body = Body(parent, PrimitiveType.Sphere, new Vector3(0f, 0.8f, 0f), new Vector3(1.1f, 1.1f, 1.1f));
            Styled(parent, PrimitiveType.Cube, "Satchel", new Vector3(0f, 1.2f, -0.5f),
                new Vector3(0.62f, 0.62f, 0.42f), StyleSlot.EnemyAccent);
            Styled(parent, PrimitiveType.Cube, "Lob arm", new Vector3(0.52f, 1.28f, 0.22f),
                new Vector3(0.2f, 0.2f, 0.8f), StyleSlot.EnemyBody).transform.localRotation = Quaternion.Euler(-30f, 0f, 0f);
            return body;
        }

        /// <summary>支援者:细高的身形、头顶的光环与手持的杖。</summary>
        private static EnemySilhouette BuildSupporter(Transform parent)
        {
            const float height = 1.8f;
            var body = Part(PrimitiveType.Capsule, "Body", parent, new Vector3(0f, height * 0.5f, 0f),
                new Vector3(0.62f, height * 0.5f, 0.62f), GenericBody, solid: true);
            Styled(parent, PrimitiveType.Cube, "Halo", new Vector3(0f, height + 0.26f, 0f),
                new Vector3(0.72f, 0.1f, 0.72f), StyleSlot.EnemyAccent);
            Styled(parent, PrimitiveType.Cube, "Staff", new Vector3(0.32f, 0.95f, 0.18f),
                new Vector3(0.1f, 1.5f, 0.1f), StyleSlot.EnemyAccent);
            return new EnemySilhouette(body.GetComponent<Collider>(), body.GetComponent<Renderer>(), GenericBody, new Vector3(0f, height * 0.5f, 0f));
        }

        /// <summary>飞行者:悬在空中的小身体与两片展开的翼。</summary>
        private static EnemySilhouette BuildFlyer(Transform parent)
        {
            var body = Body(parent, PrimitiveType.Sphere, new Vector3(0f, 1.1f, 0f), new Vector3(0.84f, 0.84f, 0.84f));
            for (var side = -1; side <= 1; side += 2)
                Styled(parent, PrimitiveType.Cube, side < 0 ? "Wing L" : "Wing R", new Vector3(0.62f * side, 1.16f, 0f),
                    new Vector3(0.86f, 0.08f, 0.42f), StyleSlot.EnemyAccent).transform.localRotation = Quaternion.Euler(0f, 0f, 18f * side);
            Styled(parent, PrimitiveType.Cube, "Beak", new Vector3(0f, 1.1f, 0.42f),
                new Vector3(0.14f, 0.12f, 0.26f), StyleSlot.EnemyAccent);
            return body;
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
