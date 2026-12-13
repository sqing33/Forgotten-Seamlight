using System;
using Shards.Game.Combat;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Movement;
using Shards.Game.Projectiles;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 一个房间里的敌人都需要的依赖:规则核心的战斗世界、位移入口、投射物系统、预警系统、出手令牌、
    /// 运行时调节数值,以及"玩家是谁"。<see cref="EnemyCombatDirector"/> 持有一份,生成敌人时传下去。
    /// </summary>
    public sealed class EnemyContext
    {
        public EnemyContext(
            CombatWorld world,
            DisplacementEntry displacement,
            ProjectileSystem projectiles,
            EnemyWarningSystem warnings,
            EnemyActionTokenManager tokens,
            EnemyCombatDirector director,
            EnemyRuntimeConfig config,
            Func<CombatActor> player)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Displacement = displacement ?? throw new ArgumentNullException(nameof(displacement));
            Projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
            Tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
            Director = director;
            Config = config ?? new EnemyRuntimeConfig();
            PlayerActor = player;
        }

        public CombatWorld World { get; }

        public DisplacementEntry Displacement { get; }

        public ProjectileSystem Projectiles { get; }

        public EnemyWarningSystem Warnings { get; }

        public EnemyActionTokenManager Tokens { get; }

        public EnemyCombatDirector Director { get; }

        public EnemyRuntimeConfig Config { get; }

        public Func<CombatActor> PlayerActor { get; }

        /// <summary>玩家;还没有创建或已经销毁时为空。</summary>
        public CombatActor Player => PlayerActor != null ? PlayerActor() : null;
    }
}
