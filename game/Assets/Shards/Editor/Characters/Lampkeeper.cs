using Shards.Game.Characters;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>
    /// 第三名正式角色「守灯人」的角色包说明(WP-13)。
    /// 正式模型/骨架/动作集尚未到位,按现有角色管线的占位方案落地:复用 KayKit Adventurers 的骑士模型与动作,
    /// 只换 rogue_texture 调色板做一个可区分的占位外形;素材缺口记在 WP-13 交付说明里。
    /// </summary>
    public static class Lampkeeper
    {
        public const string DisplayName = "守灯人（占位：KayKit Knight 换色）";

        public static readonly CharacterPackSpec Spec = Create();

        private static CharacterPackSpec Create()
        {
            var knight = KayKitAdventurers.Spec;
            return new CharacterPackSpec
            {
                Id = PlayableCharacters.LampkeeperId,
                DisplayName = DisplayName,
                Folder = KayKitAdventurers.Folder,
                CharacterModelPath = knight.CharacterModelPath,
                BodyPalettePath = KayKitAdventurers.Folder + "/rogue_texture.png",
                ModelScale = knight.ModelScale,
                TargetHeight = knight.TargetHeight,
                ModelEuler = knight.ModelEuler,
                RunCycleSpeed = knight.RunCycleSpeed,
                InPlaceBones = knight.InPlaceBones,
                HandBone = knight.HandBone,
                HeadBone = knight.HeadBone,
                UpperBodyRootBone = knight.UpperBodyRootBone,
                UpperBodyExcludedBones = knight.UpperBodyExcludedBones,
                UnusedParts = knight.UnusedParts,
                Motions = KayKitAdventurers.CreateMotions(),
                Props = knight.Props,
                RigResourcePath = CharacterRigAsset.LampkeeperResourcePath,
            };
        }
    }
}
