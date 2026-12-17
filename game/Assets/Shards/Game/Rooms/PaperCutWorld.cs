using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Game.Boot;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 剪纸世界的专属规则「分层」(shard-worlds"剪纸世界")。
    /// 房间由前、中、后数张纸景叠成:近战攻击只能命中与攻击者同一张纸上的目标,远程攻击可以穿层命中;
    /// 层按房间模板的纸面区域划分(<see cref="PaperCutLayouts"/>),角色经折线上的镂空纸门换层。
    /// 规则对玩家和敌人在命中结算的同一处生效(BeforeHitEvent),双方利用机会对等;
    /// 异层挥砍落空时在被攻击者身上迸出纸屑,每个单位头顶挂一枚当前层的菱形纸标。
    /// </summary>
    public sealed class PaperCutWorld : IDisposable
    {
        private const string TagRootName = "Paper Layer Tags";
        private const int MaxScraps = 60;

        /// <summary>纸纹水彩纸的米制周期：世界空间取样，×1 与 ×5 相同，放大后纸纹不变粗。</summary>
        public const float GroundPatternWashScale = PaperCutScenery.PaperWashScale;

        /// <summary>地面剪纸碎屑的面积密度（片/平方米）。</summary>
        public const float ScatterDensityPerSquareMetre = PaperCutScenery.ScatterDensityPerSquareMetre;

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly PaperCutLayerPlan _plan;
        private readonly PaperCutScenery _scenery;
        private readonly CombatEventBus _bus;
        private readonly Dictionary<CombatActor, GameObject> _tags = new Dictionary<CombatActor, GameObject>();
        private readonly List<Scrap> _scraps = new List<Scrap>();
        private readonly Rng _random = new Rng(unchecked(PaperCutLayouts.SeedOf("paper-cut-scrap")));
        private GameObject _tagRoot;
        private float _time;
        private bool _disposed;

        public PaperCutWorld(GameBootstrap boot, Room room)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _plan = PaperCutLayouts.For(room.TemplateId, room.ScaleFactor);
            _scenery = new PaperCutScenery(room, boot.Rendering.PaperNoise, MidfieldClustersOf(boot, room));
            _bus = boot.Combat.Bus;
            _bus.Subscribe<BeforeHitEvent>(OnBeforeHit, this);

            _tagRoot = new GameObject(TagRootName);
            _tagRoot.transform.SetParent(room.PropRoot, false);
        }

        internal PaperCutScenery Scenery => _scenery;

        // 核心层只在战斗房按面积生成中场掩体簇；这里只取与当前房间同一放大比例且确实已放大的模板数据，
        // 未放大房间(比例 1)或找不到模板时没有簇可装饰。
        private static IReadOnlyList<Vector2> MidfieldClustersOf(GameBootstrap boot, Room room)
        {
            if (boot.RoomTemplates != null
                && boot.RoomTemplates.Find(room.TemplateId) is LayoutRoomTemplate template
                && template.Layout.ScaleFactor > 1f
                && Mathf.Approximately(template.Layout.ScaleFactor, room.ScaleFactor)
                && template.Layout.MidfieldClusters.Count > 0)
            {
                return template.Layout.MidfieldClusters;
            }

            return System.Array.Empty<Vector2>();
        }

        /// <summary>铺好的纸面数量(测试与布景核对用)。</summary>
        public int SheetCount => _scenery != null ? _scenery.SheetCount : 0;

        /// <summary>铺在地面上的剪纸碎屑数量（按场地面积密度换算的布景密度）。</summary>
        public int ScatterCount => _scenery != null ? _scenery.ScatterCount : 0;

        /// <summary>围墙外三圈剪纸天际线的块数（按周长换算）。</summary>
        public int SkylineCount => _scenery != null ? _scenery.SkylineCount : 0;

        /// <summary>折线上纸门架的数量。</summary>
        public int GateCount => _scenery != null ? _scenery.GateCount : 0;

        /// <summary>中场掩体簇旁已摆上团花与纸灯柱的簇数。</summary>
        public int DressedClusterCount => _scenery != null ? _scenery.DressedClusterCount : 0;

        /// <summary>被分层规则拦下的异层近战命中次数。</summary>
        public int CrossLayerCancels { get; private set; }

        /// <summary>穿过纸层命中的远程攻击次数(规则放行,计数供验证)。</summary>
        public int CrossLayerRangedHits { get; private set; }

        /// <summary>场上还活着的纸屑数。</summary>
        public int ScrapCount => _scraps.Count;

        /// <summary>已挂层标的单位数。</summary>
        public int TagCount => _tags.Count;

        /// <summary>世界坐标处的纸层号。</summary>
        public int LayerOf(Vector3 worldPosition)
        {
            return _plan.LayerAt(worldPosition, _room.Origin);
        }

        /// <summary>战斗单位所在的纸层号;没有场景实体的规则核心单位按最底层算。</summary>
        public int LayerOf(CombatUnit unit)
        {
            if (unit == null)
            {
                return 0;
            }

            var actor = CombatWorld.ActorOf(unit);
            return actor != null ? LayerOf(actor.Position) : 0;
        }

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f))
            {
                return;
            }

            _time += scaledDelta;
            UpdateTags();
            UpdateScraps(scaledDelta);
        }

        private void OnBeforeHit(BeforeHitEvent evt)
        {
            if (_disposed || evt == null)
            {
                return;
            }

            var hit = evt.Hit;
            if (hit?.Target == null || !InRoom(hit.Target))
            {
                return;
            }

            var targetLayer = LayerOf(hit.Target);
            if (hit.Kind == AttackKind.Melee)
            {
                if (hit.Attacker == null || (hit.Attacker != null && !InRoom(hit.Attacker)))
                {
                    // 没有场景实体或来自别的房间的 melee 不按本房间的层拦截。
                    return;
                }

                if (LayerOf(hit.Attacker) == targetLayer)
                {
                    return;
                }

                // 异层挥砍落空:命中不产生任何效果,并在目标身上迸出纸屑。
                evt.Cancel = true;
                CrossLayerCancels++;
                var target = CombatWorld.ActorOf(hit.Target);
                if (target != null)
                {
                    BurstScraps(target.Center);
                }
            }
            else if (hit.Kind == AttackKind.Ranged && hit.Attacker != null && InRoom(hit.Attacker)
                && LayerOf(hit.Attacker) != targetLayer)
            {
                // 远程穿层可中:不拦截,只记录穿层命中。
                CrossLayerRangedHits++;
            }
        }

        private bool InRoom(CombatUnit unit)
        {
            var actor = CombatWorld.ActorOf(unit);
            return actor != null && InRoomBounds(actor.Position);
        }

        /// <summary>位置是否在本房间可活动范围(外扩 2 米)内:别的房间的单位不参与本房间的层判定。</summary>
        private bool InRoomBounds(Vector3 position)
        {
            var bounds = _room.Bounds;
            return position.x >= bounds.min.x - 2f && position.x <= bounds.max.x + 2f
                && position.y >= bounds.min.y - 2f && position.y <= bounds.max.y + 2f
                && position.z >= bounds.min.z - 2f && position.z <= bounds.max.z + 2f;
        }

        // 每个场上单位头顶一枚菱形纸标:水平一片、竖直一片,俯视与侧视都读得出它在哪一层。
        private void UpdateTags()
        {
            var actors = _boot.Combat.Actors;
            for (var i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                if (actor == null || actor.IsDead || !InRoomBounds(actor.Position))
                {
                    continue;
                }

                if (!_tags.TryGetValue(actor, out var tag) || tag == null)
                {
                    tag = CreateTag();
                    _tags.Add(actor, tag);
                }

                var layer = LayerOf(actor.Position);
                tag.transform.localPosition = actor.Position - _room.Origin
                    + Vector3.up * (2.9f + 0.05f * Mathf.Sin(_time * 2.4f + i));
                var material = _scenery.TagMaterial(layer);
                foreach (var renderer in tag.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterial = material;
                }
            }

            // 阵亡单位的纸标收起,不参与可读性。
            foreach (var pair in _tags)
            {
                if (pair.Key == null || pair.Key.IsDead)
                {
                    if (pair.Value != null)
                    {
                        pair.Value.SetActive(false);
                    }
                }
            }
        }

        private GameObject CreateTag()
        {
            var tag = new GameObject("Layer Tag");
            tag.transform.SetParent(_tagRoot.transform, false);
            var horizontal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            horizontal.name = "Plate";
            DestroyCollider(horizontal);
            horizontal.transform.SetParent(tag.transform, false);
            horizontal.transform.localPosition = Vector3.zero;
            horizontal.transform.localScale = new Vector3(0.62f, 0.05f, 0.62f);
            horizontal.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            var vertical = GameObject.CreatePrimitive(PrimitiveType.Cube);
            vertical.name = "Sail";
            DestroyCollider(vertical);
            vertical.transform.SetParent(tag.transform, false);
            vertical.transform.localPosition = Vector3.zero;
            vertical.transform.localScale = new Vector3(0.52f, 0.52f, 0.05f);
            vertical.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            foreach (var renderer in tag.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return tag;
        }

        private static void DestroyCollider(GameObject target)
        {
            var collider = target.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.Destroy(collider);
            }
        }

        // 异层落空的纸屑:一小把碎纸从目标身上迸出,缓慢飘落后消失。
        private void BurstScraps(Vector3 point)
        {
            for (var i = 0; i < 6; i++)
            {
                while (_scraps.Count >= MaxScraps)
                {
                    var oldest = _scraps[0];
                    if (oldest.Go != null)
                    {
                        UnityEngine.Object.Destroy(oldest.Go);
                    }

                    _scraps.RemoveAt(0);
                }

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Paper Scrap";
                DestroyCollider(go);
                go.transform.SetParent(_tagRoot.transform, false);
                go.transform.localPosition = point - _room.Origin + new Vector3(
                    _random.NextFloat(-0.15f, 0.15f), _random.NextFloat(-0.1f, 0.25f), _random.NextFloat(-0.15f, 0.15f));
                go.transform.localScale = Vector3.one * _random.NextFloat(0.08f, 0.16f);

                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = _scenery.ScrapMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                var direction = new Vector3(
                    _random.NextFloat(-1f, 1f), _random.NextFloat(0.2f, 1f), _random.NextFloat(-1f, 1f)).normalized;
                _scraps.Add(new Scrap
                {
                    Go = go,
                    Velocity = direction * _random.NextFloat(1.6f, 3f),
                    Spin = new Vector3(
                        _random.NextFloat(-6f, 6f), _random.NextFloat(-6f, 6f), _random.NextFloat(-6f, 6f)),
                    Life = _random.NextFloat(0.55f, 0.8f),
                });
            }
        }

        private void UpdateScraps(float dt)
        {
            for (var i = _scraps.Count - 1; i >= 0; i--)
            {
                var scrap = _scraps[i];
                scrap.Life -= dt;
                if (scrap.Life <= 0f || scrap.Go == null)
                {
                    if (scrap.Go != null)
                    {
                        UnityEngine.Object.Destroy(scrap.Go);
                    }

                    _scraps.RemoveAt(i);
                    continue;
                }

                // 纸屑下落慢、阻力大:飘而不是砸。
                scrap.Velocity.y -= 5.5f * dt;
                scrap.Velocity *= 1f - 1.4f * dt;
                scrap.Go.transform.localPosition += scrap.Velocity * dt;
                scrap.Go.transform.localRotation *= Quaternion.Euler(scrap.Spin * dt);
                _scraps[i] = scrap;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _bus.UnsubscribeSource(this);
            for (var i = 0; i < _scraps.Count; i++)
            {
                if (_scraps[i].Go != null)
                {
                    UnityEngine.Object.Destroy(_scraps[i].Go);
                }
            }

            _scraps.Clear();
            foreach (var pair in _tags)
            {
                if (pair.Value != null)
                {
                    UnityEngine.Object.Destroy(pair.Value);
                }
            }

            _tags.Clear();
            if (_tagRoot != null)
            {
                _tagRoot.SetActive(false);
                RoomObjects.Destroy(_tagRoot);
                _tagRoot = null;
            }

            _scenery.Dispose();
        }

        private struct Scrap
        {
            public GameObject Go;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float Life;
        }
    }
}
