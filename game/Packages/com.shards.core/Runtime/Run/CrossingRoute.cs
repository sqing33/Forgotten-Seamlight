using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;

namespace Shards.Core.Run
{
    /// <summary>两层样局。保留教学顺序和左右门的收益，只在获准的双图之间换布局。</summary>
    public static class CrossingRoute
    {
        internal const int LastLayer = 2;

        /// <summary>玻璃房开关:默认关闭保持田园→水墨基线组成;开启后六个登记房位换为彩色玻璃房。</summary>
        public static bool GlassRoomsEnabled;
        internal const string Ink = "world.ink";
        internal const string Glass = "world.stainedglass";
        private const string Pastoral = "world.pastoral";
        private const string Start = "room.pastoral.start";
        private const string Hill = "room.pastoral.shoulder.a";
        private const string Hay = "room.pastoral.shoulder.b";
        private const string Paddy = "room.pastoral.top2d.a";
        private const string Yard = "room.pastoral.top2d.b";
        private const string Lane = "room.pastoral.first.a";
        private const string Rest = "room.pastoral.rest";
        private const string Boss = "room.pastoral.boss";
        private const string Cloth = "pastoral.td2d.start.yard";
        private const string Well = "pastoral.td2d.rest.well";
        private const string Bay = "ink.ots.combat.bay";
        private const string Bridge = "ink.ots.combat.bridge";
        private const string Gallery = "ink.fp.combat.gallery";
        private const string Ferry = "ink.fp.combat.ferry";
        private const string Pool = "ink.fp.boss.pool";
        private const string Market = "pastoral.td2d.shop.market";
        private const string Stall = "ink.ots.event.inkstall";
        private const string RoseNave = "glass.ots.combat.rose-nave";
        private const string Triforium = "glass.ots.combat.triforium";
        private const string Choir = "glass.fp.combat.choir";
        private const string Lantern = "glass.fp.combat.lantern";
        private const string Lattice = "glass.td2d.combat.lattice";
        private const string Fountain = "glass.td2d.combat.fountain";

        // 在发开局武器之前检查核心目录。新增的七张实图由游戏层的样局目录单独解析。
        internal static void Validate(ContentDatabase content)
        {
            void Require(string id, ViewMode view, RoomFunction function)
            {
                if (!content.RoomTemplates.TryGet(id, out var template) || template.World != Pastoral ||
                    template.ViewMode != view || !template.Supports(function))
                {
                    throw new InvalidOperationException($"样局缺少可用于 {view} / {function} 的田园模板 {id}。");
                }
            }

            Require(Start, ViewMode.OverShoulder, RoomFunction.Start);
            Require(Hill, ViewMode.OverShoulder, RoomFunction.Combat);
            Require(Hay, ViewMode.OverShoulder, RoomFunction.Combat);
            Require(Hay, ViewMode.OverShoulder, RoomFunction.Elite);
            Require(Paddy, ViewMode.TopDown2D, RoomFunction.Combat);
            Require(Yard, ViewMode.TopDown2D, RoomFunction.Combat);
            Require(Lane, ViewMode.FirstPerson, RoomFunction.Combat);
            Require(Rest, ViewMode.OverShoulder, RoomFunction.Rest);
            Require(Boss, ViewMode.OverShoulder, RoomFunction.Boss);
            // 玻璃世界存在时严格校验三视角与哨兵;世界缺失由 BindCrossing 的房间登记 fail-fast 兜底。
            if (content.Worlds.Contains(Glass))
            {
                var glass = content.Worlds.Get(Glass);
                if (!glass.Allows(ViewMode.OverShoulder) || !glass.Allows(ViewMode.FirstPerson) || !glass.Allows(ViewMode.TopDown2D))
                    throw new InvalidOperationException("样局世界表缺少 world.stainedglass 的三视角授权。");
                if (!content.Enemies.Contains("enemy.prism_sentinel"))
                    throw new InvalidOperationException("样局敌人表缺少棱镜哨兵定义。");
                var sentinel = content.Enemies.Get("enemy.prism_sentinel");
                if (!sentinel.AppearsIn(Glass, ViewMode.OverShoulder) || !sentinel.AppearsIn(Glass, ViewMode.FirstPerson)
                    || !sentinel.AppearsIn(Glass, ViewMode.TopDown2D))
                    throw new InvalidOperationException("棱镜哨兵缺少彩色玻璃三视角的出现配置。");
            }
            CrossingEncounters.Validate(content);

            // 最多领取 3 + 2 + 3 个加成。即使先升满最便宜的几项，最后一次仍须有三项可选。
            var rewards = content.Run.Rewards;
            var weights = rewards.CategoryWeights;
            if (weights.Boon <= 0f || weights.Mod <= 0f || weights.Relic <= 0f || weights.Heal <= 0f ||
                rewards.Choices != 3 || rewards.HardBonus.ExtraPicks != 1 ||
                content.Boons.Items.OrderBy(b => b.MaxLevel).Take(content.Boons.Count - 2).Sum(b => b.MaxLevel) < 8 ||
                content.Relics.Count < 5 || content.Mods.Items.Count(m => m.Rarity >= Rarity.Rare) < 3)
            {
                throw new InvalidOperationException("样局奖励池不足以兑现三选二加成、遗物或提质模组。");
            }
        }

        internal static RoomPlan PlanStart(RunRandom random, float power)
        {
            return new RoomPlan(1, 0, 0, 0, RoomFunction.Start, new RoomCategory(Pastoral, ViewMode.OverShoulder),
                Start, RewardCategory.None, HardRewardBonus.None, power, 0f, null, random.DeriveSeed(SeedPurposes.Room, 0, 0));
        }

