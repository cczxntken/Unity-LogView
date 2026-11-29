using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // 虚拟列表：content 高度 = 条数 * 行高，行对象按 index % 池大小复用，滚动一行只重绑一行
    internal sealed class RuntimeLogPanelList
    {
        const int ParkedIndex = -1;
        const float TrackWidthRatio = 0.6f;

        static readonly Color RowSelectedOpaque = new Color(
            RuntimeLogPanelColors.RowSelected.r, RuntimeLogPanelColors.RowSelected.g, RuntimeLogPanelColors.RowSelected.b, 1f);
        static readonly Color TrackColor = new Color(1f, 1f, 1f, 0.03f);
        static readonly Color ThumbColor = new Color(
            RuntimeLogPanelColors.TextSecondary.r, RuntimeLogPanelColors.TextSecondary.g, RuntimeLogPanelColors.TextSecondary.b, 0.55f);

        sealed class RowView
        {
            public RectTransform Rect;
            public Image Background;
            public Button Button;
            public RawImage Icon;
            public Text Message;
            public Image RightBackdrop;
            public Text Repeat;
            public Text Time;
            public Text Scene;
            public Text Memory;
            public Text Fps;

            public int Index = ParkedIndex;
            public RuntimeLogEntry Entry;
            public int Serial;
            public int RepeatCount = -1;
            public bool Selected;
            public int LayoutVersion = -1;
            public Texture IconTexture;
        }

        readonly RuntimeLogCore _core;
        readonly RectTransform _container;
        readonly ScrollRect _scrollRect;
        readonly RectTransform _content;
        readonly List<RowView> _rows = new List<RowView>();
        readonly Texture2D _iconLog;
        readonly Texture2D _iconWarning;
        readonly Texture2D _iconError;
        readonly Texture2D _iconAssert;
        readonly Texture2D _iconException;

        RectTransform _track;
        Image _trackImage;
        RectTransform _thumb;
        Image _thumbImage;

        float _rowHeight = RuntimeLogPanelStyle.DefaultRowHeight;
        float _viewWidth;
        float _viewHeight;
        float _contentHeight = -1f;
        int _fontSize;
        int _secondaryFontSize;
        int _activeRowCount;
        int _firstVisible = -1;
        int _layoutVersion;
        bool _layoutCollapse;
        bool _stickBottom = true;
        long _seenEvicted;
        float _thumbHeight = -1f;
        float _thumbTop = -1f;
        bool _thumbVisible = true;

        RuntimeLogEntry _selectedEntry;
        int _selectedSerial;

        public bool ShowTime;
        public bool ShowScene;
        public bool ShowMemory;
        public bool ShowFps;

        public event Action<RuntimeLogEntry> EntryClicked;

        public RuntimeLogPanelList(RuntimeLogCore core, RectTransform container)
        {
            _core = core;
            _container = container;
            _iconLog = RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconLog);
            _iconWarning = RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconWarning);
            _iconError = RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconError);
            _iconAssert = RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconAssert);
            _iconException = RuntimeLogPanelUIFactory.LoadIcon(RuntimeLogPanelStyle.IconException);

            RuntimeLogPanelUIFactory.AddNestedCanvas(container, true);
            RectTransform viewport;
            _scrollRect = RuntimeLogPanelUIFactory.CreateScrollRect(container, "Scroll", false, out viewport, out _content);
            _scrollRect.onValueChanged.AddListener(OnScrollChanged);
            BuildThumb();
        }

        #region 构建与布局

        void BuildThumb()
        {
            _trackImage = RuntimeLogPanelUIFactory.CreateImage(_container, "Track", TrackColor, true);
            _track = _trackImage.rectTransform;
            _thumbImage = RuntimeLogPanelUIFactory.CreateImage(_track, "Thumb", ThumbColor, false);
            _thumb = _thumbImage.rectTransform;
            _thumb.anchorMin = new Vector2(0f, 1f);
            _thumb.anchorMax = new Vector2(1f, 1f);
            _thumb.pivot = new Vector2(0.5f, 1f);

            RuntimeLogPanelScrollThumb handler = _track.gameObject.AddComponent<RuntimeLogPanelScrollThumb>();
            handler.Track = _track;
            handler.Dragged = OnThumbDragged;
        }

        RowView CreateRow()
        {
            RowView row = new RowView();
            row.Rect = RuntimeLogPanelUIFactory.CreateRect("Row", _content);
            row.Rect.anchorMin = new Vector2(0f, 1f);
            row.Rect.anchorMax = new Vector2(1f, 1f);
            row.Rect.pivot = new Vector2(0.5f, 1f);

            row.Background = row.Rect.gameObject.AddComponent<Image>();
            row.Background.color = RuntimeLogPanelColors.RowEven;
            row.Button = row.Rect.gameObject.AddComponent<Button>();
            row.Button.transition = Selectable.Transition.None;
            row.Button.targetGraphic = row.Background;
            Navigation navigation = row.Button.navigation;
            navigation.mode = Navigation.Mode.None;
            row.Button.navigation = navigation;
            row.Button.onClick.AddListener(() => OnRowClicked(row));

            row.Icon = RuntimeLogPanelUIFactory.CreateRawImage(row.Rect, "Icon", _iconLog);
            row.Message = RuntimeLogPanelUIFactory.CreateText(row.Rect, "Message", 16, RuntimeLogPanelColors.LogText, TextAnchor.MiddleLeft);
            // 正文横向不裁剪，右侧列区需要底色遮住溢出的正文
            row.RightBackdrop = RuntimeLogPanelUIFactory.CreateImage(row.Rect, "RightBackdrop", RuntimeLogPanelColors.RowEven, false);
            row.Repeat = RuntimeLogPanelUIFactory.CreateText(row.Rect, "Repeat", 16, RuntimeLogPanelColors.Accent, TextAnchor.MiddleRight, FontStyle.Bold);
            row.Time = CreateColumnText(row.Rect, "Time");
            row.Scene = CreateColumnText(row.Rect, "Scene");
            row.Memory = CreateColumnText(row.Rect, "Memory");
            row.Fps = CreateColumnText(row.Rect, "Fps");
            return row;
        }

        static Text CreateColumnText(Transform parent, string name)
        {
            Text text = RuntimeLogPanelUIFactory.CreateText(parent, name, 16, RuntimeLogPanelColors.TextSecondary, TextAnchor.MiddleLeft);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return text;
        }

        public void SetMetrics(float rowHeight, float width, float height)
        {
            _rowHeight = rowHeight;
            _viewHeight = height;

            float trackWidth = rowHeight * TrackWidthRatio;
            _viewWidth = Mathf.Max(1f, width - trackWidth);
            _scrollRect.scrollSensitivity = rowHeight * 0.5f;
            RuntimeLogPanelUIFactory.Stretch((RectTransform)_scrollRect.transform, 0f, trackWidth, 0f, 0f);
            _track.anchorMin = new Vector2(1f, 0f);
            _track.anchorMax = new Vector2(1f, 1f);
            _track.pivot = new Vector2(1f, 0.5f);
            _track.anchoredPosition = Vector2.zero;
            _track.sizeDelta = new Vector2(trackWidth, 0f);

            Relayout();
        }

        // 行高、列开关、折叠态任一变化后调用：重排行内元素并强制重绑可见行
        public void Relayout()
        {
            EnsurePool();
            LayoutRows();
            _layoutVersion++;
            _contentHeight = -1f;
            _thumbHeight = -1f;
            _thumbTop = -1f;
            _firstVisible = -1;
            Refresh();
        }

        void EnsurePool()
        {
            int need = Mathf.CeilToInt(_viewHeight / _rowHeight) + 2;
            while (_rows.Count < need)
                _rows.Add(CreateRow());
            _activeRowCount = need;
        }

        void LayoutRows()
        {
            float r = _rowHeight;
            float pad = r * 0.2f;
            float iconSize = r * 0.7f;
            _fontSize = RuntimeLogPanelStyle.RowFontSizeOf(r);
            _secondaryFontSize = RuntimeLogPanelStyle.RowSecondaryFontSizeOf(r);
            _layoutCollapse = _core.Collapse;

            for (int i = 0; i < _rows.Count; i++)
            {
                RowView row = _rows[i];
                row.Rect.sizeDelta = new Vector2(0f, r);

                RectTransform iconRect = row.Icon.rectTransform;
                RuntimeLogPanelUIFactory.SetAnchored(iconRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(pad, 0f), new Vector2(iconSize, iconSize));

                float messageX = pad * 2f + iconSize;
                RuntimeLogPanelUIFactory.SetAnchored(row.Message.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(messageX, 0f), new Vector2(Mathf.Max(1f, _viewWidth - messageX), r));
                row.Message.fontSize = _fontSize;

                float x = pad;
                PlaceRight(row.Fps, ShowFps, r * 2.2f, ref x);
                PlaceRight(row.Memory, ShowMemory, r * 2.6f, ref x);
                PlaceRight(row.Scene, ShowScene, r * 3.5f, ref x);
                PlaceRight(row.Time, ShowTime, r * 2.4f, ref x);
                if (_layoutCollapse && x > pad)
                    x += pad;
                PlaceRight(row.Repeat, _layoutCollapse, r * 1.6f, ref x);

                bool hasRight = x > pad;
                row.RightBackdrop.enabled = hasRight;
                if (hasRight)
                {
                    RuntimeLogPanelUIFactory.SetAnchored(row.RightBackdrop.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        Vector2.zero, new Vector2(x + pad * 0.5f, r));
                }

                if (i >= _activeRowCount)
                    Park(row);
            }
        }

        void PlaceRight(Text text, bool visible, float width, ref float x)
        {
            text.enabled = visible;
            if (!visible)
                return;
            RuntimeLogPanelUIFactory.SetAnchored(text.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-x, 0f), new Vector2(width, _rowHeight));
            text.fontSize = _secondaryFontSize;
            x += width;
        }

        #endregion

        #region 数据同步与绑定

        public void Refresh()
        {
            float contentHeight = _core.FilteredCount * _rowHeight;
            if (contentHeight != _contentHeight)
            {
                _contentHeight = contentHeight;
                _content.sizeDelta = new Vector2(0f, contentHeight);
            }

            // 队首被淘汰后全部索引整体前移，未贴底时需反向补偿滚动位置，避免正在阅读的内容漂移
            long evicted = _core.FilteredEvictedTotal;
            int shift = (int)(evicted - _seenEvicted);
            _seenEvicted = evicted;

            float y = ScrollY;
            float max = MaxScroll();
            float target = _stickBottom ? max : Mathf.Clamp(y - shift * _rowHeight, 0f, max);
            if (target != y)
                _content.anchoredPosition = new Vector2(0f, target);

            RebindVisible(true);
            UpdateThumb();
        }

        public void SetSelected(RuntimeLogEntry entry)
        {
            _selectedEntry = entry;
            _selectedSerial = entry != null ? entry.Serial : 0;
            RebindVisible(true);
        }

        float ScrollY => _content.anchoredPosition.y;

        float MaxScroll()
        {
            return Mathf.Max(0f, _contentHeight - _viewHeight);
        }

        void OnScrollChanged(Vector2 position)
        {
            HandleScroll();
        }

        void HandleScroll()
        {
            _stickBottom = ScrollY >= MaxScroll() - _rowHeight * 0.5f;
            RebindVisible(false);
            UpdateThumb();
        }

        void RebindVisible(bool force)
        {
            int count = _core.FilteredCount;
            int first = count == 0 ? 0 : Mathf.Clamp((int)(ScrollY / _rowHeight), 0, count - 1);
            if (!force && first == _firstVisible)
                return;
            _firstVisible = first;

            int poolSize = _activeRowCount;
            int last = Mathf.Min(count, first + poolSize);
            for (int i = first; i < last; i++)
                Bind(_rows[i % poolSize], i);
            for (int i = last; i < first + poolSize; i++)
                Park(_rows[i % poolSize]);
        }

        void Bind(RowView row, int index)
        {
            RuntimeLogEntry entry = _core.GetFiltered(index);
            bool layoutChanged = row.LayoutVersion != _layoutVersion;
            bool moved = layoutChanged || row.Index != index;
            bool contentChanged = layoutChanged || row.Entry != entry || row.Serial != entry.Serial;
            bool selected = _selectedEntry == entry && _selectedSerial == entry.Serial;

            if (moved)
            {
                row.Rect.anchoredPosition = new Vector2(0f, -index * _rowHeight);
                row.Index = index;
            }

            if (contentChanged)
            {
                row.Entry = entry;
                row.Serial = entry.Serial;
                row.Message.text = entry.GetRowText();
                row.Message.color = RuntimeLogPanelColors.GetLogTextColor(entry.Type);

                Texture icon = GetTypeIcon(entry.Type);
                if (row.IconTexture != icon)
                {
                    row.IconTexture = icon;
                    row.Icon.texture = icon;
                }

                if (ShowTime)
                    row.Time.text = entry.GetTimeText();
                if (ShowScene)
                    row.Scene.text = _core.GetSceneName(entry.SceneId);
                if (ShowMemory)
                    row.Memory.text = entry.GetMemoryText();
                if (ShowFps)
                    row.Fps.text = entry.GetFpsText();
            }

            if (_layoutCollapse && (contentChanged || row.RepeatCount != entry.RepeatCount))
            {
                row.RepeatCount = entry.RepeatCount;
                row.Repeat.text = entry.RepeatCount.ToString();
            }

            if (moved || contentChanged || row.Selected != selected)
            {
                row.Selected = selected;
                Color baseColor = (index & 1) == 0 ? RuntimeLogPanelColors.RowEven : RuntimeLogPanelColors.RowOdd;
                row.Background.color = selected ? RuntimeLogPanelColors.RowSelected : baseColor;
                row.RightBackdrop.color = selected ? RowSelectedOpaque : baseColor;
            }

            row.LayoutVersion = _layoutVersion;
        }

        // 不使用 SetActive 轮换：无数据的行挪到 content 顶端之上，由 RectMask2D 裁掉
        void Park(RowView row)
        {
            if (row.Index == ParkedIndex)
                return;
            row.Index = ParkedIndex;
            row.Entry = null;
            row.Rect.anchoredPosition = new Vector2(0f, _rowHeight);
        }

        Texture GetTypeIcon(LogType type)
        {
            switch (type)
            {
                case LogType.Log: return _iconLog;
                case LogType.Warning: return _iconWarning;
                case LogType.Error: return _iconError;
                case LogType.Assert: return _iconAssert;
                case LogType.Exception: return _iconException;
                default: return _iconError;
            }
        }

        void OnRowClicked(RowView row)
        {
            RuntimeLogEntry entry = row.Entry;
            if (entry == null || entry.Serial != row.Serial)
                return;
            EntryClicked?.Invoke(entry);
        }

        #endregion

        #region 滑块

        void UpdateThumb()
        {
            bool scrollable = _contentHeight > _viewHeight + 0.5f;
            if (_thumbVisible != scrollable)
            {
                _thumbVisible = scrollable;
                _thumbImage.enabled = scrollable;
                _trackImage.raycastTarget = scrollable;
            }
            if (!scrollable)
                return;

            float thumbHeight = Mathf.Max(_rowHeight, _viewHeight * _viewHeight / _contentHeight);
            float max = MaxScroll();
            float top = (_viewHeight - thumbHeight) * (max > 0f ? Mathf.Clamp01(ScrollY / max) : 0f);
            if (thumbHeight != _thumbHeight)
            {
                _thumbHeight = thumbHeight;
                _thumb.sizeDelta = new Vector2(-_rowHeight * 0.2f, thumbHeight);
            }
            if (top != _thumbTop)
            {
                _thumbTop = top;
                _thumb.anchoredPosition = new Vector2(0f, -top);
            }
        }

        void OnThumbDragged(float yFromTop)
        {
            float travel = Mathf.Max(1f, _viewHeight - _thumbHeight);
            float t = Mathf.Clamp01((yFromTop - _thumbHeight * 0.5f) / travel);
            _scrollRect.StopMovement();
            _content.anchoredPosition = new Vector2(0f, t * MaxScroll());
            HandleScroll();
        }

        #endregion
    }
}
