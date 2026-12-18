using System;
using System.Collections.Generic;
using System.Globalization;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Weapons;

namespace Shards.Core.Run
{
    /// <summary>结算里的一把武器:它是什么、什么品质、上面装着哪些模组。</summary>
    public sealed class WeaponSummary
    {
        internal WeaponSummary(WeaponDef def, Rarity quality, bool isHeld, List<ModDef> mods)
        {
            Def = def;
            Quality = quality;
            IsHeld = isHeld;
            Mods = mods;
        }

        public WeaponDef Def { get; }

        /// <summary>品质。</summary>
        public Rarity Quality { get; }

        /// <summary>结束时是否拿在手里。</summary>
        public bool IsHeld { get; }

        /// <summary>装在它上面的模组,按槽位顺序。</summary>
        public IReadOnlyList<ModDef> Mods { get; }
    }

    /// <summary>结算里的一个加成及其等级。</summary>
    public sealed class BoonSummary
    {
        internal BoonSummary(BoonDef def, int level)
        {
            Def = def;
            Level = level;
        }

        public BoonDef Def { get; }

        public int Level { get; }
    }

    /// <summary>结算里的一个已激活的共鸣。</summary>
    public sealed class ResonanceSummary
    {
        internal ResonanceSummary(TagDef tag, int tier, int count)
        {
            Tag = tag;
            Tier = tier;
            Count = count;
        }

        public TagDef Tag { get; }

        /// <summary>激活到第几档。</summary>
        public int Tier { get; }

        /// <summary>持有的带这个标签的物品件数。</summary>
        public int Count { get; }
    }

    /// <summary>
    /// 一局的结算数据(run-structure"死亡与结算"):结局、种子、到达的层与房间数、用时、击败数、
    /// 本局的武器与构筑。它是一局结束那一刻的快照,只保存定义和数值,
    /// 之后开始新的一局、丢弃旧的构筑都不影响它。第一阶段不发放局外货币。
    /// </summary>
    public sealed class RunResult
    {
        private RunResult()
        {
        }

        /// <summary>结局:通关、死亡或放弃。</summary>
        public RunOutcome Outcome { get; private set; }

        public bool IsVictory
        {
            get { return Outcome == RunOutcome.Victory; }
        }

        /// <summary>本局的种子。</summary>
        public ulong Seed { get; private set; }

        /// <summary>种子的文字形式,结算界面显示它;玩家可以照着它再开同一局。</summary>
        public string SeedText
        {
            get { return RunSeeds.Format(Seed); }
        }

        /// <summary>到达的层,从 1 起。</summary>
        public int Layer { get; private set; }

        /// <summary>是否固定难度模式(无高难门、实敌=基准);结算按此标记模式。</summary>
        public bool FixedDifficulty { get; private set; }

        /// <summary>本局总层数:原型 1、样局 2、完整旅程取路线配置。</summary>
        public int TotalLayers { get; private set; }

        /// <summary>到达的房间数:进过的房间里不算起始房间。在第 4 个房间死亡时是 4。</summary>
        public int RoomsReached { get; private set; }

        /// <summary>清空的战斗类房间和 Boss 房间的数量。</summary>
        public int RoomsCleared { get; private set; }

        /// <summary>结束时所在的房间。</summary>
        public RoomPlan LastRoom { get; private set; }

        /// <summary>用时(秒)。</summary>
        public float ElapsedSeconds { get; private set; }

        /// <summary>击败的敌人数。</summary>
        public int Kills { get; private set; }

        /// <summary>结束时的战力评分。</summary>
        public float PowerScore { get; private set; }

        /// <summary>携带的武器,按栏位顺序。</summary>
        public IReadOnlyList<WeaponSummary> Weapons { get; private set; }

        /// <summary>模组储备里的模组。</summary>
        public IReadOnlyList<ModDef> ReserveMods { get; private set; }

        /// <summary>遗物,按获得先后。</summary>
        public IReadOnlyList<RelicDef> Relics { get; private set; }

        /// <summary>加成及等级,按获得先后。</summary>
        public IReadOnlyList<BoonSummary> Boons { get; private set; }

        /// <summary>主动技能,按槽位顺序。</summary>
        public IReadOnlyList<SkillDef> Skills { get; private set; }

        /// <summary>已激活的共鸣。</summary>
        public IReadOnlyList<ResonanceSummary> Resonances { get; private set; }

        /// <summary>击败的精英数量(可选字段,旧样本缺省为 0):局外结算按此计精英来源。</summary>
        public int ElitesCleared { get; private set; }

        /// <summary>击败的首领数量(可选字段,旧样本缺省为 0):局外结算按此计首领来源。</summary>
        public int BossesCleared { get; private set; }

        /// <summary>进入过的高难房间数量(可选字段,旧样本缺省为 0):局外结算按此计高难来源。</summary>
        public int HardRoomsEntered { get; private set; }

