using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Randomness;

namespace Shards.Core.Data
{
    /// <summary>奖励所在房间的难度档。物品稀有度的出现权重按它调整。</summary>
    public enum RewardRoomTier
    {
        /// <summary>普通战斗房间。</summary>
        Normal = 0,

        /// <summary>精英房间。</summary>
        Elite = 1,

        /// <summary>高难房间。</summary>
        Hard = 2,
    }

    /// <summary>每档稀有度一个数。第一阶段只用普通、稀有、史诗,传说可以不填(按 0 处理)。</summary>
    public sealed class RarityWeightSet
    {
        [JsonProperty(Required = Required.Always)]
        public float Common { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Rare { get; set; }

        [JsonProperty(Required = Required.Always)]
        public float Epic { get; set; }

        public float Legendary { get; set; }

        public float Get(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Common: return Common;
                case Rarity.Rare: return Rare;
                case Rarity.Epic: return Epic;
                default: return Legendary;
            }
        }

        /// <summary>全部权重之和。</summary>
        [JsonIgnore]
        public float Total
        {
            get { return Common + Rare + Epic + Legendary; }
        }

        /// <summary>
        /// "稀有度提高一档"之后的权重:每一档的权重挪到高一档上,已经到 cap 的(以及更高的)都并入 cap。
        /// cap 取候选里实际存在的最高一档,这样提高后的权重不会落在没有物品的档位上。
        /// </summary>
        public RarityWeightSet ShiftedUp(Rarity cap)
        {
            var shifted = new float[4];
            for (int i = 0; i < 4; i++)
            {
                int target = Math.Min(i + 1, (int)cap);
                shifted[target] += Get((Rarity)i);
            }

            return new RarityWeightSet { Common = shifted[0], Rare = shifted[1], Epic = shifted[2], Legendary = shifted[3] };
        }

        /// <summary>高稀有度(稀有及以上)所占的比例。</summary>
        [JsonIgnore]
        public float HighRarityShare
        {
            get
            {
                float total = Total;
                return total > 0f ? (Rare + Epic + Legendary) / total : 0f;
            }
        }
    }

    /// <summary>各难度档房间对稀有度权重的倍率。</summary>
    public sealed class RoomRarityScaleTable
    {
        [JsonProperty(Required = Required.Always)]
        public RarityWeightSet Normal { get; set; }

        [JsonProperty(Required = Required.Always)]
        public RarityWeightSet Elite { get; set; }

        [JsonProperty(Required = Required.Always)]
        public RarityWeightSet Hard { get; set; }

        public RarityWeightSet Get(RewardRoomTier tier)
        {
            switch (tier)
            {
                case RewardRoomTier.Elite: return Elite;
                case RewardRoomTier.Hard: return Hard;
                default: return Normal;
            }
        }
    }

    /// <summary>
    /// 物品稀有度的出现权重(build.json 的 rarityWeights 一节)。
    /// 某一档稀有度的权重 = max(0, base + perFloor × (层数 − 1)) × 该房间难度档的倍率。
    /// 稀有度越高权重越低;层数越高、房间难度越高,高稀有度的权重越高。
    /// </summary>
    public sealed class RarityWeightsConfig
    {
        private static readonly Rarity[] Order = { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };

        /// <summary>第 1 层普通房间的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityWeightSet Base { get; set; }

        /// <summary>每高一层,各档权重增加多少(可以为负)。</summary>
        [JsonProperty(Required = Required.Always)]
        public RarityWeightSet PerFloor { get; set; }

        /// <summary>各难度档房间的倍率。</summary>
        [JsonProperty(Required = Required.Always)]
        public RoomRarityScaleTable RoomScale { get; set; }

        /// <summary>某个难度档的房间在某一层的稀有度权重。</summary>
        /// <param name="tier">房间的难度档。</param>
        /// <param name="floor">层数,从 1 起。</param>
        public RarityWeightSet GetWeights(RewardRoomTier tier, int floor)
        {
            int extraFloors = Math.Max(0, floor - 1);
            RarityWeightSet scale = RoomScale.Get(tier);
            return new RarityWeightSet
            {
                Common = Weight(Rarity.Common, extraFloors, scale),
                Rare = Weight(Rarity.Rare, extraFloors, scale),
                Epic = Weight(Rarity.Epic, extraFloors, scale),
                Legendary = Weight(Rarity.Legendary, extraFloors, scale),
            };
        }

        /// <summary>按权重抽一档稀有度。</summary>
        public Rarity Roll(Rng rng, RewardRoomTier tier, int floor)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            RarityWeightSet weights = GetWeights(tier, floor);
            var list = new float[Order.Length];
            for (int i = 0; i < Order.Length; i++)
            {
                list[i] = weights.Get(Order[i]);
            }

