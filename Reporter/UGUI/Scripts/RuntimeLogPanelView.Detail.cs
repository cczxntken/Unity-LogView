using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // 堆栈详情区 + 底部信息条 + 选中状态
    internal sealed partial class RuntimeLogPanelView
    {
        const int InfoBarGroupCount = 4;

        static readonly string[] InfoBarIcons =
        {
            RuntimeLogPanelStyle.IconTime,
            RuntimeLogPanelStyle.IconScene,
            RuntimeLogPanelStyle.IconMemory,
            RuntimeLogPanelStyle.IconFps,
        };

        readonly RawImage[] _infoBarIconImages = new RawImage[InfoBarGroupCount];
        readonly Text[] _infoBarTexts = new Text[InfoBarGroupCount];

        RectTransform _detailRect;
        RectTransform _detailContent;
        ScrollRect _detailScroll;
        Text _detailText;
        RectTransform _infoBarRect;

        RuntimeLogEntry _selectedEntry;
        int _selectedSerial;

        bool HasSelection => _selectedEntry != null && _selectedEntry.Serial == _selectedSerial;

        #region 构建

        void BuildDetail()
        {
            _detailRect = RuntimeLogPanelUIFactory.CreateRect("Detail", _logsPage);
            RuntimeLogPanelUIFactory.AddNestedCanvas(_detailRect, true);

            RectTransform viewport;
            _detailScroll = RuntimeLogPanelUIFactory.CreateScrollRect(_detailRect, "Scroll", false, out viewport, out _detailContent);

            // 详情含 '<' '>' 的堆栈，必须关闭富文本；纵向全部展开，由 content 高度决定滚动范围
            _detailText = RuntimeLogPanelUIFactory.CreateText(_detailContent, "Text", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.UpperLeft);
            _detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _detailText.verticalOverflow = VerticalWrapMode.Overflow;
            _detailText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailText.rectTransform.pivot = new Vector2(0.5f, 1f);

            Image separator = RuntimeLogPanelUIFactory.CreateImage(_detailRect, "Separator", RuntimeLogPanelColors.Separator, false);
            separator.rectTransform.anchorMin = new Vector2(0f, 1f);
            separator.rectTransform.anchorMax = new Vector2(1f, 1f);
            separator.rectTransform.pivot = new Vector2(0.5f, 1f);
            separator.rectTransform.anchoredPosition = Vector2.zero;
            separator.rectTransform.sizeDelta = new Vector2(0f, 1f);

            BuildInfoBar();
        }

        void BuildInfoBar()
        {
            Image background = RuntimeLogPanelUIFactory.CreateImage(_logsPage, "InfoBar", RuntimeLogPanelColors.ToolbarBackground, true);
            _infoBarRect = background.rectTransform;

            for (int i = 0; i < InfoBarGroupCount; i++)
            {
                RawImage icon = RuntimeLogPanelUIFactory.CreateRawImage(_infoBarRect, "Icon" + i, RuntimeLogPanelUIFactory.LoadIcon(InfoBarIcons[i]));
                Text text = RuntimeLogPanelUIFactory.CreateText(_infoBarRect, "Text" + i, 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = MinBestFitFontSize;
                _infoBarIconImages[i] = icon;
                _infoBarTexts[i] = text;
            }
            _infoBarRect.gameObject.SetActive(false);
        }

        #endregion

        #region 布局

        void LayoutDetail()
        {
            float rowHeight = _rowHeight;
            _detailText.fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            _detailScroll.scrollSensitivity = rowHeight * 0.5f;
            if (HasSelection)
                MeasureDetail();
        }

        void LayoutInfoBar()
        {
            float rowHeight = _rowHeight;
            float pad = rowHeight * 0.2f;
            float iconSize = rowHeight * 0.7f;
            float groupWidth = _panelWidth / InfoBarGroupCount;
            int fontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);

            for (int i = 0; i < InfoBarGroupCount; i++)
            {
                float x = i * groupWidth + pad;
                RuntimeLogPanelUIFactory.SetAnchored(_infoBarIconImages[i].rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(x, 0f), new Vector2(iconSize, iconSize));

                float textX = x + iconSize + pad;
                _infoBarTexts[i].fontSize = fontSize;
                _infoBarTexts[i].resizeTextMaxSize = fontSize;
                RuntimeLogPanelUIFactory.SetAnchored(_infoBarTexts[i].rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(textX, 0f), new Vector2(Mathf.Max(1f, groupWidth - (textX - x) - pad), rowHeight));
            }
        }

        // 详情内容高度由文本预计算得到，不使用 ContentSizeFitter，避免选中变化触发布局重建
        void MeasureDetail()
        {
            float pad = _rowHeight * 0.2f;
            float width = Mathf.Max(1f, _panelWidth - pad * 2f);
            string text = _detailText.text;
            TextGenerationSettings settings = _detailText.GetGenerationSettings(new Vector2(width, 0f));
            float height = _detailText.cachedTextGeneratorForLayout.GetPreferredHeight(text, settings) / _detailText.pixelsPerUnit;

            RectTransform textRect = _detailText.rectTransform;
            textRect.anchoredPosition = new Vector2(0f, -pad);
            textRect.sizeDelta = new Vector2(-pad * 2f, height);
            _detailContent.sizeDelta = new Vector2(0f, height + pad * 2f);
        }

        #endregion

        #region 选中

        void SelectEntry(RuntimeLogEntry entry)
        {
            _selectedEntry = entry;
            _selectedSerial = entry.Serial;
            _list.SetSelected(entry);
            ApplyDetail(entry);
            ApplyInfoBar(entry);
        }

        void ClearSelection()
        {
            if (_selectedEntry == null)
                return;

            _selectedEntry = null;
            _selectedSerial = 0;
            _list.SetSelected(null);
            _detailText.text = string.Empty;
            _detailContent.sizeDelta = Vector2.zero;
            _infoBarRect.gameObject.SetActive(false);
        }

        void ValidateSelection()
        {
            if (_selectedEntry != null && !HasSelection)
                ClearSelection();
        }

        void ApplyDetail(RuntimeLogEntry entry)
        {
            _builder.Clear().Append(entry.Condition).Append("\n\n").Append(entry.Stacktrace);
            if (_builder.Length > RuntimeLogPanelStyle.MaxDetailChars)
            {
                _builder.Length = RuntimeLogPanelStyle.MaxDetailChars;
                _builder.Append("\n...");
            }

            _detailText.text = _builder.ToString();
            _builder.Clear();
            _detailContent.anchoredPosition = Vector2.zero;
            MeasureDetail();
        }

        void ApplyInfoBar(RuntimeLogEntry entry)
        {
            _infoBarTexts[0].text = entry.GetTimeText();
            _infoBarTexts[1].text = _core.GetSceneName(entry.SceneId);
            _infoBarTexts[2].text = entry.GetMemoryText();
            _infoBarTexts[3].text = entry.GetFpsText();
            _infoBarRect.gameObject.SetActive(true);
        }

        #endregion
    }
}
