using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Player;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 飘带灵(shard-worlds 规格"敦煌壁画世界"的原生敌人):贴着洞窟地面滑翔的飘带之灵。
    /// 平时悬浮在离地约 1.5 米的高度缓缓游动,蓄力出手时落到地面;隔一段时间朝玩家来一次滑翔突进。
    /// 悬空滑翔时 <see cref="Gliding"/> 为真,敦煌世界的空中伤害加成对它的出手生效。
    /// 视觉:头顶金光、身上朱砂披帛、三条随行飘带;材质自持,随敌人销毁。
    /// </summary>
    public sealed class DunhuangRibbonSpirit : MonoBehaviour
    {
        private const float HoverHeight = 1.55f;
        private const float BobAmplitude = 0.18f;
        private const float StrikeHeight = 0.12f;
        private const float HoverLerp = 6f;
        private const float SurgeSpeed = 4.2f;
        private const float SurgeSeconds = 0.55f;
        private const float SurgeMinDistance = 3.5f;
        private const float SurgeCooldownMin = 2.2f;
        private const float SurgeCooldownMax = 3.8f;
        private const float ProbeInterval = 0.35f;

        private readonly List<Transform> _ribbonPivots = new List<Transform>();
        private readonly List<Object> _owned = new List<Object>();
        private EnemyActor _actor;
        private Transform _player;
        private float _groundY;
        private float _probeRemaining;
        private float _surgeRemaining;
        private float _nextSurge;
        private float _phase;
        private Vector3 _surgeDirection;

        /// <summary>是否在滑翔(悬空)。空中伤害加成看这个。</summary>
        public bool Gliding { get; private set; }

        public EnemyActor Actor => _actor;

        public void Attach(EnemyActor actor)
        {
            _actor = actor;
            _phase = Random.value * Mathf.PI * 2f;
            _nextSurge = Time.time + Random.Range(SurgeCooldownMin, SurgeCooldownMax);
            var boot = GetComponentInParent<GameBootstrap>();
            if (boot != null) BuildVisuals(boot.Rendering?.PaperNoise);
        }

        private void BuildVisuals(Texture grain)
        {
            Material Pigment(string name, Color color)
            {
                var recipe = new WatercolorRecipe
                {
                    BaseColor = color,
                    WashColor = Color.Lerp(color, new Color(0.12f, 0.1f, 0.09f), 0.3f),
                    ColorVariation = 0.5f,
                    WashScale = 2.5f,
                    WashStrength = 0.12f,
                    ShadowTint = new Color(0.55f, 0.58f, 0.8f),
                    DistanceWash = 0f,
                };
                var material = grain != null ? recipe.CreateMaterial(grain) : recipe.CreateMaterial(null);
                material.name = "Dunhuang Spirit " + name;
                _owned.Add(material);
                return material;
            }

            // 头顶金光:一枚压扁的圆柱。
            var halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            halo.name = "Spirit Halo";
            halo.transform.SetParent(transform, false);
            halo.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            halo.transform.localScale = new Vector3(0.62f, 0.03f, 0.62f);
            Object.DestroyImmediate(halo.GetComponent<Collider>());
            halo.GetComponent<Renderer>().sharedMaterial = Pigment("Halo", new Color32(222, 176, 92, 255));

            // 身上披帛:斜跨身体的朱砂细条。
            var sash = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sash.name = "Spirit Sash";
            sash.transform.SetParent(transform, false);
            sash.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            sash.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);
            sash.transform.localScale = new Vector3(0.16f, 0.9f, 1.05f);
            Object.DestroyImmediate(sash.GetComponent<Collider>());
            sash.GetComponent<Renderer>().sharedMaterial = Pigment("Sash", new Color32(176, 72, 54, 255));

            // 三条随行飘带:各挂在一个可摆动的支点下,向后拖出长条。
            var colors = new[]
            {
                new Color32(66, 104, 156, 255),
                new Color32(238, 230, 208, 255),
                new Color32(100, 140, 86, 255),
            };
            for (var i = 0; i < 3; i++)
            {
                var pivot = new GameObject("Spirit Ribbon " + (i + 1));
                pivot.transform.SetParent(transform, false);
                pivot.transform.localPosition = new Vector3((i - 1) * 0.3f, 1.25f, -0.25f);
                var tail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tail.name = "Spirit Ribbon Tail";
                tail.transform.SetParent(pivot.transform, false);
                tail.transform.localPosition = new Vector3(0f, 0f, -0.85f);
                tail.transform.localScale = new Vector3(0.1f, 0.04f, 1.7f);
                Object.DestroyImmediate(tail.GetComponent<Collider>());
                tail.GetComponent<Renderer>().sharedMaterial = Pigment("Ribbon" + i, colors[i]);
                _ribbonPivots.Add(pivot.transform);
            }
        }

        private void Update()
        {
            if (_actor == null || _actor.IsDead)
            {
                Gliding = false;
                return;
            }

            var dt = Time.deltaTime;
            if (_player == null || !_player)
            {
                var go = GameObject.FindGameObjectWithTag(PlayerFactory.PlayerTag);
                _player = go != null ? go.transform : null;
            }

            _probeRemaining -= dt;
            if (_probeRemaining <= 0f)
            {
                _probeRemaining = ProbeInterval;
                ProbeGround();
            }

            var committed = _actor.IsCommitted;
            var target = _groundY + (committed ? StrikeHeight : HoverHeight + BobAmplitude * Mathf.Sin(Time.time * 1.8f + _phase));
            var position = transform.position;
            position.y = Mathf.MoveTowards(position.y, target, HoverLerp * dt);

            // 滑翔突进:离玩家还远、路径无遮挡时,贴地一掠而过。
            if (!committed && _player != null && Time.time >= _nextSurge)
            {
                var toPlayer = _player.position - position;
                toPlayer.y = 0f;
                // 用贴近地面/掩体厚度的视线判断能否滑翔突进：低掩体也要挡住落点，避免冲到掩体顶上落进没有导航网格的区域。
                if (toPlayer.magnitude >= SurgeMinDistance && PathClear(position + Vector3.up * 0.35f, _player.position + Vector3.up * 0.35f))
                {
                    _surgeRemaining = SurgeSeconds;
                    _surgeDirection = toPlayer.normalized;
                }
                _nextSurge = Time.time + Random.Range(SurgeCooldownMin, SurgeCooldownMax);
            }
            if (_surgeRemaining > 0f)
            {
                // 滑翔突进的落点也必须落在导航网格上：不让飘带灵掠到低掩体顶上，落地后变成与主区域不连通的孤立点。
                var next = position + _surgeDirection * (SurgeSpeed * dt);
                var probe = new Vector3(next.x, _groundY + 0.1f, next.z);
                if (UnityEngine.AI.NavMesh.SamplePosition(probe, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas)
                    && new Vector2(hit.position.x - next.x, hit.position.z - next.z).magnitude <= 0.35f)
                {
                    position = next;
                    _surgeRemaining -= dt;
                }
                else
                {
                    _surgeRemaining = 0f;
                }
            }
            transform.position = position;

            for (var i = 0; i < _ribbonPivots.Count; i++)
            {
                var pivot = _ribbonPivots[i];
                if (pivot == null) continue;
                var t = Time.time * 2.2f + _phase + i * 2.1f;
                pivot.localRotation = Quaternion.Euler(Mathf.Sin(t) * 16f, Mathf.Sin(t * 0.63f + 1.3f) * 12f, Mathf.Sin(t * 0.41f + 2.6f) * 9f);
            }

            Gliding = !committed && transform.position.y - _groundY > 0.7f;
        }

        private void ProbeGround()
        {
            var hits = new RaycastHit[8];
            var origin = transform.position + Vector3.up * 2.5f;
            var count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (hits[i].collider != null && !hits[i].collider.gameObject.transform.IsChildOf(transform) && hits[i].collider.transform != transform)
                {
                    _groundY = hits[i].point.y;
                    return;
                }
            }
        }

        /// <summary>从自己胸口到玩家的直线有没有被关卡几何挡住(自己与玩家不算)。</summary>
        private bool PathClear(Vector3 from, Vector3 to)
        {
            var offset = to - from;
            var distance = offset.magnitude;
            if (distance < 1e-3f) return true;
            var hits = new RaycastHit[12];
            var count = Physics.RaycastNonAlloc(from, offset / distance, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var go = hits[i].collider != null ? hits[i].collider.gameObject : null;
                if (go == null || go == gameObject) continue;
                if (go.transform.IsChildOf(transform)) continue;
                if (go.CompareTag(PlayerFactory.PlayerTag)) continue;
                if (hits[i].distance < distance - 0.8f) return false;
            }
            return true;
        }

        private void OnDestroy()
        {
            foreach (var asset in _owned) Object.Destroy(asset);
            _owned.Clear();
            _ribbonPivots.Clear();
        }
    }
}
