using System.Collections.Generic;
using Shards.Game.Characters;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>
    /// KayKit : Adventurers Character Pack 1.0(Kay Lousberg,CC0)里骑士角色的导入说明。
    /// 来源与许可见 <c>docs/third-party.md</c>;文件在 <c>Assets/Authored/Characters/KayKitAdventurers/</c>。
    /// 这是第一阶段的替身角色:游戏自己的角色美术到位后换一份说明即可。
    /// </summary>
    /// <remarks>
    /// 下面的数字都是对着导入结果量出来的(2026-12-12):
    /// 模型原始身高 2.467(含头盔顶),正面朝 -Z;各攻击剪辑的"出手"时刻取自右手挂点速度曲线的峰段(30 帧/秒)。
    /// </remarks>
    public static class KayKitAdventurers
    {
        public const string Folder = "Assets/Authored/Characters/KayKitAdventurers";

        /// <summary>模型的原始身高(模型单位,脚底到头盔顶)。</summary>
        public const float SourceHeight = 2.467f;

        public static readonly CharacterPackSpec Spec = Create();

        private static CharacterPackSpec Create()
        {
            const float TargetHeight = 1.7f;

            // 武器模型按"握把在原点"制作:剑刃沿模型的 +Y,弩的前端沿模型的 -Z。
            // 手部挂点骨骼的 +Y 是"手指向的方向",-X 是手背朝上时的上方。
            return new CharacterPackSpec
            {
                Id = PlayableCharacters.KnightId,
                DisplayName = "KayKit Adventurers 1.0 / Knight",
                Folder = Folder,
                CharacterModelPath = Folder + "/Knight.fbx",
                BodyPalettePath = Folder + "/knight_texture.png",
                ModelScale = TargetHeight / SourceHeight,
                TargetHeight = TargetHeight,
                ModelEuler = new Vector3(0f, 180f, 0f),
                RunCycleSpeed = 5f,
                InPlaceBones = new List<string> { "root", "hips" },
                HandBone = "handslot.r",
                HeadBone = "head",
                UpperBodyRootBone = "spine",
                UnusedParts = new List<string>
                {
                    "Rectangle_Shield", "Round_Shield", "Spike_Shield", "Badge_Shield",
                    "1H_Sword_Offhand", "2H_Sword", "1H_Sword",
                },
                Motions = CreateMotions(),
                Props = new List<HeldPropImportSpec>
                {
                    new HeldPropImportSpec
                    {
                        Kind = HeldWeaponKind.Sword,
                        ModelPath = Folder + "/sword_1handed.fbx",
                        PalettePath = Folder + "/knight_texture.png",
                        HandRotation = Quaternion.identity,
                        // 画面里:剑刃朝里(锚点的 +Z),剑身的宽面对着镜头。
                        ViewRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward),
                    },
                    new HeldPropImportSpec
                    {
                        Kind = HeldWeaponKind.Gun,
                        ModelPath = Folder + "/crossbow_2handed.fbx",
                        PalettePath = Folder + "/rogue_texture.png",
                        // 弩的前端对着手指向的方向,弩的上方对着手背一侧。
                        HandRotation = Quaternion.LookRotation(Vector3.down, Vector3.left),
                        // 画面里:前端朝里,正着拿。
                        ViewRotation = Quaternion.LookRotation(Vector3.back, Vector3.up),
                    },
                },
                RigResourcePath = CharacterRigAsset.PlayerResourcePath,
            };
        }

        /// <summary>
        /// 骑士的动作表。骨骼名与层级和骑士相同的角色(例如 <see cref="CloakWoman"/>)直接共用这张表:
        /// 剪辑由生成器按她的骨骼长度改写,动作表本身不变。
        /// </summary>
        public static List<MotionImportSpec> CreateMotions()
        {
            const CharacterMotionLayer Locomotion = CharacterMotionLayer.Locomotion;
            const CharacterMotionLayer Upper = CharacterMotionLayer.UpperBody;
            const CharacterMotionLayer Full = CharacterMotionLayer.FullBody;

            return new List<MotionImportSpec>
            {
                new MotionImportSpec(CharacterMotion.Idle, "Idle", Locomotion, loop: true),
                new MotionImportSpec(CharacterMotion.RunForward, "Running_A", Locomotion, loop: true),
                new MotionImportSpec(CharacterMotion.RunBackward, "Walking_Backwards", Locomotion, loop: true),
                new MotionImportSpec(CharacterMotion.StrafeLeft, "Running_Strafe_Left", Locomotion, loop: true),
                new MotionImportSpec(CharacterMotion.StrafeRight, "Running_Strafe_Right", Locomotion, loop: true),

                // 代码里的跳跃一按就离地,所以跳过剪辑开头的下蹲蓄力,只用蹬地腾空的那一段。
                new MotionImportSpec(CharacterMotion.JumpStart, "Jump_Start", Locomotion, firstFrame: 8),
                new MotionImportSpec(CharacterMotion.Airborne, "Jump_Idle", Locomotion, loop: true),
                new MotionImportSpec(CharacterMotion.Land, "Jump_Land", Locomotion),

                // 原始剪辑把 root 和 hips 两根骨骼挪出去 0.3 到 0.8 个单位再停在那里,导入时抹平;位移由代码给。
                new MotionImportSpec(CharacterMotion.DodgeForward, "Dodge_Forward", Full, inPlace: true),
                new MotionImportSpec(CharacterMotion.DodgeBackward, "Dodge_Backward", Full, inPlace: true),
                new MotionImportSpec(CharacterMotion.DodgeLeft, "Dodge_Left", Full, inPlace: true),
                new MotionImportSpec(CharacterMotion.DodgeRight, "Dodge_Right", Full, inPlace: true),

                new MotionImportSpec(CharacterMotion.Flinch, "Hit_A", Upper),
                new MotionImportSpec(CharacterMotion.Stagger, "Hit_B", Full),
                new MotionImportSpec(CharacterMotion.Death, "Death_A", Full),

                new MotionImportSpec(CharacterMotion.MeleeSwing1, "1H_Melee_Attack_Slice_Diagonal", Upper, strikeStart: 0.333f, strikeEnd: 0.467f),
                new MotionImportSpec(CharacterMotion.MeleeSwing2, "1H_Melee_Attack_Slice_Horizontal", Upper, strikeStart: 0.2f, strikeEnd: 0.333f),
                new MotionImportSpec(CharacterMotion.MeleeSwing3, "1H_Melee_Attack_Stab", Upper, strikeStart: 0.333f, strikeEnd: 0.433f),

                // 终结段:跃起下劈,全身动作。
                new MotionImportSpec(CharacterMotion.MeleeFinisher, "1H_Melee_Attack_Chop", Full, strikeStart: 0.533f, strikeEnd: 0.633f),

                // 突进斩:包里没有单手的突进斩击,用双手突刺(身体前冲)代替。
                new MotionImportSpec(CharacterMotion.DashAttack, "2H_Melee_Attack_Stab", Full, strikeStart: 0.333f, strikeEnd: 0.433f),

                new MotionImportSpec(CharacterMotion.GuardHold, "Blocking", Upper, loop: true),
                new MotionImportSpec(CharacterMotion.GuardHit, "Block_Hit", Upper),
                new MotionImportSpec(CharacterMotion.Parry, "Block_Attack", Upper),

                // 持枪待机:包里没有长枪的腰间持握,用双手近战的持握姿势代替。
                new MotionImportSpec(CharacterMotion.GunHold, "2H_Melee_Idle", Upper, loop: true),
                new MotionImportSpec(CharacterMotion.GunAim, "2H_Ranged_Aiming", Upper, loop: true),

                // 开枪与蓄能弹共用一段剪辑:0.267 秒举枪到位,0.267–0.333 秒是后坐。
                new MotionImportSpec(CharacterMotion.GunFire, "2H_Ranged_Shoot", Upper, strikeStart: 0.267f, strikeEnd: 0.333f),
                new MotionImportSpec(CharacterMotion.GunChargedShot, "2H_Ranged_Shoot", Upper, strikeStart: 0.267f, strikeEnd: 0.333f),

                // 换武:包里没有换武动作,取"使用物品"里伸手去拿的前 0.6 秒,按规则给的换武时长播完。
                new MotionImportSpec(CharacterMotion.WeaponSwap, "Use_Item", Upper, firstFrame: 0, lastFrame: 18),
            };
        }
    }
}
