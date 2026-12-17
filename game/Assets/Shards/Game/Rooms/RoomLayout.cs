using System;
using System.Collections.Generic;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间模板的功能类型。精英与高难房间使用战斗模板,所以模板只分这四种
    /// (room-system 规格"房间功能类型"的第一阶段范围)。
    /// </summary>
    public enum RoomFunction
    {
        Start = 0,
        Combat = 1,
        Rest = 2,
        Boss = 3,
        Shop = 4,
        Event = 5,
    }

    /// <summary>门位的角色:玩家进来的入口,或通往下一个房间的出口。</summary>
    public enum RoomDoorRole
    {
        Entry = 0,
        Exit = 1,
    }

    /// <summary>敌人出现点的标签:与波次无关,只描述这个位置的性质。</summary>
    public static class RoomSpawnTags
    {
        /// <summary>在地面上。</summary>
        public const string Ground = "ground";

        /// <summary>在平台上(高于地面)。</summary>
        public const string Elevated = "elevated";

        /// <summary>Boss 的出现位置。</summary>
        public const string Boss = "boss";

        public static readonly IReadOnlyList<string> All = new[] { Ground, Elevated, Boss };
    }

    /// <summary>
    /// 一个房间模板的布局数据(design.md D12):<c>StreamingAssets/Data/rooms/&lt;id&gt;.json</c> 的内容。
    /// </summary>
    /// <remarks>
    /// 单位是米,角度是度。坐标系是房间自己的:原点在场地地面的中心,+X 向东、+Z 向北、+Y 向上,地面的上表面在 y = 0。
    /// 2D 俯视下画面上方是 +Z。朝向 <c>yaw</c> 是从上往下看顺时针的角度,0 表示朝 +Z。
    /// 写成两个数的位置是 <c>[x, z]</c>(贴在地面上的东西),写成三个数的是 <c>[x, y, z]</c>。
    /// 完整的字段说明见 <c>docs/room-layout-format.md</c>。
    /// </remarks>
    public sealed class RoomLayout
    {
        /// <summary>模板的稳定 id,也是文件名(不含扩展名)。</summary>
        public string Id;

        /// <summary>给开发者看的一句话说明(可选);不会显示给玩家。</summary>
        public string Description;

        /// <summary>所属碎片世界的 id(例如 <c>world.pastoral</c>)。</summary>
        public string World;

        /// <summary>这个模板为哪个视角档位设计。</summary>
        public ViewModeId ViewMode;

        public RoomFunction Function;

        public RoomArena Arena = new RoomArena();

        /// <summary>场地内部的墙:挡路、挡视线,顶面不可站立。四周的围墙由场地尺寸自动生成,不写在这里。</summary>
        public List<RoomBox> Walls = new List<RoomBox>();

        /// <summary>掩体:挡路、挡子弹,顶面不可站立。</summary>
        public List<RoomBox> Cover = new List<RoomBox>();

        /// <summary>
        /// 由 <see cref="RoomLayoutScale"/> 按场地面积生成的中场布景 / 掩体簇中心（房间局部坐标 x, z）。
        /// 核心层已在这些位置周围生成掩体；各世界布景可复用这批点摆放本世界的装饰簇，避免放大后只有贴墙才有东西。
        /// </summary>
        public List<Vector2> MidfieldClusters = new List<Vector2>();

        /// <summary>
        /// 世界专属的关键点位（如彩色玻璃的窗与棱镜）；读入时为未放大坐标，由 <see cref="RoomLayoutScale"/> 一起缩放，
        /// 按面积补掩体与中场落点簇时避开这些点。
        /// </summary>
        public List<Vector2> ProtectedPoints = new List<Vector2>();

        /// <summary>平台:顶面可以站立,形成高低差。</summary>
        public List<RoomBox> Platforms = new List<RoomBox>();

        /// <summary>坡道:把地面与平台(或两层平台)连起来的斜面。</summary>
        public List<RoomRamp> Ramps = new List<RoomRamp>();

        public RoomPlayerSpawn PlayerSpawn = new RoomPlayerSpawn();

        public List<RoomEnemySpawn> EnemySpawns = new List<RoomEnemySpawn>();

        /// <summary>门位:一个入口,一到三个出口,都在场地的边界上。</summary>
        public List<RoomDoor> Doors = new List<RoomDoor>();

        public RoomProps Props = new RoomProps();

        /// <summary>
        /// 奖励点:战斗与 Boss 房间清房后奖励出现的位置;休整房间里是恢复点的位置;起始房间里留给开局要放的东西。
        /// </summary>
        public Vector3 RewardSpot;

        /// <summary>读入后由 <see cref="RoomLayoutScale"/> 写入的长宽比例；未放大的模板为 1。</summary>
        public float ScaleFactor = 1f;

        /// <summary>数据文件的位置描述(报错用)。</summary>
        public string SourceName => RoomLayoutFiles.FileOf(Id);
    }

    /// <summary>场地:一块以原点为中心的矩形地面,四周是围墙。</summary>
    public sealed class RoomArena
    {
        /// <summary>围墙内侧围出的范围,<c>[x 方向的长度, z 方向的长度]</c>。</summary>
        public Vector2 Size;

        /// <summary>围墙的高度;同时是可活动范围的高度。</summary>
        public float WallHeight;
    }

    /// <summary>一个盒体:底面中心在 <c>(center.x, base, center.y)</c>,绕竖直轴转 <c>yaw</c>。</summary>
    public sealed class RoomBox
    {
        /// <summary>底面中心,<c>[x, z]</c>。</summary>
        public Vector2 Center;

        /// <summary>底面尺寸,<c>[x 方向, z 方向]</c>(转动之前)。</summary>
        public Vector2 Size;

        /// <summary>底面离地面的高度;缺省是 0。</summary>
        public float Base;

        public float Height;

        public float Yaw;

        public float Top => Base + Height;
    }

    /// <summary>
    /// 一条坡道:楔形体,低端在 <c>base</c>,沿 <c>yaw</c> 的方向升高 <c>rise</c>。
    /// <c>size</c> 是 <c>[宽度, 水平长度]</c>;<c>yaw</c> 为 0 时坡道朝 +Z 升高。
    /// </summary>
    public sealed class RoomRamp
    {
        public Vector2 Center;

        public Vector2 Size;

        public float Base;

        public float Rise;

        public float Yaw;

        public float Top => Base + Rise;

        /// <summary>坡面的倾角(度)。</summary>
        public float SlopeDegrees => Mathf.Atan2(Rise, Size.y) * Mathf.Rad2Deg;
    }

    public sealed class RoomPlayerSpawn
    {
        public Vector3 Position;

        /// <summary>出生时面朝的方向。</summary>
        public float Yaw;
    }

    public sealed class RoomEnemySpawn
    {
        public Vector3 Position;

        /// <summary>见 <see cref="RoomSpawnTags"/>。</summary>
        public List<string> Tags = new List<string>();
    }

    public sealed class RoomDoor
    {
        public RoomDoorRole Role;

        /// <summary>门位在边界上的位置,<c>[x, z]</c>。</summary>
        public Vector2 Position;
    }

    /// <summary>世界规则要用的道具位置(田园的风场:旗帜与草丛)。道具本身由世界规则摆放。</summary>
    public sealed class RoomProps
    {
        public List<Vector3> WindFlags = new List<Vector3>();

        public List<RoomGrassPatch> GrassPatches = new List<RoomGrassPatch>();
    }

    public sealed class RoomGrassPatch
    {
        public Vector3 Position;

        public float Radius;
    }

    /// <summary>房间模板数据文件的位置约定。</summary>
    public static class RoomLayoutFiles
    {
        /// <summary>模板目录,相对数据根目录(<c>StreamingAssets/Data</c>)。</summary>
        public const string Folder = "rooms";

        /// <summary>模板清单:全部模板 id 只写在这一个文件里。</summary>
        public const string IndexFile = Folder + "/index.json";

        public static string FileOf(string templateId) => Folder + "/" + templateId + ".json";
    }

    /// <summary>房间布局里用到的平面几何:点与(可以转动的)盒体底面之间的关系。</summary>
    public static class RoomGeometry
    {
        /// <summary>把世界(房间)坐标里的点换到盒体自己的坐标里(原点在底面中心,不转动)。</summary>
        public static Vector2 ToLocal(Vector2 center, float yawDegrees, Vector2 point)
        {
            var offset = point - center;
            var radians = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);

            // yaw 是从上往下看顺时针:本地 +Z 在世界里指向 (sin, cos),本地 +X 指向 (cos, -sin)。
            return new Vector2(offset.x * cos - offset.y * sin, offset.x * sin + offset.y * cos);
        }

        /// <summary>点到盒体底面的水平距离;点在底面内时为 0。</summary>
        public static float DistanceToFootprint(Vector2 center, Vector2 size, float yawDegrees, Vector2 point)
        {
            var local = ToLocal(center, yawDegrees, point);
            var dx = Mathf.Max(Mathf.Abs(local.x) - size.x * 0.5f, 0f);
            var dz = Mathf.Max(Mathf.Abs(local.y) - size.y * 0.5f, 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static bool FootprintContains(Vector2 center, Vector2 size, float yawDegrees, Vector2 point, float tolerance = 0f)
        {
            var local = ToLocal(center, yawDegrees, point);
            return Mathf.Abs(local.x) <= size.x * 0.5f + tolerance && Mathf.Abs(local.y) <= size.y * 0.5f + tolerance;
        }

        /// <summary>坡面在某个水平位置上的高度;位置不在坡道底面内时返回假。</summary>
        public static bool TryRampHeight(RoomRamp ramp, Vector2 point, float tolerance, out float height)
        {
            var local = ToLocal(ramp.Center, ramp.Yaw, point);
            if (Mathf.Abs(local.x) > ramp.Size.x * 0.5f + tolerance || Mathf.Abs(local.y) > ramp.Size.y * 0.5f + tolerance)
            {
                height = 0f;
                return false;
            }

            var along = Mathf.Clamp01(local.y / ramp.Size.y + 0.5f);
            height = ramp.Base + ramp.Rise * along;
            return true;
        }

        /// <summary>
        /// 某个水平位置上能站立的最高表面:地面(0)、盖住这个位置的平台顶面、坡面。
        /// </summary>
        public static float SupportHeight(RoomLayout layout, Vector2 point, float tolerance)
        {
            var best = 0f;
            foreach (var platform in layout.Platforms)
            {
                if (FootprintContains(platform.Center, platform.Size, platform.Yaw, point, tolerance))
                {
                    best = Math.Max(best, platform.Top);
                }
            }

            foreach (var ramp in layout.Ramps)
            {
                if (TryRampHeight(ramp, point, tolerance, out var height))
                {
                    best = Math.Max(best, height);
                }
            }

            return best;
        }
    }
}
