using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // 顶部条：抽屉箭头 + 搜索框 + 类型过滤开关 + Close；其余按钮见 Drawer 部分
    internal sealed partial class RuntimeLogPanelView
    {
        // 顺序与 Info 页「Hide or Show tool bar buttons」的 9 个开关一一对应
        enum ToolbarOption
        {
            ClearOnScene,
            Time,
            Scene,
            Memory,
            Fps,
            Search,
            Copy,
            CopyAll,
            Save,
        }

        const int ToolbarOptionCount = 9;
        // 类型开关右侧计数区宽度占按钮边长的比例，保证 4 位计数不压到图标
        const float CountAreaRatio = 0.9f;
        const string NoLogSelectedText = "No log selected";

        static readonly string[] GroupIcons =
        {
            RuntimeLogPanelStyle.IconLog,
            RuntimeLogPanelStyle.IconWarning,
            RuntimeLogPanelStyle.IconError,
        };

        static readonly Color[] GroupCountColors =
        {
            RuntimeLogPanelColors.Accent,
            RuntimeLogPanelColors.Warning,
            RuntimeLogPanelColors.Error,
        };

        readonly bool[] _optionVisible = { true, true, true, true, true, true, true, true, true };
        readonly RuntimeLogIconButton[] _groupButtons = new RuntimeLogIconButton[3];
        readonly Text[] _groupCountTexts = new Text[3];
        readonly int[] _lastGroupCounts = { -1, -1, -1 };

        RectTransform _toolbarRect;
        RectTransform _groupDynamic;
        RuntimeLogIconButton _btnDrawer;
        RuntimeLogIconButton _btnClose;

        RectTransform _searchRoot;
        RectTransform _searchIconBox;
        RectTransform _searchIcon;
        InputField _searchInput;

        bool _searchPending;
        string _pendingSearch = string.Empty;
        float _searchTimer;

        float ToolbarHeight => _rowHeight * 2f + RuntimeLogPanelStyle.ToolbarVerticalMargin * 2f;

        #region 构建

        void BuildToolbar()
        {
            Image background = RuntimeLogPanelUIFactory.CreateImage(_logsPage, "Toolbar", RuntimeLogPanelColors.ToolbarBackground, true);
            _toolbarRect = background.rectTransform;
            RuntimeLogPanelUIFactory.AddNestedCanvas(_toolbarRect, true);

            Image separator = RuntimeLogPanelUIFactory.CreateImage(_toolbarRect, "Separator", RuntimeLogPanelColors.Separator, false);
            RuntimeLogPanelUIFactory.SetBottomStretch(separator.rectTransform, RuntimeLogPanelStyle.ToolbarSeparatorHeight);

            _btnDrawer = RuntimeLogPanelUIFactory.CreateIconButton(_toolbarRect, "DrawerToggle", RuntimeLogPanelStyle.IconChevron);
            _btnDrawer.Button.onClick.AddListener(ToggleDrawer);
            ApplyDrawerArrow();

            BuildSearch();

            for (int i = 0; i < _groupButtons.Length; i++)
            {
                RuntimeLogGroup group = (RuntimeLogGroup)i;
                _groupButtons[i] = RuntimeLogPanelUIFactory.CreateIconButton(_toolbarRect, "Group" + group, GroupIcons[i], RuntimeLogIconTint.TypeToggle);
                _groupButtons[i].Button.onClick.AddListener(() => OnGroupClicked(group));
                if (i > 0)
                {
                    Image divider = RuntimeLogPanelUIFactory.CreateImage(_groupButtons[i].Rect, "Divider", RuntimeLogPanelColors.Separator, false);
                    RuntimeLogPanelUIFactory.SetLeftStretch(divider.rectTransform, RuntimeLogPanelStyle.DividerWidth);
                }
            }

            _btnClose = RuntimeLogPanelUIFactory.CreateIconButton(_toolbarRect, "Close", RuntimeLogPanelStyle.IconClose);
            _btnClose.Button.onClick.AddListener(OnCloseClicked);
            AnchorRight(_btnClose.Rect);

            _groupDynamic = RuntimeLogPanelUIFactory.CreateRect("GroupDynamic", _toolbarRect);
            RuntimeLogPanelUIFactory.Stretch(_groupDynamic);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_groupDynamic, false);
            for (int i = 0; i < _groupCountTexts.Length; i++)
            {
                Text count = RuntimeLogPanelUIFactory.CreateText(_groupDynamic, "Count" + i, 16, GroupCountColors[i], TextAnchor.MiddleRight, FontStyle.Bold);
                AnchorLeft(count.rectTransform);
                _groupCountTexts[i] = count;
            }
        }

        static void AnchorRight(RectTransform rect)
        {
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
        }

        static void AnchorLeft(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
        }

        // 描边用外层 Image + 内缩 1px 的底色 Image 实现，避免 Outline 组件的多倍网格开销
        void BuildSearch()
        {
            Image border = RuntimeLogPanelUIFactory.CreateImage(_toolbarRect, "Search", RuntimeLogPanelColors.SearchBorder, false);
            _searchRoot = border.rectTransform;
            Image fill = RuntimeLogPanelUIFactory.CreateImage(_searchRoot, "Fill", RuntimeLogPanelColors.SearchBackground, false);
            float inset = RuntimeLogPanelStyle.DividerWidth;
            RuntimeLogPanelUIFactory.Stretch(fill.rectTransform, inset, inset, inset, inset);

            _searchIconBox = RuntimeLogPanelUIFactory.CreateRect("IconBox", _searchRoot);
            RawImage icon = RuntimeLogPanelUIFactory.CreateRawImage(_searchIconBox, "Icon", RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconSearch));
            _searchIcon = icon.rectTransform;
            _searchInput = RuntimeLogPanelUIFactory.CreateInputField(_searchRoot, "Input", "Search...");
            _searchInput.onValueChanged.AddListener(OnSearchTextChanged);
            _searchInput.gameObject.AddComponent<RuntimeLogPanelPointerDownRelay>().PointerDown = CloseDrawer;
        }

        #endregion

        #region 布局

        // 从左到右：箭头 → 搜索框（弹性宽度）→ 类型开关（右对齐）→ Close；元素间距统一为 ToolbarGroupGap
        void LayoutToolbar()
        {
            float rowHeight = _rowHeight;
            float side = rowHeight * 2f;
            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            float margin = RuntimeLogPanelStyle.ToolbarButtonGap;
            float spacing = RuntimeLogPanelStyle.ToolbarGroupGap;
            float countPad = rowHeight * 0.2f;
            float searchMinWidth = rowHeight * RuntimeLogPanelStyle.SearchMinWidthRatio;
            float searchPreferredWidth = side + rowHeight * RuntimeLogPanelStyle.SearchPreferredInputRatio;
            int groupCount = _groupButtons.Length;

            _btnDrawer.Rect.anchoredPosition = new Vector2(margin, 0f);
            _btnDrawer.SetSize(side, side);
            _btnClose.Rect.anchoredPosition = new Vector2(-margin, 0f);
            _btnClose.SetSize(side, side);

            // 箭头、Close 固定为 side 见方；搜索框与开关共享剩余宽度，先压缩开关计数区，仍不足再压缩搜索框
            float shared = _panelWidth - margin - side - spacing - spacing - spacing - side - margin;
            float fullGroupWidth = side + side * CountAreaRatio;
            float minCountGroupWidth = side + countPad + fontSize * 2f;
            float groupWidth = Mathf.Clamp((shared - searchPreferredWidth) / groupCount, minCountGroupWidth, fullGroupWidth);
            if (shared - groupWidth * groupCount < searchMinWidth)
                groupWidth = Mathf.Max(side, (shared - searchMinWidth) / groupCount);

            float countWidth = groupWidth - side - countPad;
            bool countVisible = countWidth >= fontSize * 2f;
            float groupsLeft = _panelWidth - margin - side - spacing - groupWidth * groupCount;
            for (int i = 0; i < groupCount; i++)
            {
                float left = groupsLeft + i * groupWidth;
                _groupButtons[i].Rect.anchoredPosition = new Vector2(left, 0f);
                _groupButtons[i].SetSize(groupWidth, side);
                PlaceGroupCount(_groupCountTexts[i], left + side, countWidth, side, fontSize, countVisible);
            }

            float searchX = margin + side + spacing;
            float searchWidth = Mathf.Max(searchMinWidth, groupsLeft - spacing - searchX);
            PlaceSearch(searchX, searchWidth, side, fontSize);

            LayoutDrawer();
            RefreshToolbarStates();
        }

        void PlaceSearch(float x, float totalWidth, float side, int fontSize)
        {
            bool visible = _optionVisible[(int)ToolbarOption.Search];
            _searchRoot.gameObject.SetActive(visible);
            if (!visible)
                return;

            float inputWidth = totalWidth - side;
            float pad = _rowHeight * 0.2f;
            float border = RuntimeLogPanelStyle.DividerWidth;
            RuntimeLogPanelUIFactory.SetAnchored(_searchRoot, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(x, 0f), new Vector2(totalWidth, side));
            RuntimeLogPanelUIFactory.SetAnchored(_searchIconBox, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(side, side));
            RuntimeLogPanelUIFactory.SetAnchored(_searchIcon, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(side * RuntimeLogPanelStyle.ToolbarIconRatio, side * RuntimeLogPanelStyle.ToolbarIconRatio));

            RectTransform inputRect = (RectTransform)_searchInput.transform;
            RuntimeLogPanelUIFactory.SetAnchored(inputRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(side, 0f), new Vector2(inputWidth - border, side));
            _searchInput.textComponent.fontSize = fontSize;
            RuntimeLogPanelUIFactory.Stretch(_searchInput.textComponent.rectTransform, pad, pad, 0f, 0f);
            Text placeholder = (Text)_searchInput.placeholder;
            placeholder.fontSize = fontSize;
            RuntimeLogPanelUIFactory.Stretch(placeholder.rectTransform, pad, pad, 0f, 0f);
        }

        static void PlaceGroupCount(Text label, float x, float width, float height, int fontSize, bool visible)
        {
            label.gameObject.SetActive(visible);
            if (!visible)
                return;
            label.fontSize = fontSize;
            label.rectTransform.anchoredPosition = new Vector2(x, 0f);
            label.rectTransform.sizeDelta = new Vector2(width, height);
        }

        void RefreshToolbarStates()
        {
            for (int i = 0; i < _groupButtons.Length; i++)
            {
                bool visible = _core.IsTypeVisible((RuntimeLogGroup)i);
                _groupButtons[i].SetActiveState(visible);
                _groupCountTexts[i].color = visible ? GroupCountColors[i] : RuntimeLogPanelColors.TextDisabled;
            }

            RefreshDrawerStates();
        }

        #endregion

        #region 动态数值

        void UpdateToolbarDynamic()
        {
            bool collapse = _core.Collapse;
            for (int i = 0; i < _groupCountTexts.Length; i++)
            {
                RuntimeLogGroup group = (RuntimeLogGroup)i;
                int count = collapse ? _core.GetCollapsedCount(group) : _core.GetTotalCount(group);
                if (count != _lastGroupCounts[i])
                {
                    _lastGroupCounts[i] = count;
                    _groupCountTexts[i].text = count.ToString();
                }
            }

            // 抽屉收起时标签不可见，省去无意义的文本重建；展开时由 SetDrawerOpen 补一次刷新
            if (_drawerOpen)
                UpdateDrawerLabels();
        }

        #endregion

        #region 操作

        void OnCloseClicked()
        {
            CloseDrawer();
            CloseRequested?.Invoke();
        }

        void OnClearClicked()
        {
            _core.Clear();
            ClearSelection();
            RefreshLogs();
            UpdateToolbarDynamic();
            CloseDrawer();
        }

        void OnCollapseClicked()
        {
            _core.SetCollapse(!_core.Collapse);
            OnFilterChanged(true);
        }

        void OnClearOnSceneClicked()
        {
            _core.ClearOnSceneLoaded = !_core.ClearOnSceneLoaded;
            RefreshToolbarStates();
        }

        void ToggleColumn(ToolbarOption column)
        {
            switch (column)
            {
                case ToolbarOption.Time: _list.ShowTime = !_list.ShowTime; break;
                case ToolbarOption.Scene: _list.ShowScene = !_list.ShowScene; break;
                case ToolbarOption.Memory: _list.ShowMemory = !_list.ShowMemory; break;
                case ToolbarOption.Fps: _list.ShowFps = !_list.ShowFps; break;
            }
            _list.Relayout();
            RefreshToolbarStates();
        }

        void OnGroupClicked(RuntimeLogGroup group)
        {
            CloseDrawer();
            _core.SetTypeVisible(group, !_core.IsTypeVisible(group));
            OnFilterChanged(false);
        }

        void OnSearchTextChanged(string text)
        {
            _pendingSearch = text;
            _searchTimer = RuntimeLogPanelStyle.SearchDebounce;
            _searchPending = true;
        }

        void OnCopyClicked()
        {
            GUIUtility.systemCopyBuffer = HasSelection
                ? _selectedEntry.Condition + "\n\n" + _selectedEntry.Stacktrace
                : NoLogSelectedText;
            CloseDrawer();
        }

        void OnCopyAllClicked()
        {
            _builder.Clear();
            for (int i = 0; i < _core.Count; i++)
            {
                RuntimeLogEntry entry = _core.GetEntry(i);
                _builder.Append(entry.Condition).Append("\n\n").Append(entry.Stacktrace);
            }

            string all = _builder.ToString();
            GUIUtility.systemCopyBuffer = string.IsNullOrWhiteSpace(all) ? NoLogSelectedText : all;
            _builder.Clear();
            CloseDrawer();
        }

        void OnSaveClicked()
        {
            CloseDrawer();
            string path = Application.persistentDataPath + "/logs.txt";
            try
            {
                using (StreamWriter writer = new StreamWriter(path, false))
                {
                    for (int i = 0; i < _core.Count; i++)
                    {
                        RuntimeLogEntry entry = _core.GetEntry(i);
                        writer.Write(entry.Type.ToString());
                        writer.Write('\n');
                        writer.Write(entry.Condition);
                        writer.Write('\n');
                        writer.Write(entry.Stacktrace);
                        writer.WriteLine();
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[RuntimeLogPanel] 保存日志失败: " + path + "\n" + e);
                return;
            }
            Debug.Log("[RuntimeLogPanel] Logs saved to " + path);
        }

        #endregion
    }
}
