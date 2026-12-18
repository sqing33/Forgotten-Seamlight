using System;
using System.Collections.Generic;
using Shards.Game.Movement;

namespace Shards.Game.Views
{
    /// <summary>游戏的六个视角档位(view-modes 规格"六个视角档位")。</summary>
    public enum ViewModeId
    {
        FirstPerson = 0,
        OverTheShoulder = 1,
        TopDown3D = 2,
        SideScroll25D = 3,
        SideScroll2D = 4,
        TopDown2D = 5,
    }

    /// <summary>档位固定的镜头类型。</summary>
    public enum CameraKind
    {
        /// <summary>角色眼睛位置的透视镜头。</summary>
        FirstPersonEye,

        /// <summary>角色肩后的透视镜头,带遮挡避让。</summary>
        ShoulderFollow,

        /// <summary>固定角度的高位透视镜头。</summary>
        FixedHighAngle,

        /// <summary>侧向透视镜头。</summary>
        SidePerspective,

        /// <summary>侧向正交镜头。</summary>
        SideOrthographic,

        /// <summary>正上方的正交镜头。</summary>
        OverheadOrthographic,
    }

    /// <summary>档位固定的活动空间。</summary>
    public enum MovementSpaceKind
    {
        /// <summary>完整三维,含高低差和跳跃。</summary>
        Full3D,

        /// <summary>有限宽度的纵深带:左右、跳跃,带内前后。</summary>
        DepthBand,

        /// <summary>单一竖直平面:左右和跳跃,没有纵深。</summary>
        VerticalPlane,

        /// <summary>单一水平平面:没有高度差,不能跳。</summary>
        HorizontalPlane,
    }

    /// <summary>档位固定的瞄准方式。</summary>
    public enum AimKind
    {
        /// <summary>屏幕中心准星。</summary>
        ScreenCenter,

        /// <summary>鼠标在地面上的落点。</summary>
        PointerOnGround,

        /// <summary>鼠标在画面上的位置相对角色的方向。</summary>
        PointerOnScreen,
    }

    /// <summary>
    /// 一个视角档位的档案(design.md D6):由三个可替换的部件组成——镜头装置、活动空间约束、瞄准解算。
    /// 档位之间的差异只存在于这三个部件里;加一个新档位就是加一份档案,不改玩家、武器、敌人的代码。
    /// </summary>
    public sealed class ViewModeProfile
    {
        private readonly Func<ICameraRig> _createRig;
        private readonly Func<ViewModeContext, IMovementSpace> _createSpace;
        private readonly Func<IAimSolver> _createAimSolver;

        /// <summary>声明一个档位并给出它的三个部件。部件全为空表示这个档位只有声明、还没有实现。</summary>
        public ViewModeProfile(
            ViewModeId id,
            string nameKey,
            CameraKind camera,
            MovementSpaceKind space,
            AimKind aim,
            Func<ICameraRig> createRig = null,
            Func<ViewModeContext, IMovementSpace> createSpace = null,
            Func<IAimSolver> createAimSolver = null)
        {
            Id = id;
            NameKey = nameKey ?? throw new ArgumentNullException(nameof(nameKey));
            Camera = camera;
            Space = space;
            Aim = aim;
            _createRig = createRig;
            _createSpace = createSpace;
            _createAimSolver = createAimSolver;

            var provided = (createRig != null ? 1 : 0) + (createSpace != null ? 1 : 0) + (createAimSolver != null ? 1 : 0);
            if (provided != 0 && provided != 3)
            {
                throw new ArgumentException($"档位 {id} 的三个部件要么全部提供,要么全部留空。");
            }
        }

        public ViewModeId Id { get; }

        /// <summary>档位名称的本地化键。</summary>
        public string NameKey { get; }

        /// <summary>这个档位的操作提示的本地化键(换房间进入不同档位时显示)。</summary>
        public string HintKey => NameKey + ".hint";

        public CameraKind Camera { get; }

        public MovementSpaceKind Space { get; }

        public AimKind Aim { get; }

        /// <summary>三个部件是否都有实现。</summary>
        public bool IsImplemented => _createRig != null;

        public ICameraRig CreateCameraRig() => Require(_createRig)();

        public IMovementSpace CreateMovementSpace(ViewModeContext context) => Require(_createSpace)(context);

        public IAimSolver CreateAimSolver() => Require(_createAimSolver)();

        private T Require<T>(T factory)
            where T : class
        {
            return factory ?? throw new NotSupportedException($"视角档位 {Id} 只有声明,还没有实现。");
        }
    }

    /// <summary>
    /// 档位清单:声明全部六个档位(view-modes 规格"六个视角档位"),六档都带完整的三件套实现。
    /// </summary>
    public static class ViewModeCatalog
    {
        private static readonly ViewModeProfile[] Profiles =
        {
            new ViewModeProfile(
                ViewModeId.FirstPerson, "viewmode.first_person",
                CameraKind.FirstPersonEye, MovementSpaceKind.Full3D, AimKind.ScreenCenter,
                () => new FirstPersonRig(),
                _ => FreeMovementSpace.Instance,
                () => new ScreenCenterAimSolver()),
            new ViewModeProfile(
                ViewModeId.OverTheShoulder, "viewmode.over_the_shoulder",
                CameraKind.ShoulderFollow, MovementSpaceKind.Full3D, AimKind.ScreenCenter,
                () => new OverShoulderRig(),
                _ => FreeMovementSpace.Instance,
                () => new ScreenCenterAimSolver()),
            new ViewModeProfile(
                ViewModeId.TopDown3D, "viewmode.top_down_3d",
                CameraKind.FixedHighAngle, MovementSpaceKind.Full3D, AimKind.PointerOnGround,
                () => new TopDown3DRig(),
                _ => FreeMovementSpace.Instance,
                () => new PointerOnGroundAimSolver()),
            new ViewModeProfile(
                ViewModeId.SideScroll25D, "viewmode.side_scroll_25d",
                CameraKind.SidePerspective, MovementSpaceKind.DepthBand, AimKind.PointerOnScreen,
                () => new SideScroll25DRig(),
                context => DepthBandMovementSpace.ForContext(context),
                () => new PointerOnScreenAimSolver()),
            new ViewModeProfile(
                ViewModeId.SideScroll2D, "viewmode.side_scroll_2d",
                CameraKind.SideOrthographic, MovementSpaceKind.VerticalPlane, AimKind.PointerOnScreen,
                () => new SideScroll2DRig(),
                context => VerticalPlaneMovementSpace.ForContext(context),
                () => new PointerOnScreenAimSolver()),
            new ViewModeProfile(
                ViewModeId.TopDown2D, "viewmode.top_down_2d",
                CameraKind.OverheadOrthographic, MovementSpaceKind.HorizontalPlane, AimKind.PointerOnScreen,
                () => new TopDown2DRig(),
                context => new PlanarMovementSpace(context.FloorHeight),
                () => new PointerPlaneAimSolver()),
        };

        /// <summary>全部六个档位。</summary>
        public static IReadOnlyList<ViewModeProfile> All => Profiles;

        /// <summary>带实现、房间可以使用的档位。</summary>
        public static IEnumerable<ViewModeProfile> Available
        {
            get
            {
                foreach (var profile in Profiles)
                {
                    if (profile.IsImplemented)
                    {
                        yield return profile;
                    }
                }
            }
        }

        public static ViewModeProfile Get(ViewModeId id)
        {
            foreach (var profile in Profiles)
            {
                if (profile.Id == id)
                {
                    return profile;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(id), id, "档位清单里没有这个档位。");
        }
    }
}