        internal static List<RoomPlan> PlanDoors(RunRandom random, PlayerBuild build, DoorContext context)
        {
            var content = build.Content;
            var current = context.Current;
            int index = current.RoomIndex + 1;
            int layer = current.Function == RoomFunction.Boss ? current.Layer + 1 : current.Layer;
            int step = layer == current.Layer ? current.Step + 1 : 0;
            var doors = new List<RoomPlan>(2);

            void Add(string id, RewardCategory reward, RoomFunction function = RoomFunction.Combat)
            {
                int door = doors.Count;
                RoomCategory category = id switch
                {
                    Cloth or Well or Market => new RoomCategory(Pastoral, ViewMode.TopDown2D),
                    Bay or Bridge or Stall => new RoomCategory(Ink, ViewMode.OverShoulder),
                    Gallery or Ferry or Pool => new RoomCategory(Ink, ViewMode.FirstPerson),
                    RoseNave or Triforium => new RoomCategory(Glass, ViewMode.OverShoulder),
                    Choir or Lantern => new RoomCategory(Glass, ViewMode.FirstPerson),
                    Lattice or Fountain => new RoomCategory(Glass, ViewMode.TopDown2D),
                    _ => content.RoomTemplates.Get(id).Category,
                };
                var bonus = HardRewardBonus.None;
                if (function == RoomFunction.Elite)
                {
                    // 精英前一房分别是模组/治疗、模组/治疗，未领奖励不会消耗遗物。
                    if (RewardGenerator.Eligible(build, RewardCategory.Relic).Count(r => r.Rarity >= Rarity.Rare) < 3)
                    {
                        reward = RewardCategory.Mod;
                    }

                    bonus = HardRewardBonus.RarityUp;
                }
                else if (function == RoomFunction.Boss && layer < LastLayer)
                {
                    bonus = HardRewardBonus.ExtraPick;
                }

                if (reward != RewardCategory.None && !RunPlanner.IsOfferable(content, build, context, reward))
                {
                    throw new InvalidOperationException($"样局 {layer}.{step} 的 {reward} 门没有足够候选。");
                }

                float expected = 0f;
                EncounterPlan encounter = null;
                if (RoomFunctions.HasEnemies(function))
                {
                    encounter = CrossingEncounters.Plan(content, layer, step, category, function, context.PlayerPower,
                        random.CreateStream(SeedPurposes.Enemies, index, door), out expected);
                }

                doors.Add(new RoomPlan(layer, step, index, door, function, category, id, reward, bonus, context.PlayerPower,
                    expected, encounter, random.DeriveSeed(SeedPurposes.Room, index, door)));
            }

            string Alternate(string a, string b)
            {
                if (current.TemplateId == a) return b;
                if (current.TemplateId == b) return a;
                return random.CreateStream(SeedPurposes.Template, index, doors.Count).Chance(0.5f) ? a : b;
            }

            switch (layer, step)
            {
                case (1, 1): Add(Paddy, RewardCategory.Boon); break;
                case (1, 2):
                    Add(Hill, RewardCategory.Mod);
                    Add(Yard, RewardCategory.Heal);
                    break;
                case (1, 3):
                    Add(Paddy, RewardCategory.Boon);
                    Add(Hay, RewardCategory.Relic, RoomFunction.Elite);
                    break;
                case (1, 4):
                    Add(Hill, RewardCategory.Heal);
                    Add(current.TemplateId == Hay ? Hill : Hay, RewardCategory.Mod);
                    break;
                case (1, 5):
                    Add(Yard, RewardCategory.Relic);
                    Add(context.ViewModeStreak >= 3 ? Yard : Alternate(Hill, Hay), RewardCategory.Boon);
                    break;
                case (1, 6):
                    string first = Alternate(Paddy, Yard);
                    Add(first, RewardCategory.Mod);
                    Add(current.ViewMode == ViewMode.TopDown2D ? first : first == Paddy ? Yard : Paddy, RewardCategory.Heal);
                    break;
                case (1, 7): Add(Rest, RewardCategory.None, RoomFunction.Rest); break;
                case (1, 8): Add(Boss, RewardCategory.Boon, RoomFunction.Boss); break;
                case (2, 0): Add(Cloth, RewardCategory.None, RoomFunction.Start); break;
                case (2, 1): Add(GlassRoomsEnabled ? RoseNave : Bay, RewardCategory.Mod); break;
                case (2, 2):
                    Add(Hay, RewardCategory.None);
                    Add(GlassRoomsEnabled ? Lattice : Yard, RewardCategory.Heal);
                    if (GlassRoomsEnabled) Add(Fountain, RewardCategory.None);
                    break;
                case (2, 3):
                    Add(GlassRoomsEnabled ? Choir : Gallery, RewardCategory.Relic);
                    Add(Ferry, RewardCategory.Boon);
                    break;
                case (2, 4):
                    Add(Bridge, RewardCategory.Mod);
                    if (context.InkStallAllowed) Add(Stall, RewardCategory.None, RoomFunction.Event);
                    else Add(Lane, RewardCategory.Heal);
                    break;
                case (2, 5):
                    Add(GlassRoomsEnabled ? Triforium : Bay, RewardCategory.Boon);
                    Add(Bay, RewardCategory.Relic, RoomFunction.Elite);
                    Add(Market, RewardCategory.None, RoomFunction.Shop);
                    break;
                case (2, 6):
                    Add(GlassRoomsEnabled ? Lantern : Ferry, RewardCategory.Heal);
                    Add(Gallery, RewardCategory.Mod);
                    break;
                case (2, 7): Add(Well, RewardCategory.None, RoomFunction.Rest); break;
                case (2, 8): Add(Pool, RewardCategory.None, RoomFunction.Boss); break;
                default: throw new InvalidOperationException($"样局没有房位 {layer}.{step}。");
            }

            return doors;
        }
    }
}
