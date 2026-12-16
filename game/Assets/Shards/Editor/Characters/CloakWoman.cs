using System.Collections.Generic;
using Shards.Game.Characters;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>
    /// 游戏自己的角色"披风女子"的导入说明:身体与骨架在 <c>Assets/Authored/Characters/CloakWoman/</c>,
    /// 动画沿用骑士的剪辑(骨骼名与层级相同,生成器按她的腿长改写髋部高度)。
    /// </summary>
    /// <remarks>
    /// 下面的数字对着 Blender 里的实测(2026-12-17):模型原始身高 1.751(脚底到发顶),正面朝 -Z;
    /// FaceHeight 是换算到最终单位后眼睛的高度。
    /// </remarks>
    public static class CloakWoman
    {
        public const string Folder = "Assets/Authored/Characters/CloakWoman";

        /// <summary>模型的原始身高(模型单位,脚底到发顶)。</summary>
        public const float SourceHeight = 1.751f;

        /// <summary>缩放后的目标身高(米)。</summary>
        public const float TargetHeight = 1.68f;

        /// <summary>跑动剪辑按原速播放时对应的移动速度(米/秒)。</summary>
        public const float RunCycleSpeed = 4.5f;

        /// <summary>脸离脚底的高度(米)。</summary>
        public const float FaceHeight = 1.52f;

        public static readonly CharacterPackSpec Spec = Create();

        private static CharacterPackSpec Create()
        {
            // 长杖按"握点在原点"制作:杖身沿模型的 +Y,晶石在 +Y 端(和骑士剑同一个约定)。
            return new CharacterPackSpec
            {
                Id = PlayableCharacters.CloakWomanId,
                DisplayName = "披风女子",
                Folder = Folder,
                CharacterModelPath = Folder + "/cloak_woman.fbx",
                ClipSourcePath = KayKitAdventurers.Folder + "/Knight.fbx",
                BodyPalettePath = Folder + "/cloak_woman_palette.png",
                ModelScale = TargetHeight / SourceHeight,
                TargetHeight = TargetHeight,
                ModelEuler = new Vector3(0f, 180f, 0f),
                RunCycleSpeed = RunCycleSpeed,
                FaceHeight = FaceHeight,
                InPlaceBones = new List<string> { "root", "hips" },
                HandBone = "handslot.r",
                HeadBone = "head",
                UpperBodyRootBone = "spine",
                UnusedParts = new List<string>(),
                Motions = KayKitAdventurers.CreateMotions(),
                Props = new List<HeldPropImportSpec>
                {
                    new HeldPropImportSpec
                    {
                        Kind = HeldWeaponKind.Sword,
                        ModelPath = Folder + "/cloak_woman_staff.fbx",
                        PalettePath = Folder + "/cloak_woman_palette.png",
                        HandRotation = Quaternion.identity,
                        // 画面里的摆法同骑士剑:杖身朝里(锚点的 +Z)。
                        ViewRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward),
                    },
                    new HeldPropImportSpec
                    {
                        // 弩直接用骑士那套资源里的文件,不复制。
                        Kind = HeldWeaponKind.Gun,
                        ModelPath = KayKitAdventurers.Folder + "/crossbow_2handed.fbx",
                        PalettePath = KayKitAdventurers.Folder + "/rogue_texture.png",
                        // 弩的前端对着手指向的方向,弩的上方对着手背一侧。
                        HandRotation = Quaternion.LookRotation(Vector3.down, Vector3.left),
                        // 画面里:前端朝里,正着拿。
                        ViewRotation = Quaternion.LookRotation(Vector3.back, Vector3.up),
                    },
                },
                RigResourcePath = CharacterRigAsset.CloakWomanResourcePath,
            };
        }
    }
}
