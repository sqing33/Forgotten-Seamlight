namespace Shards.Game.Views
{
    /// <summary>
    /// 战斗代码能从"当前视角"拿到的全部东西(design.md D6):移动基与瞄准结果。
    /// 玩家移动、以后的武器和技能只依赖这个接口,所以它们里面没有按档位分支的代码。
    /// 第三样——经过活动空间约束的位移——走 <see cref="Shards.Game.Movement.DisplacementEntry"/>。
    /// </summary>
    public interface IGameplayView
    {
        /// <summary>"前进 = 远离镜头"的移动基。</summary>
        MoveBasis MoveBasis { get; }

        /// <summary>当前的瞄准结果。</summary>
        AimState Aim { get; }
    }
}
