namespace Shards.Game.Rooms
{
    /// <summary>
    /// 木刻版画世界(world.woodcut)的稳定标识:注册 id、中文键与三张战斗房模板的 id。
    /// 世界规则「刀痕」是环境规则:黑白刀刻的块面与留白铺成场地,朱红印只标敌人落点与清房奖励点(见 <see cref="WoodcutScenery"/>)。
    /// </summary>
    public static class WoodcutContent
    {
        /// <summary>世界在世界表里的注册 id(与 worlds.json 一致)。</summary>
        public const string WorldId = "world.woodcut";

        /// <summary>进房规则横幅取的规则名键(WorldId + ".rule.name",与 JourneyController.WorldRuleBanner 一致)。</summary>
        public const string RuleNameKey = WorldId + ".rule.name";

        /// <summary>暂停页规则页追加的提示行键(与 JourneyMenus.Rules 的世界分支一致)。</summary>
        public const string RuleHintKey = "woodcut.room.rule";

        /// <summary>林间空地:树桩与石块散落,中央老树桩高台。</summary>
        public const string ClearingId = "woodcut.ots.combat.clearing";

        /// <summary>溪谷石滩:溪流把场地分成两半,两处涉水浅滩。</summary>
        public const string CreekId = "woodcut.ots.combat.creek";

        /// <summary>谷仓内院:中央谷仓与围栏。</summary>
        public const string BarnId = "woodcut.ots.combat.barn";

        /// <summary>本世界的全部战斗房模板 id(布局与计划各登记一次)。</summary>
        public static readonly string[] CombatTemplateIds = { ClearingId, CreekId, BarnId };
    }
}
