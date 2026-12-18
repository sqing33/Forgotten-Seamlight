using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Editor.Characters;
using Shards.Game.Characters;
using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// 可选角色(披风女子)接入的 EditMode 检查:角色包说明、导入设置、生成的绑定数据、剪辑改写。
    /// 披风女子的资产还没放进来、绑定数据还没生成时,依赖它们的用例被跳过并说明原因。
    /// </summary>
    public sealed class CharacterRigTests
    {
        // ------------------------------------------------------------ 角色包说明

        [Test]
        public void CharacterPacks_RegisterKnightAndCloakWoman_AndPlayerStaysKnight()
        {
            var knight = KayKitAdventurers.Spec;
            var pack = CloakWoman.Spec;

            Assert.That(CharacterPacks.Player, Is.SameAs(knight), "Player 仍是骑士。");
            Assert.That(CharacterPacks.All.Select(each => each.Id), Is.EqualTo(new[] { PlayableCharacters.KnightId, PlayableCharacters.CloakWomanId, PlayableCharacters.LampkeeperId }));
            Assert.That(CharacterPacks.Find(PlayableCharacters.KnightId), Is.SameAs(knight));
            Assert.That(CharacterPacks.Find(PlayableCharacters.CloakWomanId), Is.SameAs(pack));
            Assert.That(CharacterPacks.Find(PlayableCharacters.LampkeeperId), Is.SameAs(Lampkeeper.Spec));
            Assert.That(CharacterPacks.Find("nobody"), Is.Null);

            Assert.That(knight.HasExternalClipSource, Is.False, "骑士用自己的剪辑。");
            Assert.That(pack.HasExternalClipSource, Is.True, "披风女子用骑士的剪辑。");
            Assert.That(pack.ClipSourcePath, Is.EqualTo(knight.CharacterModelPath));
            Assert.That(pack.Folder, Is.EqualTo("Assets/Authored/Characters/CloakWoman"));
            Assert.That(pack.CharacterModelPath, Is.EqualTo(pack.Folder + "/cloak_woman.fbx"));
            Assert.That(pack.BodyPalettePath, Is.EqualTo(pack.Folder + "/cloak_woman_palette.png"));
            Assert.That(pack.ModelScale, Is.EqualTo(CloakWoman.TargetHeight / CloakWoman.SourceHeight).Within(1e-6f));
            Assert.That(pack.ModelEuler, Is.EqualTo(new Vector3(0f, 180f, 0f)));
            Assert.That(pack.RunCycleSpeed, Is.EqualTo(CloakWoman.RunCycleSpeed));
            Assert.That(pack.FaceHeight, Is.EqualTo(CloakWoman.FaceHeight));
            Assert.That(knight.FaceHeight, Is.Zero, "骑士沿用原来的公式。");
            Assert.That(pack.HandBone, Is.EqualTo(knight.HandBone));
            Assert.That(pack.HeadBone, Is.EqualTo(knight.HeadBone));
            Assert.That(pack.UpperBodyRootBone, Is.EqualTo(knight.UpperBodyRootBone));
            Assert.That(pack.UnusedParts, Is.Empty);
            Assert.That(pack.InPlaceBones, Is.EqualTo(knight.InPlaceBones));

            // 动作表与骑士完全相同。
            Assert.That(pack.Motions.Select(MotionKey), Is.EqualTo(knight.Motions.Select(MotionKey)));
            Assert.That(pack.Motions, Is.Not.SameAs(knight.Motions), "两边各有一份动作表。");

            // 武器:长杖用她自己的模型与调色板;弩直接引用骑士那套资源,朝向相同。
            var sword = pack.Props.Single(prop => prop.Kind == HeldWeaponKind.Sword);
            var knightSword = knight.Props.Single(prop => prop.Kind == HeldWeaponKind.Sword);
            Assert.That(sword.ModelPath, Is.EqualTo(pack.Folder + "/cloak_woman_staff.fbx"));
            Assert.That(sword.PalettePath, Is.EqualTo(pack.BodyPalettePath));
            Assert.That(sword.HandRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(sword.ViewRotation, Is.EqualTo(knightSword.ViewRotation));
            var gun = pack.Props.Single(prop => prop.Kind == HeldWeaponKind.Gun);
            var knightGun = knight.Props.Single(prop => prop.Kind == HeldWeaponKind.Gun);
            Assert.That(gun.ModelPath, Is.EqualTo(knightGun.ModelPath));
            Assert.That(gun.PalettePath, Is.EqualTo(knightGun.PalettePath));
            Assert.That(gun.HandRotation, Is.EqualTo(knightGun.HandRotation));
            Assert.That(gun.ViewRotation, Is.EqualTo(knightGun.ViewRotation));

            // 运行时的角色表与这里的标识、路径一致。
            Assert.That(PlayableCharacters.All.Select(character => character.Id), Is.EqualTo(CharacterPacks.All.Select(each => each.Id)));
            foreach (var character in PlayableCharacters.All)
            {
                Assert.That(CharacterPacks.Find(character.Id).RigResourcePath, Is.EqualTo(character.ResourcePath));
                Assert.That(character.NameKey, Does.StartWith("character."), "角色名字走本地化键。");
            }

            Assert.That(CharacterRigGenerator.RigAssetPath(knight), Is.EqualTo(CharacterRigGenerator.PlayerRigPath));
            Assert.That(CharacterRigGenerator.RigAssetPath(pack), Is.EqualTo("Assets/Generated/Resources/Characters/CloakWomanRig.asset"));
            Assert.That(CharacterRigGenerator.ClipAssetPath(pack, "Idle"), Is.EqualTo("Assets/Generated/Characters/CloakWoman/Clips/Idle.anim"));
        }

        // ------------------------------------------------------------ 导入设置

        [Test]
        public void Knight_ImportsItsOwnAnimations()
        {
            var importer = AssetImporter.GetAtPath(KayKitAdventurers.Spec.CharacterModelPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null, "骑士模型应该已经导入。");
            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(importer.importAnimation, Is.True);
            Assert.That(importer.globalScale, Is.EqualTo(KayKitAdventurers.Spec.ModelScale).Within(1e-5f));
        }

        [Test]
        public void CloakWoman_ImportsSkeletonOnly_AnimationsComeFromKnight()
        {
            var pack = CloakWoman.Spec;
            var importer = AssetImporter.GetAtPath(pack.CharacterModelPath) as ModelImporter;
            if (importer == null)
            {
                Assert.Ignore($"还没有导入 {pack.CharacterModelPath}:放入资产后重新导入。");
            }

            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(importer.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(importer.importAnimation, Is.False, "她的模型不导入动画,剪辑由生成器从骑士那里复制。");
            Assert.That(importer.globalScale, Is.EqualTo(pack.ModelScale).Within(1e-5f));
        }

        // ------------------------------------------------------------ 骑士绑定数据

        /// <summary>骑士的绑定数据与现在的说明、生成器产出的一致:重新生成不会改变它。</summary>
        [Test]
        public void PlayerRig_MatchesTheKnightSpec()
        {
            var onDisk = LoadKnightRig();
            var built = CharacterRigGenerator.Build(KayKitAdventurers.Spec);
            try
            {
                Assert.That(onDisk.name, Is.EqualTo("PlayerRig"));
                Assert.That(onDisk.DisplayName, Is.EqualTo(built.DisplayName));
                Assert.That(onDisk.Model, Is.SameAs(built.Model));
                Assert.That(onDisk.ModelEuler, Is.EqualTo(built.ModelEuler));
                Assert.That(onDisk.RunCycleSpeed, Is.EqualTo(built.RunCycleSpeed));
                Assert.That(onDisk.Height, Is.EqualTo(built.Height));
                Assert.That(onDisk.FaceHeight, Is.Zero, "骑士沿用原来的公式。");
                Assert.That(onDisk.BodyPalette, Is.SameAs(built.BodyPalette));
                Assert.That(onDisk.BodyShader, Is.SameAs(built.BodyShader));
                Assert.That(onDisk.UnusedParts, Is.EqualTo(built.UnusedParts));
                Assert.That(onDisk.HandBone, Is.EqualTo(built.HandBone));
                Assert.That(onDisk.HeadBone, Is.EqualTo(built.HeadBone));
                Assert.That(onDisk.UpperBodyRootBone, Is.EqualTo(built.UpperBodyRootBone));
                Assert.That(onDisk.UpperBodyExcludedBones, Is.EqualTo(built.UpperBodyExcludedBones));
                Assert.That(onDisk.Motions.Select(MotionClipKey), Is.EqualTo(built.Motions.Select(MotionClipKey)));
                Assert.That(onDisk.Props.Select(PropKey), Is.EqualTo(built.Props.Select(PropKey)));
                foreach (var motion in onDisk.Motions)
                {
                    Assert.That(AssetDatabase.GetAssetPath(motion.Clip), Is.EqualTo(KayKitAdventurers.Spec.CharacterModelPath), "剪辑仍然来自骑士模型文件。");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(built);
            }
        }

        // ------------------------------------------------------------ 剪辑改写

        /// <summary>改写后的剪辑:没有缩放曲线,只有髋部带位置曲线且整体乘以比例;旋转曲线与循环设置原样保留。</summary>
        [Test]
        public void RetargetedClip_KeepsOnlyHipsPosition_ScaledByTheFactor()
        {
            const float Scale = 0.9f;
            var rig = LoadKnightRig();
            foreach (var motion in new[] { CharacterMotion.Idle, CharacterMotion.DodgeForward, CharacterMotion.MeleeSwing1 })
            {
                var source = rig.FindMotion(motion).Clip;
                var clip = CharacterRigGenerator.CreateRetargetedClip(source, Scale);
                try
                {
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    Assert.That(bindings.Any(IsScale), Is.False, $"{clip.name} 不应该带缩放曲线。");
                    var positions = bindings.Where(IsPosition).ToList();
                    Assert.That(positions, Has.Count.EqualTo(3));
                    Assert.That(positions.Select(binding => BoneName(binding.path)).Distinct(), Is.EqualTo(new[] { CharacterRigGenerator.HipsBone }), $"{clip.name} 只保留髋部的位置曲线。");

                    foreach (var axis in new[] { "x", "y", "z" })
                    {
                        var binding = new EditorCurveBinding { type = typeof(Transform), path = positions[0].path, propertyName = "m_LocalPosition." + axis };
                        var before = AnimationUtility.GetEditorCurve(source, binding);
                        var after = AnimationUtility.GetEditorCurve(clip, binding);
                        Assert.That(after.length, Is.EqualTo(before.length));
                        for (var i = 0; i < before.length; i++)
                        {
                            Assert.That(after.keys[i].value, Is.EqualTo(before.keys[i].value * Scale).Within(1e-5f));
                        }
                    }

                    var sourceRotations = AnimationUtility.GetCurveBindings(source).Where(IsRotation).ToList();
                    var rotations = bindings.Where(IsRotation).ToList();
                    Assert.That(rotations, Has.Count.EqualTo(sourceRotations.Count), "旋转曲线一条不少。");
                    foreach (var binding in rotations)
                    {
                        Assert.That(
                            AnimationUtility.GetEditorCurve(clip, binding).keys.Select(key => key.value),
                            Is.EqualTo(AnimationUtility.GetEditorCurve(source, binding).keys.Select(key => key.value)));
                    }

                    var settings = AnimationUtility.GetAnimationClipSettings(clip);
                    var sourceSettings = AnimationUtility.GetAnimationClipSettings(source);
                    Assert.That(settings.loopTime, Is.EqualTo(sourceSettings.loopTime));
                    Assert.That(settings.loopBlend, Is.EqualTo(sourceSettings.loopBlend));
                    Assert.That(settings.keepOriginalPositionY, Is.EqualTo(sourceSettings.keepOriginalPositionY));
                    Assert.That(clip.isLooping, Is.EqualTo(source.isLooping));
                    Assert.That(clip.length, Is.EqualTo(source.length).Within(1e-5f));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(clip);
                }
            }
        }

        /// <summary>把改写后的剪辑摆到模型上:髋部高度按比例变化,其他骨骼回到模型自己的位置,上半身相对髋部的形状不变。</summary>
        [Test]
        public void RetargetedClip_OnTheModel_ScalesTheHips_AndKeepsTheModelsOwnBones()
        {
            const float Scale = 0.9f;
            var rig = LoadKnightRig();
            var source = rig.FindMotion(CharacterMotion.Idle).Clip;
            var clip = CharacterRigGenerator.CreateRetargetedClip(source, Scale);

            // 两个独立的实例:一个摆源剪辑,一个摆改写后的剪辑。采样不会复位没有曲线的属性,所以不能共用一个实例。
            var original = UnityEngine.Object.Instantiate(rig.Model);
            var instance = UnityEngine.Object.Instantiate(rig.Model);
            try
            {
                original.transform.localRotation = Quaternion.Euler(rig.ModelEuler);
                instance.transform.localRotation = Quaternion.Euler(rig.ModelEuler);
                var rest = new Dictionary<Transform, Vector3>();
                foreach (var bone in instance.GetComponentsInChildren<Transform>(true))
                {
                    rest[bone] = bone.localPosition;
                }

                // 源剪辑里带位置曲线的骨骼(髋部除外):改写后它们的位置应该回到模型自己的。
                var repositioned = AnimationUtility.GetCurveBindings(source).Where(IsPosition)
                    .Select(binding => CharacterModel.FindDeep(instance.transform, BoneName(binding.path)))
                    .Where(bone => bone != null && bone.name != CharacterRigGenerator.HipsBone)
                    .Distinct()
                    .ToList();
                Assert.That(repositioned, Is.Not.Empty, "前提:源剪辑里除髋部外还有带位置曲线的骨骼。");

                var originalHips = CharacterModel.FindDeep(original.transform, CharacterRigGenerator.HipsBone);
                var originalHand = CharacterModel.FindDeep(original.transform, rig.HandBone);
                source.SampleAnimation(original, 0f);
                var hipsBefore = originalHips.position.y - original.transform.position.y;
                var armBefore = originalHand.position - originalHips.position;

                var hips = CharacterModel.FindDeep(instance.transform, CharacterRigGenerator.HipsBone);
                var hand = CharacterModel.FindDeep(instance.transform, rig.HandBone);

                clip.SampleAnimation(instance, 0f);
                var hipsAfter = hips.position.y - instance.transform.position.y;
                Debug.Log($"[Shards][Test] 改写剪辑:髋部高度 {hipsBefore:F3} → {hipsAfter:F3} 米(比例 {Scale});源剪辑里带位置曲线的其他骨骼 {repositioned.Count} 根。");
                Assert.That(hipsAfter, Is.EqualTo(hipsBefore * Scale).Within(1e-3f), "髋部高度按比例缩放。");
                Assert.That(Vector3.Distance(hand.position - hips.position, armBefore), Is.LessThan(1e-3f), "上半身相对髋部的形状不变。");
                foreach (var bone in repositioned)
                {
                    Assert.That(Vector3.Distance(bone.localPosition, rest[bone]), Is.LessThan(1e-4f), $"{bone.name} 的位置是模型自己的。");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(original);
                UnityEngine.Object.DestroyImmediate(instance);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void HipsValidation_PassesForProportionalHips_AndThrowsWithTheNumbersOtherwise()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(KayKitAdventurers.Spec.CharacterModelPath);
            Assert.That(model, Is.Not.Null, "前提:骑士模型已经导入。");
            var leg = CharacterRigGenerator.MeasureLegLength(model);
            var hips = CharacterRigGenerator.MeasureBoneHeight(model, CharacterRigGenerator.HipsBone);
            Debug.Log($"[Shards][Test] 骑士:腿长 {leg:F4} 米,髋部静止高度 {hips:F4} 米(导入缩放 {KayKitAdventurers.Spec.ModelScale:F4})。");
            // 0.3745 是 Blender 里量的文件单位下的腿长:导入后的世界坐标应该等于它乘以导入缩放。
            Assert.That(leg, Is.EqualTo(0.3745f * KayKitAdventurers.Spec.ModelScale).Within(0.005f), "腿长按骨骼的世界坐标量出来,与 Blender 里的实测一致。");
            Assert.That(hips, Is.InRange(0.05f, 1.5f));

            // 同一个模型对它自己:比例 1 时髋部高度正好相等,比例 1.1 时差出十分之一。
            Assert.DoesNotThrow(() => CharacterRigGenerator.ValidateHipsHeight(CloakWoman.Spec, model, model, 1f));
            var error = Assert.Throws<InvalidOperationException>(() => CharacterRigGenerator.ValidateHipsHeight(CloakWoman.Spec, model, model, 1.1f));
            Assert.That(error.Message, Does.Contain("k = 1.1000").And.Contain("cloak_woman.fbx").And.Contain("Knight.fbx").And.Contain("0.02"));
        }

        /// <summary>骨架根节点带着缩放时(髋部曲线的本地空间与骑士不同)校验要报错并说明数值。</summary>
        [Test]
        public void HipsParentSpaceValidation_PassesForTheSameSpace_AndThrowsWhenTheSkeletonRootIsScaled()
        {
            var knight = AssetDatabase.LoadAssetAtPath<GameObject>(KayKitAdventurers.Spec.CharacterModelPath);
            Assert.That(knight, Is.Not.Null, "前提:骑士模型已经导入。");
            Assert.DoesNotThrow(() => CharacterRigGenerator.ValidateHipsParentSpace(CloakWoman.Spec, knight, knight));

            var instance = UnityEngine.Object.Instantiate(knight);
            try
            {
                var skeleton = CharacterModel.FindDeep(instance.transform, "Rig");
                Assert.That(skeleton, Is.Not.Null, "前提:骑士的骨架根节点叫 Rig。");
                skeleton.localScale = Vector3.one * 100f;
                var error = Assert.Throws<InvalidOperationException>(() => CharacterRigGenerator.ValidateHipsParentSpace(CloakWoman.Spec, instance, knight));
                Assert.That(error.Message, Does.Contain("(100.0000, 100.0000, 100.0000)").And.Contain("(1.0000, 1.0000, 1.0000)"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        // ------------------------------------------------------------ 披风女子的绑定数据

        [Test]
        public void CloakWomanRig_IsComplete()
        {
            var pack = CloakWoman.Spec;
            var rig = LoadCloakWomanRig();

            Assert.That(rig.name, Is.EqualTo("CloakWomanRig"));
            Assert.That(rig.Model, Is.Not.Null, "模型");
            Assert.That(AssetDatabase.GetAssetPath(rig.Model), Is.EqualTo(pack.CharacterModelPath));
            Assert.That(rig.BodyPalette, Is.Not.Null, "调色板");
            Assert.That(AssetDatabase.GetAssetPath(rig.BodyPalette), Is.EqualTo(pack.BodyPalettePath));
            Assert.That(rig.BodyShader, Is.Not.Null, "着色器");
            Assert.That(rig.ModelEuler, Is.EqualTo(pack.ModelEuler));
            Assert.That(rig.RunCycleSpeed, Is.EqualTo(CloakWoman.RunCycleSpeed));
            Assert.That(rig.FaceHeight, Is.EqualTo(CloakWoman.FaceHeight));

            // 每个动作都有剪辑,剪辑是改写后存盘的那一份。
            Assert.That(rig.Motions.Select(motion => motion.Motion), Is.EqualTo(pack.Motions.Select(motion => motion.Motion)));
            foreach (var motion in rig.Motions)
            {
                Assert.That(motion.Clip, Is.Not.Null, $"动作 {motion.Motion} 没有剪辑");
                var clipName = pack.Motions.First(spec => spec.Motion == motion.Motion).ClipName;
                Assert.That(AssetDatabase.GetAssetPath(motion.Clip), Is.EqualTo(CharacterRigGenerator.ClipAssetPath(pack, clipName)));
            }

            // 手、头、上半身根骨骼和量腿长用的骨骼都在模型里。
            foreach (var bone in new[] { rig.HandBone, rig.HeadBone, rig.UpperBodyRootBone, CharacterRigGenerator.HipsBone, CharacterRigGenerator.UpperLegBone, CharacterRigGenerator.FootBone })
            {
                Assert.That(CharacterModel.FindDeep(rig.Model.transform, bone), Is.Not.Null, $"模型里没有骨骼 {bone}");
            }

            // 身高。
            Assert.That(rig.Height, Is.InRange(1.60f, 1.75f), "绑定数据记的身高");
            Assert.That(CharacterRigGenerator.MeasureHeight(rig.Model, rig.UnusedParts), Is.EqualTo(rig.Height).Within(1e-3f));

            // 手持武器:长杖是她自己的模型与调色板,弩是骑士那套。
            var sword = rig.FindProp(HeldWeaponKind.Sword);
            Assert.That(AssetDatabase.GetAssetPath(sword.Model), Is.EqualTo(pack.Folder + "/cloak_woman_staff.fbx"));
            Assert.That(sword.Palette, Is.SameAs(rig.BodyPalette));
            var gun = rig.FindProp(HeldWeaponKind.Gun);
            Assert.That(AssetDatabase.GetAssetPath(gun.Model), Is.EqualTo(KayKitAdventurers.Folder + "/crossbow_2handed.fbx"));
            Assert.That(gun.Palette, Is.Not.Null);
        }

        /// <summary>把她的待机剪辑摆到她的模型上:髋部高度与腿长成比例,脚踩在地上。</summary>
        [Test]
        public void CloakWoman_IdlePose_HipsMatchHerLegs_AndFeetStayOnTheGround()
        {
            var rig = LoadCloakWomanRig();
            var knight = LoadKnightRig();

            foreach (var motion in rig.Motions)
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(motion.Clip))
                {
                    Assert.That(IsScale(binding), Is.False, $"{motion.Clip.name} 不应该带缩放曲线。");
                    if (IsPosition(binding))
                    {
                        Assert.That(BoneName(binding.path), Is.EqualTo(CharacterRigGenerator.HipsBone), $"{motion.Clip.name} 只有髋部带位置曲线。");
                    }
                }
            }

            var scale = CharacterRigGenerator.MeasureLegLength(rig.Model) / CharacterRigGenerator.MeasureLegLength(knight.Model);
            var her = Pose(rig, CharacterMotion.Idle);
            var him = Pose(knight, CharacterMotion.Idle);
            try
            {
                var herHips = Height(her, CharacterRigGenerator.HipsBone);
                var hisHips = Height(him, CharacterRigGenerator.HipsBone);
                var herFoot = Height(her, CharacterRigGenerator.FootBone);
                var restFoot = CharacterRigGenerator.MeasureBoneHeight(rig.Model, CharacterRigGenerator.FootBone);
                Debug.Log($"[Shards][Test] 披风女子:腿长比例 {scale:F4},待机时髋部高度 {herHips:F3} 米,骑士 {hisHips:F3} × k = {hisHips * scale:F3} 米;脚踝离地 {herFoot:F3} 米(绑定姿势 {restFoot:F3} 米)。");
                Assert.That(herHips, Is.EqualTo(hisHips * scale).Within(CharacterRigGenerator.HipsTolerance), "她的髋部高度与腿长成比例。");
                Assert.That(herFoot, Is.EqualTo(restFoot).Within(0.03f), "待机时脚踩在地上:脚踝高度与绑定姿势一致。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(her);
                UnityEngine.Object.DestroyImmediate(him);
            }
        }

        // ------------------------------------------------------------ 辅助

        private static CharacterRigAsset LoadKnightRig()
        {
            var rig = AssetDatabase.LoadAssetAtPath<CharacterRigAsset>(CharacterRigGenerator.PlayerRigPath);
            Assert.That(rig, Is.Not.Null, "骑士的绑定数据应该已经生成。");
            return rig;
        }

        private static CharacterRigAsset LoadCloakWomanRig()
        {
            var path = CharacterRigGenerator.RigAssetPath(CloakWoman.Spec);
            var rig = AssetDatabase.LoadAssetAtPath<CharacterRigAsset>(path);
            if (rig == null)
            {
                Assert.Ignore($"还没有生成 {path}:放入资产后运行 pwsh tools/unity.ps1 generate。");
            }

            return rig;
        }

        /// <summary>把某个动作的剪辑摆到模型上(临时实例,原点在脚底),返回实例;用完由调用方销毁。</summary>
        private static GameObject Pose(CharacterRigAsset rig, CharacterMotion motion)
        {
            var instance = UnityEngine.Object.Instantiate(rig.Model);
            instance.transform.localRotation = Quaternion.Euler(rig.ModelEuler);
            rig.FindMotion(motion).Clip.SampleAnimation(instance, 0f);
            return instance;
        }

        private static float Height(GameObject instance, string bone) =>
            CharacterModel.FindDeep(instance.transform, bone).position.y - instance.transform.position.y;

        private static bool IsTransform(EditorCurveBinding binding) => binding.type == typeof(Transform);

        private static bool IsScale(EditorCurveBinding binding) =>
            IsTransform(binding) && binding.propertyName.StartsWith("m_LocalScale.", StringComparison.Ordinal);

        private static bool IsPosition(EditorCurveBinding binding) =>
            IsTransform(binding) && binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal);

        private static bool IsRotation(EditorCurveBinding binding) =>
            IsTransform(binding) && binding.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal);

        private static string BoneName(string path) => path.Substring(path.LastIndexOf('/') + 1);

        private static object MotionKey(MotionImportSpec spec) =>
            (spec.Motion, spec.Take, spec.Layer, spec.Loop, spec.StrikeStart, spec.StrikeEnd, spec.FirstFrame, spec.LastFrame, spec.InPlace);

        private static object MotionClipKey(CharacterMotionClip clip) =>
            (clip.Motion, clip.Clip, clip.Loop, clip.Layer, clip.StrikeStart, clip.StrikeEnd);

        private static object PropKey(CharacterHeldProp prop) =>
            (prop.Kind, prop.Model, prop.Palette, prop.HandPosition, prop.HandRotation, prop.ViewPosition, prop.ViewRotation);
    }
}
