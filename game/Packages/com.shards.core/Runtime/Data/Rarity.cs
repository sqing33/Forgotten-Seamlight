namespace Shards.Core.Data
{
    /// <summary>稀有度 / 品质。第一阶段只使用前三档,传说留给后续阶段。</summary>
    public enum Rarity
    {
        Common = 0,
        Rare = 1,
        Epic = 2,
        Legendary = 3,
    }

    public static class Rarities
    {
        /// <summary>稀有度名称的本地化键,例如 rarity.common。</summary>
        public static string NameKey(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Common: return "rarity.common";
                case Rarity.Rare: return "rarity.rare";
                case Rarity.Epic: return "rarity.epic";
                default: return "rarity.legendary";
            }
        }
    }
}
