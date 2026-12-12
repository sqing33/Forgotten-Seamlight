namespace Shards.Game.Flow.States
{
    /// <summary>规则提示:显示世界名与该世界规则的一句话说明。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomRulePromptState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomRulePrompt;
    }
}
