using System.Collections;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;

namespace Shards.Tests
{
    /// <summary>
    /// 需要敌人与预警的 PlayMode 测试的底座:在测试场地之上建一个房间的敌人调度器(任务 9.3–9.5)。
    /// 调度器用启动对象的真实服务(战斗世界、位移入口、投射物、可读性材质、主镜头),
    /// 与以后 GameBootstrap 里的接线是同一条路径。
    /// </summary>
    public abstract class EnemyTestBase : GameplayTestBase
    {
        protected EnemyCombatDirector Enemies { get; private set; }

        protected EnemyWarningSystem Warnings => Enemies.Warnings;

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            Enemies = EnemyCombatDirector.Create(
                Bootstrap.transform,
                Combat,
                Bootstrap.Displacement,
                Bootstrap.Projectiles,
                Bootstrap.Rendering.Readability,
                Bootstrap.MainCamera,
                viewMode: () => Bootstrap.Views.IsActive ? Bootstrap.Views.Current.Id : (ViewModeId?)null);
        }

        /// <summary>让玩家打不死,测试才看得到完整的过程(攻击仍然照常发生,只是穿过无敌的目标)。</summary>
        protected void MakePlayerInvincible() => Player.Unit.Invincibility.Add("test");
    }
}
