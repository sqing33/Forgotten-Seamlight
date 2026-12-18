using System;
using System.Collections.Generic;
using Shards.Game.Combat;
using Shards.Game.Presentation;
using Shards.Game.Rendering.Readability;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Enemies.Warnings
{
    /// <summary>
    /// 预警系统(任务 9.2,design.md D11):贴地的圆、扇形、矩形、线四种预警,
    /// 时长下限由系统强制、不可弹反的固定标识、屏幕外远程攻击的方向提示事件与预警音效事件。
    /// <list type="bullet">
    /// <item>时长下限读 difficulty.json 的 enemyRules.minWarning(0.4 秒);请求的时长更短时被抬到下限,
    /// 敌人实际使用的起手时长也用同一个值,所以预警永远不短于玩家能反应的时间。</item>
    /// <item>预警的外观全部来自可读性色表(任务 9.1):世界画风档案碰不到它的颜色与轮廓。</item>
    /// <item>每次预警开始都发出一个 <see cref="EnemyWarningAudioCue"/>;攻击来自画面外且是远程攻击时,
    /// 另外发出一个 <see cref="EnemyOffscreenCue"/>,界面与音频据此提示方向(任务 12.4、13.2)。</item>
    /// </list>
    /// 由 <see cref="EnemyCombatDirector"/> 持有并每帧推进;不自己注册到战斗世界,暂停时随敌人一起停住。
    /// </summary>
    public sealed class EnemyWarningSystem : Shards.Game.Combat.ICombatTickable
    {
        private readonly List<EnemyWarning> _active = new List<EnemyWarning>();
        private readonly Transform _parent;
        private readonly ReadabilityKit _kit;
        private readonly Camera _camera;
        private readonly float _offscreenMargin;
        private readonly Func<ViewModeId?> _viewMode;
        private static readonly int CoreSizeId = Shader.PropertyToID("_CoreSize");

        /// <param name="viewMode">当前视角档位;2D 俯视没有"视野外"的概念,不发屏幕外方向提示。留空表示不知道档位。</param>
        public EnemyWarningSystem(
            Transform parent,
            ReadabilityKit kit,
            Camera camera,
            float minimumDuration,
            float offscreenMargin = 0.02f,
            Func<ViewModeId?> viewMode = null)
        {
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _camera = camera;
            _offscreenMargin = Mathf.Max(0f, offscreenMargin);
            _viewMode = viewMode;
            MinimumDuration = minimumDuration > 0f ? minimumDuration : EnemyRuntimeConfig.DefaultMinimumWarning;
        }

        /// <summary>档位里有没有"视野外"这回事:越肩与第一人称有,2D 俯视没有。</summary>
        private bool HasOffscreenConcept => _viewMode?.Invoke() != ViewModeId.TopDown2D;

        /// <summary>当前是不是横版档位:预警要贴到竖直平面而不是地面。</summary>
        private bool IsSideView()
        {
            var mode = _viewMode?.Invoke();
            return mode == ViewModeId.SideScroll25D || mode == ViewModeId.SideScroll2D;
        }

        /// <summary>预警时长下限(秒):数据里的 enemyRules.minWarning。</summary>
        public float MinimumDuration { get; }

        /// <summary>正在显示的预警,按创建顺序。</summary>
        public IReadOnlyList<EnemyWarning> Active => _active;

        /// <summary>一条预警开始显示(测试与调试用)。</summary>
        public event Action<EnemyWarning> WarningStarted;

        /// <summary>预警音效请求;真正播放是任务 13.2。</summary>
        public event Action<EnemyWarningAudioCue> AudioCueRaised;

        /// <summary>屏幕外远程攻击的方向提示请求;界面与音频在任务 12.4、13.2 里接。</summary>
        public event Action<EnemyOffscreenCue> OffscreenCueRaised;

        /// <summary>
        /// 显示一条预警。返回的 <see cref="EnemyWarning.Duration"/> 是抬到下限之后的实际时长;
        /// 请求的时长低于下限时自动延长,不会出现"短到看不完"的预警。
        /// </summary>
        public EnemyWarning Show(EnemyWarningRequest request)
        {
            var duration = Mathf.Max(request.Duration, MinimumDuration);
            var side = IsSideView();
            Vector3 position;
            Vector3 facing;
            Quaternion rotation;
            if (side)
            {
                // 2D 横版与 2.5D 横版:预警贴在角色活动的竖直平面上,面朝侧向镜头。
                var cameraRotation = _camera != null ? _camera.transform.rotation : Quaternion.identity;
                var cameraForward = cameraRotation * Vector3.forward;
                var normal = -cameraForward;
                position = request.Position - cameraForward * ReadabilityKit.GroundLift;
                var projected = Vector3.ProjectOnPlane(request.Direction, cameraForward);
                if (projected.sqrMagnitude < 1e-6f)
                {
                    projected = cameraRotation * Vector3.up;
                }

                facing = projected.normalized;
                // 方片的局部 +Z 是形状正面方向、局部 +Y 是法线:把正面转到平面内的攻击方向,法线朝镜头。
                rotation = Quaternion.LookRotation(facing, normal);
            }
            else
            {
                position = new Vector3(request.Position.x, request.Position.y + ReadabilityKit.GroundLift, request.Position.z);
                facing = Planar(request.Direction);
                // 扇形朝 +Z 张开、矩形与线形的长边沿物体 Z:三者都要按攻击方向摆放,只有圆不需要。
                rotation = request.Shape == EnemyWarningShape.Sector
                           || request.Shape == EnemyWarningShape.Box
                           || request.Shape == EnemyWarningShape.Line
                    ? Quaternion.LookRotation(facing, Vector3.up)
                    : Quaternion.identity;
            }

            var mark = _kit.CreateGroundMark($"Warning {request.Shape}", ReadabilityRole.HostileDanger, _parent);
            mark.transform.SetPositionAndRotation(position, rotation);

            switch (request.Shape)
            {
                case EnemyWarningShape.Circle:
                    mark.SetCircle(Mathf.Max(0.1f, request.Radius));
                    break;
                case EnemyWarningShape.Sector:
                    mark.SetSector(Mathf.Max(0.1f, request.Radius), Mathf.Max(1f, request.Angle) * 0.5f);
                    break;
                case EnemyWarningShape.Box:
                    mark.SetBox(Mathf.Max(0.05f, request.Width), Mathf.Max(0.05f, request.Length));
                    break;
                default:
                    mark.SetLine(Mathf.Max(0.05f, request.Width), Mathf.Max(0.05f, request.Length));
                    break;
            }

            WarningChevrons.Attach(mark, request, _camera);
            GameObject marker = null;
            if (!request.Parryable)
            {
                var markerPosition = request.MarkerPosition ?? (position + Vector3.up * 1.15f);
                marker = CreateUnparryableMarker(markerPosition);
            }

            var warning = new EnemyWarning(mark, marker, duration, request.Parryable, request.Shape, facing);
            _active.Add(warning);
            WarningStarted?.Invoke(warning);
            AudioCueRaised?.Invoke(new EnemyWarningAudioCue(
                request.Parryable ? EnemyWarningCues.Warning : EnemyWarningCues.Unparryable,
                position,
                request.Parryable,
                request.Source));

            if (request.Delivery == EnemyWarningDelivery.Ranged
                && request.Source != null
                && HasOffscreenConcept
                && IsOffscreen(request.Source.Center))
            {
                var fromCamera = Planar(request.Source.Center - (_camera != null ? _camera.transform.position : Vector3.zero));
                OffscreenCueRaised?.Invoke(new EnemyOffscreenCue(request.Source, request.Source.Center, fromCamera, request.Delivery));
            }

            return warning;
        }

        /// <summary>推进所有预警:进度、到时的销毁。由房间的敌人在受缩放的游戏时间里调用。</summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f) || _active.Count == 0)
            {
                return;
            }

            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var warning = _active[i];
                warning.Advance(deltaTime);
                if (warning.IsFinished)
                {
                    _active.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 作为战斗世界的可推进对象时每帧推进(测试与以后需要独立驱动预警的场合);
        /// 房间里的敌人调度器自己调用 <see cref="Tick"/>,不会重复登记。
        /// </summary>
        void Shards.Game.Combat.ICombatTickable.CombatTick(float deltaTime) => Tick(deltaTime);

        /// <summary>清掉所有预警(清房、离开房间);返回清掉了几个。</summary>
        public int ClearAll()
        {
            var count = _active.Count;
            for (var i = 0; i < _active.Count; i++)
            {
                _active[i].Cancel();
            }

            _active.Clear();
            return count;
        }

        /// <summary>
        /// 一个世界位置是否在画面的视野外(越肩与第一人称下用来选更小的近战令牌池)。
        /// 2D 俯视的镜头上方俯看整个房间,几乎所有东西都在画面里,自然用不到它。
        /// </summary>
        public bool IsOffscreen(Vector3 worldPosition)
        {
            if (_camera == null)
            {
                return false;
            }

            var viewport = _camera.WorldToViewportPoint(worldPosition);
            return viewport.z <= 0f
                   || viewport.x < -_offscreenMargin
                   || viewport.x > 1f + _offscreenMargin
                   || viewport.y < -_offscreenMargin
                   || viewport.y > 1f + _offscreenMargin;
        }

        private GameObject CreateUnparryableMarker(Vector3 position)
        {
            var root = new GameObject("Unparryable marker");
            root.transform.SetParent(_parent, false);
            root.transform.position = position;

            // 固定的标识:一个立着的小菱形薄板。形状与颜色对所有不可弹反的攻击都一样,
            // 不受画风影响(可读性材质,D16);始终转向镜头,俯视时也能看见。
            var plate = PrimitiveKit.Create(
                PrimitiveType.Cube,
                "Badge",
                root.transform,
                Vector3.zero,
                new Vector3(0.42f, 0.42f, 0.06f),
                Color.white,
                solid: false);
            plate.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var renderer = plate.GetComponent<Renderer>();
            _kit.ApplySolid(renderer, ReadabilityRole.HostileWarning);

            // 可读性立体着色器在正对镜头处取高亮芯色,而警示色的芯几乎是米白;截图里标识因此被读成米白。
            // 只给这一块复制一份材质,把"芯 → 主色"的边界压到镜头之外,让标识整体是警示色(橙)加对比描边。
            var material = new Material(renderer.sharedMaterial) { name = "Readability Unparryable badge" };
            material.SetFloat(CoreSizeId, -0.25f);
            renderer.sharedMaterial = material;
            var owned = root.AddComponent<WarningBadgeMaterial>();
            owned.Material = material;

            var billboard = root.AddComponent<WarningBillboard>();
            billboard.Camera = _camera;
            return root;
        }

        private static Vector3 Planar(Vector3 direction)
        {
            var planar = new Vector3(direction.x, 0f, direction.z);
            return planar.sqrMagnitude > 1e-6f ? planar.normalized : Vector3.forward;
        }
    }

    /// <summary>标识自己的材质副本:随标识一起销毁,不改共享材质(其他立体可读性元素照旧)。</summary>
    [DisallowMultipleComponent]
    public sealed class WarningBadgeMaterial : MonoBehaviour
    {
        public Material Material { get; set; }

        private void OnDestroy()
        {
            if (Material != null)
            {
                Destroy(Material);
            }
        }
    }

    /// <summary>让不可弹反标识始终转向镜头;俯视时它平躺在画面上,同样看得见。</summary>
    [DisallowMultipleComponent]
    public sealed class WarningBillboard : MonoBehaviour
    {
        public Camera Camera { get; set; }

        private void LateUpdate()
        {
            if (Camera == null)
            {
                return;
            }

            var toCamera = transform.position - Camera.transform.position;
            if (toCamera.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
            }
        }
    }
}
