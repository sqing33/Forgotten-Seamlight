namespace Shards.Game.Rooms
{
    /// <summary>蓝图制图世界(world.blueprint)的稳定标识:世界 id、本地化键与三个战斗房模板 id。</summary>
    public static class BlueprintContent
    {
        /// <summary>世界 id(与 worlds.json、room_templates.json、房间 JSON 的 world 字段一致)。</summary>
        public const string WorldId = "world.blueprint";

        public const string WorldNameKey = "world.blueprint.name";
        public const string RuleNameKey = "world.blueprint.rule.name";
        public const string RuleDescKey = "world.blueprint.rule.desc";

        /// <summary>车间(机床与工作台)。</summary>
        public const string MachineShopTemplateId = "blueprint.ots.combat.machine-shop";

        /// <summary>装配线平台(传送带与平台)。</summary>
        public const string AssemblyLineTemplateId = "blueprint.ots.combat.assembly-line";

        /// <summary>仓库货架巷道。</summary>
        public const string RackAisleTemplateId = "blueprint.ots.combat.rack-aisle";

        /// <summary>本世界的全部战斗房模板 id(布局文件 id)。</summary>
        public static readonly string[] TemplateIds =
        {
            MachineShopTemplateId, AssemblyLineTemplateId, RackAisleTemplateId,
        };
    }
}
