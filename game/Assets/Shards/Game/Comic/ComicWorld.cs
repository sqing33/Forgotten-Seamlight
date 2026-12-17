using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的专属规则:拟声字(规格 W06,world-traversal"可利用的场景规则")。
    ///
    /// 造字:任何一方打出暴击、连击终结段、专属/武器技能这类重击,命中点砸出一个"实字"。
    /// 挡弹:实字带着碰撞盒立在场地上,投射物扫到它就消失(HitScenery)。
    /// 击飞:实字再被投射物打到、或被附近任何一次攻击的生效冲击波掀到,就沿来向飞出去;
    /// 飞行沿途撞到的每个战斗单位(敌我都有)各挨一次环境伤害,记名在击飞者身上。
    /// 收字:实字立满一定时间自己淡出;同屏最多存字上限,超出的先淡出最老的。
    ///
    /// 生命周期挂在房间上:离房时由持有者 Dispose,订阅全部退掉、字与飘字全部销毁,不留场景状态。
    /// 风场那套位移过滤在这里用不上,Filter 原样放行。
    /// </summary>
    public sealed class ComicWorld : IWorldRule
    {
        /// <summary>重拳怪的敌人 id:它的每一次命中都造字(世界的招牌敌人)。</summary>
        public const string HeavyPuncherId = "enemy.comic_heavypunch";

        /// <summary>同屏实字上限。</summary>
        public const int MaxLetters = 6;

        /// <summary>实字落地后多久淡出(秒)。</summary>
        public const float LetterLifetime = 9f;

        /// <summary>两次造字之间的最小间隔(秒)。</summary>
        public const float ForgeCooldown = 0.22f;

        /// <summary>实字飞行撞伤(点伤害)。</summary>
        public const float ImpactDamage = 14f;

        /// <summary>攻击进入生效窗口时,把多近的字掀飞(米)。</summary>
        public const float ShockwaveRadius = 2.4f;

        /// <summary>两次飘字之间的最小间隔(秒)。</summary>
        public const float PopupCooldown = 0.12f;

        private const int PopupPoolSize = 10;
        private const float PopupLifetime = 0.8f;

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly CombatEventBus _bus;
        private readonly ProjectileSystem _shots;
        private readonly ComicScenery _scenery;
        private readonly List<ComicLetter> _letters = new List<ComicLetter>();
        private readonly List<Popup> _popups = new List<Popup>();
        private readonly HashSet<long> _forged = new HashSet<long>();
        private readonly Dictionary<Color, Material> _flatMaterials = new Dictionary<Color, Material>();
        private Material _outlineMaterial;
        private float _forgeCooldown;
        private float _popupCooldown;
        private int _cursor;
        private bool _disposed;

        public ComicWorld(GameBootstrap boot, Room room)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _bus = boot.Combat.Bus;
            _shots = boot.Projectiles;
            _scenery = new ComicScenery(room, boot.Rendering.PaperNoise, boot.MainCamera, MidfieldClustersOf(boot, room));
            _bus.Subscribe<AfterHitEvent>(OnAfterHit, this);
            _bus.Subscribe<AttackPhaseChangedEvent>(OnAttackPhase, this);
            _shots.Despawned += OnDespawned;
        }

        private static IReadOnlyList<Vector2> MidfieldClustersOf(GameBootstrap boot, Room room)
        {
            if (room == null || room.ScaleFactor <= 1.01f || boot.RoomTemplates == null || string.IsNullOrEmpty(room.TemplateId))
            {
                return null;
            }

            return boot.RoomTemplates.Find(room.TemplateId) is LayoutRoomTemplate template
                ? template.Layout.MidfieldClusters
                : null;
        }

        /// <summary>字与飘字都挂在房间的道具根下,随房间一起清理。</summary>
        public Transform PropParent => _room.PropRoot;

        /// <summary>场外背景画格板数量(按周长)。</summary>
        public int PanelCount => _scenery.PanelCount;

        /// <summary>地面印渍数量(按面积)。</summary>
        public int BlotchCount => _scenery.BlotchCount;

        /// <summary>地面半调网点色块数量(按面积)。</summary>
        public int PrintPatchCount => _scenery.PrintPatchCount;

        /// <summary>地面墨线数量(按面积)。</summary>
        public int InkLineCount => _scenery.InkLineCount;

        /// <summary>地面漫画分格框数量(按面积)。</summary>
        public int FrameCount => _scenery.FrameCount;

        /// <summary>沿墙标题框数量(按周长)。</summary>
        public int CaptionBoxCount => _scenery.CaptionBoxCount;

        /// <summary>复用核心层中场簇铺下的半调标记数量。</summary>
        public int MidfieldClusterCount => _scenery.MidfieldClusterCount;

        /// <summary>中场簇周围摆下的布景件数(含标记与速度线)。</summary>
        public int MidfieldDressingCount => _scenery.MidfieldDressingCount;

        /// <summary>地面布景总数(色块 + 墨线 + 分格框 + 标题框 + 印渍 + 中场标记站点)。</summary>
        public int GroundDecalCount => _scenery.GroundDecalCount;

        /// <summary>按场地尺寸预期的背景画格板数量。</summary>
        public static int ExpectedPanels(float roomScale) => ComicScenery.ExpectedPanels(roomScale);

        /// <summary>按场地尺寸预期的地面印渍数量。</summary>
        public static int ExpectedBlotches(float roomScale) => ComicScenery.ExpectedBlotches(roomScale);

        /// <summary>按场地面积预期的半调色块数量。</summary>
        public static int ExpectedPrintPatches(float width, float depth) => ComicScenery.ExpectedPrintPatches(width, depth);

        /// <summary>按场地面积预期的地面墨线数量。</summary>
        public static int ExpectedInkLines(float width, float depth) => ComicScenery.ExpectedInkLines(width, depth);

        /// <summary>按场地面积预期的地面分格框数量。</summary>
        public static int ExpectedFrames(float width, float depth) => ComicScenery.ExpectedFrames(width, depth);

        /// <summary>按房间比例预期的沿墙标题框数量。</summary>
        public static int ExpectedCaptionBoxes(float roomScale) => ComicScenery.ExpectedCaptionBoxes(roomScale);

        /// <summary>离给定世界坐标最近的室内地面布景水平距离(米)。</summary>
        public float NearestSceneryDistance(Vector3 worldPosition) => _scenery.NearestSceneryDistance(worldPosition);

        /// <summary>给定世界坐标半径内的室内地面布景站点数。</summary>
        public int SceneryWithin(Vector3 worldPosition, float radius) => _scenery.SceneryWithin(worldPosition, radius);

        /// <summary>当前存活的实字数量。</summary>
        public int LetterCount => _letters.Count;

        public IReadOnlyList<ComicLetter> Letters => _letters;

        /// <summary>当前在飞的飘字数量。</summary>
        public int PopupCount
        {
            get
            {
                var count = 0;
                foreach (var popup in _popups)
                {
                    if (popup.Active)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f))
            {
                return;
            }

            _forgeCooldown = Mathf.Max(0f, _forgeCooldown - scaledDelta);
            _popupCooldown = Mathf.Max(0f, _popupCooldown - scaledDelta);

            for (var i = _letters.Count - 1; i >= 0; i--)
            {
                if (_letters[i].Tick(scaledDelta, _boot.MainCamera))
                {
                    continue;
                }

                RoomObjects.Destroy(_letters[i].Root);
                _letters.RemoveAt(i);
            }

            for (var i = 0; i < _popups.Count; i++)
            {
                TickPopup(_popups[i], scaledDelta);
            }
        }

        /// <summary>
        /// 把 point 附近(1.2 米内)最近的立着的字沿 direction 击飞;source 记名。
        /// 投射物命中场景与攻击冲击波都走这里,测试也直接用它。返回是否击中了字。
        /// </summary>
        public bool KnockAt(Vector3 point, Vector3 direction, CombatUnit source)
        {
            if (_disposed)
            {
                return false;
            }

            ComicLetter best = null;
            var bestDistance = 1.2f;
            foreach (var letter in _letters)
            {
                if (letter.State != ComicLetterState.Idle)
                {
                    continue;
                }

                var distance = Vector3.Distance(letter.Center, point);
                if (distance <= bestDistance + letter.Width * 0.5f)
                {
                    best = letter;
                    bestDistance = distance;
                }
            }

            if (best == null)
            {
                return false;
            }

            best.Knock(direction, source);
            SpawnPopup(best.Center + Vector3.up * 0.7f, ComicGlyphs.FlyWords, 0.62f);
            return true;
        }

        /// <summary>实字飞行途中撞到一个单位:按环境伤害结算,敌我都打。</summary>
        public void ResolveImpact(ComicLetter letter, CombatActor actor, Vector3 point, Vector3 direction)
        {
            if (_disposed || actor == null)
            {
                return;
            }

            var heading = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector3.forward;
            _boot.Combat.ResolveHit(new HitRequest
            {
                Attacker = letter.SourceAttacker,
                Target = actor.Unit,
                BaseDamage = ImpactDamage,
                Kind = AttackKind.Environment,
                AttackId = _boot.Combat.Context.NextAttackId(),
                // 世界规则明文:飞出去的字伤及路径目标,不分敌我。
                IgnoreFactionRule = true,
            }, point, heading);
        }

        /// <summary>碰撞体是不是本房间的房间几何:飞行实字只被它拦停,穿过敌人身体继续飞。</summary>
        internal bool IsRoomGeometry(Collider collider) => _room.Owns(collider);

        /// <summary>位移过滤:拟声字不改位移,原样放行。</summary>
        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement) => displacement;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _bus.UnsubscribeSource(this);
            _shots.Despawned -= OnDespawned;

            foreach (var letter in _letters)
            {
                RoomObjects.Destroy(letter.Root);
            }

            _letters.Clear();
            foreach (var popup in _popups)
            {
                RoomObjects.Destroy(popup.Go);
            }

            _popups.Clear();
            foreach (var material in _flatMaterials.Values)
            {
                RoomObjects.Destroy(material);
            }

            _flatMaterials.Clear();
            if (_outlineMaterial != null)
            {
                RoomObjects.Destroy(_outlineMaterial);
                _outlineMaterial = null;
            }

            _scenery.Dispose();
        }

        // ---- 造字 ----

        private void OnAfterHit(AfterHitEvent evt)
        {
            if (_disposed)
            {
                return;
            }

            var result = evt.Result;
            var hit = evt.Hit;
            if (hit == null || result.Outcome != HitOutcome.Damaged)
            {
                return;
            }

            if (hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment)
            {
                // 持续伤害和字自己的撞击不再生新的一轮字。
                return;
            }

            var target = CombatWorld.ActorOf(hit.Target);
            var point = target != null ? target.Center : Vector3.zero;

            // 动态拟声字:每次真实命中都飘一个小词,这是画面的"声音"。
            SpawnPopup(point + Vector3.up * 1.1f, ComicGlyphs.HitWords, 0.5f);

            var heavy = result.IsCrit
                || hit.IsFinisher
                || hit.Action == AttackAction.Special
                || hit.Action == AttackAction.WeaponSkill
                || hit.Action == AttackAction.ActiveSkill
                || IsHeavyPuncher(hit.Attacker);
            if (!heavy || _forgeCooldown > 0f)
            {
                return;
            }

            // 一次攻击打多个目标只造一个字。
            if (!_forged.Add(hit.AttackId))
            {
                return;
            }

            if (_forged.Count > 64)
            {
                _forged.Clear();
            }

            ForgeLetter(point, target);
            _forgeCooldown = ForgeCooldown;
        }

        private bool IsHeavyPuncher(CombatUnit attacker)
        {
            if (attacker == null)
            {
                return false;
            }

            foreach (var enemy in _boot.Enemies.Enemies)
            {
                if (ReferenceEquals(enemy.Unit, attacker) && string.Equals(enemy.Def.Id, HeavyPuncherId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private void ForgeLetter(Vector3 point, CombatActor target)
        {
            // 字立在命中者身边半步外,不砸在目标身上。
            var side = UnityEngine.Random.onUnitSphere;
            side.y = 0f;
            if (side.sqrMagnitude < 1e-4f)
            {
                side = Vector3.right;
            }

            var stand = FindStandPoint(point + side.normalized * 1.5f);
            var word = ComicGlyphs.ForgeWords[_cursor % ComicGlyphs.ForgeWords.Length];
            var color = ComicStyles.LetterPalette[_cursor % ComicStyles.LetterPalette.Length];
            _cursor++;

            var letter = ComicLetter.Create(this, word, color, stand, 1.1f, FlatMaterial(color), OutlineMaterial());
            letter.Lifetime = LetterLifetime;
            _letters.Add(letter);

            // 超出上限:最老的立着的字先擦除。
            if (_letters.Count > MaxLetters)
            {
                ComicLetter oldest = null;
                foreach (var candidate in _letters)
                {
                    if (candidate.State == ComicLetterState.Idle && (oldest == null || candidate.Age > oldest.Age))
                    {
                        oldest = candidate;
                    }
                }

                oldest?.BeginFade();
            }
        }

        /// <summary>把候选点收进场地并落到地面上。</summary>
        private Vector3 FindStandPoint(Vector3 candidate)
        {
            var bounds = _room.Bounds;
            var margin = 1.5f;
            var x = Mathf.Clamp(candidate.x, bounds.min.x + margin, bounds.max.x - margin);
            var z = Mathf.Clamp(candidate.z, bounds.min.z + margin, bounds.max.z - margin);
            var probe = new Vector3(x, candidate.y + 3f, z);
            if (Physics.Raycast(probe, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }

            return new Vector3(x, _room.FloorHeight, z);
        }

        // ---- 击飞 ----

        private void OnAttackPhase(AttackPhaseChangedEvent evt)
        {
            if (_disposed || evt.Current != AttackPhase.Active || evt.Previous == AttackPhase.Active)
            {
                return;
            }

            var attacker = evt.Attack != null ? CombatWorld.ActorOf(evt.Attack.Owner) : null;
            if (attacker == null)
            {
                return;
            }

            // 攻击进入生效窗口的冲击波:把身边的字掀飞,方向沿"字背离攻击者"。
            foreach (var letter in _letters.ToArray())
            {
                if (letter.State != ComicLetterState.Idle)
                {
                    continue;
                }

                var away = letter.Center - attacker.Center;
                away.y = 0f;
                if (away.sqrMagnitude <= (ShockwaveRadius + letter.Width * 0.5f) * (ShockwaveRadius + letter.Width * 0.5f))
                {
                    letter.Knock(away, evt.Attack.Owner);
                    SpawnPopup(letter.Center + Vector3.up * 0.7f, ComicGlyphs.FlyWords, 0.62f);
                }
            }
        }

        private void OnDespawned(Projectile projectile, ProjectileEndReason reason)
        {
            if (_disposed || projectile == null || reason != ProjectileEndReason.HitScenery)
            {
                return;
            }

            // 投射物打在场景上:如果撞的正是某个实字,把它沿弹道击飞。
            var source = projectile.State != null ? projectile.State.Owner : null;
            KnockAt(projectile.transform.position, projectile.Direction, source);
        }

        // ---- 飘字 ----

        private sealed class Popup
        {
            public GameObject Go;
            public GameObject Word;
            public bool Active;
            public float Age;
            public Vector3 Velocity;
            public float Scale = 1f;
        }

        private void EnsurePopupPool()
        {
            if (_popups.Count > 0)
            {
                return;
            }

            for (var i = 0; i < PopupPoolSize; i++)
            {
                var go = new GameObject("Comic Popup");
                go.transform.SetParent(_room.PropRoot, false);
                go.SetActive(false);
                var popup = new Popup { Go = go };
                popup.Word = ComicGlyphs.CreateWord("Word", "POW!", FlatMaterial(ComicStyles.Yellow), 0.5f, go.transform);

                _popups.Add(popup);
            }
        }

        private void SpawnPopup(Vector3 point, string[] words, float scale)
        {
            if (_disposed || _popupCooldown > 0f)
            {
                return;
            }

            EnsurePopupPool();
            Popup popup = null;
            foreach (var candidate in _popups)
            {
                if (!candidate.Active)
                {
                    popup = candidate;
                    break;
                }
            }

            if (popup == null)
            {
                return;
            }

            _popupCooldown = PopupCooldown;
            popup.Active = true;
            popup.Age = 0f;
            popup.Scale = scale;
            popup.Velocity = new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), 1.5f, UnityEngine.Random.Range(-0.3f, 0.3f));
            popup.Go.transform.position = point;
            popup.Go.transform.rotation = Quaternion.identity;
            popup.Go.SetActive(true);

            var word = words[UnityEngine.Random.Range(0, words.Length)];
            var color = ComicStyles.LetterPalette[UnityEngine.Random.Range(0, ComicStyles.LetterPalette.Length)];
            if (popup.Word != null)
            {
                RoomObjects.Destroy(popup.Word);
            }

            popup.Word = ComicGlyphs.CreateWord("Word", word, FlatMaterial(color), 0.5f, popup.Go.transform);
        }

        private void TickPopup(Popup popup, float dt)
        {
            if (!popup.Active)
            {
                return;
            }

            popup.Age += dt;
            if (popup.Age >= PopupLifetime)
            {
                popup.Active = false;
                popup.Go.SetActive(false);
                return;
            }

            popup.Go.transform.position += popup.Velocity * dt;

            // 弹出曲线:先放大过冲,再收平,最后缩小退场。
            var curve = popup.Age < 0.12f
                ? Mathf.Lerp(0.4f, 1.15f, popup.Age / 0.12f)
                : popup.Age > PopupLifetime - 0.2f
                    ? Mathf.Clamp01((PopupLifetime - popup.Age) / 0.2f)
                    : 1f;
            popup.Go.transform.localScale = Vector3.one * popup.Scale * curve;

            if (_boot.MainCamera != null)
            {
                var toCamera = _boot.MainCamera.transform.position - popup.Go.transform.position;
                toCamera.y = 0f;
                if (toCamera.sqrMagnitude > 1e-4f)
                {
                    popup.Go.transform.rotation = Quaternion.LookRotation(toCamera);
                }
            }
        }

        // ---- 材质 ----

        private Material FlatMaterial(Color color)
        {
            if (!_flatMaterials.TryGetValue(color, out var material))
            {
                material = ComicStyles.Flat($"Comic Flat {color}", color);
                _flatMaterials.Add(color, material);
            }

            return material;
        }

        private Material OutlineMaterial()
        {
            _outlineMaterial ??= ComicStyles.Flat("Comic Outline", ComicStyles.Ink);
            return _outlineMaterial;
        }
    }
}
