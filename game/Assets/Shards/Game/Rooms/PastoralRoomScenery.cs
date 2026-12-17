using System.Collections.Generic;
using UnityEngine;
using static Shards.Game.Rooms.SceneryMesh.Paint;
using Paint = Shards.Game.Rooms.SceneryMesh.Paint;

namespace Shards.Game.Rooms
{
    /// <summary>只读模板几何。围墙内侧和门位的局部 +Z 都指向室内,从而四面共用一套构件。</summary>
    internal sealed class PastoralRoomScenery
    {
        private readonly RoomLayout _room;
        private readonly SceneryMesh _mesh;
        private readonly System.Random _random = new System.Random(7831);
        private readonly bool _plan;
        private readonly List<Object> _owned;
        private RoomKit _kit;
        private float Height => _room.Arena.WallHeight;
        private float HalfX => _room.Arena.Size.x * 0.5f;
        private float HalfZ => _room.Arena.Size.y * 0.5f;
        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)_random.NextDouble());
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        public PastoralRoomScenery(RoomLayout layout, Material source, List<Object> owned)
        {
            _room = layout;
            _owned = owned;
            _mesh = new SceneryMesh(source, owned);
            _plan = layout.ViewMode == Views.ViewModeId.TopDown2D;
        }

        public void Build(Transform layer, List<RoomDoorSocket> doors, Vector3 origin)
        {
            Border(V(0, 0, HalfZ), 180, HalfX);
            Border(V(0, 0, -HalfZ), 0, HalfX);
            Border(V(HalfX, 0, 0), -90, HalfZ);
            Border(V(-HalfX, 0, 0), 90, HalfZ);
            foreach (var door in doors)
            {
                _mesh.Frame(door.Position - origin, Vector3.SignedAngle(Vector3.forward, door.Inward, Vector3.up));
                Threshold(door.Role == RoomDoorRole.Exit);
            }
            foreach (var wall in _room.Walls) Trim(wall, true);
            foreach (var cover in _room.Cover) Trim(cover, false);
            foreach (var platform in _room.Platforms) Deck(platform);
            foreach (var ramp in _room.Ramps) Ramp(ramp);
            _mesh.Frame(Vector3.zero);
            Paths();
            MeadowDetails();
            _mesh.Flush(layer);
            _kit = RoomKit.Harvest(layer, _owned);
            HarvestBeds();
            MidfieldDressing();
        }

        // 复用核心层按面积生成的中场簇中心：在簇旁空地上补矮草与花点，放大后中场不再只有空地面。
        private void MidfieldDressing()
        {
            int index = 0;
            var offsets = new[]
            {
                new Vector2(2.9f, 0f), new Vector2(-2.9f, 0f),
                new Vector2(0f, 2.9f), new Vector2(0f, -2.9f),
                new Vector2(4.6f, 4.6f), new Vector2(-4.6f, 4.6f),
                new Vector2(4.6f, -4.6f), new Vector2(-4.6f, -4.6f),
            };
            foreach (var cluster in _room.MidfieldClusters)
            {
                foreach (var offset in offsets)
                {
                    var point = cluster + offset;
                    if (Mathf.Abs(point.x) > HalfX - 1f || Mathf.Abs(point.y) > HalfZ - 1f) continue;
                    if (RoomGeometry.SupportHeight(_room, point, 0f) > 0.02f) continue;
                    var blocked = false;
                    foreach (var box in _room.Cover)
                        if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < 1.2f) { blocked = true; break; }
                    if (blocked) continue;
                    foreach (var box in _room.Walls)
                        if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < 1.2f) { blocked = true; break; }
                    if (blocked) continue;
                    var at = V(point.x, 0.02f, point.y);
                    _kit.Place(_plan ? "Sheaf" : "Sward" + (1 + index % 3), at, 25f * (index % 4), _plan ? 0.8f : 0.82f);
                    _kit.Place("Daisies", at + V(0.45f, 0f, 0.25f), 30f, 0.72f);
                    index++;
                }
            }
        }

        // 放大后的场地按面积铺草地色块与野花：全部贴地（<3 cm 预警层）、无碰撞；数量走 RoomScaleDensity.FromArea，不设上限。
        private void MeadowDetails()
        {
            var scale = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
            if (scale <= 1.01f) return;
            var seed = 268582165;
            foreach (var c in _room.Id ?? string.Empty) seed = unchecked((seed ^ c) * 16777619);
            var random = new System.Random(unchecked((int)seed));
            float Pick(float a, float b) => a + (b - a) * (float)random.NextDouble();

            // 1) 按面积铺草地色块（每约 170 m² 一块），让 ×5 的大场地从总览与近景都读得出草甸层次。
            var patches = RoomScaleDensity.FromArea(1f / 170f, _room.Arena.Size);
            var laid = 0;
            for (int attempt = 0; attempt < patches * 14 && laid < patches; attempt++)
            {
                if (!OpenGroundPoint(random, 0.75f, out var point)) continue;
                var paint = (laid % 5) switch { 0 => Leaf, 1 => Sage, 2 => Bud, 3 => Leaf, _ => Sage };
                _mesh.Paving(paint, V(point.x, 0.011f, point.y), Pick(0.9f, 2.2f), Pick(0.7f, 1.8f), Pick(0f, 180f));
                if (laid % 2 == 0)
                    _mesh.Paving(Leaf, V(point.x + Pick(-0.9f, 0.9f), 0.012f, point.y + Pick(-0.7f, 0.7f)),
                        Pick(0.5f, 1.3f), Pick(0.4f, 1.1f), Pick(0f, 180f));
                laid++;
            }

            // 2) 按面积撒野花与碎草（每约 110 m² 一处）；高度低于贴地预警。
            var target = RoomScaleDensity.FromArea(1f / 110f, _room.Arena.Size);
            var placed = 0;
            for (int attempt = 0; attempt < target * 14 && placed < target; attempt++)
            {
                if (!OpenGroundPoint(random, 0.45f, out var point)) continue;
                var at = V(point.x, 0.016f, point.y);
                var paint = (placed % 4) switch { 0 => Cream, 1 => Straw, 2 => Bud, _ => Leaf };
                _mesh.Paving(paint, at, Pick(0.16f, 0.32f), Pick(0.20f, 0.38f), Pick(0f, 180f));
                if (placed % 3 == 0)
                    _mesh.Paving(Earth, at + V(0.22f, 0f, 0.16f), Pick(0.20f, 0.30f), Pick(0.26f, 0.38f), Pick(0f, 180f));
                placed++;
            }
        }

        // 在场地内找一个避开门、出生/出现点、奖励点、平台坡道与既有墙/掩体的地面点（含确定性随机采样）。
        private bool OpenGroundPoint(System.Random random, float clearance, out Vector2 point)
        {
            var halfX = _room.Arena.Size.x * 0.5f;
            var halfZ = _room.Arena.Size.y * 0.5f;
            point = new Vector2(
                ((float)random.NextDouble() * 2f - 1f) * Mathf.Max(0f, halfX - 1.5f),
                ((float)random.NextDouble() * 2f - 1f) * Mathf.Max(0f, halfZ - 1.5f));
            if (RoomGeometry.SupportHeight(_room, point, 0f) > 0.02f) return false;
            if (SolidClearance(point, clearance)) return false;
            var player = new Vector2(_room.PlayerSpawn.Position.x, _room.PlayerSpawn.Position.z);
            if (Vector2.Distance(point, player) < 2.5f) return false;
            if (Vector2.Distance(point, new Vector2(_room.RewardSpot.x, _room.RewardSpot.z)) < 1.5f) return false;
            foreach (var protectedPoint in _room.ProtectedPoints)
                if (Vector2.Distance(point, protectedPoint) < 1.5f) return false;
            foreach (var door in _room.Doors)
                if (Vector2.Distance(point, door.Position) < 2.2f) return false;
            foreach (var spawn in _room.EnemySpawns)
                if (Vector2.Distance(point, new Vector2(spawn.Position.x, spawn.Position.z)) < 1f) return false;
            return true;
        }

        private bool SolidClearance(Vector2 point, float clearance)
        {
            foreach (var box in _room.Cover)
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            foreach (var box in _room.Walls)
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            return false;
        }

        private void Box(Paint color, float x, float y, float z, float w, float h, float d, float roll = 0f) =>
            _mesh.Box(color, V(x, y, z), V(w, h, d), Quaternion.Euler(0, 0, roll));

        private void Border(Vector3 center, float yaw, float half)
        {
            _mesh.Frame(center, yaw);
            var rotation = Quaternion.Euler(0, yaw, 0);
            // 整段空出裂隙槽和两侧标柱。贴墙构件不伸入越肩镜头与角色之间。
            bool NearDoor(float x)
            {
                var p = center + rotation * V(x, 0, 0);
                foreach (var door in _room.Doors)
                    if ((new Vector2(p.x, p.z) - door.Position).sqrMagnitude < 7.3f) return true;
                return false;
            }
            Box(Slate, 0, Height + 0.04f, -0.34f, 2*half, 0.1f, 0.88f);
            Box(Bark, 0, Height - 0.28f, 0, 2*half, 0.15f, 0.16f);
            int bays = Mathf.RoundToInt(half * 0.46f);
            for (int i = 0; i <= bays; i++)
            {
                float x = Mathf.Lerp(-half, half, (float)i / bays);
                if (NearDoor(x)) continue;
                Box(Slate, x, Height/2, 0, 0.42f, Height, 0.18f);
                Box(Cream, x, Height, -0.27f, 0.68f, 0.36f, 0.92f);
                Box(Slate, x, 0.36f, 0, 0.69f, 0.72f, 0.32f);
                if (!_plan)
                {
                    // 墙顶垂下不同长度的藤蔓,避免墙面形成一条齐平的直线。
                    for (int j = -2; j <= 2; j++)
                    {
                        float length = Range(0.45f, 1.9f);
                        _mesh.Crown(j % 2 == 0 ? Fern : Leaf, V(x+j*0.37f, Height+0.28f-length/2, 0.06f),
                            V(Range(0.25f, 0.55f), length/2, 0.24f), 5);
                    }
                }
            }
            for (float x = -half+0.45f; x < half; x += Range(0.48f, 0.96f))
            {
                if (NearDoor(x)) continue;
                float h = Range(0.22f, 0.65f);
                _mesh.Crown(h > 0.47f ? Fern : Leaf, V(x, h*0.34f, 0.13f), V(0.62f, h, 0.42f), 6);
                if (_plan || h < 0.41f) Flowers(x, h*0.64f, 0.44f);
            }
        }

        private void Flowers(float x, float y, float z)
        {
            for (int i = 0; i < 4; i++)
            {
                float dx = Range(-0.26f, 0.26f);
                _mesh.Crown(i % 2 == 0 ? Bud : Leaf, V(x+dx, y, z), V(0.16f, 0.24f, 0.21f), 5);
                _mesh.Crown(i == 1 ? Straw : Cream, V(x+dx, y+Range(0.16f, 0.29f), z+0.05f), V(0.085f, 0.085f, 0.085f), 5);
            }
        }

        private void Threshold(bool exit)
        {
            // 无光效、无门扇。入口只铺短灰石,出口另加青瓦路柱和麦穗纹。
            for (int row = 0; row < (exit ? 4 : 2); row++)
            {
                for (int col = -1; col <= 1; col++)
                    _mesh.Paving(row == 0 ? Slate : Earth, V(col*0.91f, 0.012f, 0.35f+row*0.71f), 0.9f, 0.69f);
            }
            if (!exit) return;
            foreach (int sign in new[] { -1, 1 })
            {
                float x = sign*1.98f;
                float h = _plan ? Height : Height+0.52f;
                Box(Bark, x, h/2, 0, 0.6f, h, 0.53f);
                Box(Slate, x, 0.48f, 0, 0.87f, 0.96f, 0.81f);
                Box(Tile, x, h*0.57f, 0.29f, 0.56f, h*0.64f, 0.09f);
                Box(Straw, x, h-0.52f, 0, 0.74f, 0.17f, 0.78f);
                Box(Bark, x, h-0.13f, 0, 1.18f, 0.19f, 1.06f);
                Box(Tile, x, h+0.04f, 0, 1.44f, 0.18f, 1.32f);
                Box(Tile, x, h+0.24f, 0, 1.05f, 0.26f, 1.06f);
                _mesh.Crown(Straw, V(x, h+0.44f, 0), V(0.4f, 0.47f, 0.4f), 4);
                Box(Straw, x, 2.4f, 0.35f, 0.045f, 1.24f, 0.04f);
                for (int j = 0; j < 3; j++)
                    for (int s = -1; s <= 1; s += 2)
                        Box(Straw, x+s*0.1f, 2.31f+j*0.24f, 0.37f, 0.11f, 0.24f, 0.05f, -s*38f);
                for (int j = 0; j < 5; j++)
                    _mesh.Paving(j == 0 ? Straw : Tile, V(sign*1.6f, 0.016f, 0.72f+j*0.43f), 0.32f, 0.41f);
                Flowers(x, 0.19f, 0.62f);
            }
        }

        private void Trim(RoomBox b, bool wall)
        {
            _mesh.Frame(V(b.Center.x, b.Base, b.Center.y), b.Yaw);
            float w = b.Size.x, d = b.Size.y, h = b.Height;
            if (_plan && wall)
            {
                if (_room.Id == "pastoral.td2d.combat.hedges") Hedge(w, d, h);
                else Haystack(w, d, h);
                return;
            }
            if (_room.Id == "pastoral.ots.combat.orchard" && h > 2f)
            {
                OrchardTree(w, d, h);
                return;
            }
            bool timber = _room.Id == "pastoral.fp.combat.lanes";
            bool boss = _room.Function == RoomFunction.Boss;
            var cap = boss ? Clay : timber ? Cedar : Slate;
            Box(cap, 0, h-0.07f, 0, w+0.11f, 0.18f, d+0.11f);
            Box(cap, 0, 0.12f, 0, w+0.065f, 0.24f, d+0.065f);
            Box(timber ? Bark : Slate, 0, h-0.28f, 0, w+0.04f, 0.06f, d+0.04f);
            if (timber)
            {
                Box(Cedar, 0, h/2, 0, w+0.02f, h-0.1f, d+0.02f);
                for (int side = 0; side < 4; side++)
                {
                    _mesh.Frame(V(b.Center.x, b.Base, b.Center.y), b.Yaw+90*side);
                    TimberFace(side%2 == 0 ? w : d, side%2 == 0 ? d : w, h);
                }
                _mesh.Frame(V(b.Center.x, b.Base, b.Center.y), b.Yaw);
            }
            else if (h > 2f)
            {
                Box(Cream, 0, h-0.42f, 0, w+0.055f, 0.16f, d+0.055f);
                for (int side = 0; side < 4; side++)
                {
                    _mesh.Frame(V(b.Center.x, b.Base, b.Center.y), b.Yaw+90*side);
                    float front = (side%2 == 0 ? d : w)*0.5f;
                    var sideWidth = side%2 == 0 ? w : d;
                    // 放大后的巨型掩体/墙每 3.2 米重复纹样，避免只画一个居中的小图案。
                    int motifs = Mathf.Max(1, Mathf.RoundToInt(sideWidth/3.2f));
                    for (int m = 0; m < motifs; m++)
                    {
                        float x = motifs == 1 ? 0f : Mathf.Lerp(-sideWidth*0.5f+1.2f, sideWidth*0.5f-1.2f, m/(float)(motifs-1));
                        Box(boss ? Clay : Tile, x, h*0.59f, front, 0.47f, h*0.45f, 0.04f);
                        Box(Straw, x, h*0.63f, front+0.026f, 0.26f, 0.26f, 0.025f, 45f);
                    }
                }
                _mesh.Frame(V(b.Center.x, b.Base, b.Center.y), b.Yaw);
            }
            if (_plan)
            {
                Box(Cream, 0, h+0.036f, 0, w-0.22f, 0.03f, d-0.22f);
                _mesh.Paving(Slate, V(0, h+0.06f, 0), w*0.49f, d*0.45f, 12f);
                return;
            }
            if (!timber && h < 2f)
            {
                int count = Mathf.CeilToInt(Mathf.Max(w, d)/1.1f);
                for (int j = 0; j < count; j++)
                {
                    float t = (j+0.5f)/count-0.5f;
                    Box(j%3 == 1 ? Earth : Cream, w>d ? w*t : 0, h+0.031f, w>d ? 0 : d*t,
                        w>d ? w/count-0.04f : w, 0.058f, w>d ? d : d/count-0.04f);
                }
            }
            Flowers(0.28f-w/2, 0.08f, d/2+0.065f);
            if (_room.Function == RoomFunction.Rest && h > 2f) WellRoof(h);
        }

        private void OrchardTree(float w, float d, float h)
        {
            Box(Bark, 0, h/2, 0, w+0.03f, h, d+0.03f);
            // 树冠与枝叶按树干截面放大（上限 3 倍），避免 ×5 后大块树桩上只剩一圈小灌木。
            var spread = Mathf.Max(1f, Mathf.Min(3f, Mathf.Min(w, d)*0.5f));
            for (int s = -1; s <= 1; s += 2)
            {
                for (int i = -2; i <= 2; i++)
                {
                    float y = Range(0.68f, 0.95f)*h;
                    Box(Cedar, i*w/5, y/2, s*d/2, Range(0.13f, 0.25f), y, 0.1f, Range(-4, 4));
                    Box(Cedar, s*w/2, y/2, i*d/5, 0.1f, y, Range(0.12f, 0.23f));
                }
                _mesh.Crown(Fern, V(s*0.55f*spread, h, 0), V(1.1f, 0.64f, 1.14f)*spread);
                _mesh.Crown(Leaf, V(s*0.72f*spread, h+0.55f, 0), V(1.12f, 0.96f, 1.31f)*spread);
                for (int i = 0; i < 8; i++)
                    _mesh.Crown(i%3 == 0 ? Reed : Clay, V(Range(-1.34f,1.34f)*spread, h+Range(0,0.8f)*spread, s*1.15f*spread), V(0.16f,0.18f,0.16f)*spread);
            }
            _mesh.Crown(Bud, V(0, h+1.12f, 0), V(1.28f, 0.93f, 1.17f)*spread);
        }

        private void TimberFace(float w, float d, float h)
        {
            int panels = Mathf.CeilToInt(w/3.5f);
            float span = w/panels;
            for (int i = 0; i <= panels; i++)
                Box(Bark, span*i-w/2, h/2, d/2, 0.12f, h, 0.14f);
            for (int i = 0; i < panels; i++)
            {
                float x = span*(i+0.5f)-w/2;
                float rise = h-0.48f;
                if (span < 1.4f) continue;
                float angle = Mathf.Atan2(rise, span)*Mathf.Rad2Deg;
                float length = Mathf.Sqrt(rise*rise+span*span);
                Box(Bark, x, h/2, d/2+0.045f, length, 0.145f, 0.055f, angle);
                if (h > 2f) Box(Bark, x, h/2, d/2+0.05f, length, 0.145f, 0.055f, -angle);
            }
            Box(Bark, 0, h-0.24f, d/2, w, 0.15f, 0.15f);
        }

        private void Hedge(float w, float d, float h)
        {
            Box(Fern, 0, h/2, 0, w+0.02f, h+0.02f, d+0.02f);
            float length = Mathf.Max(w, d);
            for (float t = 0.33f-length/2; t < length/2; t += 0.51f)
            {
                float x = w>d ? t : 0;
                float z = w>d ? 0 : t;
                _mesh.Crown(Leaf, V(x, h, z), V(0.51f, 0.33f, 0.53f));
                _mesh.Crown(Bud, V(x+0.18f, h+0.22f, z+0.1f), V(0.25f, 0.15f, 0.24f), 5);
                if (Range(0, 1) < 0.37f) Flowers(x-0.17f, h+0.18f, z-0.1f);
            }
        }

        private void Haystack(float w, float d, float h)
        {
            Box(Reed, 0, h/2, 0, w+0.05f, h+0.02f, d+0.05f);
            for (int i = 0; i < 4; i++)
            {
                float x = w*((i+0.5f)/4-0.5f);
                for (int j = -1; j <= 1; j++)
                {
                    float z = j*d/3;
                    Box(Straw, x, h, z, w/4-0.09f, 0.21f, d/3-0.08f);
                    for (int k = -1; k <= 1; k += 2)
                        Box(Cedar, x+k*w/16, h+0.11f, z, 0.09f, 0.05f, d/3-0.05f);
                    for (int k = 0; k < 9; k++)
                        _mesh.Paving(Reed, V(x+Range(-0.4f, 0.4f), h+0.12f, z+Range(-0.68f, 0.68f)), 0.43f, 0.04f, Range(-16, 16));
                }
            }
        }

        private void WellRoof(float h)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Box(Bark, s*0.83f, h/2, -1.02f, 0.16f, h+0.4f, 0.16f);
                Box(Tile, s*0.58f, h+0.44f, 0, 1.44f, 0.17f, 2.42f, -s*30f);
            }
            Box(Cedar, 0, h+0.12f, -1.04f, 2.4f, 0.16f, 0.14f);
            Box(Bark, 0, h+0.13f, -1.13f, 0.07f, 0.96f, 0.07f);
            _mesh.Crown(Reed, V(0, h-0.48f, -1.15f), V(0.25f, 0.3f, 0.2f));
        }

        private void Deck(RoomBox b)
        {
            _mesh.Frame(V(b.Center.x, b.Top, b.Center.y), b.Yaw);
            float w = b.Size.x, d = b.Size.y;
            Box(Cedar, 0, -0.14f, 0, w+0.04f, 0.18f, d+0.04f);
            Box(Bark, 0, -0.255f, 0, w+0.045f, 0.05f, d+0.045f);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(Cream, 0, 0, s*(d/2-0.09f), w, 0.021f, 0.18f);
                Box(Cream, s*(w/2-0.09f), 0, 0, 0.18f, 0.021f, d-0.36f);
            }
            if (_room.Function != RoomFunction.Rest) return;
            int count = Mathf.CeilToInt(d/0.45f);
            for (int i = 0; i < count; i++)
                Box(i%4 == 0 ? Cedar : Earth, 0, 0, (d-0.4f)*((i+0.5f)/count-0.5f), w-0.4f, 0.022f, (d-0.4f)/count-0.025f);
        }

        private void Ramp(RoomRamp ramp)
        {
            _mesh.Frame(V(ramp.Center.x, ramp.Base, ramp.Center.y), ramp.Yaw);
            float w = ramp.Size.x, d = ramp.Size.y;
            float length = Mathf.Sqrt(d*d+ramp.Rise*ramp.Rise);
            var slope = Quaternion.Euler(-ramp.SlopeDegrees, 0, 0);
            int count = Mathf.CeilToInt(length/0.44f);
            for (int i = 0; i < count; i++)
            {
                float t = (i+0.5f)/count;
                _mesh.Box(i%3 == 1 ? Earth : Cream, V(0, t*ramp.Rise, (t-0.5f)*d),
                    V(w-0.32f, 0.022f, length/count-0.034f), slope);
            }
            for (int s = -1; s <= 1; s += 2)
                _mesh.Box(Cedar, V(s*(w/2-0.08f), ramp.Rise/2, 0), V(0.15f, 0.024f, length), slope);
        }

        // 路石分段绕过固定掩体,最后几米与门槛衔接。高度低于贴地预警的 3 cm。
        private void Trail(float x, float z, float endX, float endZ)
        {
            // 模板里的路石坐标按未放大的场地书写；房间水平放大后跟着同一比例走，路才不会缩在原点附近。
            var factor = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
            x *= factor;
            z *= factor;
            endX *= factor;
            endZ *= factor;
            var a = V(x, 0, z);
            var delta = V(endX, 0, endZ)-a;
            float yaw = Mathf.Atan2(delta.x, delta.z)*Mathf.Rad2Deg;
            var side = Vector3.Cross(Vector3.up, delta.normalized);
            int n = Mathf.RoundToInt(delta.magnitude/0.86f);
            for (int i = 0; i < n; i++)
            {
                var p = a + delta*((i+0.5f)/n) + side*Range(-0.14f, 0.14f);
                var point = new Vector2(p.x, p.z);
                if (_room.Cover.Exists(b => RoomGeometry.DistanceToFootprint(b.Center, b.Size, b.Yaw, point) < 0.6f) ||
                    _room.Walls.Exists(b => RoomGeometry.DistanceToFootprint(b.Center, b.Size, b.Yaw, point) < 0.6f) ||
                    RoomGeometry.SupportHeight(_room, point, 0) > 0) continue;
                _mesh.Paving(i%4 == 1 ? Cream : Earth, p+Vector3.up*0.007f, Range(0.86f, 1.38f), Range(0.53f, 0.78f), yaw+Range(-9, 9));
                int s = i%2 == 0 ? 1 : -1;
                _mesh.Paving(Earth, p+side*(s*0.88f)+Vector3.up*0.008f, Range(0.21f, 0.38f), 0.39f, yaw+Range(-24, 24));
            }
        }

        private void Paths()
        {
            switch (_room.Id)
            {
                case "pastoral.ots.start.meadow":
                    Trail(0,-8,0.9f,-1);
                    Trail(0.9f,-1,0,7);
                    break;
                case "pastoral.ots.rest.well":
                    Trail(0,-8,0,-2);
                    Trail(-1,1,-4,7);
                    // 井边石圈按房间比例放大半径，圈数走 RoomScaleDensity.PerimeterCount（×1 时仍是 24 块、半径 2.1/1.5 米）。
                    var restFactor = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
                    var restCount = Mathf.Max(24, RoomScaleDensity.PerimeterCount(24, restFactor));
                    var restStep = 360f/restCount;
                    for (int i = 0; i < restCount; i++)
                    {
                        var angle = Quaternion.Euler(0, restStep*i, 0);
                        _mesh.Paving(i%3 == 0 ? Tile : Cream, _room.RewardSpot+angle*V(0,0.012f,2.1f*restFactor), 0.53f, 0.74f, restStep*i);
                        _mesh.Paving(Sage, _room.RewardSpot+angle*V(0,0.014f,1.5f*restFactor), 0.37f, 0.47f, restStep*i);
                    }
                    break;
                case "pastoral.ots.boss.threshing-floor":
                    Trail(0,-19,0,-11);
                    Trail(0,12,0,19);
                    var ring = 10f * (_room.ScaleFactor > 0f ? _room.ScaleFactor : 1f);
                    var segments = Mathf.Max(64, Mathf.RoundToInt(64 * (_room.ScaleFactor > 0f ? _room.ScaleFactor : 1f)));
                    for (int i = 0; i < segments; i++)
                    {
                        var angle = Quaternion.Euler(0, 360f*i/segments, 0);
                        _mesh.Paving(i%4 == 0 ? Reed : Earth, angle*V(0,0.01f,ring), 0.87f, 1.38f, 360f*i/segments);
                    }
                    break;
                case "pastoral.fp.combat.courtyard":
                    Trail(0,-14,0,-8);
                    Trail(0,8,0,13);
                    Trail(-13,5,-5,5);
                    Trail(13,-5,5,-5);
                    break;
                case "pastoral.fp.combat.lanes":
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Trail(0,-15,3*s,-11);
                        Trail(3*s,-11,3*s,13);
                        Trail(3*s,13,0,15);
                    }
                    break;
                case "pastoral.ots.combat.orchard":
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Trail(0,-11,4.6f*s,-6);
                        Trail(4.6f*s,-6,10*s,3);
                        Trail(10*s,3,15*s,4);
                    }
                    Trail(0,6,0,11);
                    break;
                case "pastoral.ots.combat.terrace":
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Trail(0,-10,4*s,-5);
                        Trail(4*s,-5,9*s,2);
                        Trail(4*s,-6,12*s,-8);
                        Trail(12*s,-8,17*s,-6);
                    }
                    Trail(-14,2,-17,10);
                    break;
                case "pastoral.td2d.combat.hedges":
                    Trail(-13,0,-2,0);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Trail(-2,0,1,4.3f*s);
                        Trail(1,4.3f*s,3,6.2f*s);
                        Trail(1,4.3f*s,8,2*s);
                        Trail(8,2*s,12.4f,1.7f*s);
                    }
                    break;
                case "pastoral.td2d.combat.pillars":
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Trail(0,-10,6.5f*s,-3);
                        Trail(6.5f*s,-3,6.5f*s,6);
                        Trail(6.5f*s,6,1.5f*s,10.5f);
                        Trail(6.5f*s,3,17*s,4);
                    }
                    break;
            }
        }

        // 新物件只占既有实心掩体的顶面。俯视可用整片种植床，低掩体只铺矮草。
        private void HarvestBeds()
        {
            int index = 0;
            foreach (var box in _room.Cover)
            {
                var top = V(box.Center.x, box.Base + box.Height + 0.055f, box.Center.y);
                float yaw = box.Yaw + (box.Size.y > box.Size.x ? 90 : 0);
                Vector3 Offset(float x) => top + Quaternion.Euler(0, yaw, 0) * V(x, 0, 0);
                if (_plan)
                {
                    if (_room.Id == "pastoral.td2d.shop.market")
                    {
                        _kit.Place("Cart", top, yaw + 90, 0.95f);
                        _kit.Place("Basket", top + V(0.35f, 0.65f, 0), yaw, 0.85f);
                    }
                    else if (Mathf.Min(box.Size.x, box.Size.y) >= 1.5f)
                    {
                        float scale = Mathf.Min(box.Size.x, box.Size.y) * 0.4f;
                        _kit.Place("Tilled_2x2", top, yaw, scale);
                        _kit.Place("Barley_2x2", top + Vector3.up * 0.04f, yaw, scale);
                    }
                    else
                    {
                        _kit.Place("Hedge", top, yaw, V(1.22f, 0.8f, 0.68f));
                        _kit.Place("Sheaf", Offset(0.7f), yaw, 0.85f);
                    }
                }
                else if (box.Height < 2f)
                {
                    var length = Mathf.Max(box.Size.x, box.Size.y);
                    for (int j = 0; j < (int)length; j++)
                        _kit.Place("Sward" + (1 + (index + j) % 3), Offset(j + 0.5f - length/2), yaw, 0.75f);
                    _kit.Place("Daisies", Offset(length * 0.23f), yaw, 0.7f);
                }
                else if (_room.Id != "pastoral.ots.combat.orchard" && _room.Function != RoomFunction.Rest)
                {
                    _kit.Place("Sunflowers", top, yaw, Mathf.Min(0.78f, box.Size.x * 0.7f));
                }
                index++;
            }
            if (_room.Id != "pastoral.td2d.combat.pillars") return;
            var pillarFactor = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
            foreach (var wall in _room.Walls)
            {
                var center = V(wall.Center.x, wall.Base + wall.Height + 0.14f, wall.Center.y);
                _kit.Place("Cart", center, 64, 1.45f);
                // 墙顶麦束/花篮的数量与摆放都按墙长与比例换算，×5 时不再挤在墙中心三米内。
                var rows = Mathf.Max(3, RoomScaleDensity.PerimeterCount(3, pillarFactor));
                var along = wall.Size.x*0.375f;
                var turn = Quaternion.Euler(0, wall.Yaw, 0);
                for (int i = 0; i < rows; i++)
                {
                    float t = rows == 1 ? 0f : Mathf.Lerp(-wall.Size.y*0.5f+pillarFactor, wall.Size.y*0.5f-pillarFactor, i/(float)(rows-1));
                    _kit.Place("Sheaf", center + turn*V(-along, 0, t), wall.Yaw+30f*(i%5-2), 1.35f);
                    _kit.Place("Basket", center + turn*V(along, 0, t), wall.Yaw+15f*(i%3-1), 1.34f);
                }
            }
        }

        public void BuildHorizon(Transform horizon)
        {
            Grove(V(0, 0, HalfZ), 180, HalfX);
            Grove(V(0, 0, -HalfZ), 0, HalfX);
            Grove(V(HalfX, 0, 0), -90, HalfZ);
            Grove(V(-HalfX, 0, 0), 90, HalfZ);
            _mesh.Flush(horizon, shadows: false);

            // 谷仓原点在门口，轮轴朝院内偏移 1.21 m。谷仓后半向墙外延伸。
            float x = HalfX * 0.53f;
            var barn = V(x, Height - 1.3f, HalfZ + 3.6f);
            float yaw = 196f;
            _kit.Place("Granary", barn, yaw);
            _kit.Place("GranaryRoof", barn, yaw);
            _kit.Place("Sunwheel", barn + Quaternion.Euler(0, yaw, 0) * V(0, 4.92f, 1.21f), yaw);
            var pear = V(-x, Height - 1.5f, HalfZ + 4.2f);
            _kit.Place("PearTrunk", pear);
            _kit.Place("PearCrown", pear);
            _kit.Place("Cypress", pear + V(-3, 0, -1), 0, 1.34f);
            _kit.Place("Cypress", pear + V(3, 0, -1));
            // 两米栏杆和石边件的原点在右端，负 X 方向拼接。
            for (int i = 0; i <= 3; i++)
            {
                var post = V(x + 3 - i*2, Height + 0.1f, HalfZ + 1.2f);
                _kit.Place("RailPost", post);
                if (i == 3) break;
                _kit.Place("Rail_2m", post);
                _kit.Place("LowWall_2m", post - Vector3.up * 0.32f);
            }
        }

        private void Grove(Vector3 at, float yaw, float half)
        {
            _mesh.Frame(at, yaw);
            for (float x = -half-8; x < half+10; x += Range(8, 15))
                _mesh.Crown(Sage, V(x, Height-5, -21), V(13, Range(7, 14), 10), 9);
            for (float x = -half; x < half; x += Range(2.6f, 5.4f))
            {
                if (yaw == 180 && Mathf.Abs(Mathf.Abs(x)-half*0.53f) < 4.4f) continue;
                float h = Height+Range(-0.5f, 2.4f);
                if (Range(0,1) < 0.32f)
                {
                    _mesh.Crown(Fern, V(x,h,-2), V(0.96f, 3.2f, 0.94f));
                    continue;
                }
                Box(Bark, x, h-1.5f, -3, 0.48f, 3, 0.5f);
                _mesh.Crown(Fern, V(x,h,-3), V(2.45f, 1.85f, 2.2f));
                for (int i = 0; i < 5; i++)
                    _mesh.Crown(i == 4 ? Bud : Leaf, V(x+Range(-1.55f,1.55f), h+Range(0,1.45f), -2.34f),
                        V(Range(1,1.78f), Range(0.88f,1.36f), 1.23f));
            }
        }
    }
}
