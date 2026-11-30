using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // 工具栏抽屉：浮在列表之上的按钮面板，展开时由全屏透明遮挡承接「点击外部收起」
    internal sealed partial class RuntimeLogPanelView
    {
        // Option 为 -1 表示常驻按钮，否则对应 Info 页 9 个显隐开关之一
        readonly struct DrawerItem
        {
            public readonly RectTransform Rect;
            public readonly RuntimeLogIconButton Icon;
            public readonly int Option;
            // 扩展页按钮：没有注册任何扩展页时整体不占位，避免抽屉出现空洞
            public readonly bool ExtensionOnly;

            public DrawerItem(RuntimeLogIconButton button, int option)
            {
                Rect = button.Rect;
                Icon = button;
                Option = option;
                ExtensionOnly = false;
            }

            public DrawerItem(RuntimeLogTextButton button, int option)
            {
                Rect = button.Rect;
                Icon = null;
                Option = option;
                ExtensionOnly = true;
            }
        }

        const int AlwaysVisibleOption = -1;
        static readonly Vector2 TopLeft = new Vector2(0f, 1f);

        readonly List<DrawerItem> _drawerItems = new List<DrawerItem>(12);

        RectTransform _drawerRoot;
        RectTransform _drawerPanel;
        RectTransform _drawerDynamic;

        RuntimeLogIconButton _btnClear;
        RuntimeLogIconButton _btnCollapse;
        RuntimeLogIconButton _btnClearOnScene;
        RuntimeLogIconButton _btnTime;
        RuntimeLogIconButton _btnScene;
        RuntimeLogIconButton _btnMemory;
        RuntimeLogIconButton _btnFps;
        RuntimeLogTextButton _btnGm;

        Text _labelTime;
        Text _labelScene;
        Text _labelMemory;
        Text _labelFps;

        string _lastSceneName;
        int _lastTimeTenths = -1;
        int _lastMemoryTenths = -1;
        int _lastFpsTenths = -1;

        bool _drawerOpen;

        #region 构建

        // 必须在列表与详情区之后创建，保证抽屉与遮挡在渲染和射线顺序上位于它们之上
        void BuildDrawer()
        {
            _drawerRoot = RuntimeLogPanelUIFactory.CreateRect("DrawerRoot", _logsPage);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_drawerRoot, true);

            Image overlay = RuntimeLogPanelUIFactory.CreateRaycastCatcher(_drawerRoot, "Overlay");
            RuntimeLogPanelUIFactory.Stretch(overlay.rectTransform);
            overlay.gameObject.AddComponent<RuntimeLogPanelPointerDownRelay>().PointerDown = CloseDrawer;

            Image panel = RuntimeLogPanelUIFactory.CreateImage(_drawerRoot, "Drawer", RuntimeLogPanelColors.ToolbarBackground, true);
            _drawerPanel = panel.rectTransform;

            Image separator = RuntimeLogPanelUIFactory.CreateImage(_drawerPanel, "Separator", RuntimeLogPanelColors.Separator, false);
            RuntimeLogPanelUIFactory.SetBottomStretch(separator.rectTransform, RuntimeLogPanelStyle.DividerWidth);

            _btnClear = AddDrawerButton("Clear", RuntimeLogPanelStyle.IconClear, OnClearClicked, AlwaysVisibleOption);
            _btnCollapse = AddDrawerButton("Collapse", RuntimeLogPanelStyle.IconCollapse, OnCollapseClicked, AlwaysVisibleOption);
            _btnClearOnScene = AddDrawerButton("ClearOnScene", RuntimeLogPanelStyle.IconClearOnSceneLoaded, OnClearOnSceneClicked, (int)ToolbarOption.ClearOnScene);
            _btnTime = AddDrawerButton("ShowTime", RuntimeLogPanelStyle.IconTime, () => ToggleColumn(ToolbarOption.Time), (int)ToolbarOption.Time);
            _btnScene = AddDrawerButton("ShowScene", RuntimeLogPanelStyle.IconScene, () => ToggleColumn(ToolbarOption.Scene), (int)ToolbarOption.Scene);
            _btnMemory = AddDrawerButton("ShowMemory", RuntimeLogPanelStyle.IconMemory, () => ToggleColumn(ToolbarOption.Memory), (int)ToolbarOption.Memory);
            _btnFps = AddDrawerButton("ShowFps", RuntimeLogPanelStyle.IconFps, () => ToggleColumn(ToolbarOption.Fps), (int)ToolbarOption.Fps);
            AddDrawerButton("Copy", RuntimeLogPanelStyle.IconCopy, OnCopyClicked, (int)ToolbarOption.Copy);
            AddDrawerButton("CopyAll", RuntimeLogPanelStyle.IconCopyAll, OnCopyAllClicked, (int)ToolbarOption.CopyAll);
            AddDrawerButton("Save", RuntimeLogPanelStyle.IconSave, OnSaveClicked, (int)ToolbarOption.Save);
            AddDrawerButton("Info", RuntimeLogPanelStyle.IconInfo, () => ShowPage(Page.Info), AlwaysVisibleOption);
            _btnGm = AddDrawerTextButton("Gm", "GM", () => ShowSubPage(RuntimeLogPanelBootstrap.GmPageId));

            BuildDrawerLabels();
            _drawerRoot.gameObject.SetActive(false);
        }

        RuntimeLogIconButton AddDrawerButton(string name, string iconName, UnityAction onClick, int option)
        {
            RuntimeLogIconButton button = RuntimeLogPanelUIFactory.CreateIconButton(_drawerPanel, name, iconName);
            button.Button.onClick.AddListener(onClick);
            RuntimeLogPanelUIFactory.SetAnchored(button.Rect, TopLeft, TopLeft, Vector2.zero, Vector2.zero);
            _drawerItems.Add(new DrawerItem(button, option));
            return button;
        }

        RuntimeLogTextButton AddDrawerTextButton(string name, string text, UnityAction onClick)
        {
            RuntimeLogTextButton button = RuntimeLogPanelUIFactory.CreateTextButton(_drawerPanel, name, text);
            button.Button.onClick.AddListener(onClick);
            RuntimeLogPanelUIFactory.SetAnchored(button.Rect, TopLeft, TopLeft, Vector2.zero, Vector2.zero);
            _drawerItems.Add(new DrawerItem(button, AlwaysVisibleOption));
            return button;
        }

        // 动态数值单独放进子 Canvas，文案变化只重建这一块，不触发整个抽屉重建
        void BuildDrawerLabels()
        {
            _drawerDynamic = RuntimeLogPanelUIFactory.CreateRect("Dynamic", _drawerPanel);
            RuntimeLogPanelUIFactory.Stretch(_drawerDynamic);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_drawerDynamic, false);

            _labelTime = CreateButtonLabel("TimeLabel");
            _labelScene = CreateButtonLabel("SceneLabel");
            _labelMemory = CreateButtonLabel("MemoryLabel");
            _labelFps = CreateButtonLabel("FpsLabel");
        }

        Text CreateButtonLabel(string name)
        {
            Text label = RuntimeLogPanelUIFactory.CreateText(_drawerDynamic, name, 16, RuntimeLogPanelColors.TextSecondary, TextAnchor.LowerLeft, FontStyle.Bold);
            label.rectTransform.anchorMin = TopLeft;
            label.rectTransform.anchorMax = TopLeft;
            label.rectTransform.pivot = TopLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = MinBestFitFontSize;
            return label;
        }

        #endregion

        #region 布局

        // 手工换行摆放：每行数量 = floor((宽 - 2*内边距 + 间距) / (边长 + 间距))，不使用 LayoutGroup
        void LayoutDrawer()
        {
            float side = _rowHeight * 2f;
            float gap = RuntimeLogPanelStyle.DrawerButtonGap;
            float pad = RuntimeLogPanelStyle.DrawerPadding;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((_panelWidth - pad * 2f + gap) / (side + gap)));

            int visibleCount = 0;
            for (int i = 0; i < _drawerItems.Count; i++)
            {
                DrawerItem item = _drawerItems[i];
                bool visible = (item.Option == AlwaysVisibleOption || _optionVisible[item.Option])
                    && (!item.ExtensionOnly || RuntimeLogPanelBootstrap.HasPages);
                item.Rect.gameObject.SetActive(visible);
                if (!visible)
                    continue;

                int column = visibleCount % perRow;
                int row = visibleCount / perRow;
                item.Rect.anchoredPosition = new Vector2(pad + column * (side + gap), -(pad + row * (side + gap)));
                if (item.Icon != null)
                    item.Icon.SetSize(side, side);
                else
                    item.Rect.sizeDelta = new Vector2(side, side);
                visibleCount++;
            }

            int rows = Mathf.Max(1, (visibleCount + perRow - 1) / perRow);
            float height = rows * side + (rows - 1) * gap + pad * 2f;
            RuntimeLogPanelUIFactory.Stretch(_drawerRoot, 0f, 0f, ToolbarHeight, 0f);
            RuntimeLogPanelUIFactory.SetTopStretch(_drawerPanel, 0f, height);

            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(_rowHeight);
            _btnGm.Label.fontSize = fontSize;
            _btnGm.Label.resizeTextMaxSize = fontSize;
            PlaceButtonLabel(_labelTime, _btnTime, fontSize);
            PlaceButtonLabel(_labelScene, _btnScene, fontSize);
            PlaceButtonLabel(_labelMemory, _btnMemory, fontSize);
            PlaceButtonLabel(_labelFps, _btnFps, fontSize);
        }

        // 数值标签只占按钮下半部分的单行，场景名过长时由 bestFit 缩字号而不是折行
        void PlaceButtonLabel(Text label, RuntimeLogIconButton host, int fontSize)
        {
            bool visible = host.Rect.gameObject.activeSelf;
            label.gameObject.SetActive(visible);
            if (!visible)
                return;

            float pad = _rowHeight * 0.1f;
            Vector2 size = host.Rect.sizeDelta;
            Vector2 position = host.Rect.anchoredPosition;
            label.fontSize = fontSize;
            label.resizeTextMaxSize = fontSize;
            label.rectTransform.anchoredPosition = new Vector2(position.x + pad, position.y - size.y * 0.5f);
            label.rectTransform.sizeDelta = new Vector2(size.x - pad, size.y * 0.5f);
        }

        void RefreshDrawerStates()
        {
            _btnCollapse.SetActiveState(_core.Collapse);
            _btnClearOnScene.SetActiveState(_core.ClearOnSceneLoaded);
            _btnTime.SetActiveState(_list.ShowTime);
            _btnScene.SetActiveState(_list.ShowScene);
            _btnMemory.SetActiveState(_list.ShowMemory);
            _btnFps.SetActiveState(_list.ShowFps);

            _labelTime.color = LabelColor(_list.ShowTime);
            _labelScene.color = LabelColor(_list.ShowScene);
            _labelMemory.color = LabelColor(_list.ShowMemory);
            _labelFps.color = LabelColor(_list.ShowFps);
        }

        static Color LabelColor(bool active)
        {
            return active ? RuntimeLogPanelColors.TextPrimary : RuntimeLogPanelColors.TextSecondary;
        }

        #endregion

        #region 展开收起

        void ToggleDrawer()
        {
            SetDrawerOpen(!_drawerOpen);
        }

        void CloseDrawer()
        {
            SetDrawerOpen(false);
        }

        void SetDrawerOpen(bool open)
        {
            if (_drawerOpen == open)
                return;

            _drawerOpen = open;
            ApplyDrawerArrow();
            _drawerRoot.gameObject.SetActive(open);
            if (!open)
                return;

            LayoutDrawer();
            UpdateToolbarDynamic();
        }

        void ApplyDrawerArrow()
        {
            _btnDrawer.SetActiveState(_drawerOpen);
            float angle = _drawerOpen ? RuntimeLogPanelStyle.DrawerArrowExpandedAngle : RuntimeLogPanelStyle.DrawerArrowCollapsedAngle;
            _btnDrawer.Icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        #endregion

        #region 动态数值

        void UpdateDrawerLabels()
        {
            if (_optionVisible[(int)ToolbarOption.Time])
            {
                int tenths = (int)(Time.realtimeSinceStartup * 10f);
                if (tenths != _lastTimeTenths)
                {
                    _lastTimeTenths = tenths;
                    _labelTime.text = (tenths / 10f).ToString("0.0");
                }
            }

            if (_optionVisible[(int)ToolbarOption.Scene])
            {
                string sceneName = _core.GetSceneName(_core.CurrentSceneId);
                if (!ReferenceEquals(sceneName, _lastSceneName))
                {
                    _lastSceneName = sceneName;
                    _labelScene.text = sceneName;
                }
            }

            if (_optionVisible[(int)ToolbarOption.Memory])
            {
                float memoryMB = _core.ManagedMemoryMB;
                int tenths = (int)(memoryMB * 10f);
                if (tenths != _lastMemoryTenths)
                {
                    _lastMemoryTenths = tenths;
                    _labelMemory.text = memoryMB.ToString("0.0");
                }
            }

            if (_optionVisible[(int)ToolbarOption.Fps])
            {
                float fps = _core.CurrentFps;
                int tenths = (int)(fps * 10f);
                if (tenths != _lastFpsTenths)
                {
                    _lastFpsTenths = tenths;
                    _labelFps.text = fps.ToString("0.0");
                }
            }
        }

        #endregion
    }
}
