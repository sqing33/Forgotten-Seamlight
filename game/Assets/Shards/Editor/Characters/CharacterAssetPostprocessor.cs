using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>
    /// 第三方角色资源的导入设置(design.md D2:导入配置来自代码,重新导入能复现)。
    /// 只处理登记在 <see cref="CharacterPacks"/> 里的目录;设置的内容取自对应的 <see cref="CharacterPackSpec"/>。
    /// 改了这里或说明里影响导入结果的内容之后,把 <see cref="Version"/> 加一,Unity 会重新导入。
    /// </summary>
    /// <remarks>
    /// 加了"动画来自另一个模型"的角色之后 <see cref="Version"/> 没有变:骑士的导入结果必须原样保留,已有资产不重新导入;
    /// 新角色是第一次导入,直接按新逻辑走。
    /// </remarks>
    public sealed class CharacterAssetPostprocessor : AssetPostprocessor
    {
        private const uint Version = 4;

        public override uint GetVersion() => Version;

        private void OnPreprocessModel()
        {
            var pack = CharacterPacks.FindOwner(assetPath);
            if (pack == null)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            var animated = pack.IsCharacterModel(assetPath);

            // 几何:按说明缩放到目标身高;把模型文件的坐标轴换算烘进网格,得到 Y 向上、正面朝 +Z、根节点没有多余旋转的层级。
            importer.useFileScale = true;
            importer.globalScale = pack.ModelScale;
            importer.bakeAxisConversion = true;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.addCollider = false;
            importer.swapUVChannels = false;
            importer.generateSecondaryUV = false;

            // 材质不随模型导入:身体材质由运行时的 CharacterMaterials 提供(以后换成赛璐璐着色器)。
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            // 骨架:通用骨架,从这个模型建 Avatar;不指定根运动节点——位移只来自代码(design.md D8)。
            importer.animationType = animated ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            importer.avatarSetup = animated ? ModelImporterAvatarSetup.CreateFromThisModel : ModelImporterAvatarSetup.NoAvatar;
            importer.motionNodeName = string.Empty;
            importer.optimizeGameObjects = false;
            // 动画来自另一个模型的角色(见 CharacterPackSpec.ClipSourcePath)只导入骨架,剪辑由生成器从那个模型复制过来。
            importer.importAnimation = animated && !pack.HasExternalClipSource;
            importer.importConstraints = false;
            if (animated)
            {
                importer.resampleCurves = true;
                importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                importer.animationRotationError = 0.5f;
                importer.animationPositionError = 0.5f;
                importer.animationScaleError = 0.5f;
            }
        }

        /// <summary>
        /// 动画切分:模型文件里的动画远多于用到的,只把动作表里出现的那些导入成剪辑,并按说明标上是否循环。
        /// 这个回调在模型文件已经读过之后调用,所以能拿到文件里全部动画的清单。
        /// </summary>
        private void OnPreprocessAnimation()
        {
            var pack = CharacterPacks.FindOwner(assetPath);
            if (pack == null || !pack.IsCharacterModel(assetPath) || pack.HasExternalClipSource)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            var available = importer.defaultClipAnimations.ToDictionary(clip => clip.takeName, clip => clip);
            var clips = new List<ModelImporterClipAnimation>();
            foreach (var spec in pack.UsedClips)
            {
                if (!available.TryGetValue(spec.Take, out var take))
                {
                    Debug.LogError($"[Shards][Import] {assetPath} 里没有名为 {spec.Take} 的动画(动作表要用它)。文件里有:{string.Join(", ", available.Keys)}");
                    continue;
                }

                clips.Add(new ModelImporterClipAnimation
                {
                    name = spec.ClipName,
                    takeName = spec.Take,
                    firstFrame = spec.FirstFrame < 0 ? take.firstFrame : take.firstFrame + spec.FirstFrame,
                    lastFrame = spec.LastFrame < 0 ? take.lastFrame : take.firstFrame + spec.LastFrame,
                    wrapMode = WrapMode.Default,
                    loopTime = pack.IsLoopingClip(spec.ClipName),
                    loopPose = false,
                    lockRootRotation = false,
                    lockRootHeightY = false,
                    lockRootPositionXZ = false,
                    keepOriginalOrientation = true,
                    keepOriginalPositionY = true,
                    keepOriginalPositionXZ = true,
                });
            }

            importer.clipAnimations = clips.ToArray();
        }

        /// <summary>
        /// 抹平剪辑自带的水平位移:翻滚这类动画把髋部挪出去一截再停在那里,而位移在这个游戏里只由代码给。
        /// 把带着身体移动的那几根骨骼的水平位置曲线固定在第一帧的值上,动作就成了原地的。
        /// </summary>
        private void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            var pack = CharacterPacks.FindOwner(assetPath);
            if (pack == null || pack.InPlaceBones.Count == 0 || !pack.IsInPlaceClip(clip.name))
            {
                return;
            }

            var flattened = 0;
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                var bone = binding.path.Substring(binding.path.LastIndexOf('/') + 1);
                var isPlanar = binding.propertyName == "m_LocalPosition.x" || binding.propertyName == "m_LocalPosition.z";
                if (!isPlanar || binding.type != typeof(Transform) || !pack.InPlaceBones.Contains(bone))
                {
                    continue;
                }

                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                var start = curve.length > 0 ? curve.keys[0].value : 0f;
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, clip.length, start));
                flattened++;
            }

            var expected = pack.InPlaceBones.Count * 2;
            if (flattened != expected)
            {
                Debug.LogError($"[Shards][Import] {assetPath} 的剪辑 {clip.name}:要抹平 {string.Join("、", pack.InPlaceBones)} 的水平位移,但只找到 {flattened} 条位置曲线(应为 {expected} 条)。");
            }
        }

        private void OnPreprocessTexture()
        {
            var pack = CharacterPacks.FindOwner(assetPath);
            if (pack == null)
            {
                return;
            }

            // 调色板贴图:每个面只取其中一小块纯色或渐变,所以不要多级渐远、不压缩,边缘不重复。
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 1024;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
        }
    }
}
