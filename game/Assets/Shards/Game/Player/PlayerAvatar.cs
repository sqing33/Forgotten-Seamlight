using System.Collections.Generic;
using Shards.Game.Characters;
using Shards.Game.Presentation;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Player
{
    /// <summary>
    /// 玩家角色的外观:带动画的人形模型(任务 6.7,绑定数据见 <see cref="CharacterRigAsset"/>),手持武器挂在右手的挂点骨骼上。
    /// 全部由代码搭出(design.md D2)。绑定数据没有生成时退回到几何体拼的占位外观并打日志(design.md D4)。
    /// 镜头装置只通过这里的约定来摆布角色:<see cref="BodyRenderers"/>、<see cref="HandAnchor"/>、
    /// <see cref="HeldWeapon"/>、<see cref="ApplyPresentation"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAvatar : MonoBehaviour
    {
        private static readonly Color BodyColor = new Color(0.27f, 0.52f, 0.86f);
        private static readonly Color VisorColor = new Color(0.10f, 0.12f, 0.18f);
        private static readonly Color BladeColor = new Color(0.86f, 0.88f, 0.92f);
        private static readonly Color HiltColor = new Color(0.45f, 0.28f, 0.14f);

        private readonly List<Renderer> _bodyRenderers = new List<Renderer>();
        private readonly List<Renderer> _weaponRenderers = new List<Renderer>();
        private Transform _propInstance;
        private CharacterHeldProp _prop;

        /// <summary>带动画的角色模型;用的是占位外观时为空。</summary>
        public CharacterModel Model { get; private set; }

        /// <summary>手里拿的是哪一类武器的模型。</summary>
        public HeldWeaponKind HeldKind { get; private set; } = HeldWeaponKind.Sword;

        /// <summary>身体(不含武器)的渲染器。第一人称下它们只投影、不渲染。</summary>
        public IReadOnlyList<Renderer> BodyRenderers => _bodyRenderers;

        public IReadOnlyList<Renderer> WeaponRenderers => _weaponRenderers;

        /// <summary>标出角色正面的位置(脸的前方)。</summary>
        public Transform FacingMarker { get; private set; }

        /// <summary>右手的挂点(跟着手部骨骼动):第三人称和俯视下手持武器挂在这里。</summary>
        public Transform HandAnchor { get; private set; }

        /// <summary>
        /// 手持武器的挂架:里面是当前这一类武器的模型(<see cref="SetHeldWeapon"/> 更换)。
        /// 换挂点(手上或视图锚点)时移动的是这个挂架,所以第一人称用的始终是同一个武器模型(design.md D9)。
        /// </summary>
        public Transform HeldWeapon { get; private set; }

        /// <summary>当前的表现方式。</summary>
        public SubjectPresentation Presentation { get; private set; } = SubjectPresentation.FullBody;

        /// <summary>
        /// 按镜头装置的要求切换表现(design.md D9)。身体不渲染时只保留投影;
        /// 手持武器始终是同一个模型,只是换一个挂点:角色手上,或者镜头下的视图锚点。
        /// </summary>
        public void ApplyPresentation(SubjectPresentation presentation, Transform viewAnchor)
        {
            Presentation = presentation;
            var shadowMode = presentation.RenderBody ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (var renderer in _bodyRenderers)
            {
                renderer.shadowCastingMode = shadowMode;
            }

            var mount = presentation.WeaponOnViewAnchor && viewAnchor != null ? viewAnchor : HandAnchor;
            if (HeldWeapon.parent != mount)
            {
                HeldWeapon.SetParent(mount, false);
                HeldWeapon.localPosition = Vector3.zero;
                HeldWeapon.localRotation = Quaternion.identity;
            }

            PoseProp();
        }

        /// <summary>
        /// 换成另一类手持武器的模型(换武完成、拾取、替换时由动画驱动调用;任务 8.5 的武器切换也走这里)。
        /// 挂架 <see cref="HeldWeapon"/> 不变,只换里面的模型。占位外观没有别的模型,调用无效。
        /// </summary>
        public void SetHeldWeapon(HeldWeaponKind kind)
        {
            if (Model == null || (kind == HeldKind && _propInstance != null))
            {
                return;
            }

            var instance = Model.CreateProp(kind, HeldWeapon);
            if (instance == null)
            {
                Debug.LogWarning($"[Shards] 角色 {Model.Rig.DisplayName} 没有 {kind} 的手持模型,保留原来的。");
                return;
            }

            if (_propInstance != null)
            {
                // 立即移除旧模型:渲染器清单里不应该留着一个这一帧末才销毁的物体。
                DestroyImmediate(_propInstance.gameObject);
            }

            HeldKind = kind;
            _prop = Model.Rig.FindProp(kind);
            _propInstance = instance.transform;
            _weaponRenderers.Clear();
            _weaponRenderers.AddRange(instance.GetComponentsInChildren<Renderer>(true));
            PoseProp();
        }

        /// <summary>按当前挂点摆好武器模型:在手上按手部挂点的握法,在视图锚点上按画面里的摆法。</summary>
        private void PoseProp()
        {
            if (_propInstance == null || _prop == null)
            {
                return;
            }

            var onHand = HeldWeapon.parent == HandAnchor;
            _propInstance.localPosition = onHand ? _prop.HandPosition : _prop.ViewPosition;
            _propInstance.localRotation = onHand ? _prop.HandRotation : _prop.ViewRotation;
        }

        /// <summary>在 <paramref name="owner"/> 下搭出外观:有绑定数据时用带动画的模型,否则用占位外观。</summary>
        public static PlayerAvatar Build(GameObject owner, PlayerBodyConfig body)
        {
            var avatar = owner.AddComponent<PlayerAvatar>();
            var root = new GameObject("Avatar").transform;
            root.SetParent(owner.transform, false);

            var rig = PlayableCharacters.LoadSelected();
            if (rig != null && rig.Model != null)
            {
                avatar.BuildFromRig(rig, root);
                return avatar;
            }

            Debug.LogError($"[Shards] 没有找到玩家角色的绑定数据(Resources/{CharacterRigAsset.PlayerResourcePath});先用占位外观。运行 tools/unity.ps1 generate 生成它。");

            var height = body.Height;
            var radius = body.Radius;

            // Unity 的胶囊原始体高 2、半径 0.5。
            var bodyObject = PrimitiveKit.Create(
                PrimitiveType.Capsule, "Body", root,
                new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f),
                BodyColor, solid: false);
            avatar._bodyRenderers.Add(bodyObject.GetComponent<Renderer>());

            var visor = PrimitiveKit.Create(
                PrimitiveType.Cube, "Facing Marker", root,
                new Vector3(0f, height * 0.82f, radius * 0.8f),
                new Vector3(radius * 1.3f, height * 0.08f, radius * 0.6f),
                VisorColor, solid: false);
            avatar._bodyRenderers.Add(visor.GetComponent<Renderer>());
            avatar.FacingMarker = visor.transform;

            var hand = new GameObject("Hand Anchor").transform;
            hand.SetParent(root, false);
            hand.localPosition = new Vector3(radius + 0.1f, height * 0.55f, radius * 0.5f);
            avatar.HandAnchor = hand;

            avatar.HeldWeapon = BuildPlaceholderWeapon(avatar, hand);
            return avatar;
        }

        private void BuildFromRig(CharacterRigAsset rig, Transform root)
        {
            Model = CharacterModel.Create(rig, root);
            _bodyRenderers.AddRange(Model.Renderers);

            // 脸的前方:头部骨骼(脖子)往上到脸的高度,沿身体正面往前一点。挂在头部骨骼下,跟着动作走。
            // 高度与占位外观的面罩一致(身高的八成多),镜头装置按这个位置判断角色的脸在不在画面里。
            // 绑定数据给了脸的高度时按它定位(不是 Q 版比例的角色脸比骑士低),否则沿用原来的公式。
            var facing = new GameObject("Facing Marker").transform;
            facing.SetParent(Model.HeadBone, false);
            var forward = root.forward * (rig.Height * 0.16f);
            facing.position = rig.FaceHeight > 0f
                ? new Vector3(Model.HeadBone.position.x, root.position.y + rig.FaceHeight, Model.HeadBone.position.z) + forward
                : Model.HeadBone.position + forward + Vector3.up * (rig.Height * 0.3f);
            FacingMarker = facing;

            var hand = new GameObject("Hand Anchor").transform;
            hand.SetParent(Model.HandBone, false);
            HandAnchor = hand;

            var weapon = new GameObject("Held Weapon").transform;
            weapon.SetParent(hand, false);
            HeldWeapon = weapon;
            SetHeldWeapon(HeldWeaponKind.Sword);
        }

        private static Transform BuildPlaceholderWeapon(PlayerAvatar avatar, Transform hand)
        {
            var weapon = new GameObject("Held Weapon (placeholder)").transform;
            weapon.SetParent(hand, false);

            var grip = PrimitiveKit.Create(PrimitiveType.Cube, "Grip", weapon, new Vector3(0f, 0f, -0.06f), new Vector3(0.05f, 0.05f, 0.2f), HiltColor, solid: false);
            var guard = PrimitiveKit.Create(PrimitiveType.Cube, "Guard", weapon, new Vector3(0f, 0f, 0.06f), new Vector3(0.24f, 0.06f, 0.05f), HiltColor, solid: false);
            var blade = PrimitiveKit.Create(PrimitiveType.Cube, "Blade", weapon, new Vector3(0f, 0f, 0.53f), new Vector3(0.07f, 0.03f, 0.9f), BladeColor, solid: false);
            avatar._weaponRenderers.Add(grip.GetComponent<Renderer>());
            avatar._weaponRenderers.Add(guard.GetComponent<Renderer>());
            avatar._weaponRenderers.Add(blade.GetComponent<Renderer>());
            return weapon;
        }
    }
}
