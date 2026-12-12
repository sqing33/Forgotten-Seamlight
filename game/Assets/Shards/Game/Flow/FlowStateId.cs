namespace Shards.Game.Flow
{
    /// <summary>
    /// 局流程的状态(design.md D13):
    /// 主菜单 → 开局说明 → 【进入房间 → 过渡 → 规则提示 → 关入口 → 波次 → 清房 → 领奖 → 选门】循环 → 休整 → Boss → 结算。
    /// </summary>
    public enum FlowStateId
    {
        /// <summary>状态机尚未启动。</summary>
        None = 0,
        MainMenu,
        RunIntro,
        RoomEnter,
        RoomTransition,
        RoomRulePrompt,
        RoomSealEntrance,
        RoomWaves,
        RoomCleared,
        RoomReward,
        DoorChoice,
        Rest,
        Boss,
        Results,
    }
}
