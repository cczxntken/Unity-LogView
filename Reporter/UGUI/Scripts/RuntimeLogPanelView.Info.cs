using System;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // Info 页：设备/运行信息、工具栏按钮显隐开关、尺寸滑块
    internal sealed partial class RuntimeLogPanelView
    {
        enum InfoRowId
        {
            BuildFrom,
            Device,
            Graphics,
            Screen,
            SystemMemory,
            MemoryUsage,
            OperatingSystem,
            Date,
            Time,
            Fps,
            User,
            Scene,
            UnityVersion,
        }

        const int InfoRowCount = 13;
        const float ToolbarToggleGap = 4f;

        static readonly string[] InfoRowIcons =
        {
            RuntimeLogPanelStyle.IconBuildFrom,
            RuntimeLogPanelStyle.IconComputer,
            RuntimeLogPanelStyle.IconGraphicCard,
            null,
            RuntimeLogPanelStyle.IconMemory,
            null,
            RuntimeLogPanelStyle.IconSoftware,
            RuntimeLogPanelStyle.IconDate,
            RuntimeLogPanelStyle.IconTime,
            RuntimeLogPanelStyle.IconFps,
            RuntimeLogPanelStyle.IconUser,
            RuntimeLogPanelStyle.IconScene,
            RuntimeLogPanelStyle.IconUnityVersion,
        };

        static readonly string[] ToggleIcons =
        {
            RuntimeLogPanelStyle.IconClearOnSceneLoaded,
            RuntimeLogPanelStyle.IconTime,
            RuntimeLogPanelStyle.IconScene,
            RuntimeLogPanelStyle.IconMemory,
            RuntimeLogPanelStyle.IconFps,
            RuntimeLogPanelStyle.IconSearch,
            RuntimeLogPanelStyle.IconCopy,
            RuntimeLogPanelStyle.IconCopyAll,
            RuntimeLogPanelStyle.IconSave,
        };

        readonly RawImage[] _infoRowIcons = new RawImage[InfoRowCount];
        readonly Text[] _infoRowTexts = new Text[InfoRowCount];
        readonly RuntimeLogIconButton[] _toggleButtons = new RuntimeLogIconButton[ToolbarOptionCount];

        RectTransform _infoContent;
        RectTransform _infoViewport;
        ScrollRect _infoScroll;
        Scrollbar _infoScrollbar;
        Text _toggleHeading;
        Text _sizeLabel;
        Slider _sizeSlider;
        RuntimeLogIconButton _btnBack;
        string _buildDate = string.Empty;

        bool _sizePending;
        int _pendingRowHeight;
        float _sizeTimer;

        #region 构建

        void BuildInfoPage()
        {
            RuntimeLogPanelUIFactory.AddNestedCanvas(_infoPage, true);
            _infoScroll = RuntimeLogPanelUIFactory.CreateScrollRect(_infoPage, "Scroll", false, out _infoViewport, out _infoContent);
            _infoScrollbar = RuntimeLogPanelUIFactory.CreateThinVerticalScrollbar(_infoScroll, _infoViewport, _infoPage);

            for (int i = 0; i < InfoRowCount; i++)
            {
                string iconName = InfoRowIcons[i];
                Texture icon = iconName != null ? RuntimeLogPanelUIFactory.LoadIcon(iconName) : null;
                _infoRowIcons[i] = RuntimeLogPanelUIFactory.CreateRawImage(_infoContent, "Icon" + i, icon);
                Text rowText = RuntimeLogPanelUIFactory.CreateText(_infoContent, "Text" + i, 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
                // 长信息行靠 bestFit 缩字号保持单行占满宽度，而不是被右侧裁切
                rowText.horizontalOverflow = HorizontalWrapMode.Wrap;
                rowText.resizeTextForBestFit = true;
                rowText.resizeTextMinSize = MinBestFitFontSize;
                _infoRowTexts[i] = rowText;
            }

            _toggleHeading = RuntimeLogPanelUIFactory.CreateText(_infoContent, "ToggleHeading", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
            _toggleHeading.text = "Hide or Show tool bar buttons";

            for (int i = 0; i < ToolbarOptionCount; i++)
            {
                int optionIndex = i;
                RuntimeLogIconButton toggle = RuntimeLogPanelUIFactory.CreateIconButton(_infoContent, "Toggle" + i, ToggleIcons[i]);
                toggle.Button.onClick.AddListener(() => OnToolbarOptionToggled(optionIndex));
                _toggleButtons[i] = toggle;
            }

            _sizeLabel = RuntimeLogPanelUIFactory.CreateText(_infoContent, "SizeLabel", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
            _sizeSlider = RuntimeLogPanelUIFactory.CreateSlider(_infoContent, "SizeSlider", RuntimeLogPanelStyle.MinRowHeight, RuntimeLogPanelStyle.MaxRowHeight);
            _sizeSlider.onValueChanged.AddListener(OnSizeSliderChanged);

            BuildIconLegend();

            // 返回按钮挂在 Info 页固定层（滚动视口之外），并保持末位兄弟节点以绘制在滚动内容之上
            _btnBack = RuntimeLogPanelUIFactory.CreateIconButton(_infoPage, "Back", RuntimeLogPanelStyle.IconBack);
            _btnBack.Button.onClick.AddListener(() => ShowPage(Page.Logs));
        }

        #endregion

        #region 布局

        void LayoutInfoPage()
        {
            float rowHeight = _rowHeight;
            float pad = rowHeight * 0.2f;
            float left = rowHeight * 0.5f;
            float iconSize = rowHeight * 0.8f;
            float side = rowHeight * 2f;
            float textX = left + iconSize + pad;
            float contentWidth = _panelWidth - RuntimeLogPanelStyle.VerticalScrollbarWidth;
            float textWidth = Mathf.Max(1f, contentWidth - textX - left);
            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Vector2 topLeft = new Vector2(0f, 1f);

            _infoScroll.scrollSensitivity = rowHeight * 0.5f;

            // 固定返回按钮独占顶部 headerHeight 带，滚动视口整体下移同高，内容不会滚到按钮下方
            float headerHeight = side + pad * 2f;
            RuntimeLogPanelUIFactory.SetVerticalScrollbarInsets(_infoScrollbar, _infoViewport, headerHeight, 0f);
            RuntimeLogPanelUIFactory.SetAnchored(_btnBack.Rect, topLeft, topLeft, new Vector2(left, -pad), new Vector2(side, side));
            _btnBack.SetSize(side, side);

            float y = pad;
            for (int i = 0; i < InfoRowCount; i++)
            {
                RuntimeLogPanelUIFactory.SetAnchored(_infoRowIcons[i].rectTransform, topLeft, topLeft,
                    new Vector2(left, -(y + (rowHeight - iconSize) * 0.5f)), new Vector2(iconSize, iconSize));
                _infoRowTexts[i].fontSize = fontSize;
                _infoRowTexts[i].resizeTextMaxSize = fontSize;
                RuntimeLogPanelUIFactory.SetAnchored(_infoRowTexts[i].rectTransform, topLeft, topLeft,
                    new Vector2(textX, -y), new Vector2(textWidth, rowHeight));
                y += rowHeight;
            }

            y += rowHeight;
            _toggleHeading.fontSize = fontSize;
            RuntimeLogPanelUIFactory.SetAnchored(_toggleHeading.rectTransform, topLeft, topLeft,
                new Vector2(left, -y), new Vector2(textWidth, rowHeight));
            y += rowHeight;

            int perRow = Mathf.Max(1, Mathf.FloorToInt((contentWidth - left * 2f + ToolbarToggleGap) / (side + ToolbarToggleGap)));
            for (int i = 0; i < ToolbarOptionCount; i++)
            {
                int column = i % perRow;
                int row = i / perRow;
                RuntimeLogIconButton toggle = _toggleButtons[i];
                RuntimeLogPanelUIFactory.SetAnchored(toggle.Rect, topLeft, topLeft,
                    new Vector2(left + column * (side + ToolbarToggleGap), -(y + row * (side + ToolbarToggleGap))), new Vector2(side, side));
                toggle.SetSize(side, side);
                toggle.SetActiveState(_optionVisible[i]);
            }
            int toggleRows = (ToolbarOptionCount + perRow - 1) / perRow;
            y += toggleRows * (side + ToolbarToggleGap) + rowHeight;

            _sizeLabel.fontSize = fontSize;
            _sizeLabel.text = "Size = " + _rowHeight;
            float labelWidth = rowHeight * 4f;
            float sliderX = left + labelWidth;
            RuntimeLogPanelUIFactory.SetAnchored(_sizeLabel.rectTransform, topLeft, topLeft,
                new Vector2(left, -y), new Vector2(labelWidth, rowHeight));
            RuntimeLogPanelUIFactory.SetAnchored((RectTransform)_sizeSlider.transform, topLeft, topLeft,
                new Vector2(sliderX, -y), new Vector2(Mathf.Max(rowHeight, contentWidth - sliderX - left), rowHeight));
            LayoutSliderHandle(rowHeight * 0.6f);
            _sizeSlider.SetValueWithoutNotify(_rowHeight);
            y += rowHeight * 2f;

            y = LayoutIconLegend(y, contentWidth, rowHeight, left, iconSize, pad, fontSize);

            _infoContent.sizeDelta = new Vector2(0f, y);
        }

        void LayoutSliderHandle(float handleWidth)
        {
            RectTransform handle = _sizeSlider.handleRect;
            RectTransform handleArea = (RectTransform)handle.parent;
            handleArea.offsetMin = new Vector2(handleWidth * 0.5f, 0f);
            handleArea.offsetMax = new Vector2(-handleWidth * 0.5f, 0f);
            handle.sizeDelta = new Vector2(handleWidth, 0f);
        }

        #endregion

        #region 内容

        public void SetBuildDate(string buildDate)
        {
            _buildDate = buildDate;
            if (_page == Page.Info)
                UpdateInfoStatic();
        }

        void UpdateInfoStatic()
        {
            _infoRowTexts[(int)InfoRowId.BuildFrom].text = _buildDate;

            _builder.Clear()
                .Append(SystemInfo.deviceModel).Append("    ")
                .Append(SystemInfo.deviceType).Append("    ")
                .Append(SystemInfo.deviceName);
            _infoRowTexts[(int)InfoRowId.Device].text = _builder.ToString();

            _builder.Clear()
                .Append(SystemInfo.graphicsDeviceName).Append("    ")
                .Append(SystemInfo.graphicsMemorySize).Append("    ")
                .Append(SystemInfo.maxTextureSize);
            _infoRowTexts[(int)InfoRowId.Graphics].text = _builder.ToString();

            _builder.Clear().Append(SystemInfo.systemMemorySize).Append(" mb");
            _infoRowTexts[(int)InfoRowId.SystemMemory].text = _builder.ToString();

            _infoRowTexts[(int)InfoRowId.OperatingSystem].text = SystemInfo.operatingSystem;

            _builder.Clear().Append("Unity Version = ").Append(Application.unityVersion);
            _infoRowTexts[(int)InfoRowId.UnityVersion].text = _builder.ToString();
            _builder.Clear();
        }

        void UpdateInfoDynamic()
        {
            _builder.Clear().Append("Screen Width ").Append(Screen.width).Append("    Screen Height ").Append(Screen.height);
            _infoRowTexts[(int)InfoRowId.Screen].text = _builder.ToString();

            _builder.Clear()
                .Append("Mem Usage Of Logs ").Append(_core.LogsMemoryMB.ToString("0.000")).Append(" mb    GC Memory ")
                .Append(_core.ManagedMemoryMB.ToString("0.000")).Append(" mb");
            _infoRowTexts[(int)InfoRowId.MemoryUsage].text = _builder.ToString();

            _builder.Clear().Append(DateTime.Now.ToString()).Append(" - Application Started At ").Append(_launchTimeText);
            _infoRowTexts[(int)InfoRowId.Date].text = _builder.ToString();

            _infoRowTexts[(int)InfoRowId.Time].text = Time.realtimeSinceStartup.ToString("000");
            _infoRowTexts[(int)InfoRowId.Fps].text = _core.CurrentFps.ToString("0.000");
            _infoRowTexts[(int)InfoRowId.User].text = UserData;
            _infoRowTexts[(int)InfoRowId.Scene].text = _core.GetSceneName(_core.CurrentSceneId);
            _builder.Clear();
        }

        #endregion

        #region 操作

        void OnToolbarOptionToggled(int optionIndex)
        {
            _optionVisible[optionIndex] = !_optionVisible[optionIndex];
            _toggleButtons[optionIndex].SetActiveState(_optionVisible[optionIndex]);
            LayoutToolbar();
        }

        void OnSizeSliderChanged(float value)
        {
            int rowHeight = Mathf.RoundToInt(value);
            _sizeLabel.text = "Size = " + rowHeight;
            _pendingRowHeight = rowHeight;
            _sizePending = rowHeight != _rowHeight;
            _sizeTimer = RuntimeLogPanelStyle.SizeApplyDebounce;
        }

        #endregion
    }
}
