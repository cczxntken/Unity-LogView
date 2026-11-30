using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // Info 页「图标说明」分区：静态映射表驱动全部图标条目，布局方式与 Info 页其余分区一致（手工定位，无 LayoutGroup）
    internal sealed partial class RuntimeLogPanelView
    {
        readonly struct IconLegendEntry
        {
            public readonly string Icon;
            public readonly string Name;
            public readonly string Description;

            public IconLegendEntry(string icon, string name, string description)
            {
                Icon = icon;
                Name = name;
                Description = description;
            }
        }

        // 单条最小宽度取行高 10 倍：最长条目约 24 个汉字，低于该宽度降为单列，避免 bestFit 缩到不可读
        const float IconLegendItemMinWidthRatio = 10f;
        const int IconLegendMaxColumns = 2;

        static readonly IconLegendEntry[] IconLegendEntries =
        {
            new IconLegendEntry(RuntimeLogPanelStyle.IconLog, "Log", "Log 级别过滤开关，兼作列表行图标"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconWarning, "Warning", "Warning 级别过滤开关，兼作列表行图标"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconError, "Error", "Error 级别过滤开关，兼作列表行图标"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconAssert, "Assert", "Assert 断言失败日志的列表行图标"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconException, "Exception", "Exception 异常日志的列表行图标"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconSearch, "搜索", "搜索日志内容"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconClose, "关闭", "关闭日志面板"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconChevron, "抽屉箭头", "收起/展开抽屉按钮面板，箭头旋转指示状态"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconBack, "返回", "从 Info 页返回日志列表"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconClear, "清空", "清空全部日志"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconCollapse, "折叠", "折叠重复日志，合并相同条目并显示重复次数"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconClearOnSceneLoaded, "切场景清空", "切换场景时自动清空日志（开关）"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconCopy, "复制", "复制选中日志的正文与堆栈"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconCopyAll, "复制全部", "复制全部日志的正文与堆栈"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconSave, "保存", "导出全部日志到 logs.txt 文件"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconInfo, "信息", "打开 Info 详情页"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconTime, "时间", "列表时间列显示开关，Info 页显示运行时长"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconScene, "场景", "列表场景列显示开关，Info 页显示当前场景名"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconUnityVersion, "Unity 版本", "Unity 引擎版本号"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconMemory, "内存", "列表内存列显示开关，Info 页显示内存占用"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconFps, "帧率", "列表 FPS 列显示开关，Info 页显示当前帧率"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconBuildFrom, "构建信息", "构建信息（读取 build_info 文件）"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconComputer, "设备", "设备型号、类型与设备名称"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconGraphicCard, "显卡", "显卡型号、显存与最大纹理尺寸"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconSoftware, "系统", "操作系统版本"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconDate, "日期", "当前时间与应用程序启动时间"),
            new IconLegendEntry(RuntimeLogPanelStyle.IconUser, "用户", "用户/账号信息"),
        };

        Text _iconLegendHeading;
        readonly RawImage[] _iconLegendIcons = new RawImage[IconLegendEntries.Length];
        readonly Text[] _iconLegendTexts = new Text[IconLegendEntries.Length];

        #region 构建

        void BuildIconLegend()
        {
            _iconLegendHeading = RuntimeLogPanelUIFactory.CreateText(_infoContent, "IconLegendHeading", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
            _iconLegendHeading.text = "图标说明";

            for (int i = 0; i < IconLegendEntries.Length; i++)
            {
                IconLegendEntry entry = IconLegendEntries[i];
                _iconLegendIcons[i] = RuntimeLogPanelUIFactory.CreateRawImage(_infoContent, "LegendIcon" + i, RuntimeLogPanelUIFactory.LoadIcon(entry.Icon));
                Text text = RuntimeLogPanelUIFactory.CreateText(_infoContent, "LegendText" + i, 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
                // 与信息行同机制：bestFit 缩字号保持单行，窄列下不裁切
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = MinBestFitFontSize;
                text.text = entry.Name + " — " + entry.Description;
                _iconLegendTexts[i] = text;
            }
        }

        #endregion

        #region 布局

        // contentWidth 为已扣除滚动条的内容宽；返回布局结束后的 y；列数算法与工具栏显隐开关网格一致，上限两列
        float LayoutIconLegend(float y, float contentWidth, float rowHeight, float left, float iconSize, float pad, int fontSize)
        {
            _iconLegendHeading.fontSize = fontSize;
            RuntimeLogPanelUIFactory.SetAnchored(_iconLegendHeading.rectTransform, TopLeft, TopLeft,
                new Vector2(left, -y), new Vector2(Mathf.Max(1f, contentWidth - left * 2f), rowHeight));
            y += rowHeight;

            float gap = ToolbarToggleGap;
            float available = contentWidth - left * 2f;
            int columns = Mathf.Clamp(Mathf.FloorToInt((available + gap) / (rowHeight * IconLegendItemMinWidthRatio + gap)), 1, IconLegendMaxColumns);
            float itemWidth = (available - (columns - 1) * gap) / columns;
            float textWidth = Mathf.Max(1f, itemWidth - iconSize - pad);

            for (int i = 0; i < IconLegendEntries.Length; i++)
            {
                int column = i % columns;
                int row = i / columns;
                float x = left + column * (itemWidth + gap);
                float rowY = y + row * rowHeight;
                RuntimeLogPanelUIFactory.SetAnchored(_iconLegendIcons[i].rectTransform, TopLeft, TopLeft,
                    new Vector2(x, -(rowY + (rowHeight - iconSize) * 0.5f)), new Vector2(iconSize, iconSize));
                _iconLegendTexts[i].fontSize = fontSize;
                _iconLegendTexts[i].resizeTextMaxSize = fontSize;
                RuntimeLogPanelUIFactory.SetAnchored(_iconLegendTexts[i].rectTransform, TopLeft, TopLeft,
                    new Vector2(x + iconSize + pad, -rowY), new Vector2(textWidth, rowHeight));
            }

            int rows = (IconLegendEntries.Length + columns - 1) / columns;
            return y + rows * rowHeight + rowHeight;
        }

        #endregion
    }
}
