using System;
using Shards.Core.Enemies;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 生成一个敌人(任务 9.5):按 enemies.json 的定义建规则核心的战斗单位、用几何体拼出轮廓、
    /// 挂上移动与行为,并登记到房间的敌人调度器。
    /// </summary>
    public static class EnemyFactory
    {
        private static int _nextId;

        /// <summary>在 <paramref name="position"/>(脚底)生成一个敌人。</summary>
        /// <param name="agentTypeId">房间烘焙导航网格时用的代理类型;没有导航网格时会被忽略。</param>
        public static EnemyActor Create(EnemyContext context, string enemyId, Vector3 position, int agentTypeId = 0)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var def = context.World.Content.Enemies.Get(enemyId);
            if (def == null)
            {
                throw new ArgumentException($"内容数据里没有敌人 {enemyId}。", nameof(enemyId));
            }

            return Create(context, EnemyRules.Resolve(def, false, null, 1f, 1f), position, -1, agentTypeId);
        }

        internal static EnemyActor Create(EnemyContext context, EnemyStats stats, Vector3 position, int packId,
            int agentTypeId = 0, EnemyActor summoner = null)
        {
            var enemyId = stats.EnemyId;
            var def = context.World.Content.Enemies.Get(enemyId);

            var root = new GameObject($"Enemy {enemyId}");
            root.transform.SetParent(context.Director != null ? context.Director.transform : null, false);
            root.transform.position = context.Displacement.ResolvePosition(position);
            root.transform.localScale = Vector3.one * stats.SizeScale;

            var silhouette = EnemySilhouettes.Build(def, root.transform, stats.IsElite);
            var unit = EnemyRules.CreateUnit(context.World.Context, $"{enemyId}#{++_nextId}", def, stats);
            var actor = context.World.Attach(root, unit, silhouette.Center);
            var navigator = new EnemyNavigator(root.transform, context.Displacement, def.Movement.Speed, agentTypeId, def.Movement.Flying);
            var enemy = root.AddComponent<EnemyActor>();
            enemy.Initialize(context, def, actor, silhouette, navigator, stats, packId, summoner);

            // 刚创建的碰撞体要同步后才能被判定查询与投射物找到。
            Physics.SyncTransforms();
            return enemy;
        }
    }
}
