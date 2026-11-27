using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // 视图主控：只依赖数据层与虚拟列表，关闭等外部动作通过事件通知上层
    internal sealed partial class RuntimeLogPanelView
    {
        enum Page
        {
            Logs,
            Info,
        }

        // 单行自适应文本的最小字号，场景名等长文本缩到此值仍放不下时被裁掉
        const int MinBestFitFontSize = 10;

        readonly RuntimeLogCore _core;
        readonly RectTransform _root;
        readonly string _launchTimeText;
        readonly StringBuilder _builder = new StringBuilder(512);

        RectTransform _logsPage;
        RectTransform _listRect;
        RectTransform _infoPage;
        RuntimeLogPanelList _list;
        Page _page = Page.Logs;

        int _rowHeight = RuntimeLogPanelStyle.DefaultRowHeight;
        float _panelWidth;
        float _panelHeight;
        float _refreshTimer;
        float _dynamicTimer;
        int _lastVersion = -1;

        public event Action CloseRequested;

        public string UserData { get; set; } = string.Empty;

        public RuntimeLogPanelView(RuntimeLogCore core, RectTransform root, string launchTimeText)
        {
            _core = core;
            _root = root;
            _launchTimeText = launchTimeText;

            Image background = _root.gameObject.AddComponent<Image>();
            background.color = RuntimeLogPanelColors.PanelBackground;

            _logsPage = RuntimeLogPanelUIFactory.CreateRect("LogsPage", _root);
            RuntimeLogPanelUIFactory.Stretch(_logsPage);
            _infoPage = RuntimeLogPanelUIFactory.CreateRect("InfoPage", _root);
            RuntimeLogPanelUIFactory.Stretch(_infoPage);

            BuildToolbar();
            BuildList();
            BuildDetail();
            BuildDrawer();
            BuildInfoPage();
            _infoPage.gameObject.SetActive(false);
        }

        #region 生命周期

        public void SetPanelSize(float width, float height)
        {
            if (Mathf.Approximately(_panelWidth, width) && Mathf.Approximately(_panelHeight, height))
                return;
            _panelWidth = width;
            _panelHeight = height;
            ApplyLayout();
        }

        public void OnShown()
        {
            _refreshTimer = 0f;
            ShowPage(Page.Logs);
        }

        public void Tick(float deltaTime)
        {
            TickDebounce(deltaTime);

            _refreshTimer += deltaTime;
            _dynamicTimer += deltaTime;

            if (_page == Page.Logs && _refreshTimer >= RuntimeLogPanelStyle.RefreshInterval)
            {
                _refreshTimer = 0f;
                if (_core.Version != _lastVersion)
                    RefreshLogs();
            }

            if (_dynamicTimer >= RuntimeLogPanelStyle.DynamicRefreshInterval)
            {
                _dynamicTimer = 0f;
                if (_page == Page.Logs)
                    UpdateToolbarDynamic();
                else
                    UpdateInfoDynamic();
            }
        }

        void TickDebounce(float deltaTime)
        {
            if (_searchPending)
            {
                _searchTimer -= deltaTime;
                if (_searchTimer <= 0f)
                {
                    _searchPending = false;
                    _core.SetSearch(_pendingSearch);
                    OnFilterChanged(false);
                }
            }

            if (_sizePending)
            {
                _sizeTimer -= deltaTime;
                if (_sizeTimer <= 0f)
                {
                    _sizePending = false;
                    ApplyRowHeight(_pendingRowHeight);
                }
            }
        }

        #endregion

        #region 页面与布局

        void ShowPage(Page page)
        {
            _page = page;
            CloseDrawer();
            _logsPage.gameObject.SetActive(page == Page.Logs);
            _infoPage.gameObject.SetActive(page == Page.Info);
            _dynamicTimer = 0f;

            if (page == Page.Logs)
            {
                RefreshLogs();
                UpdateToolbarDynamic();
            }
            else
            {
                UpdateInfoStatic();
                UpdateInfoDynamic();
            }
        }

        void RefreshLogs()
        {
            _lastVersion = _core.Version;
            ValidateSelection();
            _list.Refresh();
        }

        // 过滤条件变化：选中项即使被过滤掉也保持选中，与原实现一致
        void OnFilterChanged(bool relayoutList)
        {
            _lastVersion = _core.Version;
            ValidateSelection();
            if (relayoutList)
                _list.Relayout();
            else
                _list.Refresh();
            RefreshToolbarStates();
            UpdateToolbarDynamic();
        }

        void ApplyRowHeight(int rowHeight)
        {
            int clamped = Mathf.Clamp(rowHeight, RuntimeLogPanelStyle.MinRowHeight, RuntimeLogPanelStyle.MaxRowHeight);
            if (clamped == _rowHeight)
                return;
            _rowHeight = clamped;
            ApplyLayout();
        }

        void ApplyLayout()
        {
            if (_panelWidth <= 0f || _panelHeight <= 0f)
                return;

            float rowHeight = _rowHeight;
            float toolbarHeight = ToolbarHeight;
            float listHeight = Mathf.Max(rowHeight, _panelHeight * RuntimeLogPanelStyle.ListHeightRatio - toolbarHeight);
            float detailHeight = Mathf.Max(rowHeight, _panelHeight * RuntimeLogPanelStyle.DetailHeightRatio - rowHeight);

            RuntimeLogPanelUIFactory.SetTopStretch(_toolbarRect, 0f, toolbarHeight);
            RuntimeLogPanelUIFactory.SetTopStretch(_listRect, toolbarHeight, listHeight);
            RuntimeLogPanelUIFactory.SetTopStretch(_detailRect, toolbarHeight + listHeight, detailHeight);
            RuntimeLogPanelUIFactory.SetBottomStretch(_infoBarRect, rowHeight);

            _list.SetMetrics(rowHeight, _panelWidth, listHeight);
            LayoutToolbar();
            LayoutDetail();
            LayoutInfoBar();
            LayoutInfoPage();
        }

        #endregion

        void BuildList()
        {
            _listRect = RuntimeLogPanelUIFactory.CreateRect("List", _logsPage);
            _list = new RuntimeLogPanelList(_core, _listRect);
            _list.EntryClicked += SelectEntry;
        }
    }
}
