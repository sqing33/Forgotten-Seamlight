using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 敌人在游戏层的调节数值(design.md D11):出现保护、转身速度、被击败的表现、
    /// 逻辑里用到的尺寸与容差。战斗规则的数值(生命、时间轴、间隙)在 enemies.json 里,这里只放场景与行为自己的量。
    /// </summary>
    public sealed class EnemyRuntimeConfig
    {
        /// <summary>预警时长下限的规格值(秒):difficulty.json 没读到时用它兜底。</summary>
        public const float DefaultMinimumWarning = 0.4f;

        /// <summary>敌人出现后多久内不发动攻击(秒)。规格 enemies"出现后不立即攻击"要求至少 1 秒。</summary>
        public float SpawnProtection = 1f;

        /// <summary>预警时长下限在数据缺失时的兜底值(秒);正常情况下读 difficulty.json 的 enemyRules.minWarning。</summary>
        public float FallbackMinimumWarning = 0.4f;

        /// <summary>转身速度(度/秒)。</summary>
        public float TurnSpeed = 540f;

        /// <summary>出手位置离脚底的高度(米):远程攻击从这里发射。</summary>
        public float AimHeight = 1.2f;

        /// <summary>离目标这个距离以内就停下(米),避免贴到玩家身上。</summary>
        public float StopSlack = 0.15f;

        /// <summary>视野判定的边缘容差(视口比例):刚好压在画面边缘的仍算看得见。</summary>
        public float OffscreenMargin = 0.02f;

        /// <summary>被击败后倒下的时长(秒)。</summary>
        public float DeathDuration = 0.6f;

        /// <summary>倒下之后停留多久再移除(秒)。</summary>
        public float DeathLinger = 0.25f;

        /// <summary>倒下时下沉的深度(米)。</summary>
        public float DeathSink = 0.25f;

        /// <summary>受击闪白的时长(秒)。</summary>
        public float HitFlash = 0.08f;

        public float ReinforcementWarning = 0.65f;
        public float WatchdogInterval = 0.4f;
        public float StuckTimeout = 2.4f;
    }
}
