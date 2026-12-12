namespace Shards.Game.Flow.States
{
    /// <summary>关入口:封闭入口;玩家已有控制权,之后才开始第一波。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomSealEntranceState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomSealEntrance;
    }
}
