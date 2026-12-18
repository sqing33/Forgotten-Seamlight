using Shards.Game.Enemies;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace Shards.Game.Boot
{
    public sealed partial class JourneyPilot
    {
        private NavMeshPath _path;
        private readonly Vector3[] _corners = new Vector3[32];
        private float _yawDelta, _nextTap, _lastHit, _stalledSince;
        private Vector3 _anchor;
        private EnemyActor _target;

        private void Fight()
        {
            var enemy = FindTarget(out var blocked);
            if (!enemy)
            {
                // 首波预警时即开始走位，不在换房过渡中预按移动键。
                if (!_moved) WalkTo(Journey.Room.Bounds.center);
                return;
            }
            if (_target != enemy)
            {
                _target = enemy;
                _lastHit = Time.time;
            }
            var distance = Flat(enemy.Position - Player.Position).magnitude;
            var two = _options.Mode == "two" && Step == 2;
            var awaitingDeath = _options.Mode == "death" || (_options.Mode == "crossing-death" && _run.CurrentRoom.Layer >= 2);
            LookAt(enemy.Center);
            var guard = enemy.Def.Guard;
            if (guard != null && enemy.Actor != null && guard.Covers(enemy.Actor.AngleFromFacing(enemy.Center - Player.AimOrigin)))
            {
                // 盾卫的正面格挡：绕到背后再打。
                WalkTo(enemy.Position - enemy.Actor.Facing * 3.2f);
                return;
            }
            if (awaitingDeath || (two && !_hurt))
            {
                // 先接近到敌人自己的攻击范围,站定等待真实攻击命中。远程敌人有最小射程。
                if (blocked || distance > 6f) WalkTo(enemy.Position);
                else if (distance < 4.5f && enemy.Def.Id == "enemy.shooter") Move(Player.Position - enemy.Position);
                return;
            }
            if (two && _dealt && _moved)
            {
                _twoComplete = true;
                Picture("two-complete");
                Log("second room: moved, hurt and dealt damage");
                return;
            }

            var stuck = Time.time - _lastHit > 3f;
            var retreat = distance < 3.2f;
            var sideways = Vector3.Cross(Vector3.up, enemy.Position - Player.Position);
            // 贴掩体持续空射时，沿导航绕回开阔区；full 默认保留原版不绕行对照臂，需要时用 -shardsReroute 显式开启。
            if ((_options.Reroute || _options.Mode != "full") && Time.time - _lastHit > 5f && (Time.time - _lastHit) % 6f < 3f)
                WalkTo(Journey.Room.Bounds.center);
            else if (blocked || distance > 12f || (stuck && distance > 6f)) WalkTo(enemy.Position);
            else if (stuck || !_moved) Move(sideways);
            else if (retreat) Move(Player.Position - enemy.Position);

            if ((_options.Mode == "defend" || _options.IsCrossingMode) && _run.CurrentRoom.Function == Shards.Core.Difficulty.RoomFunction.Boss
                && !blocked && distance <= 12f && !stuck)
            {
                // 横移绕开已经锁向的攻击，靠边时优先朝场地内侧走。
                var away = Flat(Player.Position - enemy.Position).normalized;
                var inward = Flat(Journey.Room.Bounds.center - Player.Position);
                var orbit = sideways.normalized;
                if (inward.magnitude > 9f && Vector3.Dot(orbit, inward) < 0f) orbit = -orbit;
                Move(orbit + away * Mathf.Clamp((7f - distance) * 0.6f, -1f, 1.5f));
                if (!Player.Controller.IsDodging && ThreatNear())
                {
                    Tap(Key.LeftShift);
                    return;
                }
            }

            var inventory = Player.Weapons.Inventory;
            if (inventory.IsSwapping) return;
            if (inventory.HeldIndex != 1)
            {
                Tap(Key.Digit2);
                return;
            }
            if (Player.Controller.IsDodging) return;
            if (!_dodged && Step == 1)
            {
                Move(sideways);
                Tap(Key.LeftShift);
                return;
            }
            if (blocked || Mathf.Abs(_yawDelta) > 10f) return;
            _pointer = _pointer.WithButton(MouseButton.Right);
            var held = inventory.Held;
            if (held.SkillCooldown.IsReady)
            {
                // 等上次普攻收招,避免按住连射时 Q 永远被拒绝。
                if (Player.Unit.CurrentAction == null) Tap(Key.Q);
                return;
            }
            _pointer = _pointer.WithButton(MouseButton.Left);
            foreach (var active in Player.Build.Skills.Slots)
            {
                if (active != null && Player.Build.Cooldowns.IsReady(active.CooldownKey))
                    _keys.Press(active.Slot == 0 ? Key.E : Key.R);
            }
        }

        // 只看已出现的预警与场上的飞行物。用正常动作按键，是否接受闪避由角色控制器决定。
        private bool ThreatNear()
        {
            foreach (var foe in _boot.Enemies.Enemies)
            {
                if (!foe || foe.State != EnemyState.Windup || foe.CurrentWarning == null) continue;
                var mark = foe.CurrentWarning;
                if (mark.Duration - mark.Elapsed <= 0.19f && foe.DistanceToPlayer < (foe.IsBoss ? 6f : 3f))
                    return true;
            }
            foreach (var shot in _boot.Projectiles.Active)
            {
                if (!shot.IsFlying || shot.Faction != Shards.Core.Combat.Faction.Enemy) continue;
                var offset = Flat(Player.Position - shot.Position);
                var along = Vector3.Dot(offset, shot.Direction);
                if (along > 0f && along < shot.Spec.Speed * 0.22f && (offset - along * shot.Direction).sqrMagnitude < 1.44f)
                    return true;
            }
            return false;
        }

        private void Tap(Key key)
        {
            if (Time.time < _nextTap) return;
            _keys.Press(key);
            _nextTap = Time.time + 0.15f;
        }

        private EnemyActor FindTarget(out bool obstructed)
        {
            EnemyActor best = null;
            var score = float.PositiveInfinity;
            obstructed = false;
            foreach (var enemy in _boot.Enemies.Enemies)
            {
                if (!enemy || enemy.IsDead || enemy.Unit.IsDead || enemy.Unit.IsInvincible) continue;
                var blocked = Physics.Linecast(Player.AimOrigin, enemy.Center, out var hit,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Journey.Room.Owns(hit.collider);
                var cost = Vector3.Distance(Player.Position, enemy.Position) + (blocked ? 40f : 0f)
                    - (enemy.IsBoss && _options.Mode != "defend" && !_options.IsCrossingMode ? 24f : 0f) - (enemy == _target ? 1.5f : 0f);
                if (cost >= score) continue;
                best = enemy;
                score = cost;
                obstructed = blocked;
            }
            return best;
        }

        private void LookAt(Vector3 point)
        {
            var camera = _boot.MainCamera;
            _yawDelta = 0f;
            if (camera.orthographic)
            {
                // 远处目标超出画面时仍沿同一条从角色出发的射线移动指针。
                var origin = (Vector2)camera.WorldToScreenPoint(Player.AimOrigin);
                var offset = (Vector2)camera.WorldToScreenPoint(point) - origin;
                _pointer.position = origin + Vector2.ClampMagnitude(offset, Screen.height * 0.25f);
                return;
            }
            var rig = _boot.Views.Rig;
            var angle = Quaternion.LookRotation(point - camera.transform.position).eulerAngles;
            var scale = _boot.Tuning.Views.Look.DegreesPerPixel * _boot.Settings.MouseSensitivity;
            // 越肩镜头绕玩家转动而非原地转动，每帧依实际主镜头重算残差。
            _yawDelta = Mathf.Clamp(Mathf.DeltaAngle(rig.Yaw, angle.y), -55f, 55f);
            var pitch = Mathf.Clamp(Mathf.DeltaAngle(rig.Pitch, angle.x), -35f, 35f);
            _pointer.delta = new Vector2(_yawDelta, _boot.Settings.InvertY ? pitch : -pitch) / scale;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private void Move(Vector3 direction)
        {
            var basis = _boot.MainCamera.orthographic ? _boot.Views.MoveBasis
                : MoveBasis.FromYaw(_boot.Views.Rig.Yaw + _yawDelta);
            var unit = Flat(direction).normalized;
            var x = Vector3.Dot(unit, basis.Right);
            var z = Vector3.Dot(unit, basis.Forward);
            _keys.Set(Key.W, z > 0.38f);
            _keys.Set(Key.S, z < -0.38f);
            _keys.Set(Key.D, x > 0.38f);
            _keys.Set(Key.A, x < -0.38f);
        }

        // 只读路径拐点。既不添加 NavMeshAgent，也不写角色位置、速度、朝向或镜头。
        private void WalkTo(Vector3 destination)
        {
            _path ??= new NavMeshPath();
            var here = Player.Position;
            var goal = destination;
            if (NavMesh.SamplePosition(here, out var from, 2f, NavMesh.AllAreas)
                && NavMesh.SamplePosition(destination, out var to, 2f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path))
            {
                var count = _path.GetCornersNonAlloc(_corners);
                for (var i = 1; i < count; i++)
                {
                    if (Flat(_corners[i] - here).magnitude < 0.32f) continue;
                    goal = _corners[i];
                    break;
                }
            }
            if (Flat(here - _anchor).magnitude > 0.6f)
            {
                _anchor = here;
                _stalledSince = Time.time;
            }
            var direction = goal - here;
            var stalled = Time.time - _stalledSince;
            if (stalled > 0.7f)
            {
                // 卡在掩体边缘时侧移脱困，能跳的档位也试一次跳跃。
                if (!_boot.MainCamera.orthographic) _keys.Press(Key.Space);
                var sign = Mathf.FloorToInt(stalled / 1.4f) % 2 == 0 ? 1f : -1f;
                direction = Quaternion.Euler(0f, sign * 75f, 0f) * direction;
                if (stalled > 2.1f) _stalledSince = Time.time;
            }
            Move(direction);
        }
    }
}
