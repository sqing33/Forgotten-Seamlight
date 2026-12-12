namespace Shards.Game.Flow.States
{
    /// <summary>领奖:玩家领取或放弃本房间的奖励。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomRewardState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomReward;
    }
}
