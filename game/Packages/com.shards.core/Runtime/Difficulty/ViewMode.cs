namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 六个视角档位(view-modes"六个视角档位")。规则核心只把它当作房间类别的一部分和
    /// 敌人"可以出现在哪些档位"的标识,不包含任何镜头或操作逻辑。
    /// 第一阶段实际使用越肩第三人称、第一人称、2D 俯视。
    /// 数据文件里写作 firstPerson、overShoulder、topDown3D、sideScroll25D、sideScroll2D、topDown2D。
    /// </summary>
    public enum ViewMode
    {
        /// <summary>第一人称。</summary>
        FirstPerson = 0,

        /// <summary>越肩第三人称。</summary>
        OverShoulder = 1,

        /// <summary>俯视 3D。</summary>
        TopDown3D = 2,

        /// <summary>2.5D 横版。</summary>
        SideScroll25D = 3,

        /// <summary>2D 横版。</summary>
        SideScroll2D = 4,

        /// <summary>2D 俯视。</summary>
        TopDown2D = 5,
    }

    public static class ViewModes
    {
        /// <summary>全部六个视角档位。</summary>
        public static readonly ViewMode[] All =
        {
            ViewMode.FirstPerson, ViewMode.OverShoulder, ViewMode.TopDown3D, ViewMode.SideScroll25D, ViewMode.SideScroll2D, ViewMode.TopDown2D,
        };

        /// <summary>视角档位名称的本地化键,例如 viewmode.overShoulder。</summary>
        public static string NameKey(ViewMode viewMode)
        {
            switch (viewMode)
            {
                case ViewMode.FirstPerson: return "viewmode.firstPerson";
                case ViewMode.OverShoulder: return "viewmode.overShoulder";
                case ViewMode.TopDown3D: return "viewmode.topDown3D";
                case ViewMode.SideScroll25D: return "viewmode.sideScroll25D";
                case ViewMode.SideScroll2D: return "viewmode.sideScroll2D";
                default: return "viewmode.topDown2D";
            }
        }
    }
}