            return Order[rng.PickWeightedIndex(list)];
        }

        /// <summary>
        /// 从候选里按稀有度权重取一件:先在候选里出现过的稀有度之间按权重抽一档,再在这一档的候选里均匀取一件。
        /// 这样抽到某一档稀有度的概率只取决于权重,不取决于这一档里有多少件候选。
        /// 候选为空时返回 null。
        /// </summary>
        public T Pick<T>(Rng rng, IReadOnlyList<T> candidates, RewardRoomTier tier, int floor) where T : ContentDef
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            return Pick(rng, candidates, GetWeights(tier, floor));
        }

        /// <summary>
        /// 同 <see cref="Pick{T}(Rng, IReadOnlyList{T}, RewardRoomTier, int)"/>,但直接给出各档稀有度的权重
        /// (例如高难房间"稀有度提升"之后的权重,见 <see cref="RarityWeightSet.ShiftedUp"/>)。
        /// </summary>
        public T Pick<T>(Rng rng, IReadOnlyList<T> candidates, RarityWeightSet weights) where T : ContentDef
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (weights == null)
            {
                throw new ArgumentNullException(nameof(weights));
            }

            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            var list = new float[Order.Length];
            bool any = false;
            for (int i = 0; i < Order.Length; i++)
            {
                list[i] = Contains(candidates, Order[i]) ? weights.Get(Order[i]) : 0f;
                any |= list[i] > 0f;
            }

            if (!any)
            {
                // 候选里只有权重为 0 的稀有度:不让奖励落空,在全部候选里均匀取。
                return rng.Pick(candidates);
            }

            Rarity rolled = Order[rng.PickWeightedIndex(list)];
            var pool = new List<T>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (RarityOf(candidates[i]) == rolled)
                {
                    pool.Add(candidates[i]);
                }
            }

            return rng.Pick(pool);
        }

        public void Validate(ContentIssueReporter issues)
        {
            ValidateSet(issues, "rarityWeights.base", Base);
            if (!(Base.Total > 0f))
            {
                issues.Invalid("rarityWeights.base", "至少要有一档稀有度的权重大于 0");
            }

            // 稀有度越高,出现概率越低。
            if (!(Base.Common > Base.Rare && Base.Rare > Base.Epic && Base.Epic >= Base.Legendary))
            {
                issues.Invalid("rarityWeights.base", "稀有度越高权重必须越低(common > rare > epic ≥ legendary)");
            }

            // 层数越高,高稀有度的出现概率越高。
            if (!(GetWeights(RewardRoomTier.Normal, 2).HighRarityShare > GetWeights(RewardRoomTier.Normal, 1).HighRarityShare))
            {
                issues.Invalid("rarityWeights.perFloor", "层数提高时,稀有及以上所占的比例必须提高");
            }

            ValidateSet(issues, "rarityWeights.roomScale.normal", RoomScale.Normal);
            ValidateSet(issues, "rarityWeights.roomScale.elite", RoomScale.Elite);
            ValidateSet(issues, "rarityWeights.roomScale.hard", RoomScale.Hard);

            // 房间难度越高,高稀有度的出现概率越高。
            float normal = GetWeights(RewardRoomTier.Normal, 1).HighRarityShare;
            float elite = GetWeights(RewardRoomTier.Elite, 1).HighRarityShare;
            float hard = GetWeights(RewardRoomTier.Hard, 1).HighRarityShare;
            if (!(elite > normal))
            {
                issues.Invalid("rarityWeights.roomScale.elite", "精英房间里稀有及以上所占的比例必须高于普通房间");
            }

            if (!(hard > elite))
            {
                issues.Invalid("rarityWeights.roomScale.hard", "高难房间里稀有及以上所占的比例必须高于精英房间");
            }
        }

        private static void ValidateSet(ContentIssueReporter issues, string prefix, RarityWeightSet set)
        {
            issues.RequireNonNegative(prefix + ".common", set.Common);
            issues.RequireNonNegative(prefix + ".rare", set.Rare);
            issues.RequireNonNegative(prefix + ".epic", set.Epic);
            issues.RequireNonNegative(prefix + ".legendary", set.Legendary);
        }

        private float Weight(Rarity rarity, int extraFloors, RarityWeightSet scale)
        {
            float value = Base.Get(rarity) + PerFloor.Get(rarity) * extraFloors;
            return Math.Max(0f, value) * Math.Max(0f, scale.Get(rarity));
        }

        private static Rarity RarityOf(ContentDef def)
        {
            return def.Rarity.HasValue ? def.Rarity.Value : Rarity.Common;
        }

        private static bool Contains<T>(IReadOnlyList<T> candidates, Rarity rarity) where T : ContentDef
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                if (RarityOf(candidates[i]) == rarity)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
