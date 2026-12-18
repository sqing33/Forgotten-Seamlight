using System;
using Shards.Game.Input;
using Shards.Game.Movement;
using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 视角档位的切换与运转(design.md D6)。进入一个房间时由流程调用 <see cref="Enter(ViewModeId, ViewModeContext)"/>,
    /// 它按档案装上三个部件:镜头装置接管主镜头,活动空间约束装到位移入口上,瞄准解算每帧产出 <see cref="AimState"/>。
    /// 战斗代码通过 <see cref="IGameplayView"/> 读移动基和瞄准结果,不知道当前是哪个档位。
    /// </summary>
    /// <remarks>
    /// 这里没有给玩家用的切换操作:档位只在换房间时由流程决定(view-modes 规格"视角由房间决定")。
    /// 换档的过渡演出(裂隙遮罩、落位、期间无敌)是任务 7.6,接在 <see cref="Enter(ViewModeId, ViewModeContext)"/> 的外面。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    public sealed class ViewModeController : MonoBehaviour, IGameplayView
    {
        private Camera _camera;
        private ShardsInput _input;
        private GameSettings _settings;
        private ViewModeConfig _config;
        private DisplacementEntry _displacement;
        private ViewModeContext _context;
        private ICameraRig _rig;
        private IAimSolver _aimSolver;

        /// <summary>进入或离开档位后触发;参数是新的档案,离开时为空。</summary>
        public event Action<ViewModeProfile> ModeChanged;

        /// <summary>当前档位的档案;没有进入任何档位时为空。</summary>
        public ViewModeProfile Current { get; private set; }

        public bool IsActive => Current != null;

        /// <summary>当前的镜头装置。</summary>
        public ICameraRig Rig => _rig;

        /// <summary>当前的瞄准解算。</summary>
        public IAimSolver AimSolver => _aimSolver;

        /// <summary>当前的活动空间约束(与位移入口上的是同一个)。</summary>
        public IMovementSpace MovementSpace => _displacement.Space;

        /// <summary>当前档位的瞄准方式;没有进入任何档位时为空。</summary>
        public AimPointerMode? PointerMode => _aimSolver?.PointerMode;

        public MoveBasis MoveBasis { get; private set; }

        public AimState Aim { get; private set; }

        public Camera Camera => _camera;

        public void Initialize(Camera camera, ShardsInput input, GameSettings settings, ViewModeConfig config, DisplacementEntry displacement)
        {
            _camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
            _input = input ?? throw new ArgumentNullException(nameof(input));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _displacement = displacement ?? throw new ArgumentNullException(nameof(displacement));
        }

        /// <summary>进入档位清单里的一个档位。只有声明、没有实现的档位会抛出 <see cref="NotSupportedException"/>,当前档位保持不变。</summary>
        public void Enter(ViewModeId id, ViewModeContext context) => Enter(ViewModeCatalog.Get(id), context);

        /// <summary>按一份档案进入档位:换上它的镜头装置、活动空间约束和瞄准解算。</summary>
        public void Enter(ViewModeProfile profile, ViewModeContext context)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (context?.Subject == null)
            {
                throw new ArgumentException("进入档位需要镜头跟随的角色。", nameof(context));
            }

            // 先把三个部件都造出来:任何一个造不出来(档位没有实现)都不会动到当前档位。
            var rig = profile.CreateCameraRig();
            var space = profile.CreateMovementSpace(context);
            var aimSolver = profile.CreateAimSolver();

            // 先让角色回到默认表现(把武器从旧装置的视图锚点上拿走),再清理旧装置,然后才启用新装置。
            if (_rig != null)
            {
                if (SubjectAlive())
                {
                    _context.Subject.ApplyPresentation(SubjectPresentation.FullBody, null);
                }

                _rig.Deactivate();
            }

            _context = context;
            _rig = rig;
            _aimSolver = aimSolver;
            Current = profile;
            EntrySettle = 0f;
            _displacement.Space = space;

            rig.Activate(
                new CameraRigContext
                {
                    Camera = _camera,
                    RigRoot = transform,
                    Subject = context.Subject,
                    RoomBounds = context.RoomBounds,
                    FloorHeight = context.FloorHeight,
                    RoomScale = context.RoomScale,
                    Config = _config,
                    Settings = _settings,
                },
                context.Subject.FacingYaw);

            context.Subject.ApplyPresentation(rig.Presentation, rig.ViewAnchor);

            rig.LateTick(0f);
            Refresh();
            ModeChanged?.Invoke(profile);
        }

        /// <summary>离开当前档位:交还镜头,活动空间恢复为不约束。</summary>
        public void Exit()
        {
            if (!IsActive)
            {
                return;
            }

            if (SubjectAlive())
            {
                _context.Subject.ApplyPresentation(SubjectPresentation.FullBody, null);
            }

            _rig.Deactivate();
            _rig = null;
            _aimSolver = null;
            _context = null;
            Current = null;
            _displacement.Space = FreeMovementSpace.Instance;
            ModeChanged?.Invoke(null);
        }

        /// <summary>直接设置视线方向(进入房间时的落位、截图)。不随鼠标转动的档位忽略它。</summary>
        public void SetLook(float yawDegrees, float pitchDegrees)
        {
            if (!IsActive)
            {
                return;
            }

            _rig.SetLook(yawDegrees, pitchDegrees);
            _rig.LateTick(0f);
            Refresh();
        }

        /// <summary>
        /// 进入房间时的落位(design.md D7):<paramref name="amount"/> 从 1 收到 0,由当前的镜头装置在自己的投影方式内完成。
        /// 换档过渡(<see cref="ViewModeTransition"/>)在揭开画面的那一段里每帧调用。
        /// </summary>
        public void SetEntrySettle(float amount)
        {
            if (!IsActive)
            {
                return;
            }

            EntrySettle = Mathf.Clamp01(amount);
            _rig.SetEntrySettle(EntrySettle);
        }

        /// <summary>当前的落位量:1 是刚进入时最远的样子,0 是就位。</summary>
        public float EntrySettle { get; private set; }

        private void Update()
        {
            if (!IsActive)
            {
                return;
            }

            if (!SubjectAlive())
            {
                Exit();
                return;
            }

            // 鼠标位移是这一帧的像素位移,本身与帧率无关,不再乘帧间隔。界面模式下战斗动作表停用,读到的是零。
            _rig.ApplyLook(_input.Look.ReadValue<Vector2>());
            Refresh();
        }

        private void LateUpdate()
        {
            if (IsActive && SubjectAlive())
            {
                _rig.LateTick(Time.deltaTime);
            }
        }

        private void OnDestroy()
        {
            _rig?.Deactivate();
            _rig = null;
        }

        private void Refresh()
        {
            MoveBasis = _rig.MoveBasis;
            var subject = _context.Subject;
            var fallback = Aim.IsValid ? Aim.Direction : Quaternion.Euler(0f, subject.FacingYaw, 0f) * Vector3.forward;
            Aim = _aimSolver.Solve(new AimContext(
                _camera,
                _input.Point.ReadValue<Vector2>(),
                subject.AimOrigin,
                fallback,
                subject.Root,
                _config.Aim,
                _context.RoomScale,
                _context.FloorHeight));
        }

        private bool SubjectAlive()
        {
            var subject = _context?.Subject;
            if (subject == null) return false;
            // 退出销毁时角色可能先于本组件被销毁；接口的 != null 不触发 Unity 的销毁判空，
            // 直接读 Root(transform) 会抛空引用。先按 UnityEngine.Object 判活。
            if (subject is UnityEngine.Object unity && unity == null) return false;
            return subject.Root != null;
        }
    }
}
