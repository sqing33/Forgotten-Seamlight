using System;
using Shards.Game.Input;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>界面该显示哪一种瞄准指示(hud-and-menus 规格"HUD 随视角档位适配")。</summary>
    public enum AimIndicator
    {
        /// <summary>不在战斗操作中(主菜单、暂停类界面):不显示瞄准指示。</summary>
        None = 0,

        /// <summary>屏幕中心准星。</summary>
        Crosshair = 1,

        /// <summary>跟随鼠标的瞄准光标。</summary>
        AimCursor = 2,
    }

    /// <summary>
    /// 鼠标的锁定与瞄准指示(design.md D18):打开任何暂停类界面时释放鼠标;
    /// 回到战斗时按当前档位的瞄准方式决定——用屏幕中心瞄准的锁定鼠标并显示准星,
    /// 用鼠标位置瞄准的不锁定并显示瞄准光标。
    /// </summary>
    public sealed class CursorController
    {
        /// <summary>鼠标状态变化后触发。</summary>
        public event Action Changed;

        /// <summary>鼠标应该处于的锁定状态。</summary>
        public CursorLockMode LockMode { get; private set; } = CursorLockMode.None;

        /// <summary>系统鼠标指针是否显示。</summary>
        public bool SystemCursorVisible { get; private set; } = true;

        /// <summary>HUD 应该显示的瞄准指示(任务 12.3 的 HUD 读它)。</summary>
        public AimIndicator Indicator { get; private set; } = AimIndicator.None;

        /// <param name="mode">当前生效的动作表。</param>
        /// <param name="pointerMode">当前档位的瞄准方式;没有进入任何档位时为空。</param>
        public void Apply(InputMode mode, AimPointerMode? pointerMode)
        {
            CursorLockMode lockMode;
            bool visible;
            AimIndicator indicator;

            if (mode != InputMode.Gameplay || pointerMode == null)
            {
                lockMode = CursorLockMode.None;
                visible = true;
                indicator = AimIndicator.None;
            }
            else if (pointerMode == AimPointerMode.ScreenCenter)
            {
                lockMode = CursorLockMode.Locked;
                visible = false;
                indicator = AimIndicator.Crosshair;
            }
            else
            {
                // 鼠标留在窗口内自由移动。在 HUD 画出自己的瞄准光标(任务 12.3)之前,系统指针先充当瞄准光标。
                lockMode = CursorLockMode.Confined;
                visible = true;
                indicator = AimIndicator.AimCursor;
            }

            var changed = lockMode != LockMode || visible != SystemCursorVisible || indicator != Indicator;
            LockMode = lockMode;
            SystemCursorVisible = visible;
            Indicator = indicator;

            // 批处理模式(自动化测试、截图)没有游戏窗口,不去动开发机上真实的鼠标。
            if (!Application.isBatchMode)
            {
                Cursor.lockState = lockMode;
                Cursor.visible = visible;
            }

            if (changed)
            {
                Changed?.Invoke();
            }
        }
    }
}
