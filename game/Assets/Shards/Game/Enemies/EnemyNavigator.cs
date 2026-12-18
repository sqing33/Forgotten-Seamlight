using Shards.Game.Movement;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 敌人的移动(任务 9.3,design.md D11):导航代理负责算"往哪走",位移入口负责"这一步允许走多少"。
    /// <list type="bullet">
    /// <item>房间烘焙了导航网格时,敌人挂一个 <see cref="NavMeshAgent"/> 沿着路径走;代理只提供速度,
    /// 实际位移仍然经过 <see cref="DisplacementEntry"/>——2D 俯视把敌人锁在平面上,世界规则(风场)按类别改速度,
    /// 敌人都自动遵守,这里没有任何与视角档位有关的判断。</item>
    /// <item>没有导航网格的地方(测试场地、还没搭建的关卡)退化成朝目标直线走,同样经过位移入口。</item>
    /// </list>
    /// </summary>
    public sealed class EnemyNavigator
    {
        private readonly Transform _root;
        private readonly DisplacementEntry _entry;
        private readonly float _speed;
        private readonly int _agentTypeId;
        private readonly bool _flying;
        private NavMeshAgent _agent;
        private Vector3 _destination;
        private bool _hasDestination;

        public EnemyNavigator(Transform root, DisplacementEntry entry, float speed, int agentTypeId = 0, bool flying = false)
        {
            _root = root != null ? root : throw new System.ArgumentNullException(nameof(root));
            _entry = entry ?? throw new System.ArgumentNullException(nameof(entry));
            _speed = Mathf.Max(0.01f, speed);
            _agentTypeId = agentTypeId;
            _flying = flying;
            TryCreateAgent();
        }

        /// <summary>移动速度(米/秒),来自敌人的数据。</summary>
        public float Speed => _speed;

        /// <summary>速度倍率(迅捷词缀);1 表示按数据速度。</summary>
        public float SpeedScale { get; set; } = 1f;

        /// <summary>是否真的挂在导航网格上(没有烘焙导航网格时为假)。</summary>
        public bool UsesNavMesh => _agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh;

        /// <summary>这一步是否真的移动了。</summary>
        public bool IsMoving { get; private set; }

        internal bool PathFailed => UsesNavMesh && _hasDestination && !_agent.pathPending
            && _agent.pathStatus != NavMeshPathStatus.PathComplete;

        internal void Charge(Vector3 direction, float distance, float dt)
        {
            if (distance > 0f && dt > 0f) Step(direction * (distance / dt), dt, true);
        }

        /// <summary>朝 <paramref name="target"/> 走一步。已经靠近时自然停下。</summary>
        public void MoveTowards(Vector3 target, float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            Vector3 desired;
            if (UsesNavMesh)
            {
                _agent.speed = _speed * SpeedScale;
                if (!_hasDestination || Vector3.Distance(_destination, target) > 0.2f)
                {
                    _destination = target;
                    _hasDestination = _agent.SetDestination(target);
                }

                desired = _agent.desiredVelocity;
            }
            else
            {
                var toTarget = target - _root.position;
                toTarget.y = 0f;
                desired = toTarget.sqrMagnitude > 1e-4f ? toTarget.normalized * (_speed * SpeedScale) : Vector3.zero;
            }

            Step(desired, deltaTime);
        }

        /// <summary>朝某个方向走一步(直线档位与后退用)。</summary>
        public void MoveInDirection(Vector3 direction, float deltaTime)
        {
            var planar = new Vector3(direction.x, 0f, direction.z);
            var desired = planar.sqrMagnitude > 1e-6f ? planar.normalized * (_speed * SpeedScale) : Vector3.zero;
            Step(desired, deltaTime);
        }

        public void Stop()
        {
            IsMoving = false;
            _hasDestination = false;
            if (UsesNavMesh)
            {
                _agent.ResetPath();
                _agent.nextPosition = _root.position;
            }
        }

        /// <summary>直接放到某个位置(出生、被重新放置);导航代理跟着同步。</summary>
        public void Teleport(Vector3 position)
        {
            position = _entry.ResolvePosition(position);
            _root.position = position;
            _hasDestination = false;
            if (_agent == null) TryCreateAgent();
            if (_agent != null && _agent.isActiveAndEnabled && _agent.Warp(position)) _agent.ResetPath();
            _root.position = position;
        }

        public void Dispose()
        {
            if (_agent != null)
            {
                Object.Destroy(_agent);
                _agent = null;
            }
        }

        private void Step(Vector3 desiredVelocity, float deltaTime, bool charge = false)
        {
            var wanted = new Vector3(desiredVelocity.x, 0f, desiredVelocity.z) * deltaTime;
            var allowed = _entry.Resolve(new DisplacementRequest(
                DisplacementKind.Unit,
                _root.position,
                wanted,
                deltaTime,
                _root));

            // 位移入口可能把这一步收口成零(2D 俯视里没有竖直分量、世界规则挡住);那就真的不动。
            if (charge) allowed = Vector3.ClampMagnitude(allowed, wanted.magnitude);
            var before = _root.position;
            var next = before + allowed;
            if (UsesNavMesh)
            {
                if (charge && _agent.Raycast(next, out var hit)) next = hit.position;
                _agent.nextPosition = next;
                next = _agent.nextPosition;
            }
            _root.position = _entry.ResolvePosition(next);
            IsMoving = (_root.position - before).sqrMagnitude > 1e-8f;
        }

        private void TryCreateAgent()
        {
            // 飞行者不挂导航代理:它不受地面连通性限制,可以越过地面障碍走直线。
            if (_flying) return;
            var filter = new NavMeshQueryFilter { agentTypeID = _agentTypeId, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(_root.position, out _, 1.5f, filter))
            {
                // 这里没有导航网格:用直线走。
                return;
            }

            // 添加代理时 Unity 会把根节点吸到烘焙面的体素高度；代理只负责寻路。
            var feet = _root.position;
            var agent = _root.gameObject.AddComponent<NavMeshAgent>();
            agent.agentTypeID = _agentTypeId;
            agent.speed = _speed;
            agent.acceleration = 1000f;
            agent.angularSpeed = 0f;
            agent.autoBraking = false;
            agent.stoppingDistance = 0f;
            agent.updatePosition = false;
            agent.updateRotation = false;
            agent.updateUpAxis = false;
            _root.position = feet;
            _agent = agent;
        }
    }
}
