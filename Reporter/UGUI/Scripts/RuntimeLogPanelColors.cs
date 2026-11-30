using UnityEngine;

namespace RuntimeLogPanel
{
    // 全部为 sRGB 十六进制取值，保证深色主题下行间色差轻量、不抢眼
    internal static class RuntimeLogPanelColors
    {
        // 面板底
        public static readonly Color PanelBackground = Hex(0x0E1116, 0.94f);
        // 工具栏/底部信息条底
        public static readonly Color ToolbarBackground = Hex(0x11151B);
        // 偶数行底
        public static readonly Color RowEven = Hex(0x151A21);
        // 奇数行底
        public static readonly Color RowOdd = Hex(0x1A2028);
        // 选中行底
        public static readonly Color RowSelected = Hex(0x1E4E8C, 0.9f);
        // 工具栏按钮：常态/悬停/按下/激活
        public static readonly Color ButtonNormal = Hex(0x1B222B);
        public static readonly Color ButtonHover = Hex(0x232C36);
        public static readonly Color ButtonPressed = Hex(0x151A21);
        public static readonly Color ButtonActive = Hex(0x2B3947);
        // 类型过滤开关激活底
        public static readonly Color TypeToggleActive = Hex(0x22303F);
        // 分隔线与按钮组间隔线
        public static readonly Color Separator = Hex(0x232B35);
        // 主文本
        public static readonly Color TextPrimary = Hex(0xDCE3EC);
        // 次文本 / 未激活数值标签
        public static readonly Color TextSecondary = Hex(0x8A97A6);
        // 占位符与关闭态文本
        public static readonly Color TextDisabled = Hex(0x6C7A8A);
        // 单色图标 tint：常态/激活/类型开关关闭态
        public static readonly Color IconNormal = Hex(0xA8B4C2);
        public static readonly Color IconActive = Hex(0xFFFFFF);
        public static readonly Color IconOff = Hex(0x6C7A8A);
        // 搜索框
        public static readonly Color SearchBackground = Hex(0x0E1116);
        public static readonly Color SearchBorder = Hex(0x2A3340);
        // 竖向滚动条：滑轨压暗行底但不抢眼，滑块在深色行上保持可辨
        public static readonly Color ScrollbarTrack = Hex(0x0A0D11, 0.7f);
        public static readonly Color ScrollbarHandle = Hex(0x4A5666);
        // 日志正文
        public static readonly Color LogText = Hex(0xC6D2E0);
        // Warning 类型
        public static readonly Color Warning = Hex(0xE9C46A);
        // Error 类型
        public static readonly Color Error = Hex(0xF2777A);
        // Assert 类型
        public static readonly Color Assert = Hex(0xB084F5);
        // Exception 类型
        public static readonly Color Exception = Hex(0xFF6B8B);
        // 强调蓝：选中/滑块/光标/激活强调线/Log 计数
        public static readonly Color Accent = Hex(0x4C8DFF);
        // 输入框选区
        public static readonly Color InputSelection = new Color(Accent.r, Accent.g, Accent.b, 0.35f);

        public static Color GetLogTextColor(LogType type)
        {
            switch (type)
            {
                case LogType.Warning: return Warning;
                case LogType.Error: return Error;
                case LogType.Assert: return Assert;
                case LogType.Exception: return Exception;
                default: return LogText;
            }
        }

