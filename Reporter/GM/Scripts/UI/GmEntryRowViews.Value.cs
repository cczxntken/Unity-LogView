#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using RuntimeLogPanel;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeGmPanel
{
    // 枚举行：点击展开浮层单选，写回后由定时刷新回读实际值
    internal sealed class GmEnumRow : GmRowView
    {
        readonly Text _label;
        readonly RuntimeLogTextButton _button;
        readonly Action<GmEntry> _openPopup;

        public GmEnumRow(GmEntry entry, RectTransform parent, Action<GmEntry> openPopup)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            _openPopup = openPopup;
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);
            _button = RuntimeLogPanelUIFactory.CreateTextButton(Rect, "Enum", "—");
            _button.Button.onClick.AddListener(() => _openPopup?.Invoke(Entry));
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);
            float buttonWidth = Mathf.Min(Mathf.Max(RowHeight * 5f, Width * 0.3f), ControlWidth);
            PlaceControlRight(_button.Rect, buttonWidth, Height * 0.72f);
            _button.Label.fontSize = FontSize;
            _button.Label.resizeTextMaxSize = FontSize;

            Refresh();
        }

        public override void Refresh()
        {
            if (!TryReadValue(out long value))
            {
                _button.Label.text = ErrorText;
                return;
            }

            _button.Label.text = ResolveName(value) + " ▾";
        }

        string ResolveName(long value)
        {
            long[] values = Entry.EnumValues;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] == value)
                    return Entry.EnumNames[i];
            }

            return value.ToString(CultureInfo.InvariantCulture);
        }

        bool TryReadValue(out long value)
        {
            try
            {
                value = Entry.EnumGetter();
                Entry.LastReadFailed = false;
                return true;
            }
            catch (Exception e)
            {
                value = 0L;
                ReportReadError(e);
                return false;
            }
        }
    }

    // 字符串行：提交后回读实际值，聚焦期间跳过定时回读，避免覆盖正在输入的内容
    internal sealed class GmStringRow : GmRowView
    {
        readonly Text _label;
        readonly RectTransform _inputBorder;
        readonly InputField _input;

        public GmStringRow(GmEntry entry, RectTransform parent)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);
            GmBorderedInput field = CreateBorderedInput(Rect, "Value", string.Empty);
            _inputBorder = field.Border;
            _input = field.Input;
            _input.onEndEdit.AddListener(OnInputEndEdit);
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);
            PlaceControl(_inputBorder, Mathf.Max(1f, Width - Pad - ControlX), Height * 0.72f);
            StyleInput(_input);

            Refresh();
        }

        public override void Refresh()
        {
            if (_input.isFocused)
                return;

            if (!TryReadValue(out string value))
            {
                _input.SetTextWithoutNotify(ErrorText);
                return;
            }

            _input.SetTextWithoutNotify(value);
        }

        void OnInputEndEdit(string text)
        {
            Apply(() => Entry.StringSetter(text ?? string.Empty));

            if (!TryReadValue(out string value))
            {
                _input.SetTextWithoutNotify(ErrorText);
                return;
            }

            _input.SetTextWithoutNotify(value);
        }

        bool TryReadValue(out string value)
        {
            try
            {
                value = Entry.StringGetter() ?? string.Empty;
                Entry.LastReadFailed = false;
                return true;
            }
            catch (Exception e)
            {
                value = string.Empty;
                ReportReadError(e);
                return false;
            }
        }
    }
}
#endif