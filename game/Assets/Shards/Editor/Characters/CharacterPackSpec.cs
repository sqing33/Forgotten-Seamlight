using System.Collections.Generic;
using System.Linq;
using Shards.Game.Characters;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>一个动作从模型文件的哪一段动画导入。</summary>
    public sealed class MotionImportSpec
    {
        public MotionImportSpec(
            CharacterMotion motion,
            string take,
            CharacterMotionLayer layer,
            bool loop = false,
            float strikeStart = 0f,
            float strikeEnd = 0f,
            int firstFrame = -1,
            int lastFrame = -1,
            bool inPlace = false)
        {
            Motion = motion;
            Take = take;
            Layer = layer;
            Loop = loop;
            StrikeStart = strikeStart;
            StrikeEnd = strikeEnd;
            FirstFrame = firstFrame;
            LastFrame = lastFrame;
            InPlace = inPlace;
        }

        public CharacterMotion Motion { get; }

        /// <summary>模型文件里这段动画的名字。同一段动画可以给多个动作用。</summary>
        public string Take { get; }

        public CharacterMotionLayer Layer { get; }

        public bool Loop { get; }

        /// <summary>剪辑里"出手"开始与结束的时刻(秒),见 <see cref="CharacterMotionClip"/>。</summary>
        public float StrikeStart { get; }

        public float StrikeEnd { get; }

        /// <summary>只取这段动画的一部分时的起止帧;-1 表示从头、到尾。</summary>
        public int FirstFrame { get; }

        public int LastFrame { get; }

        /// <summary>
        /// 这段动画自己带着水平位移(例如翻滚把髋部挪出去一截)时设为真:导入时把位移抹平成原地动作,
        /// 位移只由代码给(design.md D8)。
        /// </summary>
        public bool InPlace { get; }

        /// <summary>导入后剪辑的名字:整段用动画名,截取一部分时带上帧范围。</summary>
        public string ClipName => FirstFrame < 0 && LastFrame < 0 ? Take : $"{Take}@{(FirstFrame < 0 ? 0 : FirstFrame)}-{(LastFrame < 0 ? "end" : LastFrame.ToString())}";
    }

    /// <summary>一种手持武器模型的导入与挂法。</summary>
    public sealed class HeldPropImportSpec
    {
        public HeldWeaponKind Kind;
        public string ModelPath;
        public string PalettePath;
        public Vector3 HandPosition;
        public Quaternion HandRotation = Quaternion.identity;
        public Vector3 ViewPosition;
        public Quaternion ViewRotation = Quaternion.identity;
    }

    /// <summary>
    /// 一套第三方角色资源怎么导入、怎么绑定到动作表:导入设置(<see cref="CharacterAssetPostprocessor"/>)
    /// 和绑定数据的生成(<see cref="CharacterRigGenerator"/>)都只读这份说明,所以重新导入能得到同样的结果(design.md D2)。
    /// </summary>
    public sealed class CharacterPackSpec
    {
        /// <summary>这套资源的标识:与运行时可选角色表 <see cref="PlayableCharacters"/> 里的 id 一致。</summary>
        public string Id;

        public string DisplayName;

        /// <summary>资源所在的目录(以 Assets/ 开头)。目录下的模型与贴图都按这份说明导入。</summary>
        public string Folder;

        public string CharacterModelPath;

        /// <summary>
        /// 动画来自哪个模型文件;留空表示用 <see cref="CharacterModelPath"/> 自己的动画。
        /// 指向另一个模型时:角色模型只导入骨架、不导入动画,生成器把这里的剪辑复制一份并按她的骨骼长度改写
        /// (见 <see cref="CharacterRigGenerator"/>)。
        /// </summary>
        public string ClipSourcePath;

        public string BodyPalettePath;

        /// <summary>导入时的整体缩放:把模型缩放到目标身高。</summary>
        public float ModelScale = 1f;

        /// <summary>缩放后的目标身高(米)。</summary>
        public float TargetHeight = 1.7f;

        /// <summary>把模型摆成正面朝 +Z 所需的旋转(欧拉角,度)。</summary>
        public Vector3 ModelEuler;

        /// <summary>跑动剪辑按原速播放时对应的移动速度(米/秒)。</summary>
        public float RunCycleSpeed = 5f;

        /// <summary>脸离脚底的高度(米);0 表示按身高推算(见 <see cref="Shards.Game.Player.PlayerAvatar"/>)。</summary>
        public float FaceHeight;

        /// <summary>抹平水平位移时处理的骨骼(带着整个身体移动的那几根)。</summary>
        public List<string> InPlaceBones = new List<string>();

        public string HandBone;

        public string HeadBone;

        public string UpperBodyRootBone;

        public List<string> UpperBodyExcludedBones = new List<string>();

        public List<string> UnusedParts = new List<string>();

        public List<MotionImportSpec> Motions = new List<MotionImportSpec>();

        public List<HeldPropImportSpec> Props = new List<HeldPropImportSpec>();

        /// <summary>生成的绑定数据在 Resources 下的路径(见 <see cref="CharacterRigGenerator.RigAssetPath"/>)。</summary>
        public string RigResourcePath;

        /// <summary>
        /// 要导入的剪辑(按剪辑名去重,顺序同动作表):模型文件里的动画远多于用到的,只有这些会被导入。
        /// 多个动作可以共用一段剪辑。
        /// </summary>
        public IReadOnlyList<MotionImportSpec> UsedClips => Motions.GroupBy(motion => motion.ClipName).Select(group => group.First()).ToList();

        /// <summary>某段剪辑是否要循环:只要有一个用它的动作是循环的。</summary>
        public bool IsLoopingClip(string clipName) => Motions.Any(motion => motion.ClipName == clipName && motion.Loop);

        /// <summary>某段剪辑是否要抹平水平位移。</summary>
        public bool IsInPlaceClip(string clipName) => Motions.Any(motion => motion.ClipName == clipName && motion.InPlace);

        public bool Owns(string assetPath) => assetPath.Replace('\\', '/').StartsWith(Folder + "/", System.StringComparison.Ordinal);

        public bool IsCharacterModel(string assetPath) => assetPath.Replace('\\', '/') == CharacterModelPath;

        /// <summary>动画是否来自另一个模型文件。</summary>
        public bool HasExternalClipSource => !string.IsNullOrEmpty(ClipSourcePath)
            && ClipSourcePath.Replace('\\', '/') != CharacterModelPath.Replace('\\', '/');
    }

    /// <summary>登记在案的角色资源。</summary>
    public static class CharacterPacks
    {
        /// <summary>玩家角色用的那一套。第一阶段是 CC0 的替身;换成游戏自己的美术时改这里指向新的说明。</summary>
        public static CharacterPackSpec Player => KayKitAdventurers.Spec;

        public static IEnumerable<CharacterPackSpec> All
        {
            get
            {
                yield return KayKitAdventurers.Spec;
                yield return CloakWoman.Spec;
                yield return Lampkeeper.Spec;
            }
        }

        /// <summary>按标识找一套资源;没有登记过这个标识时返回空。</summary>
        public static CharacterPackSpec Find(string id) => All.FirstOrDefault(pack => pack.Id == id);

        public static CharacterPackSpec FindOwner(string assetPath) => All.FirstOrDefault(pack => pack.Owns(assetPath));
    }
}