        static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }
    }

    internal static class RuntimeLogPanelStyle
    {
        public const int LogCapacity = 10000;

        // 所有派生尺寸（按钮/行高/工具栏/字号）均由 rowHeight 单变量驱动
        public const int DefaultRowHeight = 48;
        public const int MinRowHeight = 24;
        public const int MaxRowHeight = 96;

        // 正文字号（详情/底栏/Info/工具栏）= rowHeight / 2 * BodyFontScale；日志列表行单独缩到其 0.8 倍
        public const float BodyFontScale = 1.3f;
        public const float RowFontScale = 1.04f;
        // 列表行右侧数值列等次级文本在行字号基础上再乘该比例
        public const float SecondaryFontRatio = 0.85f;
        // 工具栏按钮内图标占按钮边长的比例（0.84 经两次 0.7 倍缩小）
        public const float ToolbarIconRatio = 0.4116f;

        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;
        public const float MatchWidthOrHeight = 0.5f;
        public const int SortingOrder = 9000;

        public const float ListHeightRatio = 0.75f;
        public const float DetailHeightRatio = 0.25f;

        // 工具栏布局：按钮间 1px 缝、逻辑分组间 6px 间距、激活强调线 2px、底部分隔线 2px
        public const float ToolbarButtonGap = 1f;
        public const float ToolbarGroupGap = 6f;
        public const float AccentLineHeight = 3f;
        public const float ToolbarSeparatorHeight = 2f;
        public const float ToolbarVerticalMargin = 2f;
        public const float DividerWidth = 1f;
        // 竖向细滚动条宽度：视口内缩量与各页内容宽度的唯一来源
        public const float VerticalScrollbarWidth = 6f;

        // 抽屉布局：按钮间距、内边距；chevron 基准朝下，收起 0°（朝下）/展开 180°（朝上）
        public const float DrawerButtonGap = 6f;
        public const float DrawerPadding = 6f;
        public const float DrawerArrowCollapsedAngle = 0f;
        public const float DrawerArrowExpandedAngle = 180f;
        // 搜索框整体最小宽度、期望输入区宽度占 rowHeight 的倍数（空间紧张时优先压缩类型开关的计数区）
        public const float SearchMinWidthRatio = 3f;
        public const float SearchPreferredInputRatio = 3f;

        public const float RefreshInterval = 0.2f;
        public const float DynamicRefreshInterval = 0.5f;
        public const float SearchDebounce = 0.2f;
        public const float SizeApplyDebounce = 0.25f;

        // 单行只显示首行，限长避免超长正文拖慢文本网格生成
        public const int MaxRowPreviewChars = 256;
        // 单个 Text 网格顶点上限 65000，约 16000 字符，留出余量
        public const int MaxDetailChars = 12000;

        public const string IconResourceFolder = "RuntimeLogIcons/";
        public const string IconClear = "clear";
        public const string IconCollapse = "collapse_light";
        public const string IconClearOnSceneLoaded = "clearOnSceneLoaded";
        public const string IconTime = "timer_1";
        public const string IconScene = "UnityIcon";
        public const string IconMemory = "memory";
        public const string IconFps = "fps";
        public const string IconInfo = "info";
        public const string IconSave = "Save";
        public const string IconSearch = "search";
        public const string IconCopy = "copy_light";
        public const string IconCopyAll = "copyAll_light";
        public const string IconClose = "close";
        public const string IconBuildFrom = "buildFrom";
        public const string IconComputer = "ComputerIcon";
        public const string IconGraphicCard = "graphicCard";
        public const string IconBack = "back";
        public const string IconLog = "log_icon";
        public const string IconWarning = "warning_icon";
        public const string IconError = "error_icon";
        public const string IconSoftware = "software";
        public const string IconDate = "date";
        public const string IconUser = "user";
        public const string IconUnityVersion = "unityVersion";
        public const string IconAssert = "assert_icon";
        public const string IconException = "exception_icon";
        public const string IconChevron = "chevron";

        static Font _font;

        public static Font Font
        {
            get
            {
                if (_font == null)
                    _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        // 预烘焙成亮色的单色图标，常态/激活态通过 tint 区分；其余彩色图标保持原色
        public static bool IsMonoIcon(string iconName)
        {
            return iconName == IconCollapse || iconName == IconCopy || iconName == IconCopyAll;
        }

        public static int BodyFontSizeOf(float rowHeight)
        {
            return Mathf.Max(8, Mathf.RoundToInt(rowHeight * 0.5f * BodyFontScale));
        }

        public static int RowFontSizeOf(float rowHeight)
        {
            return Mathf.Max(8, Mathf.RoundToInt(rowHeight * 0.5f * RowFontScale));
        }

        public static int RowSecondaryFontSizeOf(float rowHeight)
        {
            return Mathf.Max(8, Mathf.RoundToInt(rowHeight * 0.5f * RowFontScale * SecondaryFontRatio));
        }
    }
}
