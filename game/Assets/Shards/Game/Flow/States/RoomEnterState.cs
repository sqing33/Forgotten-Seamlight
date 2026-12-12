namespace Shards.Game.Flow.States
{
    /// <summary>进入房间:按门携带的房间计划搭建房间并放置玩家。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomEnterState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomEnter;
    }
}
