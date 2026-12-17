using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Randomness;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Rendering.Readability;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>巨浪所处的阶段。</summary>
    public enum UkiyoWavePhase
    {
        /// <summary>平静:等待下一次巨浪。</summary>
        Calm = 0,

        /// <summary>预告:浪头在场地边缘隆起,警示带闪烁,至少 2 秒后扫过。</summary>
        Warning = 1,

        /// <summary>扫过:浪头沿波向横穿场地。</summary>
        Sweeping = 2,
    }

    /// <summary>
    /// 浮世绘世界的专属规则「巨浪」(shard-worlds 规格"浮世绘世界"):
    /// 巨浪周期性地从场地一端横扫到另一端,扫过处的单位被击退并受伤;
    /// 站在高地(脚底高出地面 <see cref="SafeHeight"/>)或躲在礁石(房间几何体)后方是安全位置。
    /// 浪到来前有 <see cref="Lead"/> 秒预告(规格要求不少于 2 秒),预告与扫过都有画面表现。
    /// 独立的种子流不消费门、奖励、战斗或场景装饰的随机数。
    /// 构造时摆放本世界的木版布景(<see cref="UkiyoScenery"/>),Dispose 时全部回收,离房不残留。
    /// </summary>
    public sealed class UkiyoWave : IWorldRule
    {
        /// <summary>两次巨浪之间的平静时间(秒)。</summary>
        public const float Period = 9f;

        /// <summary>预告时长(秒);常规 2.6 秒,长帧压到 2 秒保底,规格要求不少于 2 秒。</summary>
        public const float Lead = 2.6f;

        /// <summary>预警帘高度(米):立起来的帘幕,才不会被高地和掩体整条挡住。</summary>
        public const float WarningCurtainHeight = 2.6f;

        /// <summary>浪头横扫速度(米/秒)。</summary>
        public const float SweepSpeed = 18f;

        /// <summary>命中带的半宽(米):浪头前沿这个范围内的单位会被扫到。</summary>
        public const float BandHalf = 1.6f;

        /// <summary>巨浪对开阔处单位的伤害。</summary>
        public const float Damage = 12f;

        /// <summary>巨浪的击退距离(米)。</summary>
        public const float Knock = 1.5f;

        /// <summary>脚底高出地面这么多米就算上了高地,巨浪扫不到。</summary>
        public const float SafeHeight = 1.15f;

        /// <summary>判断礁石遮挡时,从单位脚下抬起的探测高度(米)。</summary>
        public const float ReefProbeHeight = 0.9f;

        private static readonly Vector3[] Compass = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private static readonly Color WarningOrange = ReadabilityPalette.Get(ReadabilityRole.HostileWarning).Fill;
        private static readonly Color DangerRed = ReadabilityPalette.Get(ReadabilityRole.HostileDanger).Fill;

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly Rng _rng;
        private readonly UkiyoScenery _scenery;
        private readonly Vector3 _floorCenter;
        private readonly HashSet<CombatUnit> _sweepHits = new HashSet<CombatUnit>();
        private readonly RaycastHit[] _reefHits = new RaycastHit[16];
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly List<Transform> _blockerGroups = new List<Transform>();

        private CameraClearFlags _oldClearFlags;
        private bool _cameraTouched;
        private GameObject _visualRoot;
        private Transform _frontRoot;
        private Transform _bodyRoot;
        private GameObject _warnOrange;
        private GameObject _warnRed;
        private Vector3 _direction = Vector3.forward;
        private int _headingIndex;
        private UkiyoWavePhase _phase = UkiyoWavePhase.Calm;
        private float _remaining = Period;
        private float _front;
        private float _frontStart;
        private float _frontEnd;
        private bool _disposed;

        public UkiyoWave(GameBootstrap boot, Room room, ulong seed, RoomLayout layout = null)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _rng = new Rng(seed);
            _headingIndex = _rng.NextInt(Compass.Length);
            _direction = Compass[_headingIndex];

            _floorCenter = new Vector3(room.Bounds.center.x, room.FloorHeight, room.Bounds.center.z);
            // 能挡浪的只有房间静态几何组:内墙、礁石、平台、坡道;地面、围墙、角色与布景都不算。
            foreach (var groupName in new[]
                     {
                         RoomBuilder.WallsName, RoomBuilder.CoverName,
                         RoomBuilder.PlatformsName, RoomBuilder.RampsName,
                     })
            {
                var group = room.Root.Find(groupName);
                if (group != null)
                {
                    _blockerGroups.Add(group);
                }
            }
            RecomputeSpan();

            // 布景先摆:巨浪的视觉与房间几何都挂在房间下,随房间一起销毁。
            // 不传布局时按模板 id 从启动对象取同一份布局(带核心层中场簇),供布景复用。
            if (layout == null)
            {
                var template = boot.RoomTemplates?.Find(room.TemplateId) as LayoutRoomTemplate;
                layout = template != null ? template.Layout : null;
            }

            _scenery = new UkiyoScenery(room, boot.Rendering.PaperNoise, seed, layout);

            // 田园的"天空"是布景里的地平线穹顶,布景一藏天就黑:主镜头临时改 Skybox 清除,
            // 让 RenderSettings 里的浮世绘天空盒露出来;离房时还原,不碰共享设置。
            if (boot.MainCamera != null && boot.MainCamera.clearFlags != CameraClearFlags.Skybox)
            {
                _oldClearFlags = boot.MainCamera.clearFlags;
                _cameraTouched = true;
                boot.MainCamera.clearFlags = CameraClearFlags.Skybox;
            }
            BuildVisuals();
            _boot.Displacement.AddFilter(this);
        }

        /// <summary>当前波向(水平单位向量,浪沿这个方向推进)。</summary>
        public Vector3 WaveDirection => _direction;

        /// <summary>本世界按周长生成的退潮泡沫圆斑数量。</summary>
        public int TideFoamCount => _scenery.TideFoamCount;

        /// <summary>本世界按面积生成的潮池数量。</summary>
        public int TidePoolCount => _scenery.TidePoolCount;

        /// <summary>本世界按面积生成的沙纹数量。</summary>
        public int SandRippleCount => _scenery.SandRippleCount;

        /// <summary>本世界按周长生成的岸边芦苇簇数量。</summary>
        public int ShoreReedCount => _scenery.ShoreReedCount;

        /// <summary>布景复用的核心层中场掩体簇数量。</summary>
        public int MidfieldClusterCount => _scenery.MidfieldClusterCount;

        /// <summary>围绕中场簇摆放的装饰数量。</summary>
        public int MidfieldDressingCount => _scenery.MidfieldDressingCount;

        /// <summary>地面布景总数(不含场地外浪脊与日轮)。</summary>
        public int SceneryDecorationCount => _scenery.TotalDecorationCount;

        /// <summary>地面布景的世界坐标,供密度与中场簇覆盖核对。</summary>
        public IReadOnlyList<Vector3> SceneryDecorations => _scenery.Decorations;

        /// <summary>当前阶段。</summary>
        public UkiyoWavePhase Phase => _phase;

        /// <summary>预告剩余秒数;只在预告阶段大于 0,可以直接喂给 HUD。</summary>
        public float WarningSeconds => _phase == UkiyoWavePhase.Warning ? _remaining : 0f;

        /// <summary>浪头当前沿波向的投影位置(相对场地中心,米)。</summary>
        public float Front => _front;

        /// <summary>本次横扫的进度 0..1;没有横扫时为 0。</summary>
        public float FrontProgress =>
            _phase == UkiyoWavePhase.Sweeping
                ? Mathf.Clamp01((_front - _frontStart) / Mathf.Max(0.01f, _frontEnd - _frontStart))
                : 0f;

        /// <summary>预告开始时发一次;HUD 与音效在这里接提示。</summary>
        public event Action Warning;

        /// <summary>横扫开始时发一次。</summary>
        public event Action SweepStarted;

        /// <summary>横扫结束(浪尾离场)时发一次。</summary>
        public event Action SweepFinished;

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f))
            {
                return;
            }

            switch (_phase)
            {
                case UkiyoWavePhase.Calm:
                    _remaining -= scaledDelta;
                    if (_remaining <= Lead)
                    {
                        // 长帧也不能吞掉预告:从观察到预告的这一帧起至少再过 2 秒才起浪。
                        _remaining = Mathf.Max(2f, _remaining);
                        EnterWarning();
                    }

                    break;

                case UkiyoWavePhase.Warning:
                    _remaining -= scaledDelta;
                    SetCrestGrowth(1f - Mathf.Clamp01(_remaining / Lead));
                    FlashWarningBand();
                    if (_remaining <= 0f)
                    {
                        _phase = UkiyoWavePhase.Sweeping;
                        _front = _frontStart;
                        ShowWarning(false);
                        SweepStarted?.Invoke();
                    }

                    break;

                case UkiyoWavePhase.Sweeping:
                    Sweep(scaledDelta);
                    break;
            }
        }

        /// <summary>
        /// 这个脚底位置能不能躲开沿 <see cref="WaveDirection"/> 扫来的巨浪:
        /// 高地(高出地面 <see cref="SafeHeight"/>)或逆着波向有房间几何体(礁石、墙、平台侧面)遮挡。
        /// </summary>
        public bool IsShielded(Vector3 feetPosition)
        {
            if (_disposed)
            {
                return false;
            }

            if (feetPosition.y - _room.FloorHeight >= SafeHeight)
            {
                return true;
            }

            var origin = feetPosition + Vector3.up * ReefProbeHeight;
            var distance = _room.Bounds.extents.magnitude * 2f + 4f;
            var count = Physics.RaycastNonAlloc(origin, -_direction, _reefHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (BlocksWave(_reefHits[i].collider))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 这个碰撞体是不是能挡住浪的房间几何体:只有内墙、礁石、平台、坡道算;
        /// 周围墙、地面、角色和布景都不算——浪是从围墙边缘扫进场地的,贴着边界不等于有掩体。
        /// </summary>
        private bool BlocksWave(Collider collider)
        {
            if (!_room.Owns(collider))
            {
                return false;
            }

            var transform = collider.transform;
            foreach (var group in _blockerGroups)
            {
                if (transform.IsChildOf(group))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>把波向直接定到某个水平方向(测试与截图用;游戏里由种子抽取)。</summary>
        public void SelectHeading(Vector3 horizontalDirection)
        {
            ThrowIfDisposed();
            var planar = new Vector3(horizontalDirection.x, 0f, horizontalDirection.z);
            if (planar.sqrMagnitude < 1e-6f)
            {
                throw new ArgumentException("波向必须是水平方向。", nameof(horizontalDirection));
            }

            _direction = planar.normalized;
            _headingIndex = IndexOfCompass(_direction);
            RecomputeSpan();
            RepositionWarnings();
        }

        /// <summary>立刻进入预告阶段(测试与截图用)。</summary>
        public void BeginWarning()
        {
            ThrowIfDisposed();
            if (_phase == UkiyoWavePhase.Sweeping)
            {
                return;
            }

            EnterWarning();
        }

        /// <summary>立刻起浪(测试与截图用):跳过剩余预告,浪头从起点开始推进。</summary>
        public void BeginSweep()
        {
            ThrowIfDisposed();
            _phase = UkiyoWavePhase.Sweeping;
            _front = _frontStart;
            _sweepHits.Clear();
            ShowWarning(false);
            PlaceFront();
            SweepStarted?.Invoke();
        }

        /// <summary>位移入口的接缝:巨浪不修改位移,击退由命中结算给出。</summary>
        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement) => displacement;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_cameraTouched && _boot.MainCamera != null)
            {
                _boot.MainCamera.clearFlags = _oldClearFlags;
                _cameraTouched = false;
            }
            _boot.Displacement.RemoveFilter(this);
            Warning = null;
            SweepStarted = null;
            SweepFinished = null;
            _sweepHits.Clear();

            if (_visualRoot != null)
            {
                RoomObjects.Destroy(_visualRoot);
                _visualRoot = null;
            }

            _frontRoot = null;
            _bodyRoot = null;
            _warnOrange = null;
            _warnRed = null;
            foreach (var owned in _owned)
            {
                RoomObjects.Destroy(owned);
            }

            _owned.Clear();
            _scenery.Dispose();
        }

        private void EnterWarning()
        {
            _phase = UkiyoWavePhase.Warning;
            _remaining = Lead;
            _front = _frontStart;
            ShowWarning(true);
            SetCrestGrowth(0f);
            if (_frontRoot != null)
            {
                _frontRoot.gameObject.SetActive(true);
                PlaceFront();
            }

            Warning?.Invoke();
        }

        private void Sweep(float dt)
        {
            _front = Mathf.Min(_frontEnd, _front + SweepSpeed * dt);

            foreach (var actor in Units())
            {
                var unit = actor.Unit;
                if (unit == null || unit.IsDead || _sweepHits.Contains(unit))
                {
                    continue;
                }

                if (Project(actor.Position) > _front + BandHalf)
                {
                    continue;
                }

                _sweepHits.Add(unit);
                if (IsShielded(actor.Position))
                {
                    continue;
                }

                var result = _boot.Combat.ResolveHit(new HitRequest
                {
                    // 场景伤害没有攻击者;中立阵营对敌我双方都生效。
                    Target = unit,
                    BaseDamage = Damage,
                    Kind = AttackKind.Environment,
                    AttackId = _boot.Combat.Context.NextAttackId(),
                    Knockback = Knock,
                    CanCrit = false,
                }, actor.Center, _direction);

                if (result.Knockback > 0f)
                {
                    Shove(actor, result.Knockback);
                }
            }

            PlaceFront();

            if (_front >= _frontEnd)
            {
                EndSweep();
            }
        }

        private void EndSweep()
        {
            _phase = UkiyoWavePhase.Calm;
            _remaining = Period;
            _headingIndex = (_headingIndex + _rng.NextInt(1, Compass.Length)) % Compass.Length;
            _direction = Compass[_headingIndex];
            RecomputeSpan();
            RepositionWarnings();
            if (_frontRoot != null)
            {
                _frontRoot.gameObject.SetActive(false);
            }

            SweepFinished?.Invoke();
        }

        // 玩家的击退由 PlayerController 的受迫位移处理;敌人没有这个消费者,这里直接把位置推回合法点。
        private void Shove(CombatActor actor, float distance)
        {
            var enemy = actor.GetComponent<EnemyActor>();
            if (enemy == null)
            {
                return;
            }

            var next = actor.Position + _direction * distance;
            enemy.transform.position = _room.NearestValidPosition(next);
        }

        private IEnumerable<CombatActor> Units()
        {
            var player = _boot.Combat.Player;
            if (player != null && player.Unit != null && !player.Unit.IsDead)
            {
                yield return player;
            }

            foreach (var enemy in _boot.Enemies.Enemies)
            {
                if (enemy != null && !enemy.IsDead && enemy.Actor != null)
                {
                    yield return enemy.Actor;
                }
            }
        }

        private float Project(Vector3 position)
        {
            var offset = position - _floorCenter;
            return Vector3.Dot(new Vector3(offset.x, 0f, offset.z), _direction);
        }

        private void RecomputeSpan()
        {
            // 场地矩形在波向上的投影长度:四个角点投影的极差。
            var bounds = _room.Bounds;
            var min = float.MaxValue;
            var max = float.MinValue;
            for (var i = 0; i < 4; i++)
            {
                var corner = new Vector3(
                    i is 0 or 2 ? bounds.min.x : bounds.max.x,
                    0f,
                    i is 0 or 1 ? bounds.min.z : bounds.max.z);
                var projection = Vector3.Dot(corner - _floorCenter, _direction);
                min = Mathf.Min(min, projection);
                max = Mathf.Max(max, projection);
            }

            var span = max - min;
            _frontStart = -span * 0.5f + 0.4f;
            _frontEnd = span * 0.5f + 2.5f;
        }

        private void PlaceFront()
        {
            if (_frontRoot != null)
            {
                _frontRoot.position = _floorCenter + _direction * _front;
            }
        }

        private void RepositionWarnings()
        {
            var yaw = Quaternion.Euler(0f, YawOf(_direction), 0f);
            if (_frontRoot != null)
            {
                _frontRoot.rotation = yaw;
                _frontRoot.position = _floorCenter + _direction * _frontStart;
            }

            if (_warnOrange == null || _warnRed == null)
            {
                return;
            }

            var across = SpanAlong(Perpendicular(_direction)) + 5f;
            var center = _floorCenter + _direction * (-SpanAlong(_direction) * 0.5f + 1.3f);
            center.y = _room.FloorHeight;
            for (var i = 0; i < 2; i++)
            {
                var band = i == 0 ? _warnOrange : _warnRed;
                band.transform.rotation = yaw;
                band.transform.position = center;
                band.transform.localScale = new Vector3(across, WarningCurtainHeight, 1f);
            }
        }

        private static int IndexOfCompass(Vector3 direction)
        {
            var best = 0;
            var bestDot = float.MinValue;
            for (var i = 0; i < Compass.Length; i++)
            {
                var dot = Vector3.Dot(Compass[i], direction);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = i;
                }
            }

            return best;
        }

        private float SpanAlong(Vector3 direction)
        {
            var bounds = _room.Bounds;
            var min = float.MaxValue;
            var max = float.MinValue;
            for (var i = 0; i < 4; i++)
            {
                var corner = new Vector3(
                    i is 0 or 2 ? bounds.min.x : bounds.max.x,
                    0f,
                    i is 0 or 1 ? bounds.min.z : bounds.max.z);
                var projection = Vector3.Dot(corner - _floorCenter, direction);
                min = Mathf.Min(min, projection);
                max = Mathf.Max(max, projection);
            }

            return max - min;
        }

        private static Vector3 Perpendicular(Vector3 direction) => new Vector3(-direction.z, 0f, direction.x);

        private static float YawOf(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        private static Color IndigoDeep() => new Color32(24, 52, 102, 255);
        private static Color IndigoMid() => new Color32(46, 86, 140, 255);
        private static Color IndigoPale() => new Color32(96, 132, 178, 255);
        private static Color FoamWhite() => new Color32(238, 242, 238, 255);

        private void BuildVisuals()
        {
            _visualRoot = new GameObject("Ukiyo Wave");
            _visualRoot.transform.SetParent(_room.PropRoot, false);

            // 浪头:三层叠浪(前高后低)+ 贴着顶边的白色浪沫,沿波向排开。
            _frontRoot = new GameObject("Wave Front").transform;
            _frontRoot.SetParent(_visualRoot.transform, false);
            _bodyRoot = new GameObject("Wave Body").transform;
            _bodyRoot.SetParent(_frontRoot, false);

            var width = SpanAlong(Perpendicular(_direction)) + 5f;
            CreateCurtain("Crest Deep", width, 1.9f, 0.0f, IndigoDeep(), 0f);
            CreateCurtain("Crest Mid", width, 1.45f, 0.35f, IndigoMid(), -1.15f);
            CreateCurtain("Crest Pale", width, 1.0f, 0.7f, IndigoPale(), -2.3f);
            CreateFoam("Wave Foam", width, 1.9f, 0.0f);
            _frontRoot.rotation = Quaternion.Euler(0f, YawOf(_direction), 0f);
            PlaceFront();
            _frontRoot.gameObject.SetActive(false);

            // 预告:起点边缘的警示带,橙红两色闪烁;浪头在预告里逐渐隆起。
            _warnOrange = CreateBand("Wave Warning", WarningOrange, 0.5f);
            _warnRed = CreateBand("Wave Warning Flash", DangerRed, 0.62f);
            RepositionWarnings();
            ShowWarning(false);
        }

        private Transform CreateCurtain(string name, float width, float height, float crestPhase, Color color, float zOffset)
        {
            var mesh = BuildRibbon(width, height, 24, crestPhase, false, 0f);
            var child = new GameObject(name);
            child.transform.SetParent(_bodyRoot, false);
            child.transform.localPosition = new Vector3(0f, 0f, zOffset);
            var filter = child.AddComponent<MeshFilter>();
            filter.mesh = mesh;
            _owned.Add(mesh);
            child.AddComponent<MeshRenderer>().sharedMaterial = CreateMaterial(name + " Material", color, 0.96f);
            return child.transform;
        }

        private Transform CreateFoam(string name, float width, float height, float crestPhase)
        {
            // 浪沫跟着最前层浪峰的起伏走:底边压在峰线下,顶边探出一点白。
            var mesh = BuildRibbon(width, 0f, 24, crestPhase, true, height);
            var child = new GameObject(name);
            child.transform.SetParent(_bodyRoot, false);
            var filter = child.AddComponent<MeshFilter>();
            filter.mesh = mesh;
            _owned.Add(mesh);
            child.AddComponent<MeshRenderer>().sharedMaterial = CreateMaterial(name + " Material", FoamWhite(), 1f);
            return child.transform;
        }

        /// <summary>
        /// 一条竖立的浪带:顶边随正弦起伏,双面渲染,局部 +Z 朝波向前方。
        /// followCrest 为真时底边与顶边都贴着 height 那条峰线(画浪沫用)。
        /// </summary>
        private Mesh BuildRibbon(float width, float height, int segments, float crestPhase, bool followCrest, float crestHeight)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = (t - 0.5f) * width;
                var wave = 0.68f + 0.32f * Mathf.Sin(t * Mathf.PI * 5f + crestPhase * Mathf.PI * 2f);
                float bottom;
                float top;
                if (followCrest)
                {
                    bottom = crestHeight * wave - 0.06f;
                    top = crestHeight * wave + 0.16f;
                }
                else
                {
                    bottom = 0f;
                    top = height * wave;
                }

                vertices.Add(new Vector3(x, bottom, 0f));
                vertices.Add(new Vector3(x, top, 0f));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 2;
                // 正面
                triangles.Add(a);
                triangles.Add(a + 1);
                triangles.Add(a + 3);
                triangles.Add(a);
                triangles.Add(a + 3);
                triangles.Add(a + 2);
                // 背面
                triangles.Add(a);
                triangles.Add(a + 3);
                triangles.Add(a + 1);
                triangles.Add(a);
                triangles.Add(a + 2);
                triangles.Add(a + 3);
            }

            var mesh = new Mesh { name = "Ukiyo Ribbon", vertices = vertices.ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private GameObject CreateBand(string name, Color color, float alpha)
        {
            // 立式帘幕:XY 平面单位矩形,宽高交给 localScale,正背面都不剔除。
            var band = new GameObject(name);
            band.transform.SetParent(_visualRoot.transform, false);
            var vertices = new Vector3[]
            {
                new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
                new Vector3(0.5f, 1f, 0f), new Vector3(-0.5f, 1f, 0f),
            };
            var mesh = new Mesh { name = name + " Mesh", vertices = vertices, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            mesh.RecalculateNormals();
            _owned.Add(mesh);
            band.AddComponent<MeshFilter>().sharedMesh = mesh;
            band.AddComponent<MeshRenderer>().sharedMaterial = CreateMaterial(name + " Material", WithAlpha(color, alpha), 1f);
            return band;
        }

        /// <summary>本世界专属的平透材质:着色器随 Resources 进包,独立包也取得到。
        /// 共享的 CombatVisualKit 走 Shader.Find("Universal Render Pipeline/Unlit"),独立包里取不到会退错色。</summary>
        private Material CreateMaterial(string name, Color color, float alpha)
        {
            var shader = Resources.Load<Shader>("ShardsShaders/UkiyoFlat") ?? Shader.Find("Shards/UkiyoFlat");
            if (shader == null)
            {
                throw new InvalidOperationException("读不到浮世绘平涂着色器 Shards/UkiyoFlat。");
            }

            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", WithAlpha(color, alpha));
            _owned.Add(material);
            return material;
        }

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private void ShowWarning(bool visible)
        {
            if (_warnOrange == null || _warnRed == null)
            {
                return;
            }

            _warnOrange.SetActive(visible);
            _warnRed.SetActive(false);
        }

        private void FlashWarningBand()
        {
            if (_warnOrange == null || _phase != UkiyoWavePhase.Warning)
            {
                return;
            }

            // 越接近起浪闪得越急:红橙两色交替,不改材质颜色,避免着色器属性差异。
            var urgency = 1f - Mathf.Clamp01(_remaining / Lead);
            var frequency = 5f + 7f * urgency;
            var flash = Mathf.Sin(Time.unscaledTime * frequency) > 0.25f;
            _warnOrange.SetActive(!flash);
            _warnRed.SetActive(flash);
        }

        private void SetCrestGrowth(float growth)
        {
            if (_bodyRoot != null)
            {
                _bodyRoot.localScale = new Vector3(1f, Mathf.Lerp(0.25f, 1f, growth), 1f);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(UkiyoWave));
            }
        }
    }
}
