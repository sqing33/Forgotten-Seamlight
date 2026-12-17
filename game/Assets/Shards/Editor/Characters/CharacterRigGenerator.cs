using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Shards.Game.Characters;
using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Characters
{
    /// <summary>
    /// 生成角色的绑定数据 <see cref="CharacterRigAsset"/>(design.md D2):把导入说明里的动作表落到具体的剪辑、
    /// 模型和贴图引用上,写到 <c>Assets/Generated/Resources/Characters/</c> 下,运行时从 Resources 读。
    /// 登记在 <see cref="CharacterPacks"/> 里的每套资源各生成一份。
    /// 这个文件不手改;要变就改导入说明再重新生成(<c>tools/unity.ps1 generate</c>)。
    /// </summary>
    public static class CharacterRigGenerator
    {
        public const string PlayerRigPath = "Assets/Generated/Resources/" + CharacterRigAsset.PlayerResourcePath + ".asset";

        /// <summary>改写过的剪辑放在这个目录下,每套资源一个子目录。</summary>
        public const string ClipRoot = "Assets/Generated/Characters";

        /// <summary>髋部骨骼:改写剪辑时只保留它的位置曲线,并按腿长比例缩放。</summary>
        public const string HipsBone = "hips";

        /// <summary>量腿长用的骨骼:大腿根到脚踝。</summary>
        public const string UpperLegBone = "upperleg.l";

        public const string FootBone = "foot.l";

        /// <summary>髋部静止高度与"腿长比例 × 剪辑来源的髋部静止高度"之间允许的偏差(米)。</summary>
        public const float HipsTolerance = 0.02f;

        private const string BodyShaderName = "Universal Render Pipeline/Lit";

        public static void Generate()
        {
            foreach (var pack in CharacterPacks.All)
            {
                if (pack.HasExternalClipSource)
                {
                    GenerateExternalClips(pack);
                }

                var built = Build(pack);
                var path = RigAssetPath(pack);

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var existing = AssetDatabase.LoadAssetAtPath<CharacterRigAsset>(path);
                if (existing != null)
                {
                    // 内容没有变化时不写盘:文件原样保留(骑士的绑定数据必须和之前一模一样)。
                    if (JsonUtility.ToJson(existing) == JsonUtility.ToJson(built))
                    {
                        UnityEngine.Object.DestroyImmediate(built);
                        Debug.Log($"[Shards][Generate] {path} 没有变化,保持原样。");
                        continue;
                    }

                    // 覆盖内容而不是换一个文件:资产的 GUID 不变。
                    EditorUtility.CopySerialized(built, existing);
                    EditorUtility.SetDirty(existing);
                    UnityEngine.Object.DestroyImmediate(built);
                }
                else
                {
                    AssetDatabase.CreateAsset(built, path);
                }

                Debug.Log($"[Shards][Generate] 已生成 {path}({pack.DisplayName},{pack.Motions.Count} 个动作)。");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        /// <summary>一套资源的绑定数据写到哪个资产文件。</summary>
        public static string RigAssetPath(CharacterPackSpec pack) => "Assets/Generated/Resources/" + pack.RigResourcePath + ".asset";

        /// <summary>改写后的剪辑存成哪个资产文件:按资源目录分文件夹,文件名就是剪辑名。</summary>
        public static string ClipAssetPath(CharacterPackSpec pack, string clipName) =>
            $"{ClipRoot}/{Path.GetFileName(pack.Folder)}/Clips/{clipName}.anim";

        /// <summary>按导入说明在内存里建一份绑定数据(不写盘)。缺剪辑、缺骨骼、缺模型时抛出异常并说明缺了什么。</summary>
        public static CharacterRigAsset Build(CharacterPackSpec pack)
        {
            var problems = new List<string>();
            var rig = ScriptableObject.CreateInstance<CharacterRigAsset>();
            rig.name = Path.GetFileNameWithoutExtension(RigAssetPath(pack));
            rig.DisplayName = pack.DisplayName;
            rig.Model = LoadCharacterModel(pack, problems);
            rig.ModelEuler = pack.ModelEuler;
            rig.RunCycleSpeed = pack.RunCycleSpeed;
            rig.FaceHeight = pack.FaceHeight;
            rig.BodyPalette = Load<Texture2D>(pack.BodyPalettePath, problems);
            rig.BodyShader = Shader.Find(BodyShaderName);
            if (rig.BodyShader == null)
            {
                problems.Add($"找不到着色器 {BodyShaderName}");
            }

            rig.UnusedParts = new List<string>(pack.UnusedParts);
            rig.HandBone = pack.HandBone;
            rig.HeadBone = pack.HeadBone;
            rig.UpperBodyRootBone = pack.UpperBodyRootBone;
            rig.UpperBodyExcludedBones = new List<string>(pack.UpperBodyExcludedBones);

            if (rig.Model != null)
            {
                rig.Height = MeasureHeight(rig.Model, pack.UnusedParts);
                foreach (var bone in new[] { pack.HandBone, pack.HeadBone, pack.UpperBodyRootBone }.Concat(pack.UpperBodyExcludedBones).Concat(pack.UnusedParts))
                {
                    if (CharacterModel.FindDeep(rig.Model.transform, bone) == null)
                    {
                        problems.Add($"模型 {pack.CharacterModelPath} 里没有名为 {bone} 的节点");
                    }
                }
            }

            // 动画来自另一个模型的角色用改写后存盘的剪辑;其余的用模型文件里导入的剪辑。
            var clips = pack.HasExternalClipSource
                ? pack.UsedClips.ToDictionary(spec => spec.ClipName, spec => AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipAssetPath(pack, spec.ClipName)))
                : FindClips(pack.CharacterModelPath);
            foreach (var motion in pack.Motions)
            {
                if (!clips.TryGetValue(motion.ClipName, out var clip) || clip == null)
                {
                    problems.Add($"动作 {motion.Motion} 要用的剪辑 {motion.ClipName} 没有导入");
                    continue;
                }

                if (motion.StrikeEnd < motion.StrikeStart || motion.StrikeEnd > clip.length + 1e-3f)
                {
                    problems.Add($"动作 {motion.Motion} 的出手标记 {motion.StrikeStart}–{motion.StrikeEnd} 秒不在剪辑 {clip.name}(长 {clip.length} 秒)之内");
                }

                rig.Motions.Add(new CharacterMotionClip
                {
                    Motion = motion.Motion,
                    Clip = clip,
                    Loop = motion.Loop,
                    Layer = motion.Layer,
                    StrikeStart = motion.StrikeStart,
                    StrikeEnd = motion.StrikeEnd,
                });
            }

            foreach (var prop in pack.Props)
            {
                rig.Props.Add(new CharacterHeldProp
                {
                    Kind = prop.Kind,
                    Model = Load<GameObject>(prop.ModelPath, problems),
                    Palette = Load<Texture2D>(prop.PalettePath, problems),
                    HandPosition = prop.HandPosition,
                    HandRotation = prop.HandRotation,
                    ViewPosition = prop.ViewPosition,
                    ViewRotation = prop.ViewRotation,
                });
            }

            if (problems.Count > 0)
            {
                UnityEngine.Object.DestroyImmediate(rig);
                throw new InvalidOperationException($"[Shards][Generate] 角色资源 {pack.DisplayName} 不完整:\n- " + string.Join("\n- ", problems));
            }

            return rig;
        }

        /// <summary>
        /// 角色自己不带动画、用另一个模型的剪辑时:把动作表用到的每个剪辑复制成一份 .anim 资产,并按她的骨骼长度改写——
        /// 去掉缩放曲线和髋部以外的位置曲线(骨骼长度用她自己的),髋部位置整体乘以腿长比例(髋部高度与腿长成比例,脚才踩地)。
        /// 已经存在的剪辑原地覆盖,资产的 GUID 不变。
        /// </summary>
        public static void GenerateExternalClips(CharacterPackSpec pack)
        {
            var problems = new List<string>();
            var model = LoadCharacterModel(pack, problems);
            var source = Load<GameObject>(pack.ClipSourcePath, problems);
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"[Shards][Generate] 角色资源 {pack.DisplayName} 不完整:\n- " + string.Join("\n- ", problems));
            }

            Debug.Log($"[Shards][Generate] {pack.DisplayName}:骨骼实测(米,导入后的最终单位) {DescribeBones(model)} | {DescribeBones(source)}");
            ValidateHipsParentSpace(pack, model, source);
            var scale = MeasureLegLength(model) / MeasureLegLength(source);
            var clips = FindClips(pack.ClipSourcePath);
            foreach (var spec in pack.UsedClips)
            {
                if (!clips.TryGetValue(spec.ClipName, out var clip))
                {
                    throw new InvalidOperationException($"[Shards][Generate] {pack.ClipSourcePath} 里没有导入名为 {spec.ClipName} 的剪辑(动作表要用它)。");
                }

                SaveClipAsset(CreateRetargetedClip(clip, scale), ClipAssetPath(pack, spec.ClipName));
            }

            ValidateHipsHeight(pack, model, source, scale);
            var hips = MeasureBoneHeight(model, HipsBone);
            var sourceHips = MeasureBoneHeight(source, HipsBone);
            Debug.Log($"[Shards][Generate] {pack.DisplayName}:腿长比例 k = {scale:F4};{HipsBone} 静止高度 {hips:F4} 米,{Path.GetFileName(pack.ClipSourcePath)} 的 {sourceHips:F4} 米 × k = {sourceHips * scale:F4} 米;" +
                $"已把 {pack.UsedClips.Count} 个剪辑从 {pack.ClipSourcePath} 复制到 {Path.GetDirectoryName(ClipAssetPath(pack, "x"))}。");
        }

        /// <summary>
        /// 按 <paramref name="scale"/> 改写一份剪辑(在内存里,不写盘):删除全部缩放曲线和髋部以外骨骼的位置曲线
        /// (骨骼长度用角色自己的),髋部的位置曲线整体乘以 <paramref name="scale"/>;旋转曲线与循环等剪辑设置原样保留。
        /// </summary>
        public static AnimationClip CreateRetargetedClip(AnimationClip source, float scale)
        {
            var clip = new AnimationClip();
            EditorUtility.CopySerialized(source, clip);

            var hipsCurves = 0;
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform))
                {
                    continue;
                }

                var isScale = binding.propertyName.StartsWith("m_LocalScale.", StringComparison.Ordinal);
                var isPosition = binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal);
                if (!isScale && !isPosition)
                {
                    continue;
                }

                if (isScale || BoneName(binding.path) != HipsBone)
                {
                    AnimationUtility.SetEditorCurve(clip, binding, null);
                    continue;
                }

                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                var keys = curve.keys;
                for (var i = 0; i < keys.Length; i++)
                {
                    var key = keys[i];
                    key.value *= scale;
                    key.inTangent *= scale;
                    key.outTangent *= scale;
                    keys[i] = key;
                }

                curve.keys = keys;
                AnimationUtility.SetEditorCurve(clip, binding, curve);
                hipsCurves++;
            }

            if (hipsCurves != 3)
            {
                UnityEngine.Object.DestroyImmediate(clip);
                throw new InvalidOperationException($"[Shards][Generate] 剪辑 {source.name} 里应该改写 {HipsBone} 的 3 条位置曲线,实际找到 {hipsCurves} 条。");
            }

            AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(source));
            return clip;
        }

        /// <summary>把一份剪辑存成 .anim 资产;这个文件已经存在时原地覆盖内容(资产的 GUID 不变)。</summary>
        public static void SaveClipAsset(AnimationClip clip, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                EditorUtility.CopySerialized(clip, existing);
                AnimationUtility.SetAnimationClipSettings(existing, settings);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(clip);
            }
            else
            {
                AssetDatabase.CreateAsset(clip, path);
            }
        }

        /// <summary>
        /// 校验髋部位置曲线所在的本地空间与剪辑来源一致:髋部的父骨骼到模型根之间不能有多余的旋转或缩放。
        /// 髋部位置曲线是相对父骨骼的本地坐标;父骨骼带着缩放或旋转时,同一条曲线摆出来的世界位置就不对
        /// (例如父骨骼放大 100 倍,髋部会被甩到 100 倍高)。
        /// </summary>
        public static void ValidateHipsParentSpace(CharacterPackSpec pack, GameObject model, GameObject source)
        {
            var parent = Bone(model, HipsBone).parent;
            var sourceParent = Bone(source, HipsBone).parent;
            var scale = parent.lossyScale;
            var sourceScale = sourceParent.lossyScale;
            var angle = Quaternion.Angle(parent.rotation, sourceParent.rotation);
            if (Vector3.Distance(scale, sourceScale) > 1e-4f || angle > 0.01f)
            {
                throw new InvalidOperationException(
                    $"[Shards][Generate] 角色资源 {pack.DisplayName} 的 {HipsBone} 父骨骼 {parent.name} 与 {Path.GetFileName(pack.ClipSourcePath)} 的 {sourceParent.name} 本地空间不一致:" +
                    $"缩放 {scale.ToString("F4")} 对 {sourceScale.ToString("F4")},旋转夹角 {angle:F2} 度。{HipsBone} 位置曲线是相对父骨骼的本地坐标,直接套用会让她的髋部落到错误的高度;" +
                    $"请让她的骨架根节点与骑士一样不带缩放和旋转(重新导出 {pack.CharacterModelPath})。");
            }
        }

        /// <summary>
        /// 校验髋部高度与腿长成比例:她的髋部静止高度应该约等于"腿长比例 × 剪辑来源的髋部静止高度",
        /// 否则髋部曲线按腿长比例缩放之后脚会离地或陷进地里。偏差超过 <see cref="HipsTolerance"/> 时抛出异常并说明数值。
        /// </summary>
        public static void ValidateHipsHeight(CharacterPackSpec pack, GameObject model, GameObject source, float scale)
        {
            var hips = MeasureBoneHeight(model, HipsBone);
            var sourceHips = MeasureBoneHeight(source, HipsBone);
            var expected = sourceHips * scale;
            var error = Mathf.Abs(hips - expected);
            if (error > HipsTolerance)
            {
                throw new InvalidOperationException(
                    $"[Shards][Generate] 角色资源 {pack.DisplayName} 的髋部高度与腿长不成比例:" +
                    $"{Path.GetFileName(pack.CharacterModelPath)} 的 {HipsBone} 静止高度是 {hips:F3} 米,腿长比例 k = {scale:F4}," +
                    $"{Path.GetFileName(pack.ClipSourcePath)} 的 {HipsBone} 静止高度 {sourceHips:F3} 米 × k = {expected:F3} 米," +
                    $"偏差 {error:F3} 米,超过 {HipsTolerance:F2} 米。髋部曲线按 k 缩放后脚会离地或陷进地里;" +
                    $"请检查模型 {pack.CharacterModelPath} 的骨骼或它的身高常量。");
            }
        }

        /// <summary>
        /// 腿长(米):大腿根骨骼到脚踝骨骼的距离,按模型资产里骨骼的世界坐标量(导入后的最终单位)。
        /// </summary>
        public static float MeasureLegLength(GameObject model) =>
            Vector3.Distance(Bone(model, UpperLegBone).position, Bone(model, FootBone).position);

        /// <summary>某根骨骼在绑定姿势下离模型原点的高度(米),按模型资产里骨骼的世界坐标量。</summary>
        public static float MeasureBoneHeight(GameObject model, string bone) => Bone(model, bone).position.y - model.transform.position.y;

        /// <summary>模型在绑定姿势下的身高(米):脚底(原点)到最高的渲染器顶端,不算不使用的部件。</summary>
        public static float MeasureHeight(GameObject model, IReadOnlyCollection<string> unusedParts)
        {
            var top = 0f;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (unusedParts.Contains(renderer.name))
                {
                    continue;
                }

                top = Mathf.Max(top, renderer.bounds.max.y - model.transform.position.y);
            }

            return top;
        }

        /// <summary>
        /// 读出角色模型。说明里的缩放与模型已导入的缩放不一致时(改了身高常量之后模型没有重新导入)先重新导入它:
        /// 导入设置只来自说明(<see cref="CharacterAssetPostprocessor"/>),重新导入能得到同样的结果。
        /// </summary>
        private static GameObject LoadCharacterModel(CharacterPackSpec pack, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(pack.CharacterModelPath) as ModelImporter;
            if (importer != null && Mathf.Abs(importer.globalScale - pack.ModelScale) > 1e-5f)
            {
                Debug.Log($"[Shards][Generate] {pack.CharacterModelPath} 的导入缩放 {importer.globalScale:F5} 与说明里的 {pack.ModelScale:F5} 不一致,重新导入。");
                AssetDatabase.ImportAsset(pack.CharacterModelPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }

            return Load<GameObject>(pack.CharacterModelPath, problems);
        }

        private static Dictionary<string, AnimationClip> FindClips(string modelPath) =>
            AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(clip => clip.name, clip => clip);

        private static Transform Bone(GameObject model, string bone) =>
            CharacterModel.FindDeep(model.transform, bone)
            ?? throw new InvalidOperationException($"[Shards][Generate] 模型 {AssetDatabase.GetAssetPath(model)} 里没有名为 {bone} 的骨骼。");

        private static string BoneName(string path) => path.Substring(path.LastIndexOf('/') + 1);

        /// <summary>从模型根到髋部每一层的本地位置、旋转、缩放,以及髋部与量腿长用的两根骨骼的世界坐标(米),只用于日志。</summary>
        private static string DescribeBones(GameObject model)
        {
            var hips = Bone(model, HipsBone);
            var chain = new List<string>();
            for (var node = hips; node != null && node != model.transform; node = node.parent)
            {
                chain.Insert(0, $"{node.name}(位置 {node.localPosition.ToString("F4")} 旋转 {node.localRotation.eulerAngles.ToString("F1")} 缩放 {node.localScale.ToString("F4")})");
            }

            return $"{Path.GetFileName(AssetDatabase.GetAssetPath(model))}:根 {model.name} 缩放 {model.transform.localScale.ToString("F4")};" +
                $"到 {HipsBone} 的链路 {string.Join(" → ", chain)};" +
                $"世界坐标 {HipsBone} {hips.position.ToString("F4")} {UpperLegBone} {Bone(model, UpperLegBone).position.ToString("F4")} {FootBone} {Bone(model, FootBone).position.ToString("F4")}";
        }

        private static T Load<T>(string path, List<string> problems) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                problems.Add($"找不到 {typeof(T).Name}:{path}");
            }

            return asset;
        }
    }
}
