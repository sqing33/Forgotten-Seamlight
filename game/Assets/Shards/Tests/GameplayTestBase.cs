using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 需要一个可操作角色的 PlayMode 测试的底座:在模拟输入的基础上搭好测试场地,并提供生成玩家的方法。
    /// </summary>
    public abstract class GameplayTestBase : SimulatedInputTestBase
    {
        protected TestArena Arena { get; private set; }

        protected PlayerCharacter Player { get; private set; }

        protected override IEnumerator OnSceneReady()
        {
            Arena = TestArena.Build(interactions: Bootstrap.Interactions);
            // 批处理模式没有游戏窗口,镜头的宽高比不确定;固定成目标分辨率 1920×1080 的比例,
            // 与画面范围有关的断言(角色是否在画面内、俯视镜头是否越出房间)才有意义。
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        /// <summary>在测试场地里生成玩家(默认在场地的出生点,面朝 +Z)。</summary>
        protected PlayerCharacter SpawnPlayer(IGameplayView view = null, Vector3? position = null, float yawDegrees = 0f)
        {
            Player = PlayerFactory.Create(
                new PlayerDependencies
                {
                    Config = Bootstrap.Tuning.Player,
                    Input = GameInput,
                    Displacement = Bootstrap.Displacement,
                    Combat = Bootstrap.Combat,
                    Interactions = Bootstrap.Interactions,
                    View = view,
                },
                position ?? Arena.PlayerSpawn,
                yawDegrees);
            return Player;
        }

        /// <summary>
        /// 生成玩家并配一台临时的固定镜头(任务 6.2)。镜头在角色后上方,水平朝向是 <paramref name="cameraYawDegrees"/>。
        /// </summary>
        protected FixedCameraView SpawnPlayerWithFixedCamera(float cameraYawDegrees = 0f, Vector3? position = null)
        {
            var spawn = position ?? Arena.PlayerSpawn;
            var back = Quaternion.Euler(0f, cameraYawDegrees, 0f) * Vector3.back;
            var view = new FixedCameraView(
                Bootstrap.MainCamera,
                spawn + back * 10f + Vector3.up * 8f,
                spawn + Vector3.up,
                () => Player.AimOrigin);
            SpawnPlayer(view, spawn, cameraYawDegrees);
            return view;
        }

        protected ViewModeController Views => Bootstrap.Views;

        /// <summary>游戏层与规则核心之间的桥。</summary>
        protected CombatWorld Combat => Bootstrap.Combat;

        /// <summary>
        /// 一个只存在于规则核心里的敌方单位,用来当攻击者。它没有暴击率,打出的伤害是确定的。
        /// </summary>
        protected CombatUnit CreateEnemyUnit(string id = "test-enemy", float maxHealth = 100f)
        {
            return Combat.Context.CreateUnit(id, Faction.Enemy, maxHealth);
        }

        /// <summary>让 <paramref name="attacker"/> 的一次攻击命中 <paramref name="target"/>:经规则核心的命中结算。</summary>
        protected HitResult Strike(CombatUnit attacker, CombatUnit target, float damage, AttackKind kind = AttackKind.Melee)
        {
            var targetActor = CombatWorld.ActorOf(target);
            var point = targetActor != null ? targetActor.Center : Vector3.zero;
            var direction = targetActor != null ? -targetActor.Facing : Vector3.forward;
            return Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = attacker,
                    Target = target,
                    BaseDamage = damage,
                    Kind = kind,
                    AttackId = Combat.Context.NextAttackId(),
                },
                point,
                direction);
        }

        /// <summary>关掉玩家的暴击,让测试里玩家打出的伤害是确定的。</summary>
        protected void DisablePlayerCrits() => Player.Unit.Stats.SetBase(StatIds.CritChance, 0f);

        /// <summary>把测试场地当作一个房间交给视角档位。</summary>
        protected ViewModeContext ArenaContext()
        {
            return new ViewModeContext { Subject = Player, RoomBounds = Arena.Bounds, FloorHeight = Arena.FloorHeight };
        }

        /// <summary>生成玩家并进入一个视角档位,等角色落地、镜头稳定。</summary>
        protected IEnumerator SpawnPlayerInView(ViewModeId mode, Vector3? position = null, float yawDegrees = 0f)
        {
            SpawnPlayer(Views, position, yawDegrees);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
        }

        /// <summary>等镜头的跟随阻尼收敛所需的帧数。</summary>
        protected const int CameraSettleFrames = 45;

        /// <summary>等角色落稳在地面上。</summary>
        protected IEnumerator WaitUntilGrounded(int maxFrames = 120)
        {
            for (var i = 0; i < maxFrames && !Player.Motor.IsGrounded; i++)
            {
                yield return null;
            }

            Assert.That(Player.Motor.IsGrounded, Is.True, "角色没有落到地面上。");
            yield return null;
        }

        protected static Vector3 Planar(Vector3 value) => new Vector3(value.x, 0f, value.z);

        protected float PlanarSpeed => Planar(Player.Motor.Velocity).magnitude;
    }
}
