using System.Collections.Generic;
using Shards.Game.Presentation;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Player
{
    /// <summary>
    /// 占位角色的外观:一个胶囊身体、一块标出朝向的面罩,以及右手上的占位"手持武器"。
    /// 全部由代码用基础几何体拼出(design.md D2)。正式的带动画角色由任务 6.7 导入后替换这里。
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

        /// <summary>身体(不含武器)的渲染器。第一人称下它们只投影、不渲染。</summary>
        public IReadOnlyList<Renderer> BodyRenderers => _bodyRenderers;

        public IReadOnlyList<Renderer> WeaponRenderers => _weaponRenderers;

        /// <summary>标出角色正面的面罩。</summary>
        public Transform FacingMarker { get; private set; }

        /// <summary>右手的位置:第三人称和俯视下手持武器挂在这里。</summary>
        public Transform HandAnchor { get; private set; }

        /// <summary>占位的手持武器(一把由方块拼成的剑)。武器运行时(任务组 8)到位后由真正的武器模型替换。</summary>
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
        }

        /// <summary>在 <paramref name="owner"/> 下搭出占位外观。</summary>
        public static PlayerAvatar Build(GameObject owner, PlayerBodyConfig body)
        {
            var avatar = owner.AddComponent<PlayerAvatar>();
            var root = new GameObject("Avatar").transform;
            root.SetParent(owner.transform, false);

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
