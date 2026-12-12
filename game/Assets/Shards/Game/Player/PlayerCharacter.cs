using System;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Player
{
    /// <summary>
    /// 玩家角色的根组件:持有配置和各个部件,提供位置、朝向、眼位、出手位置这些几何信息。
    /// 由 <see cref="PlayerFactory"/> 用代码创建。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCharacter : MonoBehaviour, IViewSubject
    {
        public PlayerConfig Config { get; private set; }

        public ShardsInput Input { get; private set; }

        public CharacterMotor Motor { get; private set; }

        public PlayerController Controller { get; private set; }

        public PlayerAvatar Avatar { get; private set; }

        public Interactor Interactor { get; private set; }

        /// <summary>角色在场景里的战斗单位(受击、死亡、击退的事件在它上面)。</summary>
        public CombatActor Combat { get; private set; }

        /// <summary>武器运行时:三个固定按键对应手持武器的普攻、专属动作、武器技能,并做近战的判定查询。</summary>
        public PlayerWeapons Weapons { get; private set; }

        /// <summary>角色的武器与构筑(规则核心):武器库存、模组、遗物、加成、主动技能。</summary>
        public PlayerBuild Build => Weapons.Build;

        /// <summary>角色在规则核心里的战斗单位:生命、无敌标记、闪避、格挡、状态效果。</summary>
        public CombatUnit Unit => Combat.Unit;

        /// <summary>当前生命。角色自身只有这一种资源(player-character 规格"生命与死亡")。</summary>
        public float Health => Unit.Health;

        public float MaxHealth => Unit.MaxHealth;

        public bool IsDead => Unit.IsDead;

        /// <summary>
        /// 角色当前使用的视角:移动基与瞄准结果的来源(design.md D6)。由创建角色的一方设置,换房间时可以替换。
        /// </summary>
        public IGameplayView View { get; set; }

        Transform IViewSubject.Root => transform;

        /// <summary>脚底位置。</summary>
        public Vector3 Position => transform.position;

        /// <summary>身体正面在水平面上的方向。</summary>
        public Vector3 Facing
        {
            get
            {
                var forward = transform.forward;
                forward.y = 0f;
                return forward.normalized;
            }
        }

        public float FacingYaw => transform.eulerAngles.y;

        /// <summary>眼睛的位置:第一人称镜头放在这里。</summary>
        public Vector3 EyePosition => transform.position + Vector3.up * Config.Body.EyeHeight;

        /// <summary>出手位置:瞄准的起点。</summary>
        public Vector3 AimOrigin => transform.position + Vector3.up * Config.Body.AimOriginHeight;

        /// <summary>身体中心。</summary>
        public Vector3 Center => transform.position + Vector3.up * (Config.Body.Height * 0.5f);

        internal void Initialize(PlayerConfig config, ShardsInput input, CharacterMotor motor, PlayerController controller, PlayerAvatar avatar, Interactor interactor, CombatActor combat, PlayerWeapons weapons, IGameplayView view)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Input = input ?? throw new ArgumentNullException(nameof(input));
            Motor = motor;
            Controller = controller;
            Avatar = avatar;
            Interactor = interactor;
            Combat = combat ? combat : throw new ArgumentNullException(nameof(combat));
            Weapons = weapons ? weapons : throw new ArgumentNullException(nameof(weapons));
            View = view;
        }

        /// <summary>按镜头装置的要求切换表现(design.md D9):身体是否渲染、手持武器挂在手上还是视图锚点上。</summary>
        public void ApplyPresentation(SubjectPresentation presentation, Transform viewAnchor)
        {
            Avatar.ApplyPresentation(presentation, viewAnchor);
        }

        /// <summary>立刻朝向某个水平方向(不经过转身速度)。</summary>
        public void SnapFacing(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            }
        }

        /// <summary>把角色直接放到某个位置并清空速度(出生、换房间、掉出边界后送回)。</summary>
        public void Teleport(Vector3 position) => Motor.Teleport(position);
    }
}
