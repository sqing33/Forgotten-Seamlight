using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>一个动作对应的剪辑,以及把它对齐到代码时间轴所需的标记(design.md D8)。</summary>
    [Serializable]
    public sealed class CharacterMotionClip
    {
        public CharacterMotion Motion;

        public AnimationClip Clip;

        public bool Loop;

        public CharacterMotionLayer Layer;

        /// <summary>
        /// 剪辑里"出手"开始的时刻(秒):时间轴的起手阶段被映射到 0 到这里。
        /// 只对跟着攻击时间轴走的动作有意义。
        /// </summary>
        public float StrikeStart;

        /// <summary>
        /// 剪辑里"出手"结束的时刻(秒):时间轴的生效窗口被映射到 <see cref="StrikeStart"/> 到这里,
        /// 收招被映射到这里到剪辑末尾。
        /// </summary>
        public float StrikeEnd;

        /// <summary>剪辑的时长(秒)。</summary>
        public float Length => Clip != null ? Clip.length : 0f;
    }

    /// <summary>一种手持武器的模型和它的两种挂法。</summary>
    [Serializable]
    public sealed class CharacterHeldProp
    {
        public HeldWeaponKind Kind;

        /// <summary>武器模型(导入的模型资源的根)。</summary>
        public GameObject Model;

        /// <summary>模型用的调色板贴图。</summary>
        public Texture2D Palette;

        /// <summary>挂在手上时,模型相对手部挂点的位置与朝向。</summary>
        public Vector3 HandPosition;

        public Quaternion HandRotation = Quaternion.identity;

        /// <summary>
        /// 挂在第一人称视图锚点上时,模型相对锚点的位置与朝向(design.md D9:同一个武器模型换一个挂点)。
        /// 视图锚点的约定是 +Z 指向画面里,+Y 向上。
        /// </summary>
        public Vector3 ViewPosition;

        public Quaternion ViewRotation = Quaternion.identity;
    }

    /// <summary>
    /// 一套带动画角色的绑定数据:模型、每个动作用哪段剪辑、挂点骨骼、手持武器模型。
    /// 这个资产由 <c>Shards.Editor.Characters.CharacterRigGenerator</c> 生成到 <c>Assets/Generated/</c>(design.md D2),不手改;
    /// 运行时按资源路径读出。以后换成游戏自己的角色美术时,生成一份新的绑定数据即可,驱动代码不动。
    /// </summary>
    public sealed class CharacterRigAsset : ScriptableObject
    {
        /// <summary>玩家角色的绑定数据在 Resources 下的路径。</summary>
        public const string PlayerResourcePath = "Characters/PlayerRig";

        /// <summary>披风女子的绑定数据在 Resources 下的路径。</summary>
        public const string CloakWomanResourcePath = "Characters/CloakWomanRig";

        /// <summary>守灯人(第三名正式角色)的绑定数据在 Resources 下的路径。</summary>
        public const string LampkeeperResourcePath = "Characters/LampkeeperRig";

        /// <summary>这套资源的名字(只用于日志)。</summary>
        public string DisplayName;

        /// <summary>角色模型(导入的模型资源的根)。原点在脚底。</summary>
        public GameObject Model;

        /// <summary>
        /// 把模型摆正所需的旋转(欧拉角,度):实例化后模型根节点的本地朝向,使角色正面朝 +Z。
        /// </summary>
        public Vector3 ModelEuler;

        /// <summary>跑动剪辑按原速播放时对应的移动速度(米/秒);实际播放速度按角色的移动速度成比例调整。</summary>
        public float RunCycleSpeed = 5f;

        /// <summary>
        /// 脸离脚底的高度(米)。0 表示不指定,沿用按身高推算的公式(见 <see cref="Shards.Game.Player.PlayerAvatar"/>)。
        /// </summary>
        public float FaceHeight;

        /// <summary>角色模型的身高(米),用于校验。</summary>
        public float Height;

        /// <summary>身体用的调色板贴图。</summary>
        public Texture2D BodyPalette;

        /// <summary>身体材质用的着色器。由生成脚本引用,保证构建产物里带着它。</summary>
        public Shader BodyShader;

        /// <summary>模型里随角色一起导入、但不使用的部件(自带的盾、备用武器等),实例化后移除。</summary>
        public List<string> UnusedParts = new List<string>();

        /// <summary>右手的挂点骨骼:手持武器挂在它下面。</summary>
        public string HandBone;

        /// <summary>头部骨骼:用来标出角色的正面。</summary>
        public string HeadBone;

        /// <summary>上半身层的起点骨骼:它和它下面的骨骼属于上半身。</summary>
        public string UpperBodyRootBone;

        /// <summary>上半身层里不跟着动的分支(例如从上半身根骨骼分出去的腿)。</summary>
        public List<string> UpperBodyExcludedBones = new List<string>();

        public List<CharacterMotionClip> Motions = new List<CharacterMotionClip>();

        public List<CharacterHeldProp> Props = new List<CharacterHeldProp>();

        public CharacterMotionClip FindMotion(CharacterMotion motion)
        {
            for (var i = 0; i < Motions.Count; i++)
            {
                if (Motions[i].Motion == motion)
                {
                    return Motions[i];
                }
            }

            return null;
        }

        public CharacterHeldProp FindProp(HeldWeaponKind kind)
        {
            for (var i = 0; i < Props.Count; i++)
            {
                if (Props[i].Kind == kind)
                {
                    return Props[i];
                }
            }

            return null;
        }

        /// <summary>按资源路径读出绑定数据;没有生成过时返回空。</summary>
        public static CharacterRigAsset Load(string resourcePath) => Resources.Load<CharacterRigAsset>(resourcePath);

        /// <summary>读出玩家角色的绑定数据;没有生成过时返回空。</summary>
        public static CharacterRigAsset LoadPlayer() => Load(PlayerResourcePath);
    }
}