        /// <summary>本局消耗的复活次数(可选字段,旧样本缺省为 0):WP-05 结算/历史按此核对复活后死亡。</summary>
        public int RevivesUsed { get; private set; }

        internal static RunResult Capture(RunState run) => Capture(run, run != null && run.Outcome == RunOutcome.Victory);

        internal static RunResult Capture(RunState run, bool lastRoomCleared)
        {
            PlayerBuild build = run.Build;
            var weapons = new List<WeaponSummary>();
            foreach (WeaponInstance weapon in build.Weapons.GetCarried())
            {
                var mods = new List<ModDef>();
                for (int slot = 0; slot < weapon.ModSlotCount; slot++)
                {
                    ModInstance mod = weapon.GetMod(slot);
                    if (mod != null)
                    {
                        mods.Add(mod.Def);
                    }
                }

                weapons.Add(new WeaponSummary(weapon.Def, weapon.Quality, weapon.IsHeld, mods));
            }

            var reserve = new List<ModDef>();
            foreach (ModInstance mod in build.Mods.Reserve)
            {
                reserve.Add(mod.Def);
            }

            var relics = new List<RelicDef>();
            foreach (RelicInstance relic in build.Relics.Items)
            {
                relics.Add(relic.Def);
            }

            var boons = new List<BoonSummary>();
            foreach (BoonInstance boon in build.Boons.Items)
            {
                boons.Add(new BoonSummary(boon.Def, boon.Level));
            }

            var skills = new List<SkillDef>();
            foreach (SkillInstance skill in build.Skills.GetEquipped())
            {
                skills.Add(skill.Def);
            }

            var resonances = new List<ResonanceSummary>();
            foreach (ResonanceStatus status in build.Resonances.GetActive())
            {
                resonances.Add(new ResonanceSummary(status.Tag, status.Tier, status.Count));
            }

            int elitesCleared = 0;
            int bossesCleared = 0;
            int hardRoomsEntered = 0;
            for (int i = 0; i < run.History.Count; i++)
            {
                RoomPlan room = run.History[i];
                bool last = i == run.History.Count - 1;
                if (room.Function == RoomFunction.Hard) hardRoomsEntered++;
                bool cleared = !last || lastRoomCleared || run.Outcome == RunOutcome.Victory
                    || room.Function == RoomFunction.Start || room.Function == RoomFunction.Rest;
                if (!cleared) continue;
                if (room.Function == RoomFunction.Elite) elitesCleared++;
                else if (room.Function == RoomFunction.Boss) bossesCleared++;
            }

            return new RunResult
            {
                Outcome = run.Outcome,
                ElitesCleared = elitesCleared,
                BossesCleared = bossesCleared,
                HardRoomsEntered = hardRoomsEntered,
                RevivesUsed = run.RevivesUsed,
                Seed = run.Seed,
                Layer = run.CurrentRoom.Layer,
                FixedDifficulty = run.FixedDifficulty,
                TotalLayers = run.TotalLayers,
                RoomsReached = run.RoomsReached,
                RoomsCleared = run.RoomsCleared,
                LastRoom = run.CurrentRoom,
                ElapsedSeconds = run.ElapsedSeconds,
                Kills = run.Kills,
                PowerScore = run.PowerScore,
                Weapons = weapons,
                ReserveMods = reserve,
                Relics = relics,
                Boons = boons,
                Skills = skills,
                Resonances = resonances,
            };
        }
    }

    /// <summary>
    /// 种子的文字形式:16 位十六进制数字,四位一组用连字符隔开,例如 0000-0000-0134-2A7C。
    /// 结算界面显示它;输入种子开局时用 <see cref="TryParse"/> 读回来。
    /// </summary>
    public static class RunSeeds
    {
        public static string Format(ulong seed)
        {
            string hex = seed.ToString("X16", CultureInfo.InvariantCulture);
            return hex.Substring(0, 4) + "-" + hex.Substring(4, 4) + "-" + hex.Substring(8, 4) + "-" + hex.Substring(12, 4);
        }

        /// <summary>
        /// 读一个种子:接受 <see cref="Format"/> 的输出,连字符和空白可有可无,大小写不限,不足 16 位时按高位补零。
        /// </summary>
        public static bool TryParse(string text, out ulong seed)
        {
            seed = 0UL;
            if (text == null)
            {
                return false;
            }

            int digits = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '-' || char.IsWhiteSpace(c))
                {
                    continue;
                }

                int value;
                if (c >= '0' && c <= '9')
                {
                    value = c - '0';
                }
                else if (c >= 'a' && c <= 'f')
                {
                    value = c - 'a' + 10;
                }
                else if (c >= 'A' && c <= 'F')
                {
                    value = c - 'A' + 10;
                }
                else
                {
                    seed = 0UL;
                    return false;
                }

                digits++;
                if (digits > 16)
                {
                    seed = 0UL;
                    return false;
                }

                seed = (seed << 4) | (uint)value;
            }

            if (digits == 0)
            {
                seed = 0UL;
                return false;
            }

            return true;
        }
    }
}
