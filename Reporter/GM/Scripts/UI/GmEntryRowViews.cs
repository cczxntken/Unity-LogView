#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using RuntimeLogPanel;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeGmPanel
{
    internal readonly struct GmBorderedInput
    {
        public readonly RectTransform Border;
        public readonly InputField Input;

        public GmBorderedInput(RectTransform border, InputField input)
        {
            Border = border;
            Input = input;
        }
    }

    // GM 行视图基类：手工定位（不使用 LayoutGroup），行高与字号全部由 rowHeight 驱动
    internal abstract class GmRowView
    {
        protected const float LabelWidthRatio = 0.42f;
        protected const string ErrorText = "<Error>";

        public readonly RectTransform Rect;
        public readonly GmEntry Entry;
        public readonly string Category;
        public float Height { get; protected set; }

        protected float Width;
        protected float RowHeight;
        protected int FontSize;
        protected int SecondaryFontSize;

        protected GmRowView(GmEntry entry, string category, Transform parent, string name)
        {
            Entry = entry;
            Category = category;
            Rect = RuntimeLogPanelUIFactory.CreateRect(name, parent);
            Rect.anchorMin = new Vector2(0f, 1f);
            Rect.anchorMax = new Vector2(1f, 1f);
            Rect.pivot = new Vector2(0.5f, 1f);
        }

        public abstract void Layout(float width, float rowHeight);

        public virtual void Refresh()
        {
        }

        protected float Pad => RowHeight * 0.2f;

        protected float ControlX => Width * LabelWidthRatio;

        protected float ControlWidth => Mathf.Max(1f, Width * (1f - LabelWidthRatio) - Pad * 2f);

        protected void AddRowBackground(bool even)
        {
            Image image = Rect.gameObject.AddComponent<Image>();
            image.color = even ? RuntimeLogPanelColors.RowEven : RuntimeLogPanelColors.RowOdd;
            image.raycastTarget = false;
        }

        protected Text CreateLabel(string text)
        {
            Text label = RuntimeLogPanelUIFactory.CreateText(Rect, "Label", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
            label.text = text;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            return label;
        }

        protected void LayoutLabel(Text label)
        {
            label.fontSize = FontSize;
            label.resizeTextMaxSize = FontSize;
            RuntimeLogPanelUIFactory.SetAnchored(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(Pad, 0f), new Vector2(Mathf.Max(1f, Width * LabelWidthRatio - Pad * 2f), RowHeight));
        }

        protected void PlaceControl(RectTransform rect, float width, float height)
        {
            RuntimeLogPanelUIFactory.SetAnchored(rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(ControlX, 0f), new Vector2(width, height));
        }

        protected void PlaceControlRight(RectTransform rect, float width, float height)
        {
            RuntimeLogPanelUIFactory.SetAnchored(rect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-Pad, 0f), new Vector2(width, height));
        }

        // 返回外观整体：行布局只能定位 Border，Input 始终铺满 Border
        protected GmBorderedInput CreateBorderedInput(Transform parent, string name, string placeholder)
        {
            Image borderImage = RuntimeLogPanelUIFactory.CreateImage(parent, name, RuntimeLogPanelColors.SearchBorder, false);
            RectTransform border = borderImage.rectTransform;
            Image fill = RuntimeLogPanelUIFactory.CreateImage(border, "Fill", RuntimeLogPanelColors.SearchBackground, false);
            RuntimeLogPanelUIFactory.Stretch(fill.rectTransform, RuntimeLogPanelStyle.DividerWidth, RuntimeLogPanelStyle.DividerWidth,
                RuntimeLogPanelStyle.DividerWidth, RuntimeLogPanelStyle.DividerWidth);

            InputField input = RuntimeLogPanelUIFactory.CreateInputField(border, "Input", placeholder);
            RuntimeLogPanelUIFactory.Stretch((RectTransform)input.transform);
            return new GmBorderedInput(border, input);
        }

        protected void StyleInput(InputField input)
        {
            float pad = RowHeight * 0.2f;
            input.textComponent.fontSize = FontSize;
            RuntimeLogPanelUIFactory.Stretch(input.textComponent.rectTransform, pad, pad, 0f, 0f);
            Text placeholder = (Text)input.placeholder;
            placeholder.fontSize = FontSize;
            RuntimeLogPanelUIFactory.Stretch(placeholder.rectTransform, pad, pad, 0f, 0f);
        }

        protected string Describe()
        {
            return Entry == null ? Category : Entry.Category + "/" + Entry.DisplayName;
        }

        protected void ReportReadError(Exception e)
        {
            if (Entry.LastReadFailed)
                return;
            Entry.LastReadFailed = true;
            Debug.LogError("[RuntimeGmPanel] 读取 GM 条目失败: " + Describe() + "\n" + e);
        }

        protected void ReportWriteError(Exception e)
        {
            Debug.LogError("[RuntimeGmPanel] 写入 GM 条目失败: " + Describe() + "\n" + e);
        }

        protected void Apply(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                ReportWriteError(e);
            }
        }
    }

    internal static class GmRowViews
    {
        public static GmRowView Create(GmEntry entry, RectTransform parent, Action<GmEntry> openEnumPopup)
        {
            switch (entry.Kind)
            {
                case GmEntryKind.Button:
                    return new GmButtonRow(entry, parent);
                case GmEntryKind.Toggle:
                    return new GmToggleRow(entry, parent);
                case GmEntryKind.Number:
                    return new GmNumberRow(entry, parent);
                case GmEntryKind.Enum:
                    return new GmEnumRow(entry, parent, openEnumPopup);
                case GmEntryKind.String:
                    return new GmStringRow(entry, parent);
                default:
                    return new GmReadOnlyRow(entry, parent);
            }
        }

        public static GmRowView CreateCategory(string category, RectTransform parent)
        {
            return new GmCategoryRow(category, parent);
        }
    }

    internal sealed class GmCategoryRow : GmRowView
    {
        readonly Text _label;
        readonly Image _line;

        public GmCategoryRow(string category, RectTransform parent)
            : base(null, category, parent, "Category_" + category)
        {
            _label = RuntimeLogPanelUIFactory.CreateText(Rect, "Label", 16, RuntimeLogPanelColors.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            _label.text = category;
            _label.horizontalOverflow = HorizontalWrapMode.Wrap;
            _line = RuntimeLogPanelUIFactory.CreateImage(Rect, "Line", RuntimeLogPanelColors.Separator, false);
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            // 分类头略矮于条目行，视觉上只做分组不参与操作
            Height = Mathf.Max(1f, Mathf.Round(rowHeight * 0.9f));
            Rect.sizeDelta = new Vector2(0f, Height);

            _label.fontSize = FontSize;
            RuntimeLogPanelUIFactory.SetAnchored(_label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(Pad, 0f), new Vector2(Mathf.Max(1f, width - Pad * 2f), Height));
            RuntimeLogPanelUIFactory.SetBottomStretch(_line.rectTransform, RuntimeLogPanelStyle.DividerWidth);
        }
    }

    internal sealed class GmButtonRow : GmRowView
    {
        readonly Text _label;
        readonly RuntimeLogTextButton _button;

        public GmButtonRow(GmEntry entry, RectTransform parent)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);
            _button = RuntimeLogPanelUIFactory.CreateTextButton(Rect, "Run", "Run");
            _button.Button.onClick.AddListener(OnRunClicked);
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);
            float buttonWidth = Mathf.Min(RowHeight * 4f, ControlWidth);
            PlaceControlRight(_button.Rect, buttonWidth, Height * 0.72f);
            _button.Label.fontSize = FontSize;
            _button.Label.resizeTextMaxSize = FontSize;
        }

        void OnRunClicked()
        {
            Apply(Entry.InvokeAction);
        }
    }

    internal sealed class GmToggleRow : GmRowView
    {
        readonly Text _label;
        readonly RuntimeLogTextButton _button;

        public GmToggleRow(GmEntry entry, RectTransform parent)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);
            _button = RuntimeLogPanelUIFactory.CreateTextButton(Rect, "Toggle", "OFF");
            _button.Button.onClick.AddListener(OnClicked);
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);
            float buttonWidth = Mathf.Min(RowHeight * 3.4f, ControlWidth);
            PlaceControlRight(_button.Rect, buttonWidth, Height * 0.72f);
            _button.Label.fontSize = FontSize;
            _button.Label.resizeTextMaxSize = FontSize;

            Refresh();
        }

        public override void Refresh()
        {
            if (!TryReadValue(out bool value))
            {
                _button.Label.text = ErrorText;
                _button.SetActiveState(false);
                return;
            }

            _button.Label.text = value ? "ON" : "OFF";
            _button.SetActiveState(value);
        }

        void OnClicked()
        {
            if (!TryReadValue(out bool value))
                return;
            Apply(() => Entry.BoolSetter(!value));
            Refresh();
        }

        bool TryReadValue(out bool value)
        {
            try
            {
                value = Entry.BoolGetter();
                Entry.LastReadFailed = false;
                return true;
            }
            catch (Exception e)
            {
                value = false;
                ReportReadError(e);
                return false;
            }
        }
    }

    internal sealed class GmReadOnlyRow : GmRowView
    {
        readonly Text _label;
        readonly Text _value;

        public GmReadOnlyRow(GmEntry entry, RectTransform parent)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);
            _value = RuntimeLogPanelUIFactory.CreateText(Rect, "Value", 16, RuntimeLogPanelColors.TextSecondary, TextAnchor.MiddleLeft);
            _value.horizontalOverflow = HorizontalWrapMode.Wrap;
            _value.resizeTextForBestFit = true;
            _value.resizeTextMinSize = 9;
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);
            _value.fontSize = FontSize;
            _value.resizeTextMaxSize = FontSize;
            PlaceControl(_value.rectTransform, ControlWidth, Height);

            Refresh();
        }

        public override void Refresh()
        {
            try
            {
                _value.text = Entry.ReadOnlyGetter();
                Entry.LastReadFailed = false;
            }
            catch (Exception e)
            {
                _value.text = ErrorText;
                ReportReadError(e);
            }
        }
    }
}
#endif