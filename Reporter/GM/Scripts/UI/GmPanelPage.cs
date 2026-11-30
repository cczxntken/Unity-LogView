#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using RuntimeLogPanel;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeGmPanel
{
    // GM 页：复用日志面板的 Canvas 与样式，条目来自 GmRegistry 快照，过滤只切换行显隐不重建条目
    internal sealed class GmPanelPage : IRuntimePanelPage
    {
        const string AllCategory = "All";

        readonly List<GmRowView> _rows = new List<GmRowView>(64);
        readonly List<RuntimeLogTextButton> _chips = new List<RuntimeLogTextButton>(8);
        readonly List<string> _chipFilters = new List<string>(8);
        readonly List<RuntimeLogTextButton> _popupOptions = new List<RuntimeLogTextButton>(16);
        readonly HashSet<string> _matchedCategories = new HashSet<string>();

        RectTransform _root;
        RectTransform _header;
        RectTransform _searchRoot;
        InputField _searchInput;
        RuntimeLogIconButton _btnBack;
        RuntimeLogIconButton _btnClose;
        RectTransform _categoryRect;
        RectTransform _categoryContent;
        ScrollRect _categoryScroll;
        RectTransform _listRect;
        RectTransform _listViewport;
        RectTransform _listContent;
        ScrollRect _listScroll;
        Text _emptyText;

        RectTransform _popupRoot;
        RectTransform _popupPanel;
        RectTransform _popupContent;
        ScrollRect _popupScroll;
        GmEntry _popupEntry;

        string _categoryFilter;
        string _search = string.Empty;
        string _pendingSearch = string.Empty;
        float _searchTimer;
        bool _searchPending;
        float _dynamicTimer;
        int _builtVersion = -1;

        float _width;
        float _height;
        float _rowHeight;

        public string Id => RuntimeLogPanelBootstrap.GmPageId;

        public string Title => "GM";

        #region 构建

        public void Build(RectTransform pageRoot)
        {
            _root = pageRoot;
            RuntimeLogPanelUIFactory.AddNestedCanvas(pageRoot, true);

            BuildHeader();
            BuildCategoryBar();
            BuildEntryList();
            BuildPopup();
        }

        void BuildHeader()
        {
            Image background = RuntimeLogPanelUIFactory.CreateImage(_root, "Header", RuntimeLogPanelColors.ToolbarBackground, true);
            _header = background.rectTransform;
            RuntimeLogPanelUIFactory.AddNestedCanvas(_header, true);

            Image separator = RuntimeLogPanelUIFactory.CreateImage(_header, "Separator", RuntimeLogPanelColors.Separator, false);
            RuntimeLogPanelUIFactory.SetBottomStretch(separator.rectTransform, RuntimeLogPanelStyle.ToolbarSeparatorHeight);

            _btnBack = RuntimeLogPanelUIFactory.CreateIconButton(_header, "Back", RuntimeLogPanelStyle.IconBack);
            _btnBack.Button.onClick.AddListener(OnBackClicked);

            _btnClose = RuntimeLogPanelUIFactory.CreateIconButton(_header, "Close", RuntimeLogPanelStyle.IconClose);
            _btnClose.Button.onClick.AddListener(OnCloseClicked);

            Image border = RuntimeLogPanelUIFactory.CreateImage(_header, "Search", RuntimeLogPanelColors.SearchBorder, false);
            _searchRoot = border.rectTransform;
            Image fill = RuntimeLogPanelUIFactory.CreateImage(_searchRoot, "Fill", RuntimeLogPanelColors.SearchBackground, false);
            RuntimeLogPanelUIFactory.Stretch(fill.rectTransform, RuntimeLogPanelStyle.DividerWidth, RuntimeLogPanelStyle.DividerWidth,
                RuntimeLogPanelStyle.DividerWidth, RuntimeLogPanelStyle.DividerWidth);

            _searchInput = RuntimeLogPanelUIFactory.CreateInputField(_searchRoot, "Input", "Search GM...");
            RuntimeLogPanelUIFactory.Stretch((RectTransform)_searchInput.transform);
            _searchInput.onValueChanged.AddListener(OnSearchTextChanged);
        }

        void BuildCategoryBar()
        {
            _categoryRect = RuntimeLogPanelUIFactory.CreateRect("CategoryBar", _root);
            _categoryScroll = RuntimeLogPanelUIFactory.CreateScrollRect(_categoryRect, "Scroll", true, out _, out _categoryContent);
        }

        void BuildEntryList()
        {
            _listRect = RuntimeLogPanelUIFactory.CreateRect("EntryList", _root);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_listRect, true);
            _listScroll = RuntimeLogPanelUIFactory.CreateScrollRect(_listRect, "Scroll", false, out _listViewport, out _listContent);
            RuntimeLogPanelUIFactory.CreateThinVerticalScrollbar(_listScroll, _listViewport, _listRect);

            _emptyText = RuntimeLogPanelUIFactory.CreateText(_listViewport, "Empty", 16, RuntimeLogPanelColors.TextSecondary, TextAnchor.MiddleCenter);
            RuntimeLogPanelUIFactory.Stretch(_emptyText.rectTransform);
            _emptyText.text = "No GM entries";
            _emptyText.gameObject.SetActive(false);
        }

        void BuildPopup()
        {
            _popupRoot = RuntimeLogPanelUIFactory.CreateRect("EnumPopup", _root);
            RuntimeLogPanelUIFactory.Stretch(_popupRoot);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_popupRoot, true);

            Image catcher = RuntimeLogPanelUIFactory.CreateRaycastCatcher(_popupRoot, "Catcher");
            RuntimeLogPanelUIFactory.Stretch(catcher.rectTransform);
            Button catcherButton = catcher.gameObject.AddComponent<Button>();
            catcherButton.transition = Selectable.Transition.None;
            catcherButton.onClick.AddListener(ClosePopup);

            Image panel = RuntimeLogPanelUIFactory.CreateImage(_popupRoot, "Panel", RuntimeLogPanelColors.ToolbarBackground, true);
            _popupPanel = panel.rectTransform;
            _popupScroll = RuntimeLogPanelUIFactory.CreateScrollRect(_popupPanel, "Scroll", false, out _, out _popupContent);

            _popupRoot.gameObject.SetActive(false);
        }

        #endregion

        #region 布局

        public void Layout(float width, float height, float rowHeight)
        {
            if (width <= 0f || height <= 0f)
                return;

            _width = width;
            _height = height;
            _rowHeight = rowHeight;

            float pad = rowHeight * 0.2f;
            float side = rowHeight * 2f;
            float left = rowHeight * 0.5f;
            float gap = RuntimeLogPanelStyle.ToolbarGroupGap;
            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Vector2 topLeft = new Vector2(0f, 1f);

            float headerHeight = side + pad * 2f;
            RuntimeLogPanelUIFactory.SetTopStretch(_header, 0f, headerHeight);

            RuntimeLogPanelUIFactory.SetAnchored(_btnBack.Rect, topLeft, topLeft, new Vector2(left, -pad), new Vector2(side, side));
            _btnBack.SetSize(side, side);
            RuntimeLogPanelUIFactory.SetAnchored(_btnClose.Rect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-left, -pad), new Vector2(side, side));
            _btnClose.SetSize(side, side);

            float searchX = left + side + gap;
            float searchWidth = Mathf.Max(rowHeight * 2f, width - searchX - side - gap - left);
            RuntimeLogPanelUIFactory.SetAnchored(_searchRoot, topLeft, topLeft, new Vector2(searchX, -pad), new Vector2(searchWidth, side));
            _searchInput.textComponent.fontSize = fontSize;
            RuntimeLogPanelUIFactory.Stretch(_searchInput.textComponent.rectTransform, pad, pad, 0f, 0f);
            Text placeholder = (Text)_searchInput.placeholder;
            placeholder.fontSize = fontSize;
            RuntimeLogPanelUIFactory.Stretch(placeholder.rectTransform, pad, pad, 0f, 0f);

            float categoryHeight = rowHeight * 1.6f;
            RuntimeLogPanelUIFactory.SetTopStretch(_categoryRect, headerHeight, categoryHeight);
            _categoryScroll.scrollSensitivity = rowHeight * 0.5f;
            LayoutChips(left, fontSize);

            float listHeight = Mathf.Max(rowHeight, height - headerHeight - categoryHeight);
            RuntimeLogPanelUIFactory.SetTopStretch(_listRect, headerHeight + categoryHeight, listHeight);
            _listScroll.scrollSensitivity = rowHeight * 0.5f;
            _emptyText.fontSize = fontSize;

            RelayoutRows();
        }

        void LayoutChips(float left, int fontSize)
        {
            float chipHeight = _rowHeight * 1.2f;
            float chipPad = _rowHeight * 0.5f;
            float gap = RuntimeLogPanelStyle.ToolbarGroupGap;
            float x = left;

            for (int i = 0; i < _chips.Count; i++)
            {
                RuntimeLogTextButton chip = _chips[i];
                chip.Label.fontSize = fontSize;
                chip.Label.resizeTextMaxSize = fontSize;
                float chipWidth = Mathf.Max(chip.Label.preferredWidth, fontSize * 2f) + chipPad * 2f;
                RuntimeLogPanelUIFactory.SetAnchored(chip.Rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(x, 0f), new Vector2(chipWidth, chipHeight));
                x += chipWidth + gap;
            }

            _categoryContent.sizeDelta = new Vector2(x + left, 0f);
        }

        void RelayoutRows()
        {
            if (_width <= 0f)
                return;

            float rowWidth = _width - RuntimeLogPanelStyle.VerticalScrollbarWidth;
            for (int i = 0; i < _rows.Count; i++)
                _rows[i].Layout(rowWidth, _rowHeight);
            ApplyFilter();
        }

        #endregion

        #region 生命周期

        public void OnShown()
        {
            GmRegistry.FlushPendingScans();
            _dynamicTimer = 0f;
            Rebuild();
        }

        public void OnHidden()
        {
            ClosePopup();
            if (_searchInput != null && _searchInput.isFocused)
                _searchInput.DeactivateInputField();
        }

        public void Tick(float deltaTime)
        {
            if (_searchPending)
            {
                _searchTimer -= deltaTime;
                if (_searchTimer <= 0f)
                {
                    _searchPending = false;
                    _search = _pendingSearch;
                    ApplyFilter();
                }
            }

            if (GmRegistry.HasPendingScans || GmRegistry.Version != _builtVersion)
            {
                GmRegistry.FlushPendingScans();
                if (GmRegistry.Version != _builtVersion)
                    Rebuild();
                return;
            }

            _dynamicTimer += deltaTime;
            if (_dynamicTimer < RuntimeLogPanelStyle.DynamicRefreshInterval)
                return;

            _dynamicTimer = 0f;

            // 取一次快照顺带剔除已销毁 owner；若因此丢条目则直接重建，避免继续读失效对象
            GmRegistry.Snapshot();
            if (GmRegistry.Version != _builtVersion)
            {
                Rebuild();
                return;
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Rect.gameObject.activeSelf)
                    _rows[i].Refresh();
            }
        }

        #endregion

        #region 重建与过滤

        void Rebuild()
        {
            _builtVersion = GmRegistry.Version;
            float scrollY = _listContent.anchoredPosition.y;

            ClosePopup();
            ClearRows();

            IReadOnlyList<GmEntry> entries = GmRegistry.Snapshot();
            RebuildChips(entries);
            BuildRows(entries);
            RelayoutRows();
            RestoreScroll(scrollY);
        }

        void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                RectTransform rect = _rows[i].Rect;
                rect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(rect.gameObject);
            }

            _rows.Clear();
        }

        void RebuildChips(IReadOnlyList<GmEntry> entries)
        {
            for (int i = 0; i < _chips.Count; i++)
            {
                RectTransform rect = _chips[i].Rect;
                rect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(rect.gameObject);
            }

            _chips.Clear();
            _chipFilters.Clear();
            AddChip(null, AllCategory);

            for (int i = 0; i < entries.Count; i++)
            {
                string category = entries[i].Category;
                if (_chipFilters.Contains(category))
                    continue;
                AddChip(category, category);
            }

            if (_categoryFilter != null && !_chipFilters.Contains(_categoryFilter))
                _categoryFilter = null;

            RefreshChipStates();
        }

        void AddChip(string category, string label)
        {
            RuntimeLogTextButton chip = RuntimeLogPanelUIFactory.CreateTextButton(_categoryContent, "Chip", label);
            chip.Button.onClick.AddListener(() => OnCategoryClicked(category));
            _chips.Add(chip);
            _chipFilters.Add(category);
        }

        void RefreshChipStates()
        {
            for (int i = 0; i < _chips.Count; i++)
                _chips[i].SetActiveState(string.Equals(_chipFilters[i], _categoryFilter, StringComparison.Ordinal));
        }

        void BuildRows(IReadOnlyList<GmEntry> entries)
        {
            string currentCategory = null;
            for (int i = 0; i < entries.Count; i++)
            {
                GmEntry entry = entries[i];
                if (entry.Category != currentCategory)
                {
                    currentCategory = entry.Category;
                    _rows.Add(GmRowViews.CreateCategory(currentCategory, _listContent));
                }

                _rows.Add(GmRowViews.Create(entry, _listContent, OpenEnumPopup));
            }
        }

        void RestoreScroll(float scrollY)
        {
            float max = Mathf.Max(0f, _listContent.sizeDelta.y - _listViewport.rect.height);
            _listContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrollY, 0f, max));
        }

        void ApplyFilter()
        {
            _matchedCategories.Clear();
            for (int i = 0; i < _rows.Count; i++)
            {
                GmEntry entry = _rows[i].Entry;
                if (entry != null && IsMatch(entry))
                    _matchedCategories.Add(entry.Category);
            }

            float y = 0f;
            int visible = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                GmRowView row = _rows[i];
                bool show = row.Entry != null ? IsMatch(row.Entry) : _matchedCategories.Contains(row.Category);
                row.Rect.gameObject.SetActive(show);
                if (!show)
                    continue;

                row.Rect.anchoredPosition = new Vector2(0f, -y);
                y += row.Height;
                visible++;
            }

            _listContent.sizeDelta = new Vector2(0f, y);
            // 过滤后内容变短时把滚动位置收回边界内，避免出现空白区
            float maxScroll = Mathf.Max(0f, y - _listViewport.rect.height);
            if (_listContent.anchoredPosition.y > maxScroll)
                _listContent.anchoredPosition = new Vector2(0f, maxScroll);
            _emptyText.gameObject.SetActive(visible == 0);
        }

        bool IsMatch(GmEntry entry)
        {
            if (_categoryFilter != null && entry.Category != _categoryFilter)
                return false;

            if (_search.Length == 0)
                return true;

            return entry.DisplayName.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0
                || entry.Category.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void OnCategoryClicked(string category)
        {
            _categoryFilter = category;
            RefreshChipStates();
            ApplyFilter();
            _listContent.anchoredPosition = Vector2.zero;
        }

        void OnSearchTextChanged(string text)
        {
            _pendingSearch = text ?? string.Empty;
            _searchTimer = RuntimeLogPanelStyle.SearchDebounce;
            _searchPending = true;
        }

        #endregion

        #region 枚举浮层

        void OpenEnumPopup(GmEntry entry)
        {
            if (entry == null || entry.EnumNames == null || entry.EnumNames.Length == 0)
                return;

            ClosePopup();
            _popupEntry = entry;

            long current = 0L;
            try
            {
                current = entry.EnumGetter();
            }
            catch (Exception e)
            {
                Debug.LogError("[RuntimeGmPanel] 读取 GM 枚举失败: " + entry.Category + "/" + entry.DisplayName + "\n" + e);
            }

            float pad = _rowHeight * 0.2f;
            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(_rowHeight);
            float optionHeight = _rowHeight * 1.1f;
            float panelWidth = Mathf.Min(_width * 0.6f, 560f);
            float contentHeight = entry.EnumNames.Length * optionHeight;
            float panelHeight = Mathf.Min(contentHeight + pad * 2f, _height * 0.6f);

            RuntimeLogPanelUIFactory.SetAnchored(_popupPanel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(panelWidth, panelHeight));
            _popupScroll.scrollSensitivity = _rowHeight * 0.5f;
            _popupContent.sizeDelta = new Vector2(0f, contentHeight);

            for (int i = 0; i < entry.EnumNames.Length; i++)
            {
                int index = i;
                RuntimeLogTextButton option = RuntimeLogPanelUIFactory.CreateTextButton(_popupContent, "Option" + i, entry.EnumNames[i]);
                option.Label.fontSize = fontSize;
                option.Label.resizeTextMaxSize = fontSize;
                RuntimeLogPanelUIFactory.SetAnchored(option.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(pad, -i * optionHeight - pad), new Vector2(panelWidth - pad * 2f, optionHeight));
                option.SetActiveState(entry.EnumValues[i] == current);
                option.Button.onClick.AddListener(() => SelectEnum(index));
                _popupOptions.Add(option);
            }

            _popupRoot.gameObject.SetActive(true);
        }

        void SelectEnum(int index)
        {
            GmEntry entry = _popupEntry;
            ClosePopup();
            if (entry == null)
                return;

            try
            {
                entry.EnumSetter(entry.EnumValues[index]);
            }
            catch (Exception e)
            {
                Debug.LogError("[RuntimeGmPanel] 写入 GM 枚举失败: " + entry.Category + "/" + entry.DisplayName + "\n" + e);
            }
        }

        void ClosePopup()
        {
            _popupEntry = null;
            _popupRoot.gameObject.SetActive(false);

            for (int i = 0; i < _popupOptions.Count; i++)
            {
                RectTransform rect = _popupOptions[i].Rect;
                rect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(rect.gameObject);
            }

            _popupOptions.Clear();
        }

        #endregion

        #region 头部操作

        void OnBackClicked()
        {
            RuntimeLogPanelBootstrap.ShowLogsPage();
        }

        void OnCloseClicked()
        {
            RuntimeLogPanelBootstrap.Hide();
        }

        #endregion
    }
}
#endif