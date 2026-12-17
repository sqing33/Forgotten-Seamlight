using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间搭建与模板校验用到的调节数值(挂在 <c>GameTuning.Rooms</c> 上)。
    /// 每个模板自己的量(场地尺寸、墙高、各盒体)在模板的 JSON 里;这里是对所有模板都一样的量。
    /// </summary>
    public sealed class RoomBuildConfig
    {
        /// <summary>地面板的厚度;上表面在房间的地面高度。</summary>
        public float GroundThickness = 1f;

        /// <summary>四周围墙的厚度。</summary>
        public float PerimeterWallThickness = 1f;

        /// <summary>掉落回收平面在地面以下多深:低于它的角色算作掉出场景。</summary>
        public float FallPlaneDepth = 6f;
        public float RecoveryDamage = 5f;

        /// <summary>水平方向超出可活动范围多远算作出界。</summary>
        public float OutOfBoundsMargin = 0.5f;

        /// <summary>门位前的站立点离边界多远:玩家进房后出现的位置、检查门是否可达的位置。</summary>
        public float DoorStandOff = 1.8f;

        /// <summary>房间长宽缩放配置；默认只放大果园原型，其余模板保持 1。</summary>
        public RoomScaleConfig Scale { get; set; } = new RoomScaleConfig();

        public RoomNavigationConfig Navigation { get; set; } = new RoomNavigationConfig();

        public RoomRuleConfig Rules { get; set; } = new RoomRuleConfig();

        public RoomFlatStyleConfig FlatStyle { get; set; } = new RoomFlatStyleConfig();
    }

    /// <summary>运行时烘焙导航网格与导航查询的参数(design.md D11)。</summary>
    public sealed class RoomNavigationConfig
    {
        /// <summary>
        /// 烘焙用的代理类型。0 是工程自带的 Humanoid(半径 0.5、高 2、可跨 0.75 的台阶、最大坡度 45°);
        /// 敌人的导航代理要用同一个类型。
        /// </summary>
        public int AgentTypeId;

        /// <summary>小于这个面积(平方米)的孤立导航区域在烘焙时丢弃。</summary>
        public float MinRegionArea = 2f;

        /// <summary>判断一个位置"在导航网格上"时,允许它与网格的水平距离。</summary>
        public float OnMeshHorizontalTolerance = 0.3f;

        /// <summary>判断一个位置"在导航网格上"时,允许它与网格的高度差(烘焙的体素有高度误差)。</summary>
        public float OnMeshVerticalTolerance = 0.5f;

        /// <summary>找"最近的合法位置"时逐步放大的搜索半径。</summary>
        public float[] NearestSearchRadii = { 2f, 6f, 20f, 80f };

        /// <summary>把导航网格上的点落到真实表面时,向下探测的起点抬高多少、最多探多深。</summary>
        public float GroundProbeLift = 1f;

        public float GroundProbeDepth = 3f;
    }

    /// <summary>模板校验的规则数值。</summary>
    public sealed class RoomRuleConfig
    {
        public float MinArenaSide = 12f;

        public float MaxArenaSide = 80f;

        /// <summary>围墙至少这么高:越肩镜头与跳跃都不会越过它。</summary>
        public float MinWallHeight = 3f;

        /// <summary>判断"在边界上""在同一高度"时的容差。</summary>
        public float PositionTolerance = 0.02f;

        /// <summary>
        /// 出生点、出现点、奖励点周围要空出的半径:不小于导航代理的半径,也不小于玩家的碰撞半径。
        /// </summary>
        public float ClearanceRadius = 0.6f;

        /// <summary>出生点、出现点上方要空出的高度。</summary>
        public float ClearanceHeight = 2f;

        /// <summary>Boss 出现点周围要空出的半径。</summary>
        public float BossClearanceRadius = 3f;

        /// <summary>敌人出现点与玩家出生点的最小水平距离:敌人不会出现在玩家身上。</summary>
        public float EnemySpawnMinDistanceFromPlayer = 6f;

        /// <summary>
        /// 优先选取敌人出现点时允许离玩家出生点的最大水平距离（米）。
        /// 大房间（面积放大后）仍把波次落在玩家半场，避免 180 米场地上跨场追击；房间本身比这个距离还小时所有点都可用。
        /// </summary>
        public float EnemySpawnMaxDistanceFromPlayer = 40f;

        /// <summary>门位离场地拐角的最小距离。</summary>
        public float DoorCornerMargin = 2.5f;

        /// <summary>两个门位之间的最小距离。</summary>
        public float DoorMinSpacing = 5f;

        /// <summary>出口数量的上限(room-system:选择点有 2 到 3 扇门)。</summary>
        public int MaxExits = 3;

        /// <summary>坡道的最大倾角:低于导航代理的 45° 与角色控制器的坡度上限。</summary>
        public float MaxRampSlopeDegrees = 30f;

        /// <summary>坡道的最小宽度:导航代理(直径 1 米)走得上去,还留有余量。</summary>
        public float MinRampWidth = 2f;

        /// <summary>没有坡道的平台,顶面离它旁边的地面最多这么高:不超过玩家的跳跃高度。</summary>
        public float MaxJumpStep = 1f;

        /// <summary>
        /// 单一水平面的档位(2D 俯视)里,墙和掩体至少这么高:从正上方看不出高矮,
        /// 所以凡是画面上的障碍都必须高过投射物的飞行高度,确实挡得住子弹。
        /// </summary>
        public float MinPlanarObstacleHeight = 2f;

        /// <summary>三维档位的模板至少要有的掩体数量。</summary>
        public int MinCoverIn3D = 3;

        /// <summary>算作掩体的最低高度:蹲不下去的角色至少能挡住半身。</summary>
        public float MinCoverHeight = 1f;

        /// <summary>三维档位的模板至少要有的平台数量(高低差)。</summary>
        public int MinPlatformsIn3D = 1;

        /// <summary>平台顶面至少高出地面多少才算高低差。</summary>
        public float MinPlatformHeight = 0.5f;

        /// <summary>各功能类型至少要有的敌人出现点数量。起始与休整房间不允许有出现点。</summary>
        public int MinEnemySpawnsCombat = 8;

        public int MinEnemySpawnsBoss = 6;

        /// <summary>各功能类型要求的出口数量下限。</summary>
        public int MinExitsCombat = 3;

        public int MinExitsOther = 1;

        /// <summary>一个房间类别(世界 × 档位)至少要有的战斗模板数量:重复进入同一类别时才有变化。</summary>
        public int MinCombatTemplatesPerCategory = 2;

        /// <summary>Boss 场地每条边至少这么长:容得下大型 Boss 的砸地范围与直线攻击。</summary>
        public float MinBossArenaSide = 36f;

        /// <summary>各碎片世界要求模板提供的道具位置数量(世界 id → 数量)。</summary>
        public Dictionary<string, RoomPropRequirement> PropRequirements { get; set; } = new Dictionary<string, RoomPropRequirement>
        {
            // 田园的风场要靠旗帜和草丛指示风向(shard-worlds 规格"田园世界")。
            ["world.pastoral"] = new RoomPropRequirement { MinWindFlags = 2, MinGrassPatches = 2 },
        };
    }

    public sealed class RoomPropRequirement
    {
        public int MinWindFlags;

        public int MinGrassPatches;
    }

    /// <summary>
    /// 没有传入风格档案时用的平涂占位颜色(材质槽 → 颜色)。真正的材质由世界的风格档案提供(任务 10.3)。
    /// </summary>
    public sealed class RoomFlatStyleConfig
    {
        public Dictionary<string, Color> Colors { get; set; } = new Dictionary<string, Color>
        {
            [RoomStyleSlots.Ground] = new Color(0.50f, 0.64f, 0.40f),
            [RoomStyleSlots.Wall] = new Color(0.74f, 0.68f, 0.56f),
            [RoomStyleSlots.Cover] = new Color(0.55f, 0.47f, 0.40f),
            [RoomStyleSlots.Platform] = new Color(0.84f, 0.66f, 0.40f),
            [RoomStyleSlots.Prop] = new Color(0.92f, 0.90f, 0.82f),
        };

        /// <summary>风格档案没有某个材质槽时的占位颜色。</summary>
        public Color MissingSlotColor = new Color(0.85f, 0.20f, 0.75f);
    }
}
