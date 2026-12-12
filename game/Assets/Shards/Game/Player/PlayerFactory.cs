using System;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
using Shards.Game.Views;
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

        /// <summary>场上可交互物的登记表。</summary>
        public InteractionRegistry Interactions { get; set; }

        /// <summary>移动基与瞄准结果的来源;可以先留空,创建后再设置 <see cref="PlayerCharacter.View"/>。</summary>
        public IGameplayView View { get; set; }
    }

    /// <summary>
    /// 用代码创建玩家角色(design.md D2:不用预制体):角色控制器、马达、移动控制、交互器和占位外观。
    /// </summary>
    public static class PlayerFactory
    {
        /// <summary>Unity 内置的标签;镜头避让据此忽略玩家自己的碰撞体。</summary>
        public const string PlayerTag = "Player";

        public const string ObjectName = "Player";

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
            var playerController = root.AddComponent<PlayerController>();
            var interactor = root.AddComponent<Interactor>();
            character.Initialize(config, input, motor, playerController, avatar, interactor, dependencies.View);
            playerController.Initialize(character, motor);
            interactor.Initialize(character, interactions, config.Interaction);
            return character;
        }
    }
}
