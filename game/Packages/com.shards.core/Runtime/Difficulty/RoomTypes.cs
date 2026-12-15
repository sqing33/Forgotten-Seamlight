using System;

namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 房间功能类型(room-system"房间功能类型")。这里只列第一阶段使用的六种;
    /// 商店、事件属于后续阶段,加入时在末尾追加新的取值。
    /// </summary>
    public enum RoomFunction
    {
        /// <summary>起始房间,没有敌人。</summary>
        Start = 0,

        /// <summary>战斗房间。</summary>
        Combat = 1,

        /// <summary>精英房间:至少有一个精英。</summary>
        Elite = 2,

        /// <summary>高难房间:高难门通向的房间,难度用固定的更高倍率,至少有一个带词缀的精英。</summary>
        Hard = 3,

        /// <summary>休整房间,没有敌人。</summary>
        Rest = 4,

        /// <summary>Boss 房间。</summary>
        Boss = 5,

        /// <summary>商店:两层样局的局内交易房间,没有敌人。</summary>
        Shop = 6,

        /// <summary>事件房间:两层样局的洗字摊等局内事件,没有敌人。</summary>
        Event = 7,
    }

    /// <summary>门上标明的难度档。</summary>
    public enum DifficultyTier
    {
        /// <summary>普通:难度部分跟随战力。</summary>
        Normal = 0,

        /// <summary>高难:难度是基准的固定倍数,不随战力变化。</summary>
        Hard = 1,
    }

    public static class DifficultyTiers
    {
        /// <summary>难度档名称的本地化键:difficulty.tier.normal、difficulty.tier.hard。</summary>
        public static string NameKey(DifficultyTier tier)
        {
            return tier == DifficultyTier.Hard ? "difficulty.tier.hard" : "difficulty.tier.normal";
        }
    }

    public static class RoomFunctions
    {
        /// <summary>第一阶段的全部功能类型。</summary>
        public static readonly RoomFunction[] All =
        {
            RoomFunction.Start, RoomFunction.Combat, RoomFunction.Elite, RoomFunction.Hard, RoomFunction.Rest, RoomFunction.Boss,
        };

        /// <summary>功能类型名称的本地化键,例如 room.function.elite。</summary>
        public static string NameKey(RoomFunction function)
        {
            switch (function)
            {
                case RoomFunction.Start: return "room.function.start";
                case RoomFunction.Combat: return "room.function.combat";
                case RoomFunction.Elite: return "room.function.elite";
                case RoomFunction.Hard: return "room.function.hard";
                case RoomFunction.Rest: return "room.function.rest";
                case RoomFunction.Shop: return "room.function.shop";
                case RoomFunction.Event: return "room.function.event";
                default: return "room.function.boss";
            }
        }

        /// <summary>是否是经选门进入的战斗类房间(战斗、精英、高难):占难度表里的房间位置,清房后发奖励。</summary>
        public static bool IsCombatType(RoomFunction function)
        {
            return function == RoomFunction.Combat || function == RoomFunction.Elite || function == RoomFunction.Hard;
        }

        /// <summary>这种房间里有没有敌人(需要编组)。</summary>
        public static bool HasEnemies(RoomFunction function)
        {
            return function == RoomFunction.Combat
                || function == RoomFunction.Elite
                || function == RoomFunction.Hard
                || function == RoomFunction.Boss;
        }

        /// <summary>功能类型对应的难度档:只有高难房间是高难档。</summary>
        public static DifficultyTier TierOf(RoomFunction function)
        {
            return function == RoomFunction.Hard ? DifficultyTier.Hard : DifficultyTier.Normal;
        }
    }

    /// <summary>
    /// 难度表里的一个房间位置:第几层的第几个战斗类房间,或这一层的 Boss 房间。
    /// 层数和序号都从 1 起。起始房间和休整房间没有敌人,不占序号。
    /// </summary>
    public readonly struct RoomPosition : IEquatable<RoomPosition>
    {
        private RoomPosition(int layer, int room, bool isBoss)
        {
            Layer = layer;
            Room = room;
            IsBoss = isBoss;
        }

        /// <summary>层数,从 1 起。</summary>
        public int Layer { get; }

        /// <summary>这一层里第几个战斗类房间(战斗、精英、高难),从 1 起;Boss 房间为 0。</summary>
        public int Room { get; }

        /// <summary>是否是这一层的 Boss 房间。</summary>
        public bool IsBoss { get; }

        /// <summary>第 layer 层的第 room 个战斗类房间。</summary>
        public static RoomPosition Combat(int layer, int room)
        {
            if (layer < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(layer), "层数从 1 起。");
            }

            if (room < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(room), "房间序号从 1 起。");
            }

            return new RoomPosition(layer, room, false);
        }

        /// <summary>第 layer 层的 Boss 房间。</summary>
        public static RoomPosition Boss(int layer)
        {
            if (layer < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(layer), "层数从 1 起。");
            }

            return new RoomPosition(layer, 0, true);
        }

        public bool Equals(RoomPosition other)
        {
            return Layer == other.Layer && Room == other.Room && IsBoss == other.IsBoss;
        }

        public override bool Equals(object obj)
        {
            return obj is RoomPosition && Equals((RoomPosition)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Layer * 397 + Room) * 2 + (IsBoss ? 1 : 0);
            }
        }

        public override string ToString()
        {
            return IsBoss ? "第 " + Layer + " 层 Boss" : "第 " + Layer + " 层第 " + Room + " 个房间";
        }
    }
}
