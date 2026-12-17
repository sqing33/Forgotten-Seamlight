using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Movement;
using Shards.Game.Enemies;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 彩色玻璃世界的光路规则(W05 铅条透光):
    /// 彩窗投出光带,棱镜反射;站在暗处(不在任何光带照射半径与高度带内)的单位在世界结算阶段
    /// 受到的伤害乘以 <see cref="DarkFactor"/>,转镜把光照回去即恢复全额。
    /// 棱镜哨兵会抢在玩家前面走到棱镜旁转镜,把厅里弄暗。
    /// 离房 Dispose:退订事件、注销棱镜交互、销毁全部场景视觉,不留残留。
    /// </summary>
    public sealed class StainedGlassWorld : IWorldRule
    {
        /// <summary>本世界独占敌人的 id,与 enemies.json 一致。</summary>
        public const string SentinelId = "enemy.prism_sentinel";

        /// <summary>暗处承伤系数。</summary>
        public const float DarkFactor = 0.55f;

        /// <summary>光带照射的水平半径(米)。</summary>
        public const float IlluminationRadius = 0.9f;

        /// <summary>光带照射的高度带(米):单位中心高出光束太多(跳到光带之上)不算照到。</summary>
        public const float IlluminationHeightBand = 1.1f;

        /// <summary>哨兵多远以内会去转镜。</summary>
        public const float SentinelReach = 2.4f;

        /// <summary>同一面棱镜被哨兵转动的冷却(秒)。</summary>
        public const float SentinelCooldown = 6f;

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly StainedGlassFixture _fixture;
        private readonly StainedGlassScenery _scenery;
        private readonly List<StainedGlassBeamSegment> _segments = new List<StainedGlassBeamSegment>();
        private readonly List<EnemyActor> _sentinels = new List<EnemyActor>();
        private readonly List<float> _mirrorCooldown = new List<float>();
        private readonly Rng _rng;
        private bool _disposed;

        /// <summary>棱镜被转动(玩家或哨兵);参数是棱镜序号。</summary>
        public event Action<int> MirrorTurned;

        public float BeamHeight => _fixture.BeamHeight;
        public IReadOnlyList<StainedGlassBeamSegment> Segments => _segments;
        public int MirrorCount => _fixture.Mirrors.Count;
        public bool IsDisposed => _disposed;
        public StainedGlassScenery Scenery => _scenery;

        public StainedGlassWorld(GameBootstrap boot, Room room, ulong seed)
            : this(boot, room, seed, StainedGlassLayouts.FixtureOf(room.TemplateId))
        {
        }

        public StainedGlassWorld(GameBootstrap boot, Room room, ulong seed, StainedGlassFixture fixture)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _fixture = fixture ?? throw new ArgumentNullException(nameof(fixture));
            _rng = new Rng(seed);
            StainedGlassContent.EnsureInstalled(boot);

            for (var i = 0; i < _fixture.Mirrors.Count; i++)
            {
                _mirrorCooldown.Add(0f);
            }

            _scenery = new StainedGlassScenery(room, boot.Interactions, _fixture, boot.Rendering.PaperNoise, RotateMirror);
            _boot.Combat.Bus.Subscribe<DamageStageEvent>(OnDamageStage, this);
            _boot.Enemies.Spawned += OnSpawned;
            Recompute();
        }

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f))
            {
                return;
            }

            _scenery.UpdateMirrors(scaledDelta);
            for (var i = 0; i < _mirrorCooldown.Count; i++)
            {
                _mirrorCooldown[i] = Mathf.Max(0f, _mirrorCooldown[i] - scaledDelta);
            }

            TurnMirrorsViaSentinels();
        }

        /// <summary>把第 index 面棱镜转 deltaDegrees,重算光路并刷新视觉。</summary>
        public void RotateMirror(int index, float deltaDegrees)
        {
            if (_disposed || index < 0 || index >= _fixture.Mirrors.Count)
            {
                return;
            }

            var mirror = _fixture.Mirrors[index];
            mirror.YawDegrees = ((mirror.YawDegrees + deltaDegrees) % 360f + 360f) % 360f;
            _scenery.PlayMirrorTurn(index, deltaDegrees);
            Recompute();
            MirrorTurned?.Invoke(index);
        }

        public float MirrorYaw(int index) => index >= 0 && index < _fixture.Mirrors.Count ? _fixture.Mirrors[index].YawDegrees : float.NaN;

        /// <summary>第 index 面棱镜的世界坐标(XZ);越界返回零点。</summary>
        public Vector2 MirrorPosition(int index) => index >= 0 && index < _fixture.Mirrors.Count ? _fixture.Mirrors[index].Position : Vector2.zero;

        /// <summary>世界坐标的中心点(胸口)是否站在光里。</summary>
        public bool IsIlluminated(Vector3 center)
        {
            if (_disposed)
            {
                return false;
            }

            if (Mathf.Abs(center.y - _fixture.BeamHeight) > IlluminationHeightBand)
            {
                return false;
            }

            return StainedGlassLightPath.IsIlluminated(_segments, new Vector2(center.x, center.z), IlluminationRadius);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _boot.Combat.Bus.UnsubscribeSource(this);
            _boot.Enemies.Spawned -= OnSpawned;
            _sentinels.Clear();
            _scenery.Dispose();
            _segments.Clear();
            MirrorTurned = null;
        }

        private void Recompute()
        {
            _segments.Clear();
            var layout = StainedGlassLayouts.LayoutOf(_room.TemplateId);
            var obstacles = layout != null ? BuildObstacles(layout) : new List<StainedGlassObstacle>();
            if (layout == null)
            {
                Debug.LogWarning($"[Shards][Glass] {_room.TemplateId} 不在彩色玻璃模板源里,光路只被场地边界与棱镜挡。");
            }

            var half = _room.Bounds.extents;
            // 光路最长行程按房间水平比例换算：放大 ×5 后从窗到对面墙的单段就可能超过 200 米，不能沿用未放大的 260 米上限。
            var scale = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
            _segments.AddRange(StainedGlassLightPath.Solve(_fixture.Emitters, _fixture.Mirrors, obstacles, half.x, half.z, _fixture.BeamHeight,
                StainedGlassLightPath.MaxLength * scale));
            _scenery.ShowBeams(_segments, _fixture.BeamHeight);
        }

        private static List<StainedGlassObstacle> BuildObstacles(RoomLayout layout)
        {
            var obstacles = new List<StainedGlassObstacle>();
            void Add(IReadOnlyList<RoomBox> boxes, float baseHeight)
            {
                foreach (var box in boxes)
                {
                    obstacles.Add(new StainedGlassObstacle
                    {
                        Center = box.Center, Size = box.Size, Yaw = box.Yaw,
                        Base = baseHeight + box.Base, Top = baseHeight + box.Top,
                    });
                }
            }

            Add(layout.Walls, 0f);
            Add(layout.Cover, 0f);
            Add(layout.Platforms, 0f);
            foreach (var ramp in layout.Ramps)
            {
                obstacles.Add(new StainedGlassObstacle
                {
                    Center = ramp.Center, Size = ramp.Size, Yaw = ramp.Yaw,
                    Base = ramp.Base, Top = ramp.Top,
                });
            }

            return obstacles;
        }

        /// <summary>光路下的世界恒直:位移原样通过,不做过滤。</summary>
        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
            => displacement;

        private void OnDamageStage(DamageStageEvent evt)
        {
            if (_disposed || evt.Stage != DamageStage.World)
            {
                return;
            }

            var hit = evt.Context.Hit;
            if (hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment)
            {
                return;
            }

            var actor = CombatWorld.ActorOf(evt.Context.Target);
            if (actor == null || IsIlluminated(actor.Center))
            {
                return; // 站在光里(或找不到位置):全额伤害。
            }

            evt.Context.Amount *= DarkFactor;
        }

        private void OnSpawned(EnemyActor enemy)
        {
            if (_disposed || enemy == null)
            {
                return;
            }

            if (enemy.Def != null && enemy.Def.Id == SentinelId)
            {
                _sentinels.Add(enemy);
                _scenery.DressPrismSentinel(enemy);
            }
        }

        private void TurnMirrorsViaSentinels()
        {
            for (var i = _sentinels.Count - 1; i >= 0; i--)
            {
                var sentinel = _sentinels[i];
                if (sentinel == null || sentinel.IsDead)
                {
                    _sentinels.RemoveAt(i);
                    continue;
                }

                var nearest = -1;
                var best = SentinelReach * SentinelReach;
                for (var m = 0; m < _fixture.Mirrors.Count; m++)
                {
                    if (_mirrorCooldown[m] > 0f)
                    {
                        continue;
                    }

                    var mirrorWorld = _room.Origin + new Vector3(_fixture.Mirrors[m].Position.x, 0f, _fixture.Mirrors[m].Position.y);
                    var offset = sentinel.Position - mirrorWorld;
                    offset.y = 0f;
                    var distance = offset.sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        nearest = m;
                    }
                }

                if (nearest >= 0)
                {
                    _mirrorCooldown[nearest] = SentinelCooldown;
                    RotateMirror(nearest, 45f);
                }
            }
        }
    }
}
