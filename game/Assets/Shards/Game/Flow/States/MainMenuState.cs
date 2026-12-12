namespace Shards.Game.Flow.States
{
    /// <summary>主菜单:等待玩家开始游戏。(空壳,行为由后续任务填入。)</summary>
    public sealed class MainMenuState : FlowState
    {
        public override FlowStateId Id => FlowStateId.MainMenu;
    }
}
