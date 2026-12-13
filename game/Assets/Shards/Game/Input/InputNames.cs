using System.Collections.Generic;

namespace Shards.Game.Input
{
    /// <summary>
    /// 输入动作资产里的名字(design.md D18)。游戏代码只按这些语义动作读输入,不直接读按键。
    /// 资产本体是 <c>Input/Resources/ShardsInput.inputactions</c>(JSON 文本)。
    /// </summary>
    public static class InputNames
    {
        /// <summary>资产在 Resources 里的路径(不带扩展名)。</summary>
        public const string AssetResourcePath = "ShardsInput";

        public const string GameplayMap = "Gameplay";
        public const string UiMap = "UI";

        /// <summary>战斗动作表的语义动作。按键不随视角档位改变。</summary>
        public static class Gameplay
        {
            public const string Move = "Move";
            public const string Look = "Look";
            /// <summary>鼠标在屏幕上的位置:不锁定鼠标的档位用它瞄准。</summary>
            public const string Point = "Point";
            public const string PrimaryAttack = "PrimaryAttack";
            public const string WeaponAction = "WeaponAction";
            public const string WeaponSkill = "WeaponSkill";
            public const string Reload = "Reload";
            public const string ActiveSkill1 = "ActiveSkill1";
            public const string ActiveSkill2 = "ActiveSkill2";
            public const string Dodge = "Dodge";
            public const string Jump = "Jump";
            public const string PreviousWeapon = "PreviousWeapon";
            public const string NextWeapon = "NextWeapon";
            public const string WeaponSlot1 = "WeaponSlot1";
            public const string WeaponSlot2 = "WeaponSlot2";
            public const string WeaponSlot3 = "WeaponSlot3";
            public const string WeaponSlot4 = "WeaponSlot4";
            public const string Interact = "Interact";
            public const string BuildPanel = "BuildPanel";
            public const string Pause = "Pause";

            /// <summary>战斗动作表里应该有的全部动作;测试用它核对资产没有多也没有少。</summary>
            public static readonly IReadOnlyList<string> All = new[]
            {
                Move, Look, Point, PrimaryAttack, WeaponAction, WeaponSkill, Reload, ActiveSkill1, ActiveSkill2, Dodge, Jump,
                PreviousWeapon, NextWeapon, WeaponSlot1, WeaponSlot2, WeaponSlot3, WeaponSlot4, Interact, BuildPanel, Pause,
            };
        }

        /// <summary>界面动作表:暂停类界面打开期间生效。</summary>
        public static class Ui
        {
            public const string Navigate = "Navigate";
            public const string Submit = "Submit";
            public const string Cancel = "Cancel";
            public const string Point = "Point";
            public const string Click = "Click";
            public const string RightClick = "RightClick";
            public const string ScrollWheel = "ScrollWheel";
            public const string BuildPanel = "BuildPanel";

            public static readonly IReadOnlyList<string> All = new[]
            {
                Navigate, Submit, Cancel, Point, Click, RightClick, ScrollWheel, BuildPanel,
            };
        }
    }
}
