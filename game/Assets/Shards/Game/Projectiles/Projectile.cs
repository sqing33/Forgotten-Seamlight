using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Projectiles
{
    /// <summary>
    /// 投射物在场景里的那一半的调节数值。速度、射程、判定半径、穿透数、运动方式来自规则核心的
    /// <see cref="ProjectileSpec"/>(武器数据或物品),这里只有游戏层自己的量。
    /// </summary>
    public sealed class ProjectileConfig
    {
        /// <summary>投射物的射线步进检测哪些层。</summary>
        public LayerMask HitLayers = Physics.DefaultRaycastLayers;

        /// <summary>
        /// 活动空间是一个平面时,投射物锁在平面上方多高(米)。完整三维的活动空间不约束高度,用不到它。
        /// </summary>
        public float PlaneFlightHeight = 1f;

        /// <summary>一步里最多处理多少个碰到的碰撞体。</summary>
        public int MaxHitsPerStep = 32;

        /// <summary>启动时先在对象池里备好多少发。</summary>
        public int PrewarmCount = 8;

        /// <summary>折返的投射物飞回发起者身边多近算到达(米)。</summary>
        public float ReturnArriveDistance = 0.7f;

        /// <summary>折返的投射物回程最多再飞射程的多少倍(追不上一直在跑的发起者时不会永远飞下去)。</summary>
        public float ReturnRangeFactor = 3f;

        /// <summary>占位外观的最小半径(米):判定半径很小的子弹也看得见。</summary>
        public float VisualMinRadius = 0.08f;

        public Color PlayerColor = new Color(0.35f, 0.85f, 1f);

        public Color EnemyColor = new Color(1f, 0.45f, 0.2f);

        public Color NeutralColor = new Color(0.9f, 0.9f, 0.9f);
    }

    /// <summary>一发投射物是怎么结束的。</summary>
    public enum ProjectileEndReason
    {
        /// <summary>飞到了最远距离。</summary>
        OutOfRange = 0,

        /// <summary>命中目标并被消耗(没有剩余的穿透数)。</summary>
        HitTarget = 1,

        /// <summary>撞上了场景。</summary>
        HitScenery = 2,

        /// <summary>折返的投射物飞回了发起者身边。</summary>
        Returned = 3,

        /// <summary>被清除(清房、离开房间)。</summary>
        Cleared = 4,

        /// <summary>折返的投射物找不到发起者了。</summary>
        OwnerGone = 5,
    }

    /// <summary>
    /// 一发飞行中的投射物(对象池里的运动学物体,不用刚体,design.md D8)。规则部分是规则核心的
    /// <see cref="ProjectileState"/>;位置、方向、已飞距离、剩余穿透数在这里。由 <see cref="ProjectileSystem"/> 推进。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Projectile : MonoBehaviour
    {
        /// <summary>规则部分:归属、阵营、伤害参数。被弹反后阵营会变。</summary>
        public ProjectileState State { get; internal set; }

        /// <summary>飞行参数:速度、射程、判定半径、穿透、运动方式。</summary>
        public ProjectileSpec Spec { get; internal set; }

        /// <summary>当前的飞行方向(单位向量)。</summary>
        public Vector3 Direction { get; internal set; }

        /// <summary>这一趟已经飞了多远(米,按飞行速度乘时间计)。</summary>
        public float Travelled { get; internal set; }

        /// <summary>命中下一个目标之后还能再穿过几个目标。</summary>
        public int PierceLeft { get; internal set; }

        /// <summary>是否在回程(折返的投射物)。</summary>
        public bool IsReturning { get; internal set; }

        /// <summary>是否还在飞。回到对象池之后为假。</summary>
        public bool IsFlying { get; internal set; }

        /// <summary>这批投射物不与它碰撞的单位;没有时为空。</summary>
        public CombatUnit IgnoredUnit { get; internal set; }

        /// <summary>当前阵营。</summary>
        public Faction Faction => State.Faction;

        public Vector3 Position => transform.position;

        internal Renderer Visual { get; set; }

        /// <summary>外观每秒绕竖直轴自转的角度(度);0 表示不转。剑气、飞刃靠它看起来在"挥"。 </summary>
        internal float SpinDegreesPerSecond { get; set; }
    }
}
