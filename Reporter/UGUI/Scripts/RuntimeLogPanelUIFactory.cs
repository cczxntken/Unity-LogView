using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RuntimeLogPanel
{
    // None：彩色图标保持原色；Mono：预烘焙亮色的单色图标，随状态 tint；TypeToggle：类型过滤开关，关闭态压暗
    internal enum RuntimeLogIconTint
    {
        None,
        Mono,
        TypeToggle,
    }

    internal sealed class RuntimeLogIconButton
    {
        public RectTransform Rect;
        public Image Background;
        public RawImage Icon;
        public Image AccentLine;
        public Button Button;
        public RuntimeLogIconTint Tint;

        bool _active;
        bool _activeInitialized;

        // 激活态同时切换底色、图标 tint 与底部强调线，色弱下仍可辨识
        public void SetActiveState(bool active)
        {
            if (_activeInitialized && _active == active)
                return;
            _activeInitialized = true;
            _active = active;

            Color activeBackground = Tint == RuntimeLogIconTint.TypeToggle
                ? RuntimeLogPanelColors.TypeToggleActive
                : RuntimeLogPanelColors.ButtonActive;
            Color normal = active ? activeBackground : RuntimeLogPanelColors.ButtonNormal;

            ColorBlock colors = Button.colors;
            colors.normalColor = normal;
            colors.selectedColor = normal;
            colors.highlightedColor = active ? activeBackground : RuntimeLogPanelColors.ButtonHover;
            colors.pressedColor = RuntimeLogPanelColors.ButtonPressed;
            Button.colors = colors;

            AccentLine.enabled = active;
            Icon.color = ResolveIconTint(active);
        }

        Color ResolveIconTint(bool active)
        {
            switch (Tint)
            {
                case RuntimeLogIconTint.Mono:
                    return active ? RuntimeLogPanelColors.IconActive : RuntimeLogPanelColors.IconNormal;
                case RuntimeLogIconTint.TypeToggle:
                    return active ? RuntimeLogPanelColors.IconActive : RuntimeLogPanelColors.IconOff;
                default:
                    return Color.white;
            }
        }

        // 图标固定放在左侧 height 见方区域内，宽度大于高度时右侧留给计数文本
        public void SetSize(float width, float height)
        {
            Rect.sizeDelta = new Vector2(width, height);
            RectTransform iconRect = Icon.rectTransform;
            iconRect.anchoredPosition = new Vector2(height * 0.5f, 0f);
            float iconSize = height * RuntimeLogPanelStyle.ToolbarIconRatio;
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
        }
    }

    internal sealed class RuntimeLogTextButton
    {
        public RectTransform Rect;
        public Image Background;
        public Text Label;
        public Image AccentLine;
        public Button Button;

        bool _active;
        bool _activeInitialized;

        // 与图标按钮共用同一套激活语义：底色切换 + 底部强调线 + 文字提亮
        public void SetActiveState(bool active)
        {
            if (_activeInitialized && _active == active)
                return;
            _activeInitialized = true;
            _active = active;

            Color normal = active ? RuntimeLogPanelColors.ButtonActive : RuntimeLogPanelColors.ButtonNormal;
            ColorBlock colors = Button.colors;
            colors.normalColor = normal;
            colors.selectedColor = normal;
            colors.highlightedColor = active ? RuntimeLogPanelColors.ButtonActive : RuntimeLogPanelColors.ButtonHover;
            colors.pressedColor = RuntimeLogPanelColors.ButtonPressed;
            Button.colors = colors;

            AccentLine.enabled = active;
            Label.color = active ? RuntimeLogPanelColors.TextPrimary : RuntimeLogPanelColors.TextSecondary;
        }

        public void SetSize(float width, float height)
        {
            Rect.sizeDelta = new Vector2(width, height);
        }
    }

    internal static class RuntimeLogPanelUIFactory
    {
        static readonly Dictionary<string, Texture2D> _iconCache = new Dictionary<string, Texture2D>();

        public static Texture2D LoadIcon(string iconName)
        {
            if (_iconCache.TryGetValue(iconName, out Texture2D cached) && cached != null)
                return cached;

            Texture2D texture = Resources.Load<Texture2D>(RuntimeLogPanelStyle.IconResourceFolder + iconName);
            if (texture == null)
            {
                Debug.LogError("[RuntimeLogPanel] 图标加载失败: " + RuntimeLogPanelStyle.IconResourceFolder + iconName);
                return null;
            }
            _iconCache[iconName] = texture;
            return texture;
        }

        #region 基础节点

        public static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            // 引擎默认是 100x100 居中矩形，漏定位的节点会大块压行；归零后漏定位只表现为零尺寸
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void SetAnchored(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        // 顶部拉伸：距父节点顶部 top，高度 height
        public static void SetTopStretch(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(0f, height);
        }

        public static void SetBottomStretch(RectTransform rect, float height)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, height);
        }

        public static void SetLeftStretch(RectTransform rect, float width)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, 0f);
        }

        public static Image CreateImage(Transform parent, string name, Color color, bool raycastTarget)
        {
            RectTransform rect = CreateRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        // 全透明但需要接收射线的节点，必须关闭透明网格剔除，否则射线不命中
        public static Image CreateRaycastCatcher(Transform parent, string name)
        {
            Image image = CreateImage(parent, name, Color.clear, true);
            image.canvasRenderer.cullTransparentMesh = false;
            return image;
        }

        public static RawImage CreateRawImage(Transform parent, string name, Texture texture)
        {
            RectTransform rect = CreateRect(name, parent);
            RawImage raw = rect.gameObject.AddComponent<RawImage>();
            raw.texture = texture;
            raw.enabled = texture != null;
            raw.raycastTarget = false;
            return raw;
        }

        public static Text CreateText(Transform parent, string name, int fontSize, Color color, TextAnchor alignment, FontStyle fontStyle = FontStyle.Normal)
        {
            RectTransform rect = CreateRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = RuntimeLogPanelStyle.Font;
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.alignment = alignment;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        public static Canvas AddNestedCanvas(RectTransform rect, bool interactive)
        {
            Canvas canvas = rect.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = false;
            // 子 Canvas 的图形注册在自己的 Canvas 下，射线必须由同 Canvas 上的 Raycaster 处理
            if (interactive)
                rect.gameObject.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        #endregion

        #region 控件

        public static RuntimeLogIconButton CreateIconButton(Transform parent, string name, string iconName, RuntimeLogIconTint? tint = null)
        {
            RuntimeLogIconButton result = new RuntimeLogIconButton();
            result.Tint = tint ?? (RuntimeLogPanelStyle.IsMonoIcon(iconName) ? RuntimeLogIconTint.Mono : RuntimeLogIconTint.None);
            Image background = CreateImage(parent, name, Color.white, true);
            result.Rect = background.rectTransform;
            result.Rect.anchorMin = new Vector2(0f, 0.5f);
            result.Rect.anchorMax = new Vector2(0f, 0.5f);
            result.Rect.pivot = new Vector2(0f, 0.5f);
            result.Background = background;

            Button button = background.gameObject.AddComponent<Button>();
            ConfigureTintButton(button, background);
            result.Button = button;

            RawImage icon = CreateRawImage(background.transform, "Icon", LoadIcon(iconName));
            icon.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            icon.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            result.Icon = icon;

            Image accent = CreateImage(background.transform, "AccentLine", RuntimeLogPanelColors.Accent, false);
            SetBottomStretch(accent.rectTransform, RuntimeLogPanelStyle.AccentLineHeight);
            result.AccentLine = accent;

            result.SetActiveState(false);
            return result;
        }

        public static RuntimeLogTextButton CreateTextButton(Transform parent, string name, string text)
        {
            RuntimeLogTextButton result = new RuntimeLogTextButton();
            Image background = CreateImage(parent, name, Color.white, true);
            result.Rect = background.rectTransform;
            result.Rect.anchorMin = new Vector2(0f, 0.5f);
            result.Rect.anchorMax = new Vector2(0f, 0.5f);
            result.Rect.pivot = new Vector2(0f, 0.5f);
            result.Background = background;

            Button button = background.gameObject.AddComponent<Button>();
            ConfigureTintButton(button, background);
            result.Button = button;

            Text label = CreateText(background.transform, "Label", 16, RuntimeLogPanelColors.TextSecondary, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.text = text;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            Stretch(label.rectTransform, RuntimeLogPanelStyle.DividerWidth, RuntimeLogPanelStyle.DividerWidth, 0f, 0f);
            result.Label = label;

            Image accent = CreateImage(background.transform, "AccentLine", RuntimeLogPanelColors.Accent, false);
            SetBottomStretch(accent.rectTransform, RuntimeLogPanelStyle.AccentLineHeight);
            result.AccentLine = accent;

            result.SetActiveState(false);
            return result;
        }

        static void ConfigureTintButton(Button button, Graphic target)
        {
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = target;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            ColorBlock colors = button.colors;
            colors.fadeDuration = 0f;
            colors.colorMultiplier = 1f;
            colors.disabledColor = RuntimeLogPanelColors.ButtonNormal;
            button.colors = colors;
        }

        public static ScrollRect CreateScrollRect(Transform parent, string name, bool horizontal, out RectTransform viewport, out RectTransform content)
        {
            RectTransform root = CreateRect(name, parent);
            Stretch(root);
            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();

            viewport = CreateRect("Viewport", root);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            Stretch(CreateRaycastCatcher(viewport, "Catcher").rectTransform);

            content = CreateRect("Content", viewport);
            if (horizontal)
            {
                content.anchorMin = new Vector2(0f, 0f);
                content.anchorMax = new Vector2(0f, 1f);
                content.pivot = new Vector2(0f, 0.5f);
            }
            else
            {
                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
            }
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = horizontal;
            scroll.vertical = !horizontal;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.elasticity = 0f;
            scroll.horizontalScrollbar = null;
            scroll.verticalScrollbar = null;
            return scroll;
        }

        // 细窄常显竖向滚动条：滑轨贴 parent 右缘，视口同时让出滚动条宽度；parent 需与 viewport 所在 ScrollRect 同尺寸
        public static Scrollbar CreateThinVerticalScrollbar(ScrollRect scroll, RectTransform viewport, Transform parent)
        {
            Image track = CreateImage(parent, "Scrollbar", RuntimeLogPanelColors.ScrollbarTrack, true);
            Image handle = CreateImage(track.transform, "Handle", RuntimeLogPanelColors.ScrollbarHandle, true);

            Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.transition = Selectable.Transition.None;
            Navigation navigation = bar.navigation;
            navigation.mode = Navigation.Mode.None;
            bar.navigation = navigation;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.numberOfSteps = 0;
            bar.interactable = true;

            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scroll.verticalScrollbarSpacing = 0f;

            SetVerticalScrollbarInsets(bar, viewport, 0f, 0f);
            return bar;
        }

        // 视口与滑轨共用同一组上下留白，视口右缘固定让出滚动条宽度；页面有顶部固定区时由页面布局重复调用
        public static void SetVerticalScrollbarInsets(Scrollbar bar, RectTransform viewport, float top, float bottom)
        {
            Stretch(viewport, 0f, RuntimeLogPanelStyle.VerticalScrollbarWidth, top, bottom);

            RectTransform track = (RectTransform)bar.transform;
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = new Vector2(1f, 1f);
            track.pivot = new Vector2(1f, 0.5f);
            track.offsetMin = new Vector2(-RuntimeLogPanelStyle.VerticalScrollbarWidth, bottom);
            track.offsetMax = new Vector2(0f, -top);
        }

        public static InputField CreateInputField(Transform parent, string name, string placeholder)
        {
            // 底色与描边由父节点绘制，这里只提供射线承接区
            Image background = CreateRaycastCatcher(parent, name);
            background.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            background.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            background.rectTransform.pivot = new Vector2(0f, 0.5f);

            Text text = CreateText(background.transform, "Text", 16, RuntimeLogPanelColors.TextPrimary, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform);
            Text placeholderText = CreateText(background.transform, "Placeholder", 16, RuntimeLogPanelColors.TextDisabled, TextAnchor.MiddleLeft, FontStyle.Italic);
            Stretch(placeholderText.rectTransform);
            placeholderText.text = placeholder;

            InputField input = background.gameObject.AddComponent<InputField>();
            input.transition = Selectable.Transition.None;
            input.targetGraphic = background;
            input.textComponent = text;
            input.placeholder = placeholderText;
            input.lineType = InputField.LineType.SingleLine;
            input.caretWidth = 2;
            input.customCaretColor = true;
            input.caretColor = RuntimeLogPanelColors.Accent;
            input.selectionColor = RuntimeLogPanelColors.InputSelection;
            Navigation navigation = input.navigation;
            navigation.mode = Navigation.Mode.None;
            input.navigation = navigation;
            return input;
        }

        public static Slider CreateSlider(Transform parent, string name, float min, float max)
        {
            RectTransform root = CreateRect(name, parent);
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);

            Image track = CreateImage(root, "Track", RuntimeLogPanelColors.ButtonNormal, true);
            track.rectTransform.anchorMin = new Vector2(0f, 0.3f);
            track.rectTransform.anchorMax = new Vector2(1f, 0.7f);
            track.rectTransform.offsetMin = Vector2.zero;
            track.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = CreateRect("FillArea", root);
            fillArea.anchorMin = new Vector2(0f, 0.3f);
            fillArea.anchorMax = new Vector2(1f, 0.7f);
            fillArea.offsetMin = Vector2.zero;
            fillArea.offsetMax = Vector2.zero;
            Image fill = CreateImage(fillArea, "Fill", RuntimeLogPanelColors.Accent, false);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            RectTransform handleArea = CreateRect("HandleArea", root);
            Stretch(handleArea);
            Image handle = CreateImage(handleArea, "Handle", RuntimeLogPanelColors.TextPrimary, true);
            handle.rectTransform.anchorMin = new Vector2(0f, 0f);
            handle.rectTransform.anchorMax = new Vector2(0f, 1f);
            handle.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            Navigation navigation = slider.navigation;
            navigation.mode = Navigation.Mode.None;
            slider.navigation = navigation;
            return slider;
        }

        #endregion
    }
}
