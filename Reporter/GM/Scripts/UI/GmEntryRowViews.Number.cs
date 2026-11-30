#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using RuntimeLogPanel;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeGmPanel
{
    // 数值行：有 [GmRange] 用滑条，无范围用 [-]/输入框/[+]
    internal sealed class GmNumberRow : GmRowView
    {
        readonly Text _label;
        readonly Slider _slider;
        readonly Text _valueText;
        readonly RectTransform _inputBorder;
        readonly InputField _input;
        readonly RuntimeLogTextButton _btnMinus;
        readonly RuntimeLogTextButton _btnPlus;
        bool _syncing;

        public GmNumberRow(GmEntry entry, RectTransform parent)
            : base(entry, entry.Category, parent, "Row" + entry.Id)
        {
            AddRowBackground((entry.Id & 1) == 0);
            _label = CreateLabel(entry.DisplayName);

            if (entry.HasRange)
            {
                _slider = RuntimeLogPanelUIFactory.CreateSlider(Rect, "Slider", (float)entry.Min, (float)entry.Max);
                _slider.wholeNumbers = entry.IsInteger;
                _slider.onValueChanged.AddListener(OnSliderChanged);
                _valueText = RuntimeLogPanelUIFactory.CreateText(Rect, "Value", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleRight);
                _valueText.horizontalOverflow = HorizontalWrapMode.Wrap;
                return;
            }

            _btnMinus = RuntimeLogPanelUIFactory.CreateTextButton(Rect, "Minus", "-");
            _btnMinus.Button.onClick.AddListener(() => Step(-1f));
            _btnPlus = RuntimeLogPanelUIFactory.CreateTextButton(Rect, "Plus", "+");
            _btnPlus.Button.onClick.AddListener(() => Step(1f));
            GmBorderedInput field = CreateBorderedInput(Rect, "Input", string.Empty);
            _inputBorder = field.Border;
            _input = field.Input;
            _input.onEndEdit.AddListener(OnInputEndEdit);
        }

        public override void Layout(float width, float rowHeight)
        {
            Width = width;
            RowHeight = rowHeight;
            FontSize = RuntimeLogPanelStyle.BodyFontSizeOf(rowHeight);
            SecondaryFontSize = RuntimeLogPanelStyle.RowSecondaryFontSizeOf(rowHeight);
            Height = rowHeight;
            Rect.sizeDelta = new Vector2(0f, Height);

            LayoutLabel(_label);

            if (Entry.HasRange)
                LayoutRange();
            else
                LayoutInput();

            Refresh();
        }

        void LayoutRange()
        {
            float valueWidth = RowHeight * 2.6f;
            float sliderWidth = Mathf.Max(1f, ControlWidth - valueWidth - Pad);
            RuntimeLogPanelUIFactory.SetAnchored((RectTransform)_slider.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(ControlX, 0f), new Vector2(sliderWidth, RowHeight));

            float handleWidth = RowHeight * 0.35f;
            RectTransform handleArea = (RectTransform)_slider.handleRect.parent;
            handleArea.offsetMin = new Vector2(handleWidth * 0.5f, 0f);
            handleArea.offsetMax = new Vector2(-handleWidth * 0.5f, 0f);
            _slider.handleRect.sizeDelta = new Vector2(handleWidth, 0f);

            _valueText.fontSize = SecondaryFontSize;
            PlaceControlRight(_valueText.rectTransform, valueWidth, RowHeight);
        }

        void LayoutInput()
        {
            float controlHeight = Height * 0.72f;
            float buttonWidth = Mathf.Min(RowHeight * 1.4f, ControlWidth * 0.3f);
            float gap = Pad * 0.5f;

            RuntimeLogPanelUIFactory.SetAnchored(_btnMinus.Rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(ControlX, 0f), new Vector2(buttonWidth, controlHeight));
            PlaceControlRight(_btnPlus.Rect, buttonWidth, controlHeight);

            float inputX = ControlX + buttonWidth + gap;
            float inputWidth = Mathf.Max(1f, Width - Pad - buttonWidth - gap - inputX);
            RuntimeLogPanelUIFactory.SetAnchored(_inputBorder, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(inputX, 0f), new Vector2(inputWidth, controlHeight));

            _btnMinus.Label.fontSize = FontSize;
            _btnMinus.Label.resizeTextMaxSize = FontSize;
            _btnPlus.Label.fontSize = FontSize;
            _btnPlus.Label.resizeTextMaxSize = FontSize;
            StyleInput(_input);
        }

        public override void Refresh()
        {
            if (!TryReadValue(out double value))
            {
                if (_valueText != null)
                    _valueText.text = ErrorText;
                else if (_input != null && !_input.isFocused)
                    _input.SetTextWithoutNotify(ErrorText);
                return;
            }

            if (_valueText != null)
            {
                _syncing = true;
                _slider.SetValueWithoutNotify((float)value);
                _syncing = false;
                _valueText.text = Format(value);
                return;
            }

            if (!_input.isFocused)
                _input.SetTextWithoutNotify(Format(value));
        }

        string Format(double value)
        {
            if (Entry.IsInteger)
                return Math.Round(value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        double Quantize(double value)
        {
            double result = Entry.IsInteger ? Math.Round(value, MidpointRounding.AwayFromZero) : value;
            if (!Entry.IsInteger && Entry.Step > 0d)
                result = Math.Round(result / Entry.Step, MidpointRounding.AwayFromZero) * Entry.Step;

            if (Entry.HasRange)
                result = Math.Min(Entry.Max, Math.Max(Entry.Min, result));
            return result;
        }

        void OnSliderChanged(float value)
        {
            if (_syncing)
                return;

            double applied = Quantize(value);
            Apply(() => Entry.NumberSetter(applied));
            _valueText.text = Format(applied);
        }

        void Step(float direction)
        {
            if (!TryReadValue(out double value))
                return;

            double step = Entry.Step > 0d ? Entry.Step : 1d;
            double next = value + step * direction;
            if (Entry.HasRange)
                next = Math.Min(Entry.Max, Math.Max(Entry.Min, next));

            Apply(() => Entry.NumberSetter(next));
            Refresh();
        }

        void OnInputEndEdit(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value) || double.IsInfinity(value))
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值输入非法，已回滚: " + Describe() + " 输入=\"" + text + "\"");
                ApplyInputText();
                return;
            }

            Apply(() => Entry.NumberSetter(Quantize(value)));
            ApplyInputText();
        }

        // 提交后强制以实际值回写，非法输入不会残留在输入框里
        void ApplyInputText()
        {
            if (!TryReadValue(out double value))
            {
                _input.SetTextWithoutNotify(ErrorText);
                return;
            }

            _input.SetTextWithoutNotify(Format(value));
        }

        bool TryReadValue(out double value)
        {
            try
            {
                value = Entry.NumberGetter();
                Entry.LastReadFailed = false;
                return true;
            }
            catch (Exception e)
            {
                value = 0d;
                ReportReadError(e);
                return false;
            }
        }
    }
}
#endif