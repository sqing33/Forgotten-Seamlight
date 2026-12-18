using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Projectiles;
using Shards.Game.Rendering.Readability;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public sealed partial class EnemyCombatDirector
    {
        // 独立于尸体生命周期:默认倒下后 0.85 秒销毁,早于爆裂的 0.9 秒。
        private sealed class PendingEffect
        {
            public CombatUnit Source;
            public Vector3 Origin;
            public EnemyAttackDef Explosion;
            public EnemyWarning Warning;
            public EnemyStats Spawn;
            public EnemyActor Summoner;
            public int PackId;
            public ReadabilityGroundMark Mark;
            public float Elapsed;
        }

        private readonly List<PendingEffect> _effects = new List<PendingEffect>();
        private readonly List<HitCandidate> _hits = new List<HitCandidate>();
        private readonly List<AreaEffectVisual> _bursts = new List<AreaEffectVisual>();
        private ReadabilityKit _readability;
        private int _summonPack;

        private void QueueDeathEffects(EnemyActor enemy)
        {
            foreach (var id in enemy.Affixes)
            {
                var affix = _world.Content.Affixes.Get(id);
                if (affix.Behavior == SplitAffix.BehaviorId)
                {
                    foreach (var child in SplitAffix.CreateChildren(affix, enemy.Def, enemy.Stats))
                        QueueSpawn(child, enemy.Position, enemy.PackId, null);
                }
                else if (affix.Behavior == ExplosiveAffix.BehaviorId)
                {
                    var effect = new PendingEffect { Source = enemy.Unit, Origin = enemy.Position, Explosion = affix.Attack };
                    _effects.Add(effect);
                    TryWarnExplosion(effect);
                }
            }
        }

        private void TryWarnExplosion(PendingEffect effect)
        {
            if (!Tokens.TryAcquire(effect, Warnings.IsOffscreen(effect.Origin))) return;
            effect.Warning = Warnings.Show(EnemyAttackGeometry.BuildWarning(effect.Explosion,
                Combat.CombatWorld.ActorOf(effect.Source), effect.Origin, Vector3.forward, Config.AimHeight, effect.Explosion.Warning));
        }

        private void Explode(PendingEffect effect)
        {
            var attack = effect.Explosion;
            var timeline = attack.Timeline;
            _bursts.RemoveAll(burst => !burst);
            _bursts.Add(AreaEffectVisual.Create(transform, effect.Origin, timeline.Shape.Radius,
                ReadabilityPalette.GetActive(ReadabilityRole.HostileDanger).Fill, "Elite explosion"));
            var pose = new AttackPose(effect.Origin, effect.Origin + Vector3.up, Vector3.forward, Vector3.forward);
            _world.HitQuery.Collect(timeline.Shape, pose, null, _hits);
            foreach (var candidate in _hits)
            {
                if (candidate.Actor != _world.Player) continue;
                _world.ResolveHit(new HitRequest
                {
                    Attacker = effect.Source,
                    Target = candidate.Actor.Unit,
                    AttackId = _world.Context.NextAttackId(),
                    Kind = AttackKind.Skill,
                    BaseDamage = attack.Damage * timeline.DamageScale,
                    Knockback = timeline.Knockback,
                    Stagger = timeline.Stagger,
                    Parryable = timeline.Parryable,
                    CanCrit = false,
                }, candidate.Point, candidate.Actor.Position - effect.Origin);
                break;
            }
            _hits.Clear();
        }

        internal void QueueSummons(EnemyActor boss, BossSummonDef summon)
        {
            var count = 0;
            foreach (var enemy in _enemies)
                if (enemy != null && !enemy.IsDead && enemy.Summoner == boss) count++;
            foreach (var pending in _effects)
                if (pending.Summoner == boss) count++;
            var def = _world.Content.Enemies.Get(summon.Enemy);
            var stats = EnemyRules.Resolve(def, false, null, boss.Stats.MaxHealth / boss.Def.Health, boss.Stats.DamageMultiplier);
            var pack = _summonPack++;
            for (var i = 0; i < summon.Count && i + count < summon.MaxAlive; i++)
                QueueSpawn(stats, boss.Position, pack, boss);
        }

        private void QueueSpawn(EnemyStats stats, Vector3 origin, int pack, EnemyActor boss)
        {
            var effect = new PendingEffect { Spawn = stats, Origin = origin, PackId = pack, Summoner = boss };
            _effects.Add(effect);
            PlaceMarker(effect);
        }

        private void PlaceMarker(PendingEffect effect)
        {
            effect.Elapsed = 0f;
            var anchorCount = Room?.EnemySpawns.Count ?? 0;
            for (var i = 0; i < 24 + anchorCount; i++)
            {
                var offset = Quaternion.Euler(0f, i * 135f, 0f) * Vector3.right * (1.5f + i / 8 * 1.5f);
                var candidate = i < 24 ? effect.Origin + offset : Room.EnemySpawns[i - 24].Position;
                if (Room != null && i < 24) candidate = Room.NearestValidPosition(candidate);
                if (!Available(candidate, effect)) continue;
                effect.Origin = candidate;
                effect.Mark = _readability.CreateGroundMark("Reinforcement", ReadabilityRole.HostileWarning, transform);
                effect.Mark.SetCircle(0.65f);
                effect.Mark.transform.position = candidate + Vector3.up * ReadabilityKit.GroundLift;
                return;
            }
        }

        private bool Available(Vector3 point, PendingEffect current)
        {
            if (_world.Player != null && (_world.Player.Position - point).sqrMagnitude < 2.25f) return false;
            if (Room != null && (!Room.IsReachable(Room.PlayerSpawn, point) || EnemyWatchdog.Blocked(point))) return false;
            foreach (var enemy in _enemies)
                if (enemy != null && !enemy.IsDead && (enemy.Position - point).sqrMagnitude < 1.44f) return false;
            foreach (var other in _effects)
                if (other != current && other.Mark != null && (other.Origin - point).sqrMagnitude < 1.44f) return false;
            return true;
        }

        private void TickEffects(float dt)
        {
            for (var i = _effects.Count - 1; i >= 0 && i < _effects.Count; i--)
            {
                var effect = _effects[i];
                if (effect.Explosion != null)
                {
                    if (effect.Warning == null) TryWarnExplosion(effect);
                    if (effect.Warning == null || !effect.Warning.IsFinished) continue;
                    // 保持 PendingEffects 非零直到爆裂伤害真正结清。死亡回调可能同步清场。
                    Tokens.Release(effect);
                    Explode(effect);
                    _effects.Remove(effect);
                    continue;
                }

                effect.Elapsed += dt;
                var delay = Mathf.Max(Warnings.MinimumDuration, Config.ReinforcementWarning);
                if (effect.Mark != null) effect.Mark.Progress = Mathf.Clamp01(effect.Elapsed / delay);
                if (effect.Elapsed < delay) continue;
                var ready = effect.Mark != null && Available(effect.Origin, effect);
                if (effect.Mark != null) Destroy(effect.Mark.gameObject);
                effect.Mark = null;
                if (!ready)
                {
                    PlaceMarker(effect);
                    continue;
                }
                _effects.RemoveAt(i);
                Register(EnemyFactory.Create(_context, effect.Spawn, effect.Origin, effect.PackId, summoner: effect.Summoner));
            }
        }

        private void CancelSummons(EnemyActor boss)
        {
            for (var i = _effects.Count - 1; i >= 0; i--)
            {
                var effect = _effects[i];
                if (effect.Summoner != boss) continue;
                if (effect.Mark != null) Destroy(effect.Mark.gameObject);
                _effects.RemoveAt(i);
            }
            // 销账但不触发 Core 击杀、掉落或二次分裂。
            for (var i = 0; i < _enemies.Count; i++)
            {
                var enemy = _enemies[i];
                if (enemy != null && enemy.Summoner == boss) enemy.RemoveWithoutKill();
            }
        }

        private void ClearEffects()
        {
            foreach (var effect in _effects)
                if (effect.Mark != null) Destroy(effect.Mark.gameObject);
            foreach (var burst in _bursts)
                if (burst != null) Destroy(burst.gameObject);
            _bursts.Clear();
            _effects.Clear();
            _summonPack = 0;
        }
    }
}
