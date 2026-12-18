using System;
using Shards.Core.Stats;
using Shards.Game.Characters;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Player
{
    /// <summary>创建玩家角色需要的外部依赖。</summary>
    public sealed class PlayerDependencies
    {
        public PlayerConfig Config { get; set; }

        public ShardsInput Input { get; set; }

        /// <summary>统一的位移入口。</summary>
        public DisplacementEntry Displacement { get; set; }

        /// <summary>游戏层与规则核心之间的桥:玩家的战斗单位从这里创建并登记。</summary>
        public CombatWorld Combat { get; set; }

        /// <summary>场上可交互物的登记表。</summary>
        public InteractionRegistry Interactions { get; set; }

        /// <summary>移动基与瞄准结果的来源;可以先留空,创建后再设置 <see cref="PlayerCharacter.View"/>。</summary>
        public IGameplayView View { get; set; }
    }

    /// <summary>
    /// 用代码创建玩家角色(design.md D2:不用预制体):角色控制器、马达、战斗单位、移动控制、交互器、外观和动画驱动。
    /// </summary>
    public static class PlayerFactory
    {
        /// <summary>Unity 内置的标签;镜头避让据此忽略玩家自己的碰撞体。</summary>
        public const string PlayerTag = "Player";

        public const string ObjectName = "Player";

        /// <summary>玩家在规则核心里的单位标识。</summary>
        public const string UnitId = "player";

        public static PlayerCharacter Create(PlayerDependencies dependencies, Vector3 position, float yawDegrees)
        {
            if (dependencies == null)
            {
                throw new ArgumentNullException(nameof(dependencies));
            }

            var config = dependencies.Config ?? throw new ArgumentException("缺少玩家配置。", nameof(dependencies));
            var input = dependencies.Input ?? throw new ArgumentException("缺少输入。", nameof(dependencies));
            var displacement = dependencies.Displacement ?? throw new ArgumentException("缺少位移入口。", nameof(dependencies));
            var interactions = dependencies.Interactions ?? throw new ArgumentException("缺少可交互物登记表。", nameof(dependencies));
            var combat = dependencies.Combat ? dependencies.Combat : throw new ArgumentException("缺少战斗环境。", nameof(dependencies));
            var body = config.Body;

            var root = new GameObject(ObjectName) { tag = PlayerTag };
            root.transform.SetPositionAndRotation(
                displacement.ResolvePosition(position),
                Quaternion.Euler(0f, yawDegrees, 0f));

            var controller = root.AddComponent<CharacterController>();
            controller.height = body.Height;
            controller.radius = body.Radius;
            controller.center = new Vector3(0f, body.Height * 0.5f, 0f);
            controller.stepOffset = body.StepOffset;
            controller.slopeLimit = body.SlopeLimit;
            controller.skinWidth = body.SkinWidth;

            var motor = root.AddComponent<CharacterMotor>();
            motor.Initialize(controller, displacement, config.CreateMotorSettings());

            var avatar = PlayerAvatar.Build(root, body);
            var character = root.AddComponent<PlayerCharacter>();

            // 角色的基础生命/移速来自 characters.json 的角色数据表(WP-13);找不到定义时回落到角色配置(旧内容/旧测试)。
            var characterDef = CharacterCatalog.Selected(combat.Content);
            float maxHealth = characterDef != null ? characterDef.BaseHealth : config.Vitals.MaxHealth;
            float moveSpeed = characterDef != null ? characterDef.MoveSpeed : config.Movement.MoveSpeed;

            // 玩家的战斗单位:生命来自角色数据,闪避、受击保护、韧性等规则参数由规则核心从 combat.json 取。
            var actor = combat.AttachPlayer(root, UnitId, maxHealth, new Vector3(0f, body.Height * 0.5f, 0f));
            actor.AimSource = () => character.View != null ? character.View.Aim : default;

            // 移动速度是规则核心里的一个属性:基础值来自角色数据,瞄准减速、共鸣加速等以修正器作用在它上面。
            actor.Unit.Stats.SetBase(StatIds.MoveSpeed, moveSpeed);

            var playerController = root.AddComponent<PlayerController>();
            var interactor = root.AddComponent<Interactor>();
            var weapons = root.AddComponent<PlayerWeapons>();
            character.Initialize(config, input, motor, playerController, avatar, interactor, actor, weapons, dependencies.View);
            playerController.Initialize(character, motor);
            weapons.Initialize(character, combat);
            interactor.Initialize(character, interactions, config.Interaction);

            // 动画跟着规则核心的事件与移动状态走(design.md D8);用占位外观时没有动画。
            PlayerAnimationBinding.Attach(character);
            return character;
        }
    }
}
