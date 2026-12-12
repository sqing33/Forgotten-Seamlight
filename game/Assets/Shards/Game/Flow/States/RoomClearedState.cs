namespace Shards.Game.Flow.States
{
    /// <summary>清房:清除残留的敌方投射物与预警,生成奖励并打开门。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomClearedState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomCleared;
    }
}
