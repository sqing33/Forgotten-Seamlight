using System;
using System.Collections.Generic;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 木刻版画世界的场景美术:黑白高反差的刀刻线条与块面,只用朱红一种点缀色。
    /// 房间几何(地面、墙、掩体、平台)的染色由 <see cref="WoodcutStyles"/> 的风格档案负责;
    /// 这里只按房间几何生成装饰:数量全部由面积或周长推算(不写固定数量、不写固定坐标表),
    /// 位置与朝向用模板 id 做种子,同图必同画。布置内容随模板主题不同:
    /// 林间空地(外围林带与灌木)、溪谷石滩(水道波纹、两处浅滩踏石与芦苇)、谷仓内院(谷仓屋顶、围栏立柱与院外剪影)。
    /// 朱红印只印在两类地方:每个敌人落点与清房奖励点。全部装饰不产生碰撞体。
    /// </summary>
    public sealed class WoodcutScenery : IDisposable
    {
        public enum Theme
        {
            Clearing = 0,
            Creek = 1,
            Barn = 2,
        }

        private static readonly Color InkColor = new Color32(18, 16, 14, 255);
        private static readonly Color PaperColor = new Color32(248, 245, 236, 255);
        private static readonly Color VermilionColor = new Color32(196, 48, 36, 255);

        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly Texture _grain;
        private readonly float _scale;
        private readonly float _vScale;
        private readonly System.Random _rng;
        private readonly GameObject _root;
        private Transform _pastoral;
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<string, Material> _flat = new Dictionary<string, Material>();
        private readonly Painter _paint = new Painter();
        private bool _disposed;

        /// <summary>本房间的装饰主题(按模板 id 判定)。</summary>
        public Theme RoomTheme { get; }

        /// <summary>本房间实际应用的平面比例(未放大为 1)。</summary>
        public float Scale => _scale;

        /// <summary>生成的装饰元素总数(按元素计,不按三角形)。</summary>
        public int GeneratedCount { get; private set; }

        /// <summary>地面刀痕(含溪流波纹)的数量。</summary>
        public int KnifeStrokeCount { get; private set; }

        /// <summary>朱红印的数量:敌人落点数 + 1 枚奖励印。</summary>
        public int SealCount { get; private set; }

        /// <summary>沿周长生成的轮廓件数量(林带树木、院外剪影、谷仓屋顶与围栏等)。</summary>
        public int PerimeterPropCount { get; private set; }

        /// <summary>草丛数量。</summary>
        public int TuftCount { get; private set; }

        /// <summary>院中散落的低矮散件(树桩、石块、草垛、料箱等)数量。</summary>
        public int InteriorPropCount { get; private set; }

        /// <summary>两处涉水浅滩上的踏石数量(按放大后的河宽足额生成,不设上限)。</summary>
        public int SteppingStoneCount { get; private set; }

        /// <summary>复用的核心层中场掩体簇数量(×1 基准没有中场簇,为 0)。</summary>
        public int MidfieldClusterCount { get; private set; }

        /// <summary>沿中场簇中心摆放的装饰件数量。</summary>
        public int MidfieldDressingCount { get; private set; }

        public WoodcutScenery(Room room, RoomLayout layout, Texture grain)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _layout = layout;
            _grain = grain;
            _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            _vScale = Mathf.Pow(_scale, 0.75f);
            RoomTheme = ThemeOf(room.TemplateId);
            _rng = new System.Random(SeedOf(room.TemplateId ?? string.Empty));
            _root = new GameObject("Woodcut Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                Build();
                _paint.Flush(_root.transform, _owned);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>按模板 id 判定主题;未知模板按林间空地处理。</summary>
        public static Theme ThemeOf(string templateId)
        {
            if (!string.IsNullOrEmpty(templateId))
            {
                if (templateId.EndsWith(".creek", StringComparison.Ordinal)) return Theme.Creek;
                if (templateId.EndsWith(".barn", StringComparison.Ordinal)) return Theme.Barn;
            }
            return Theme.Clearing;
        }

        // ---- 施工 ----

        private void Build()
        {
            var extents = _room.Bounds.extents;
            var halfX = extents.x;
            var halfZ = extents.z;
            // 数量按放大后的实际面积/周长推算(不设上限):×5 时按面积的东西 ×25、按周长的东西 ×5,
            // 每平方米的密度与基础房间一致;刀痕/草丛/散件保持人眼尺度,外围剪影按比例放大作远景。
            var area = halfX * 2f * (halfZ * 2f);
            var perimeter = 4f * (halfX + halfZ);
            var backdrop = Mathf.Sqrt(Mathf.Max(_scale, 1f));

            PlaceSeals();
            PlaceGroundStrokes(halfX, halfZ, area);
            PlaceTufts(halfX, halfZ, area);

            switch (RoomTheme)
            {
                case Theme.Creek:
                    BuildCreek(halfX, halfZ, area, perimeter, backdrop);
                    break;
                case Theme.Barn:
                    BuildBarn(halfX, halfZ, area, perimeter, backdrop);
                    break;
                default:
                    BuildClearing(halfX, halfZ, area, perimeter, backdrop);
                    break;
            }

            PlaceInteriorProps(halfX, halfZ, area);
            PlaceMidfieldDressing(halfX, halfZ);
        }

        // ---- 朱红印:敌人落点 + 清房奖励点 ----

        private void PlaceSeals()
        {
            var vermilion = Flat("vermilion", VermilionColor);
            var spawns = _room.EnemySpawns;
            if (spawns != null)
            {
                for (var i = 0; i < spawns.Count; i++)
                {
                    var spawn = spawns[i];
                    if (spawn == null) continue;
                    var p = spawn.Position;
                    // 落点印平铺在地面上,稍微转一点角度,像手盖的印。
                    DrawSeal(new Vector3(p.x, 0f, p.z), 1.7f * _scale, NextRange(-9f, 9f), vermilion, 0.05f);
                    SealCount++;
                    GeneratedCount++;
                }
            }

            var reward = _room.RewardSpot;
            DrawSeal(new Vector3(reward.x, 0f, reward.z), 2.6f * _scale, 0f, vermilion, 0.06f);
            SealCount++;
            GeneratedCount++;
        }

        private void DrawSeal(Vector3 center, float size, float yawDeg, Material material, float y)
        {
            var half = size * 0.5f;
            var bar = size * 0.13f;
            var lift = Vector3.up * y;
            // 外框四边(角上留缝,像木刻印章的边框)。
            GroundBar(center + lift, 0f, -(half - bar * 0.5f), size, bar, yawDeg, material);
            GroundBar(center + lift, 0f, half - bar * 0.5f, size, bar, yawDeg, material);
            GroundBar(center + lift, -(half - bar * 0.5f), 0f, bar, size - bar * 2f, yawDeg, material);
            GroundBar(center + lift, half - bar * 0.5f, 0f, bar, size - bar * 2f, yawDeg, material);
            // 印心:一枚小方印。
            GroundBar(center + lift, 0f, 0f, size * 0.42f, size * 0.42f, yawDeg + 45f, material);
        }

        private void GroundBar(Vector3 center, float ox, float oz, float sx, float sz, float yawDeg, Material material)
        {
            var rotated = Quaternion.Euler(0f, yawDeg, 0f) * new Vector3(ox, 0f, oz);
            _paint.GroundRect(center + rotated, sx, sz, yawDeg, material);
        }

        // ---- 地面刀痕与草丛(按面积) ----

        private void PlaceGroundStrokes(float halfX, float halfZ, float area)
        {
            var ink = Flat("ink", InkColor);
            var count = Mathf.Max(12, RoomScaleDensity.FromArea(1f / 20f, new Vector2(halfX * 2f, halfZ * 2f)));
            for (var i = 0; i < count; i++)
            {
                var p = RandomInside(halfX, halfZ, 1.2f);
                var length = NextRange(2.4f, 6.5f);
                var width = NextRange(0.14f, 0.30f);
                var yaw = NextRange(0f, 180f);
                _paint.GroundRect(new Vector3(p.x, 0.035f, p.y), length, width, yaw, ink);
                KnifeStrokeCount++;
                GeneratedCount++;
            }
        }

        private void PlaceTufts(float halfX, float halfZ, float area)
        {
            var ink = Flat("ink", InkColor);
            // 草丛只是一丛一丛的点缀,不能铺满场地:密度取每 35 平方米一丛,叶宽与株高保持人眼尺度。
            var count = Mathf.Max(8, RoomScaleDensity.FromArea(1f / 35f, new Vector2(halfX * 2f, halfZ * 2f)));
            for (var i = 0; i < count; i++)
            {
                var p = RandomInside(halfX, halfZ, 1.2f);
                DrawTuft(new Vector3(p.x, 0f, p.y), NextRange(0.35f, 0.65f), NextRange(0.45f, 1.0f), 3 + _rng.Next(3), ink);
                TuftCount++;
                GeneratedCount++;
            }
        }

        private void DrawTuft(Vector3 basePoint, float height, float spread, int blades, Material material)
        {
            for (var k = 0; k < blades; k++)
            {
                var angle = NextRange(0f, Mathf.PI * 2f);
                var foot = basePoint + new Vector3(Mathf.Cos(angle) * spread * 0.25f, 0f, Mathf.Sin(angle) * spread * 0.25f);
                var lean = new Vector3(Mathf.Cos(angle) * spread * NextRange(0.4f, 1.1f), 0f, Mathf.Sin(angle) * spread * NextRange(0.4f, 1.1f));
                var width = 0.06f;
                var side = Vector3.Cross(Vector3.up, lean).normalized * width;
                var top = foot + Vector3.up * height * NextRange(0.7f, 1.15f) + lean;
                _paint.DoubleQuad(foot - side, foot + side, top + side * 0.4f, top - side * 0.4f, material);
            }
        }

        // ---- 林间空地:外围林带与墙根灌木(按周长) ----

        private void BuildClearing(float halfX, float halfZ, float area, float perimeter, float backdrop)
        {
            var ink = Flat("ink", InkColor);

            var trees = ScaledPerimeterCount(perimeter, 9f, 8);
            for (var i = 0; i < trees; i++)
            {
                var t = (i + NextRange(0.15f, 0.85f)) / trees * 4f;
                var p = RingPoint(halfX, halfZ, t, NextRange(4f, 9f) * _scale);
                DrawTree(new Vector3(p.x, 0f, p.y), NextRange(5.5f, 8.5f) * _vScale, NextRange(0.55f, 0.95f) * backdrop, ink);
                PerimeterPropCount++;
                GeneratedCount++;
            }

            var bushes = ScaledPerimeterCount(perimeter, 7f, 6);
            for (var i = 0; i < bushes; i++)
            {
                var t = (i + NextRange(0.1f, 0.9f)) / bushes * 4f;
                var p = RingPoint(halfX, halfZ, t, -NextRange(2.0f, 4.5f));
                var radius = NextRange(0.8f, 1.5f) * backdrop;
                var height = NextRange(0.35f, 0.6f) * _vScale;
                var yaw = NextRange(0f, 90f);
                _paint.Box(new Vector3(p.x, height * 0.5f, p.y), new Vector3(radius * 2f, height, radius * 2f), yaw, ink);
                PerimeterPropCount++;
                GeneratedCount++;
            }
        }

        private void DrawTree(Vector3 basePoint, float height, float radius, Material material)
        {
            var trunkHeight = height * 0.42f;
            _paint.Box(basePoint + Vector3.up * (trunkHeight * 0.5f), new Vector3(radius * 1.15f, trunkHeight, radius * 1.15f), NextRange(0f, 40f), material);

            // 叠层方冠:三层错角的方块,像木刻的针叶树剪影。
            var crown1 = new Vector3(radius * 5.6f, height * 0.24f, radius * 5.6f);
            _paint.Box(basePoint + Vector3.up * (trunkHeight + height * 0.12f), crown1, NextRange(18f, 42f), material);
            var crown2 = new Vector3(radius * 4.2f, height * 0.24f, radius * 4.2f);
            _paint.Box(basePoint + Vector3.up * (trunkHeight + height * 0.33f), crown2, NextRange(2f, 16f), material);
            var crown3 = new Vector3(radius * 2.5f, height * 0.22f, radius * 2.5f);
            _paint.Box(basePoint + Vector3.up * (trunkHeight + height * 0.53f), crown3, NextRange(30f, 58f), material);
        }

        // ---- 溪谷石滩:水道波纹、两处浅滩踏石、芦苇与院外石脊 ----

        private void BuildCreek(float halfX, float halfZ, float area, float perimeter, float backdrop)
        {
            var ink = Flat("ink", InkColor);
            var paper = Flat("paper", PaperColor);
            var (left, right) = CreekChannel(halfX, halfZ);
            var channelWidth = Mathf.Max(right - left, 1f);

            // 波纹:按放大后的河道面积生成,留白水面上刻短折线。
            var waves = Mathf.Max(12, RoomScaleDensity.FromArea(1f / 22f, new Vector2(channelWidth, halfZ * 2f)));
            for (var i = 0; i < waves; i++)
            {
                var z = NextRange(-halfZ + 1.2f * _scale, halfZ - 1.2f * _scale);
                var x = NextRange(left + 0.9f * _scale, right - 0.9f * _scale);
                var length = NextRange(1.4f, 3.2f) * backdrop;
                DrawWave(new Vector3(x, 0.035f, z), length, 0.18f * backdrop, NextRange(-18f, 18f), ink);
                KnifeStrokeCount++;
                GeneratedCount++;
            }

            // 两处涉水浅滩:每处按浅滩长度与河道宽度铺踏石(墨圈留白心),踏石保持人眼尺度、按河宽排满。
            var fords = CreekFords(halfZ);
            foreach (var gap in fords)
            {
                var gapMid = (gap.x + gap.y) * 0.5f;
                var gapLength = gap.y - gap.x;
                // 按放大后的河宽足额铺满,不设数量上限(基础河宽 6 m、×5 后 30 m;30÷2.4=12.5,Mathf.RoundToInt 取偶为 12,每处 12 颗、两处共 24 颗)。
                var across = Mathf.Max(3, Mathf.RoundToInt(channelWidth / 2.4f));
                for (var i = 0; i < across; i++)
                {
                    var fx = Mathf.Lerp(left + 1.3f * _scale, right - 1.3f * _scale, (i + 0.5f) / across);
                    var fz = gapMid + NextRange(-0.22f, 0.22f) * gapLength;
                    var radius = NextRange(0.72f, 0.98f) * backdrop;
                    var yaw = NextRange(0f, 60f);
                    _paint.GroundOctagon(new Vector3(fx, 0.045f, fz), radius, yaw, ink);
                    _paint.GroundOctagon(new Vector3(fx, 0.055f, fz), radius * 0.68f, yaw, paper);
                    SteppingStoneCount++;
                    GeneratedCount++;
                }
            }

            // 河岸芦苇:沿两岸按放大后的河长生成,浅滩口留空。
            var reedsPerSide = ScaledPerimeterCount(halfZ * 2f, 4.2f, 4);
            for (var side = 0; side < 2; side++)
            {
                var edgeX = side == 0 ? left + 0.5f * _scale : right - 0.5f * _scale;
                for (var i = 0; i < reedsPerSide; i++)
                {
                    var z = Mathf.Lerp(-halfZ + 1.5f * _scale, halfZ - 1.5f * _scale, (i + 0.5f) / reedsPerSide) + NextRange(-0.6f, 0.6f) * _scale;
                    if (InAnyGap(z, fords, 1.0f * _scale)) continue;
                    DrawTuft(new Vector3(edgeX, 0f, z), NextRange(1.3f, 2.2f), NextRange(0.9f, 1.8f), 4 + _rng.Next(3), ink);
                    TuftCount++;
                    GeneratedCount++;
                }
            }

            // 院外石脊:沿周长摆墨黑石块剪影。
            var boulders = ScaledPerimeterCount(perimeter, 11f, 6);
            for (var i = 0; i < boulders; i++)
            {
                var t = (i + NextRange(0.15f, 0.85f)) / boulders * 4f;
                var p = RingPoint(halfX, halfZ, t, NextRange(4f, 10f) * _scale);
                var size = NextRange(1.6f, 3.2f) * backdrop;
                var height = NextRange(1.2f, 2.4f) * _vScale;
                _paint.Box(new Vector3(p.x, height * 0.5f, p.y), new Vector3(size, height, size * NextRange(0.7f, 1.1f)), NextRange(0f, 90f), ink);
                PerimeterPropCount++;
                GeneratedCount++;
            }
        }

        private void DrawWave(Vector3 center, float length, float width, float yawDeg, Material material)
        {
            // 一段折线波纹:三段短横线,中间一段抬高一档形成弯。
            var rot = Quaternion.Euler(0f, yawDeg, 0f);
            var seg = length / 3f;
            var lift = width * 1.6f;
            for (var i = 0; i < 3; i++)
            {
                var local = new Vector3((i - 1) * seg, 0f, i == 1 ? -lift : 0f);
                _paint.GroundRect(center + rot * local, seg * 1.06f, width, yawDeg + (i == 1 ? 9f : 0f), material);
            }
        }

        private bool InAnyGap(float z, List<Vector2> gaps, float margin)
        {
            foreach (var gap in gaps)
            {
                if (z > gap.x - margin && z < gap.y + margin) return true;
            }
            return false;
        }

        /// <summary>水道两侧内壁的 x 位置:从布局的溪岸墙块推导(西岸取最大内壁,东岸取最小内壁)。</summary>
        private (float left, float right) CreekChannel(float halfX, float halfZ)
        {
            if (_layout != null && _layout.Walls.Count >= 2)
            {
                var left = float.NegativeInfinity;
                var right = float.PositiveInfinity;
                foreach (var wall in _layout.Walls)
                {
                    if (wall.Center.x < 0f) left = Mathf.Max(left, wall.Center.x + wall.Size.x * 0.5f);
                    else right = Mathf.Min(right, wall.Center.x - wall.Size.x * 0.5f);
                }
                if (left > -halfX && right < halfX && right - left > 1f * _scale) return (left, right);
            }
            return (-3f * _scale, 3f * _scale);
        }

        /// <summary>涉水浅滩的 z 区间:从西岸各段墙块之间剩下的空档推导。</summary>
        private List<Vector2> CreekFords(float halfZ)
        {
            var gaps = new List<Vector2>();
            if (_layout == null) return gaps;
            var segments = new List<Vector2>();
            foreach (var wall in _layout.Walls)
            {
                if (wall.Center.x >= 0f) continue;
                segments.Add(new Vector2(wall.Center.y - wall.Size.y * 0.5f, wall.Center.y + wall.Size.y * 0.5f));
            }
            segments.Sort((a, b) => a.x.CompareTo(b.x));
            var cursor = -halfZ;
            foreach (var seg in segments)
            {
                if (seg.x - cursor > 0.6f * _scale) gaps.Add(new Vector2(cursor, seg.x));
                cursor = Mathf.Max(cursor, seg.y);
            }
            if (halfZ - cursor > 0.6f * _scale) gaps.Add(new Vector2(cursor, halfZ));
            return gaps;
        }

        // ---- 谷仓内院:谷仓屋顶、围栏立柱、院外剪影 ----

        private void BuildBarn(float halfX, float halfZ, float area, float perimeter, float backdrop)
        {
            var ink = Flat("ink", InkColor);
            var paper = Flat("paper", PaperColor);

            if (_layout != null)
            {
                // 最大墙块就是谷仓:给它盖上双坡屋顶与白色山墙。
                RoomBox barn = null;
                var best = 0f;
                foreach (var wall in _layout.Walls)
                {
                    var volume = wall.Size.x * wall.Size.y * wall.Height;
                    if (volume > best)
                    {
                        best = volume;
                        barn = wall;
                    }
                }
                if (barn != null)
                {
                    DrawGableRoof(barn, ink, paper);
                    PerimeterPropCount++;
                    GeneratedCount++;
                }

                // 薄而长的掩体是围栏:给每段加端柱与压顶横杆(从布局几何推导,不写坐标表)。
                foreach (var cover in _layout.Cover)
                {
                    var longSide = Mathf.Max(cover.Size.x, cover.Size.y);
                    var shortSide = Mathf.Min(cover.Size.x, cover.Size.y);
                    if (shortSide <= 0f || longSide < 4.5f * shortSide) continue;
                    DrawFence(cover, ink, paper);
                    PerimeterPropCount++;
                    GeneratedCount++;
                }
            }

            // 院外剪影:谷仓筒与草垛沿周长交替。
            var silhouettes = ScaledPerimeterCount(perimeter, 22f, 5);
            for (var i = 0; i < silhouettes; i++)
            {
                var t = (i + NextRange(0.2f, 0.8f)) / silhouettes * 4f;
                var p = RingPoint(halfX, halfZ, t, NextRange(5f, 12f) * _scale);
                if ((i & 1) == 0)
                {
                    DrawSilo(new Vector3(p.x, 0f, p.y), NextRange(1.4f, 1.9f) * backdrop, NextRange(5f, 7f) * _vScale, ink);
                }
                else
                {
                    DrawHaystack(new Vector3(p.x, 0f, p.y), NextRange(1.8f, 2.6f) * backdrop, NextRange(1.6f, 2.4f) * _vScale, ink);
                }
                PerimeterPropCount++;
                GeneratedCount++;
            }
        }

        private void DrawGableRoof(RoomBox barn, Material ink, Material paper)
        {
            var center = new Vector3(barn.Center.x, 0f, barn.Center.y);
            var rot = Quaternion.Euler(0f, barn.Yaw, 0f);
            var sx = barn.Size.x;
            var sz = barn.Size.y;
            var top = barn.Top;
            var overhang = 0.6f * _scale;
            var alongX = sx >= sz;
            var longSide = alongX ? sx : sz;
            var shortSide = alongX ? sz : sx;
            var ridge = 0.30f * shortSide;

            Vector3 P(float x, float y, float z) => center + rot * new Vector3(alongX ? x : z, y, alongX ? z : x);

            var hx = longSide * 0.5f + overhang;
            var hz = shortSide * 0.5f + overhang;
            // 两坡墨面 + 屋脊处的留白脊线。
            _paint.DoubleQuad(P(-hx, top, -hz), P(hx, top, -hz), P(hx, top + ridge, 0f), P(-hx, top + ridge, 0f), ink);
            _paint.DoubleQuad(P(-hx, top + ridge, 0f), P(hx, top + ridge, 0f), P(hx, top, hz), P(-hx, top, hz), ink);
            _paint.DoubleQuad(P(-hx, top + ridge + 0.05f * _scale, 0f), P(hx, top + ridge + 0.05f * _scale, 0f),
                P(hx, top + ridge + 0.05f * _scale, 0f) + Vector3.up * (0.22f * _scale),
                P(-hx, top + ridge + 0.05f * _scale, 0f) + Vector3.up * (0.22f * _scale), paper);
            // 两端的白山墙。
            var gx = longSide * 0.5f;
            _paint.DoubleTri(P(-gx, top, -shortSide * 0.5f), P(-gx, top, shortSide * 0.5f), P(-gx, top + ridge, 0f), paper);
            _paint.DoubleTri(P(gx, top, shortSide * 0.5f), P(gx, top, -shortSide * 0.5f), P(gx, top + ridge, 0f), paper);
        }

        private void DrawFence(RoomBox cover, Material ink, Material paper)
        {
            var center = new Vector3(cover.Center.x, 0f, cover.Center.y);
            var rot = Quaternion.Euler(0f, cover.Yaw, 0f);
            var alongX = cover.Size.x >= cover.Size.y;
            var longSide = alongX ? cover.Size.x : cover.Size.y;
            var shortSide = alongX ? cover.Size.y : cover.Size.x;
            var postSize = Mathf.Max(0.34f * _scale, shortSide * 0.9f);
            var postHeight = cover.Top + 0.45f * _vScale;

            for (var end = -1; end <= 1; end += 2)
            {
                var local = alongX ? new Vector3(end * longSide * 0.5f, 0f, 0f) : new Vector3(0f, 0f, end * longSide * 0.5f);
                var c = center + rot * local + Vector3.up * (postHeight * 0.5f);
                _paint.Box(c, alongX ? new Vector3(postSize, postHeight, postSize) : new Vector3(postSize, postHeight, postSize), 0f, ink);
            }

            // 压顶横杆:一道留白纸色的细梁盖在围栏顶上,黑白分明。
            var railSize = alongX
                ? new Vector3(longSide + postSize, 0.16f * _scale, shortSide * 0.72f)
                : new Vector3(shortSide * 0.72f, 0.16f * _scale, longSide + postSize);
            _paint.Box(center + Vector3.up * (cover.Top + 0.08f * _scale), railSize, cover.Yaw, paper);
        }

        private void DrawSilo(Vector3 basePoint, float radius, float height, Material material)
        {
            var bodyHeight = height * 0.74f;
            _paint.Prism(basePoint, radius, radius, bodyHeight, 8, NextRange(0f, 30f), material, false);
            _paint.Prism(basePoint + Vector3.up * bodyHeight, radius * 1.06f, radius * 0.5f, height * 0.26f, 8, 0f, material, true);
        }

        private void DrawHaystack(Vector3 basePoint, float radius, float height, Material material)
        {
            _paint.Prism(basePoint, radius, radius * 0.32f, height, 7, NextRange(0f, 30f), material, true);
        }

        // ---- 院中散件:按面积生成的低矮树桩/石块/草垛/料箱,填住场地中段 ----

        private void PlaceInteriorProps(float halfX, float halfZ, float area)
        {
            var ink = Flat("ink", InkColor);
            var count = Mathf.Max(3, RoomScaleDensity.FromArea(1f / 420f, new Vector2(halfX * 2f, halfZ * 2f)));
            if (RoomTheme == Theme.Creek)
            {
                var (left, right) = CreekChannel(halfX, halfZ);
                var placed = 0;
                for (var i = 0; i < count * 6 && placed < count; i++)
                {
                    var p = RandomInside(halfX, halfZ, 3f);
                    if (p.x > left - 1.6f && p.x < right + 1.6f) continue; // 卵石只落在两岸,不压水道
                    if (NearSeal(p.x, p.y, 2.6f)) continue;
                    DrawInteriorProp(new Vector3(p.x, 0f, p.y), ink, placed);
                    placed++;
                    InteriorPropCount++;
                    GeneratedCount++;
                }
                return;
            }

            for (var i = 0; i < count; i++)
            {
                var p = RandomInside(halfX, halfZ, 3f);
                if (NearSeal(p.x, p.y, 2.6f)) continue;
                DrawInteriorProp(new Vector3(p.x, 0f, p.y), ink, i);
                InteriorPropCount++;
                GeneratedCount++;
            }
        }

        // ---- 复用核心层的中场掩体簇:在簇旁空地补本世界的散件,放大后中场不再只是空地面 ----

        private void PlaceMidfieldDressing(float halfX, float halfZ)
        {
            if (_layout == null) return;
            var ink = Flat("ink", InkColor);
            var offsets = new[]
            {
                new Vector2(2.9f, 0f), new Vector2(-2.9f, 0f),
                new Vector2(0f, 2.9f), new Vector2(0f, -2.9f),
            };
            var index = 0;
            foreach (var cluster in _layout.MidfieldClusters)
            {
                MidfieldClusterCount++;
                foreach (var offset in offsets)
                {
                    var point = cluster + offset;
                    if (Mathf.Abs(point.x) > halfX - 1f || Mathf.Abs(point.y) > halfZ - 1f) continue;
                    if (RoomGeometry.SupportHeight(_layout, point, 0f) > 0.02f) continue;
                    if (NearSeal(point.x, point.y, 1.6f)) continue;
                    var blocked = false;
                    foreach (var box in _layout.Cover)
                        if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < 1.2f) { blocked = true; break; }
                    if (blocked) continue;
                    foreach (var box in _layout.Walls)
                        if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < 1.2f) { blocked = true; break; }
                    if (blocked) continue;
                    DrawInteriorProp(new Vector3(point.x, 0f, point.y), ink, index++);
                    InteriorPropCount++;
                    MidfieldDressingCount++;
                    GeneratedCount++;
                }
            }
        }

        private void DrawInteriorProp(Vector3 p, Material ink, int index)
        {
            switch (RoomTheme)
            {
                case Theme.Creek:
                    _paint.Prism(p, NextRange(0.5f, 1.0f), NextRange(0.32f, 0.65f), NextRange(0.35f, 0.75f), 6, NextRange(0f, 60f), ink, true);
                    break;
                case Theme.Barn:
                    if ((index & 1) == 0)
                    {
                        var width = NextRange(0.9f, 1.5f);
                        _paint.Box(p + Vector3.up * 0.4f, new Vector3(width, 0.8f, width * NextRange(0.6f, 0.9f)), NextRange(-20f, 20f), ink);
                    }
                    else
                    {
                        _paint.Box(p + Vector3.up * 0.45f, new Vector3(NextRange(0.8f, 1.2f), 0.9f, NextRange(0.8f, 1.2f)), NextRange(0f, 45f), ink);
                    }
                    break;
                default:
                    if ((index & 1) == 0)
                    {
                        _paint.Prism(p, NextRange(0.55f, 0.95f), NextRange(0.45f, 0.8f), NextRange(0.35f, 0.8f), 8, NextRange(0f, 45f), ink, true);
                    }
                    else
                    {
                        _paint.Prism(p, NextRange(0.7f, 1.25f), NextRange(0.4f, 0.8f), NextRange(0.3f, 0.65f), 6, NextRange(0f, 60f), ink, true);
                    }
                    break;
            }
        }

        private bool NearSeal(float x, float z, float radius)
        {
            var limit = radius * radius;
            var reward = _room.RewardSpot;
            if ((reward.x - x) * (reward.x - x) + (reward.z - z) * (reward.z - z) < limit) return true;
            var spawns = _room.EnemySpawns;
            if (spawns == null) return false;
            for (var i = 0; i < spawns.Count; i++)
            {
                var spawn = spawns[i];
                if (spawn == null) continue;
                var p = spawn.Position;
                if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < limit) return true;
            }
            return false;
        }

        // ---- 工具 ----

        /// <summary>按放大后的周长推算件数:先折回 ×1 基准件数,再用核心层无上限的 PerimeterCount 放大。</summary>
        private int ScaledPerimeterCount(float scaledSpan, float spacing, int minimum)
        {
            var baseSpan = scaledSpan / Mathf.Max(_scale, 1f);
            var baseCount = Mathf.Max(minimum, Mathf.RoundToInt(baseSpan / spacing));
            return Mathf.Max(minimum, RoomScaleDensity.PerimeterCount(baseCount, _scale));
        }

        private static int SeedOf(string templateId)
        {
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < templateId.Length; i++) hash = hash * 31 + templateId[i];
                return hash & 0x7fffffff;
            }
        }

        private float NextRange(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

        private Vector2 RandomInside(float halfX, float halfZ, float margin)
        {
            var x = NextRange(-halfX + margin, halfX - margin);
            var z = NextRange(-halfZ + margin, halfZ - margin);
            return new Vector2(x, z);
        }

        /// <summary>沿场地周长取一点;offset 为正时在墙外 offset 米,为负时在墙内。</summary>
        private static Vector2 RingPoint(float halfX, float halfZ, float t, float offset)
        {
            var wrapped = Mathf.Repeat(t, 4f);
            var side = Mathf.FloorToInt(wrapped);
            var f = wrapped - side;
            switch (side)
            {
                case 0: return new Vector2(Mathf.Lerp(-halfX, halfX, f), -halfZ - offset);
                case 1: return new Vector2(halfX + offset, Mathf.Lerp(-halfZ, halfZ, f));
                case 2: return new Vector2(Mathf.Lerp(halfX, -halfX, f), halfZ + offset);
                default: return new Vector2(-halfX - offset, Mathf.Lerp(halfZ, -halfZ, f));
            }
        }

        private Material Flat(string key, Color color)
        {
            if (_flat.TryGetValue(key, out var cached)) return cached;
            var recipe = new WoodcutRecipe
            {
                PaperColor = color,
                InkColor = color,
                AccentColor = color,
                AccentAmount = 0f,
                CarveScale = 2.2f,
                LineStrength = 0f,
                HatchStrength = 0f,
                ShadeThreshold = 0.5f,
                ShadeSoftness = 0.05f,
                PaperGrain = 0.09f,
                DistanceWash = 0f,
            };
            var material = recipe.CreateMaterial(_grain);
            material.name = "Woodcut Flat " + key;
            _owned.Add(material);
            _flat.Add(key, material);
            return material;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            _pastoral = null;
            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
            }
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _owned.Clear();
            _flat.Clear();
        }

        /// <summary>按材质合批的静态装饰网格:顶点在房间局部空间,无碰撞体。法线与绕序按 Unity 正面约定。</summary>
        private sealed class Painter
        {
            private readonly Dictionary<Material, List<Vector3>> _vertices = new Dictionary<Material, List<Vector3>>();
            private readonly Dictionary<Material, List<int>> _indices = new Dictionary<Material, List<int>>();

            private void Face(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                var vertices = Vertices(material);
                var indices = _indices[material];
                var i = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                indices.Add(i);
                indices.Add(i + 1);
                indices.Add(i + 2);
                if (!d.HasValue) return;
                vertices.Add(d.Value);
                indices.Add(i);
                indices.Add(i + 2);
                indices.Add(i + 3);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material) => Face(material, a, b, c, d);

            public void DoubleQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
            {
                Face(material, a, b, c, d);
                Face(material, d, c, b, a);
            }

            public void DoubleTri(Vector3 a, Vector3 b, Vector3 c, Material material)
            {
                Face(material, a, b, c);
                Face(material, c, b, a);
            }

            /// <summary>平铺在地面上的矩形(朝上),绕竖轴转 yawDeg。</summary>
            public void GroundRect(Vector3 center, float sx, float sz, float yawDeg, Material material)
            {
                var rot = Quaternion.Euler(0f, yawDeg, 0f);
                var hx = sx * 0.5f;
                var hz = sz * 0.5f;
                var a = center + rot * new Vector3(-hx, 0f, -hz);
                var b = center + rot * new Vector3(hx, 0f, -hz);
                var c = center + rot * new Vector3(hx, 0f, hz);
                var d = center + rot * new Vector3(-hx, 0f, hz);
                Face(material, a, b, c, d);
            }

            /// <summary>平铺在地面上的正八边形(踏石这类用)。</summary>
            public void GroundOctagon(Vector3 center, float radius, float yawDeg, Material material)
            {
                const int sides = 8;
                var rot = Quaternion.Euler(0f, yawDeg, 0f);
                var c = center;
                for (var i = 0; i < sides; i++)
                {
                    var a0 = i * Mathf.PI * 2f / sides;
                    var a1 = (i + 1) * Mathf.PI * 2f / sides;
                    var p0 = center + rot * new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                    var p1 = center + rot * new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                    Face(material, c, p0, p1);
                }
            }

            public void Box(Vector3 center, Vector3 size, float yawDeg, Material material)
            {
                var rotation = Quaternion.Euler(0f, yawDeg, 0f);
                var x = rotation * Vector3.right * (size.x * 0.5f);
                var y = Vector3.up * (size.y * 0.5f);
                var z = rotation * Vector3.forward * (size.z * 0.5f);
                void Side(Vector3 p, Vector3 u, Vector3 v) => Face(material, p - u - v, p + u - v, p + u + v, p - u + v);
                Side(center + x, y, z);
                Side(center - x, z, y);
                Side(center + y, z, x);
                Side(center - y, x, z);
                Side(center + z, x, y);
                Side(center - z, y, x);
            }

            /// <summary>棱柱/棱台:底面中心在 baseCenter,底面半径 bottomRadius,顶面半径 topRadius;cap 为真时封顶。</summary>
            public void Prism(Vector3 baseCenter, float bottomRadius, float topRadius, float height, int sides, float yawDeg, Material material, bool cap)
            {
                if (height <= 0f) return;
                var rot = Quaternion.Euler(0f, yawDeg, 0f);
                Vector3 Ring(int i, float radius, float y) =>
                    baseCenter + Vector3.up * y + rot * new Vector3(Mathf.Cos(i * Mathf.PI * 2f / sides) * radius, 0f, Mathf.Sin(i * Mathf.PI * 2f / sides) * radius);
                for (var i = 0; i < sides; i++)
                {
                    var b0 = Ring(i, bottomRadius, 0f);
                    var b1 = Ring(i + 1, bottomRadius, 0f);
                    var t0 = Ring(i, topRadius, height);
                    var t1 = Ring(i + 1, topRadius, height);
                    Quad(b0, b1, t1, t0, material);
                }
                if (cap && topRadius > 0.001f)
                {
                    var apex = baseCenter + Vector3.up * height;
                    for (var i = 0; i < sides; i++)
                    {
                        var a0 = i * Mathf.PI * 2f / sides;
                        var a1 = (i + 1) * Mathf.PI * 2f / sides;
                        var p0 = apex + rot * new Vector3(Mathf.Cos(a0) * topRadius, 0f, Mathf.Sin(a0) * topRadius);
                        var p1 = apex + rot * new Vector3(Mathf.Cos(a1) * topRadius, 0f, Mathf.Sin(a1) * topRadius);
                        Face(material, apex, p0, p1);
                    }
                }
            }

            private List<Vector3> Vertices(Material material)
            {
                if (!_vertices.TryGetValue(material, out var list))
                {
                    list = new List<Vector3>();
                    _vertices.Add(material, list);
                    _indices.Add(material, new List<int>());
                }
                return list;
            }

            public void Flush(Transform root, List<Object> owned)
            {
                var index = 0;
                foreach (var pair in _vertices)
                {
                    if (pair.Value.Count == 0) continue;
                    var mesh = new Mesh { name = "Woodcut Decor " + index };
                    owned.Add(mesh);
                    if (pair.Value.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.SetVertices(pair.Value);
                    mesh.SetTriangles(_indices[pair.Key].ToArray(), 0);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var go = new GameObject("Woodcut Decor " + index);
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    index++;
                }
            }
        }
    }
}
