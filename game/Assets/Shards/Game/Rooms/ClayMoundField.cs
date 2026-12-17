using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 泥团场第一段:RoomBuilder 搭完几何体、烘焙导航网格之前,在场地里确定性长出泥团
    /// (带 MeshCollider,作为障碍进导航网格)。位置避开入口、出口、出生点、奖励点与既有几何体;
    /// 同一个模板 id 永远长出同一片泥团场。网格与Collider同物体,第二段只缩放 Transform。
    /// </summary>
    public static class ClayMoundField
    {
        /// <summary>泥团场节点名;第二段按这个名字找回泥团。</summary>
        public const string FieldName = "Clay Mound Field";

        private const float WallMargin = 3.0f;
        private const int MaxAttempts = 600;

        /// <summary>长出全部泥团,返回实际数量。owned 收集网格资产,随房间销毁;doors 与 origin 用来把门前站立点也划进禁入圈。</summary>
        public static int Build(RoomLayout layout, Transform parent, List<UnityEngine.Object> owned,
            System.Collections.Generic.IReadOnlyList<RoomDoorSocket> doors = null, Vector3 origin = default)
        {
            if (layout == null || parent == null)
            {
                return 0;
            }

            var rng = new Rng(StableSeed(layout.Id));
            // 泥团既是布景也是掩体：数量按场地面积放大，放大后单位面积上的泥团密度不下降。
            var baseWanted = layout.Function == RoomFunction.Combat || layout.Function == RoomFunction.Boss ? 7 : 4;
            var wanted = Mathf.Max(baseWanted, RoomScaleDensity.AreaCount(baseWanted, layout.ScaleFactor));
            var maxAttempts = Mathf.Max(MaxAttempts, Mathf.CeilToInt(MaxAttempts * Mathf.Max(1f, layout.ScaleFactor * layout.ScaleFactor)));
            var half = layout.Arena.Size * 0.5f;
            var obstacles = new List<RoomBox>(layout.Walls.Count + layout.Cover.Count + layout.Platforms.Count);
            obstacles.AddRange(layout.Walls);
            obstacles.AddRange(layout.Cover);
            obstacles.AddRange(layout.Platforms);
            var ramps = new List<RoomRamp>(layout.Ramps);

            // 关键点的禁入圈:出生、刷怪、门位与门前站立点、奖励点。
            var keepOut = new List<Vector2>();
            var keepOutRadius = new List<float>();
            void Reserve(Vector2 point, float radius)
            {
                keepOut.Add(point);
                keepOutRadius.Add(radius);
            }
            Reserve(new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z), 2.2f);
            foreach (var spawn in layout.EnemySpawns)
            {
                Reserve(new Vector2(spawn.Position.x, spawn.Position.z), 1.8f);
            }
            foreach (var door in layout.Doors)
            {
                Reserve(door.Position, 2.4f);
            }
            if (doors != null)
            {
                foreach (var socket in doors)
                {
                    // 站立点是进房后脚落的地方,泥团不能压在上面。
                    Reserve(new Vector2(socket.StandPosition.x - origin.x, socket.StandPosition.z - origin.z), 2.0f);
                }
            }
            Reserve(new Vector2(layout.RewardSpot.x, layout.RewardSpot.z), 1.8f);

            var placed = new List<Vector2>();
            var placedRadius = new List<float>();
            var built = 0;
            var attempts = 0;
            while (built < wanted && attempts < maxAttempts)
            {
                attempts++;
                var radius = rng.NextFloat(0.9f, 1.35f);
                var limitX = half.x - WallMargin - radius;
                var limitZ = half.y - WallMargin - radius;
                if (limitX <= 0f || limitZ <= 0f)
                {
                    break;
                }
                var x = rng.NextFloat(-limitX, limitX);
                var z = rng.NextFloat(-limitZ, limitZ);
                var point = new Vector2(x, z);
                if (!Clear(keepOut, keepOutRadius, placed, placedRadius, radius, point, obstacles, ramps))
                {
                    continue;
                }
                Place(layout, parent, owned, rng, built, radius, x, z);
                placed.Add(point);
                placedRadius.Add(radius);
                built++;
            }
            return built;
        }

        private static bool Clear(List<Vector2> keepOut, List<float> keepOutRadius, List<Vector2> placed,
            List<float> placedRadius, float radius, Vector2 point, List<RoomBox> obstacles, List<RoomRamp> ramps)
        {
            for (var i = 0; i < keepOut.Count; i++)
            {
                if ((point - keepOut[i]).sqrMagnitude < (radius + keepOutRadius[i]) * (radius + keepOutRadius[i]))
                {
                    return false;
                }
            }
            for (var i = 0; i < placed.Count; i++)
            {
                var minimum = radius + placedRadius[i] + 1.1f;
                if ((point - placed[i]).sqrMagnitude < minimum * minimum)
                {
                    return false;
                }
            }
            for (var i = 0; i < obstacles.Count; i++)
            {
                if (InsideBox(point, obstacles[i], radius + 0.6f))
                {
                    return false;
                }
            }
            foreach (var ramp in ramps)
            {
                if (InsideBox(point, ramp.Center, ramp.Size, ramp.Yaw, radius + 0.6f))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>点是否落在(按 yaw 转动并外扩 margin 的)盒体足迹内。</summary>
        private static bool InsideBox(Vector2 point, RoomBox box, float margin) =>
            InsideBox(point, box.Center, box.Size, box.Yaw, margin);

        private static bool InsideBox(Vector2 point, Vector2 center, Vector2 size, float yaw, float margin)
        {
            var dx = point.x - center.x;
            var dz = point.y - center.y;
            var cos = Mathf.Cos(yaw * Mathf.Deg2Rad);
            var sin = Mathf.Sin(yaw * Mathf.Deg2Rad);
            // 世界差值转回盒体本地坐标(yaw 的逆旋转)。
            var lx = dx * cos - dz * sin;
            var lz = dx * sin + dz * cos;
            return Mathf.Abs(lx) <= size.x * 0.5f + margin && Mathf.Abs(lz) <= size.y * 0.5f + margin;
        }

        private static void Place(RoomLayout layout, Transform parent, List<UnityEngine.Object> owned,
            Rng rng, int index, float radius, float x, float z)
        {
            var height = rng.NextFloat(1.7f, 2.7f);
            var mesh = BuildMesh(radius, height, rng);
            owned.Add(mesh);
            var go = new GameObject($"Clay Mound {index + 1}");
            go.transform.SetParent(parent, false);
            // 抬高一点点,底面不与地面顶面共面闪面;侧面照常埋进地里一厘米,看起来是"长"出来的。
            go.transform.localPosition = new Vector3(x, 0.015f, z);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            var mound = go.AddComponent<ClayMound>();
            mound.Radius = radius;
            mound.Height = height;
            mound.ApplyTransform();
        }

        /// <summary>手捏穹顶:底宽顶窄的旋成体,叠加正弦起伏当指纹与抹痕;三角形绕序自检后翻正。</summary>
        private static Mesh BuildMesh(float radius, float height, Rng rng)
        {
            const int rings = 9;
            const int segments = 20;
            var phaseA = rng.NextFloat(0f, Mathf.PI * 2f);
            var phaseB = rng.NextFloat(0f, Mathf.PI * 2f);
            var wobbleA = rng.NextInt(3, 6);
            var wobbleB = rng.NextInt(2, 4);

            var vertices = new List<Vector3> { Vector3.zero }; // 0:底面中心
            for (var r = 0; r <= rings; r++)
            {
                var t = r / (float)rings;
                var y = height * t;
                // cos(π/2) 在浮点下可能是极小负数,Pow 负数的分数次幂会出 NaN,钳到 0。
                var profile = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(t * Mathf.PI * 0.5f)), 0.75f);
                for (var s = 0; s < segments; s++)
                {
                    var a = s / (float)segments * Mathf.PI * 2f;
                    // 手捏肌理:两组正弦叠加,顶部收拢处仍留一点不均匀。
                    var hand = 1f
                        + 0.085f * Mathf.Sin(wobbleA * a + phaseA + t * 2.1f) * Mathf.Sin(wobbleB * a * 0.5f + phaseB)
                        + 0.05f * Mathf.Sin(t * 9f + phaseA) * (1f - t);
                    var radial = radius * (0.16f + 0.84f * profile) * hand;
                    vertices.Add(new Vector3(Mathf.Cos(a) * radial, y + 0.05f * Mathf.Sin(3f * a + phaseB) * (1f - t), Mathf.Sin(a) * radial));
                }
            }
            var topCenter = vertices.Count;
            vertices.Add(new Vector3(0f, height + 0.04f, 0f));

            int Ring(int r, int s) => 1 + r * segments + (s % segments);
            var triangles = new List<int>();
            // 底面扇形(朝下)。
            for (var s = 0; s < segments; s++)
            {
                triangles.Add(0);
                triangles.Add(Ring(0, s));
                triangles.Add(Ring(0, s + 1));
            }
            // 侧面四边形。
            for (var r = 0; r < rings; r++)
            {
                for (var s = 0; s < segments; s++)
                {
                    var a = Ring(r, s);
                    var b = Ring(r + 1, s);
                    var c = Ring(r + 1, s + 1);
                    var d = Ring(r, s + 1);
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(a); triangles.Add(c); triangles.Add(d);
                }
            }
            // 顶面扇形(朝上)。
            for (var s = 0; s < segments; s++)
            {
                triangles.Add(topCenter);
                triangles.Add(Ring(rings, s + 1));
                triangles.Add(Ring(rings, s));
            }

            var mesh = new Mesh { name = "Clay Mound", vertices = vertices.ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // 绕序自检:取侧面中部的 +X 侧顶点,法线必须朝外(+X);朝内就整体翻面。
            var probe = Ring(rings >> 1, 0);
            if (mesh.normals[probe].x < 0f)
            {
                for (var i = 0; i < triangles.Count; i += 3)
                {
                    var swap = triangles[i + 1];
                    triangles[i + 1] = triangles[i + 2];
                    triangles[i + 2] = swap;
                }
                mesh.triangles = triangles.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            return mesh;
        }

        /// <summary>模板 id 的 FNV-1a 哈希:同一模板永远长出同一片泥团场,不消费门、奖励或战斗的随机数。</summary>
        private static ulong StableSeed(string id)
        {
            unchecked
            {
                var hash = 1469598103934665603UL;
                foreach (var c in id ?? string.Empty)
                {
                    hash ^= c;
                    hash *= 1099511628211UL;
                }
                return hash;
            }
        }
    }
}
