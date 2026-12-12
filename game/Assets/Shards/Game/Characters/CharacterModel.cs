using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 一个带动画角色在场景里的实例:按绑定数据把模型实例化到某个物体下面,配好材质、挂点和动画图。
    /// 全部由代码搭出(design.md D2)。它只管"长什么样、骨骼在哪、动画图在哪";播什么动作由
    /// <see cref="CharacterAnimationDriver"/> 决定。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterModel : MonoBehaviour
    {
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material> _ownedMaterials = new List<Material>();

        public CharacterRigAsset Rig { get; private set; }

        public Animator Animator { get; private set; }

        /// <summary>动画图。</summary>
        public CharacterAnimationGraph Graph { get; private set; }

        /// <summary>身体的全部渲染器(不含手持武器)。</summary>
        public IReadOnlyList<Renderer> Renderers => _renderers;

        /// <summary>右手的挂点骨骼。</summary>
        public Transform HandBone { get; private set; }

        public Transform HeadBone { get; private set; }

        /// <summary>
        /// 在 <paramref name="parent"/> 下实例化角色模型:原点在脚底,正面朝 <paramref name="parent"/> 的 +Z。
        /// </summary>
        public static CharacterModel Create(CharacterRigAsset rig, Transform parent, string name = "Model")
        {
            var instance = Instantiate(rig.Model, parent, false);
            instance.name = name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.Euler(rig.ModelEuler);
            instance.transform.localScale = Vector3.one;

            var model = instance.AddComponent<CharacterModel>();
            model.Rig = rig;

            foreach (var part in rig.UnusedParts)
            {
                var unused = FindDeep(instance.transform, part);
                if (unused != null)
                {
                    // 立即移除:它们不应该出现在渲染器清单和这一帧的画面里。
                    DestroyImmediate(unused.gameObject);
                }
            }

            var material = CharacterMaterials.CreateBody(rig.BodyShader, rig.BodyPalette, $"Character Body ({rig.DisplayName})");
            model._ownedMaterials.Add(material);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial = material;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    // 动作幅度大时(倒地、翻滚)网格会离开绑定姿势的包围盒;让包围盒跟着骨骼更新,免得被错误裁掉。
                    skinned.updateWhenOffscreen = true;
                }

                model._renderers.Add(renderer);
            }

            model.HandBone = FindDeep(instance.transform, rig.HandBone);
            model.HeadBone = FindDeep(instance.transform, rig.HeadBone);
            if (model.HandBone == null)
            {
                Debug.LogError($"[Shards] 角色 {rig.DisplayName} 里找不到手部挂点骨骼 {rig.HandBone};手持武器会挂在模型根上。");
                model.HandBone = instance.transform;
            }

            if (model.HeadBone == null)
            {
                model.HeadBone = instance.transform;
            }

            var animator = instance.GetComponent<Animator>();
            if (animator == null)
            {
                animator = instance.AddComponent<Animator>();
            }

            // 位移只来自代码(design.md D8):不应用根运动。看不见(第一人称下只投影)时也照常求值,投影和挂点才是对的。
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            model.Animator = animator;
            model.Graph = new CharacterAnimationGraph(animator, rig);
            return model;
        }

        /// <summary>
        /// 实例化一种手持武器的模型,挂到 <paramref name="parent"/> 下(本地位置与朝向由调用方按挂点设置)。
        /// 绑定数据里没有这种武器时返回空。
        /// </summary>
        public GameObject CreateProp(HeldWeaponKind kind, Transform parent)
        {
            var prop = Rig.FindProp(kind);
            if (prop == null || prop.Model == null)
            {
                return null;
            }

            var instance = Instantiate(prop.Model, parent, false);
            instance.name = $"{kind} Model";
            var material = CharacterMaterials.CreateBody(Rig.BodyShader, prop.Palette, $"Held Weapon ({kind})");
            _ownedMaterials.Add(material);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial = material;
            }

            return instance;
        }

        /// <summary>按名字在整棵子树里找一个节点;找不到返回空。</summary>
        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (root.name == name)
            {
                return root;
            }

            for (var i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private void OnDestroy()
        {
            Graph?.Dispose();
            foreach (var material in _ownedMaterials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            _ownedMaterials.Clear();
        }
    }
}
