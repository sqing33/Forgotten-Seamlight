using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具,不是游戏内容】任务 8.1 用的"测试武器":一把只有一段普攻的剑,加一个带冷却的武器技能。
    /// 它是用代码拼出来的武器定义,不在 weapons.json 里,数字只为让测试好算(伤害是整数、阶段时长是整帧)。
    /// 正式的武器见 weapons.json(铁刃、细剑、步枪、手炮)。
    /// </summary>
    public static class TestWeapons
    {
        public const string BladeId = "weapon.test_blade";
        public const string SwingId = "test_blade.swing";
        public const string ThrustId = "test_blade.thrust";

        /// <summary>测试剑的基础伤害。</summary>
        public const float BladeDamage = 10f;

        /// <summary>普攻:面前 90 度、半径 2.5 米的扇形。</summary>
        public const float SwingRadius = 2.5f;
        public const float SwingAngle = 90f;

        /// <summary>武器技能:面前长 4 米、宽 1 米的盒,伤害两倍,冷却 2 秒。</summary>
        public const float ThrustLength = 4f;
        public const float ThrustWidth = 1f;
        public const float ThrustDamageScale = 2f;
        public const float ThrustCooldown = 2f;

        /// <summary>每次调用给一份新的定义,测试可以放心改它。</summary>
        public static WeaponDef CreateBlade()
        {
            return new WeaponDef
            {
                Id = BladeId,
                NameKey = BladeId + ".name",
                DescKey = BladeId + ".desc",
                Type = WeaponType.Sword,
                BaseDamage = BladeDamage,
                Combo = new ComboDef
                {
                    ResetInterval = 0.8f,
                    InputBuffer = 0.2f,
                    Stages = new List<AttackTimelineDef> { CreateSwing() },
                },
                Skill = new WeaponSkillDef
                {
                    Cooldown = ThrustCooldown,
                    Timeline = CreateThrust(),
                },
            };
        }

        /// <summary>测试剑的普攻时间轴:起手 0.1 秒、生效窗口 0.15 秒(跨好几帧)、收招 0.3 秒,收招可以被闪避取消。</summary>
        public static AttackTimelineDef CreateSwing()
        {
            return new AttackTimelineDef
            {
                Id = SwingId,
                Windup = 0.1f,
                Active = 0.15f,
                Recovery = 0.3f,
                DamageScale = 1f,
                MoveSpeedScale = 0.4f,
                DodgeCancel = new List<AttackPhase> { AttackPhase.Recovery },
                Shape = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = SwingRadius, Angle = SwingAngle },
            };
        }

        public static AttackTimelineDef CreateThrust()
        {
            return new AttackTimelineDef
            {
                Id = ThrustId,
                Windup = 0.1f,
                Active = 0.1f,
                Recovery = 0.2f,
                DamageScale = ThrustDamageScale,
                MoveSpeedScale = 0.4f,
                DodgeCancel = new List<AttackPhase> { AttackPhase.Recovery },
                Shape = new HitShapeDef { Kind = HitShapeKind.Box, Length = ThrustLength, Width = ThrustWidth },
            };
        }
    }
}
