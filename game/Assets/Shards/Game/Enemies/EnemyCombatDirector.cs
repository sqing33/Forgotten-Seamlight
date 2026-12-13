using System;
using System.Collections.Generic;
using Shards.Core.Difficulty;
using Shards.Game.Rooms;
using Shards.Game.Combat;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using Shards.Game.Rendering.Readability;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 一个房间的敌人调度器(任务 9.3–9.9,design.md D11):持有预警系统与出手令牌管理器,
    /// 生成与推进房间里的敌人。每帧由 <see cref="CombatWorld"/> 用受缩放的游戏时间推进,
    /// 所以暂停时敌人、预警和令牌一起停住。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class EnemyCombatDirector : MonoBehaviour, ICombatTickable
    {
        private readonly List<EnemyActor> _enemies = new List<EnemyActor>();
        private EnemyContext _context;
        private CombatWorld _world;

        /// <summary>预警系统:贴地预警、预警音效事件、屏幕外方向提示事件。</summary>
        public EnemyWarningSystem Warnings { get; private set; }

        /// <summary>出手令牌:同时出手的敌人上限与视野外近战的更小令牌池。</summary>
        public EnemyActionTokenManager Tokens { get; private set; }

        /// <summary>场景里的敌人,按生成顺序。</summary>
        public IReadOnlyList<EnemyActor> Enemies => _enemies;

        public EnemyRuntimeConfig Config { get; private set; }

        public event Action<EnemyActor> Spawned;

        public event Action<EnemyActor> Defeated;

        public event Action GustRequested;
        public Func<Vector3> WindDirection { get; set; }
        public Room Room { get; private set; }
        public int PendingEffects => _effects.Count;

        public void BindRoom(Room room) => Room = room;

        internal void RequestGust() => GustRequested?.Invoke();

        /// <summary>回收通知,不是胜负判定。</summary>
        public event Action Cleared;

        /// <summary>
        /// 建立一个敌人调度器。数量与预警下限来自 difficulty.json 的 enemyRules;
        /// 没有数据时用 <see cref="EnemyRuntimeConfig"/> 的兜底值。
        /// </summary>
        public static EnemyCombatDirector Create(
            Transform parent,
            CombatWorld world,
            DisplacementEntry displacement,
            ProjectileSystem projectiles,
            ReadabilityKit readability,
            Camera camera,
            EnemyRuntimeConfig config = null,
            Func<ViewModeId?> viewMode = null)
        {
            var host = new GameObject("Enemies");
            host.transform.SetParent(parent, false);
            var director = host.AddComponent<EnemyCombatDirector>();
            director.Initialize(world, displacement, projectiles, readability, camera, config, viewMode);
            return director;
        }

        /// <summary>生成一个敌人;波次系统按编组调用它。</summary>
        public EnemyActor Spawn(string enemyId, Vector3 position, int agentTypeId = 0)
        {
            return Register(EnemyFactory.Create(_context, enemyId, position, agentTypeId));
        }

        public EnemyActor Spawn(EncounterEnemy plan, Vector3 position)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            return Register(EnemyFactory.Create(_context, plan.Resolve(_world.Content), position, plan.PackId));
        }

        private EnemyActor Register(EnemyActor enemy)
        {
            _enemies.Add(enemy);
            enemy.Defeated += OnDefeated;
            Spawned?.Invoke(enemy);
            enemy.AnnounceHealth();
            return enemy;
        }

        /// <summary>清房:收回所有预警与令牌,移除场上的敌人。</summary>
        public void Clear()
        {
            ClearEffects();
            Room = null;
            Warnings.ClearAll();
            Tokens.Reset();
            var copy = _enemies.ToArray();
            _enemies.Clear();
            for (var i = 0; i < copy.Length; i++)
            {
                if (copy[i] != null)
                {
                    copy[i].Defeated -= OnDefeated;
                    copy[i].Despawn();
                }
            }

            Cleared?.Invoke();
        }

        /// <summary>场上还活着的敌人数量。</summary>
        public int AliveCount
        {
            get
            {
                var alive = 0;
                for (var i = 0; i < _enemies.Count; i++)
                {
                    if (_enemies[i] != null && !_enemies[i].IsDead)
                    {
                        alive++;
                    }
                }

                return alive;
            }
        }

        void ICombatTickable.CombatTick(float deltaTime)
        {
            if (!(deltaTime > 0f)) return;
            Warnings.Tick(deltaTime);
            TickEffects(deltaTime);
            for (var i = 0; i < _enemies.Count; i++)
            {
                var enemy = _enemies[i];
                if (enemy != null)
                {
                    enemy.Tick(deltaTime);
                }
            }
        }

        private void Initialize(
            CombatWorld world,
            DisplacementEntry displacement,
            ProjectileSystem projectiles,
            ReadabilityKit readability,
            Camera camera,
            EnemyRuntimeConfig config,
            Func<ViewModeId?> viewMode)
        {
            _world = world ? world : throw new ArgumentNullException(nameof(world));
            _readability = readability;
            Config = config ?? new EnemyRuntimeConfig();
            var rules = world.Content != null && world.Content.Difficulty != null ? world.Content.Difficulty.EnemyRules : null;
            var minimumWarning = rules != null && rules.MinWarning > 0f ? rules.MinWarning : Config.FallbackMinimumWarning;
            var simultaneous = rules != null ? rules.SimultaneousAttacks : 2;
            var offscreen = rules != null ? rules.OffscreenMeleeAttacks : 1;

            Warnings = new EnemyWarningSystem(transform, readability, camera, minimumWarning, Config.OffscreenMargin, viewMode);
            Tokens = new EnemyActionTokenManager(simultaneous, offscreen);
            _context = new EnemyContext(
                world,
                displacement,
                projectiles,
                Warnings,
                Tokens,
                this,
                Config,
                () => world.Player);
            world.AddTickable(this);
        }

        private void OnDefeated(EnemyActor enemy)
        {
            // 先登记后续危险再通知波次,最后一击回调里也不会误报全灭。
            if (enemy.IsBoss) CancelSummons(enemy);
            if (!enemy.WasRemoved) QueueDeathEffects(enemy);
            Defeated?.Invoke(enemy);
        }

        private void OnDestroy()
        {
            ClearEffects();
            Warnings?.ClearAll();
            if (_world != null)
            {
                _world.RemoveTickable(this);
            }
        }
    }
}
