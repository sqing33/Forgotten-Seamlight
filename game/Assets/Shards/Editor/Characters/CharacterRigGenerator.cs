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
    /// 生成玩家角色的绑定数据 <see cref="CharacterRigAsset"/>(design.md D2):把导入说明里的动作表落到具体的剪辑、
    /// 模型和贴图引用上,写到 <c>Assets/Generated/Resources/Characters/PlayerRig.asset</c>,运行时从 Resources 读。
    /// 这个文件不手改;要变就改导入说明再重新生成(<c>tools/unity.ps1 generate</c>)。
    /// </summary>
    public static class CharacterRigGenerator
    {
        public const string PlayerRigPath = "Assets/Generated/Resources/" + CharacterRigAsset.PlayerResourcePath + ".asset";

        private const string BodyShaderName = "Universal Render Pipeline/Lit";

        public static void Generate()
        {
            var pack = CharacterPacks.Player;
            var built = Build(pack);

            Directory.CreateDirectory(Path.GetDirectoryName(PlayerRigPath));
            var existing = AssetDatabase.LoadAssetAtPath<CharacterRigAsset>(PlayerRigPath);
            if (existing != null)
            {
                // 覆盖内容而不是换一个文件:资产的 GUID 不变。
                EditorUtility.CopySerialized(built, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(built);
            }
            else
            {
                AssetDatabase.CreateAsset(built, PlayerRigPath);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Shards][Generate] 已生成 {PlayerRigPath}({pack.DisplayName},{pack.Motions.Count} 个动作)。");
        }

        /// <summary>按导入说明在内存里建一份绑定数据(不写盘)。缺剪辑、缺骨骼、缺模型时抛出异常并说明缺了什么。</summary>
        public static CharacterRigAsset Build(CharacterPackSpec pack)
        {
            var problems = new List<string>();
            var rig = ScriptableObject.CreateInstance<CharacterRigAsset>();
            rig.name = Path.GetFileNameWithoutExtension(PlayerRigPath);
            rig.DisplayName = pack.DisplayName;
            rig.Model = Load<GameObject>(pack.CharacterModelPath, problems);
            rig.ModelEuler = pack.ModelEuler;
            rig.RunCycleSpeed = pack.RunCycleSpeed;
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

            var clips = AssetDatabase.LoadAllAssetsAtPath(pack.CharacterModelPath).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(clip => clip.name, clip => clip);
            foreach (var motion in pack.Motions)
            {
                if (!clips.TryGetValue(motion.ClipName, out var clip))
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
