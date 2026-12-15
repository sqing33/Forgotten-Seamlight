using Shards.Core.Combat;
using Shards.Core.Enemies;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies.Warnings;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public sealed partial class EnemyActor
    {
        private EnemySilhouettes.InkBrush _ink;
        private bool _practiceDouble;
        private bool _chainStroke;
        private Vector3? _oldPosition;

        private void InitializeInk()
        {
            if (Def.Id != "enemy.ink_shadow" && Def.Id != "enemy.boss.ink_tide") return;
            _ink = new EnemySilhouettes.InkBrush(this, _silhouette.BodyRenderer);
            var room = GetComponentInParent<GameBootstrap>()?.Journey?.Run?.CurrentRoom;
            if (room != null) ConfigureInkRoom(room.Layer, room.Step);
        }

        /// <summary>独立场景也可在生成后、首次出手前指定练习位。两扇门和所有难度共用同一判定。</summary>
        public void ConfigureInkRoom(int layer, int step) => _practiceDouble = layer == 2 && step == 6;

        private void PrepareInk(EnemyAttackDef attack, AttackTimelineDef timeline, Vector3 aim, ref EnemyWarningRequest request)
        {
            _oldPosition = null;
            _chainStroke = attack.Id == "stroke" && (IsBoss ? Phase.Attacks.Contains("retrace") : _practiceDouble);
            // 首划生效窗结束后另起时间轴。只改本次副本，单划和追划仍保留各自的停笔时间。
            if (_chainStroke) timeline.Recovery = 0f;
            if (timeline.Shape.Kind != HitShapeKind.Line) return;

            // 原生线形查询只收集战斗单位。预警与命中同时截到第一处实体掩体，保留沿坡的瞄准角。
            var shape = timeline.Shape;
            var length = shape.Length;
            foreach (var hit in Physics.RaycastAll(AimOrigin, aim, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (CombatActor.FromCollider(hit.collider) == null) length = Mathf.Min(length, hit.distance);
            var radius = shape.Radius;
            timeline.Shape = new HitShapeDef { Kind = HitShapeKind.Line, Radius = radius, Length = Mathf.Max(0f, length - radius) };
            request.Length = length * new Vector2(aim.x, aim.z).magnitude;
            request.Position = Position + request.Direction * (request.Length * 0.5f);
            request.MarkerPosition = Center + Vector3.up * (IsBoss ? 1.95f : 1.15f);
        }
    }
}
