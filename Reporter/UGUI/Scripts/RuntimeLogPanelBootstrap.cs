using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
#endif

namespace RuntimeLogPanel
{
    // 运行时日志面板入口：单例、日志采集、画圈手势、Canvas/安全区与生命周期
    public sealed class RuntimeLogPanelBootstrap : MonoBehaviour
    {
        const int NumOfCircleToShow = 2;
        const float GestureMinStep = 10f;
        const int GestureMinPoints = 10;
        const float FpsUpdateInterval = 0.25f;
        const int FpsRequiredFrames = 10;
        const string BuildInfoFileName = "build_info";

        static RuntimeLogPanelBootstrap _instance;
        static string _userData = string.Empty;

        readonly List<Vector2> _gesturePoints = new List<Vector2>(64);

        RuntimeLogCore _core;
        RuntimeLogPanelView _view;
        Application.LogCallback _logCallback;
        string _launchTimeText;

        GameObject _canvasRoot;
        RectTransform _panelRect;
        GameObject _ownEventSystem;
        bool _panelVisible;

        Rect _lastSafeArea;
        Vector2 _appliedPanelSize;
        int _lastScreenWidth;
        int _lastScreenHeight;

        int _gestureCount;
        int _fpsFrames;
        float _fpsLastUpdate;

        #region 公开 API

        public static bool IsVisible => _instance != null && _instance._panelVisible;

        // 对应 Info 页的 UserData 行
        public static string UserData
        {
            get => _userData;
            set
            {
                _userData = value ?? string.Empty;
                if (_instance != null && _instance._view != null)
                    _instance._view.UserData = _userData;
            }
        }

        public static void Show()
        {
            GetOrCreate().OpenPanel();
        }

        public static void Hide()
        {
            if (_instance != null)
                _instance.ClosePanel();
        }

        public static void Toggle()
        {
            RuntimeLogPanelBootstrap instance = GetOrCreate();
            if (instance._panelVisible)
                instance.ClosePanel();
            else
                instance.OpenPanel();
        }

        #endregion

        #region 单例与生命周期

#if UNITY_EDITOR || DEV_SERVER || TEST_SERVER || DEVELOPMENT_BUILD
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            GetOrCreate();
        }
#endif

        static RuntimeLogPanelBootstrap GetOrCreate()
        {
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject("RuntimeLogPanel");
            DontDestroyOnLoad(go);
            return go.AddComponent<RuntimeLogPanelBootstrap>();
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            _core = new RuntimeLogCore(RuntimeLogPanelStyle.LogCapacity);
            _launchTimeText = DateTime.Now.ToString();
            _fpsLastUpdate = Time.realtimeSinceStartup;
            RegisterCurrentScene();

            // 与 Reporter 各自独立订阅，互不替换对方的回调
            _logCallback = _core.AddLog;
            Application.logMessageReceived += _logCallback;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            if (_instance != this)
                return;

            Application.logMessageReceived -= _logCallback;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _instance = null;
        }

        void Update()
        {
            UpdateFps();

            if (_panelVisible)
            {
                if (IsScreenLayoutChanged())
                    ApplyScreenLayout();
                _view.Tick(Time.unscaledDeltaTime);
            }
            else if (IsGestureDone())
            {
                OpenPanel();
            }
        }

        void UpdateFps()
        {
            _fpsFrames++;
            float now = Time.realtimeSinceStartup;
            float elapsed = now - _fpsLastUpdate;
            if (elapsed > FpsUpdateInterval && _fpsFrames > FpsRequiredFrames)
            {
                _core.SetFps(_fpsFrames / elapsed);
                _fpsLastUpdate = now;
                _fpsFrames = 0;
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_core.ClearOnSceneLoaded)
                _core.Clear();
            RegisterCurrentScene();
        }

        void RegisterCurrentScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            _core.SetCurrentScene(unchecked((byte)scene.buildIndex), scene.name);
        }

        #endregion

        #region 面板显隐

        void OpenPanel()
        {
            if (_panelVisible)
                return;

            EnsureView();
            EnsureEventSystem();
            _canvasRoot.SetActive(true);
            _panelVisible = true;
            ApplyScreenLayout();
            ResetGesture();
            _view.OnShown();
        }

        void ClosePanel()
        {
            if (!_panelVisible)
                return;

            _panelVisible = false;
            _canvasRoot.SetActive(false);
            if (_ownEventSystem != null)
                _ownEventSystem.SetActive(false);
            ResetGesture();
        }

        void EnsureView()
        {
            if (_view != null)
                return;

            _canvasRoot = new GameObject("RuntimeLogPanelCanvas", typeof(RectTransform));
            _canvasRoot.SetActive(false);
            _canvasRoot.layer = LayerMask.NameToLayer("UI");
            _canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = _canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = RuntimeLogPanelStyle.SortingOrder;

            CanvasScaler scaler = _canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RuntimeLogPanelStyle.ReferenceWidth, RuntimeLogPanelStyle.ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = RuntimeLogPanelStyle.MatchWidthOrHeight;

            _canvasRoot.AddComponent<GraphicRaycaster>();

            _panelRect = RuntimeLogPanelUIFactory.CreateRect("Panel", _canvasRoot.transform);
            _view = new RuntimeLogPanelView(_core, _panelRect, _launchTimeText);
            _view.UserData = _userData;
            _view.CloseRequested += ClosePanel;

            StartCoroutine(LoadBuildInfoAsync());
        }

        // 项目场景通常自带 EventSystem；没有时才自建，且仅在面板打开期间存在
        void EnsureEventSystem()
        {
            if (EventSystem.current != null)
                return;

            if (_ownEventSystem == null)
            {
                _ownEventSystem = new GameObject("RuntimeLogPanelEventSystem");
                _ownEventSystem.SetActive(false);
                _ownEventSystem.transform.SetParent(transform, false);
                _ownEventSystem.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
                _ownEventSystem.AddComponent<InputSystemUIInputModule>();
#else
                _ownEventSystem.AddComponent<StandaloneInputModule>();
#endif
            }
            _ownEventSystem.SetActive(true);
        }

        IEnumerator LoadBuildInfoAsync()
        {
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, BuildInfoFileName);
            string url = path.Contains("://") ? path : "file://" + path;
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError("[RuntimeLogPanel] 读取 build_info 失败: " + request.error);
                    yield break;
                }
                _view.SetBuildDate(request.downloadHandler.text);
            }
        }

        #endregion

        #region 屏幕与安全区

        bool IsScreenLayoutChanged()
        {
            return Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight
                || Screen.safeArea != _lastSafeArea || _panelRect.rect.size != _appliedPanelSize;
        }

        void ApplyScreenLayout()
        {
            int width = Screen.width;
            int height = Screen.height;
            if (width <= 0 || height <= 0)
                return;

            Rect safeArea = Screen.safeArea;
            _lastSafeArea = safeArea;
            _lastScreenWidth = width;
            _lastScreenHeight = height;

            _panelRect.anchorMin = new Vector2(safeArea.xMin / width, safeArea.yMin / height);
            _panelRect.anchorMax = new Vector2(safeArea.xMax / width, safeArea.yMax / height);
            _panelRect.offsetMin = Vector2.zero;
            _panelRect.offsetMax = Vector2.zero;

            // 直接取 CanvasScaler 换算后的实际尺寸（参考分辨率单位），不自行复刻缩放公式
            Vector2 size = _panelRect.rect.size;
            _appliedPanelSize = size;
            if (size.x <= 0f || size.y <= 0f)
                return;
            _view.SetPanelSize(size.x, size.y);
        }

        #endregion

        #region 画圈手势

        void ResetGesture()
        {
            _gesturePoints.Clear();
            _gestureCount = 0;
        }

        bool IsGestureDone()
        {
            ReadPointer(out bool isMultiTouch, out bool isPressed, out bool wasReleased, out Vector2 position);
            if (isMultiTouch || wasReleased)
            {
                ResetGesture();
            }
            else if (isPressed)
            {
                int last = _gesturePoints.Count - 1;
                if (last < 0 || (position - _gesturePoints[last]).magnitude > GestureMinStep)
                    _gesturePoints.Add(position);
            }

            if (_gesturePoints.Count < GestureMinPoints)
                return false;

            Vector2 sum = Vector2.zero;
            Vector2 previousDelta = Vector2.zero;
            float length = 0f;
            for (int i = 0; i < _gesturePoints.Count - 2; i++)
            {
                Vector2 delta = _gesturePoints[i + 1] - _gesturePoints[i];
                length += delta.magnitude;
                sum += delta;

                if (Vector2.Dot(delta, previousDelta) < 0f)
                {
                    ResetGesture();
                    return false;
                }
                previousDelta = delta;
            }

            float gestureBase = (Screen.width + Screen.height) / 4;
            if (length > gestureBase && sum.magnitude < gestureBase * 0.5f)
            {
                _gesturePoints.Clear();
                _gestureCount++;
                if (_gestureCount >= NumOfCircleToShow)
                {
                    _gestureCount = 0;
                    return true;
                }
            }
            return false;
        }

        static void ReadPointer(out bool isMultiTouch, out bool isPressed, out bool wasReleased, out Vector2 position)
        {
            isMultiTouch = false;
            isPressed = false;
            wasReleased = false;
            position = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var touches = touchscreen.touches;
                int pressedCount = 0;
                int releasedCount = 0;
                TouchControl activeTouch = null;
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchControl touch = touches[i];
                    if (touch.press.isPressed)
                    {
                        pressedCount++;
                        if (activeTouch == null)
                            activeTouch = touch;
                    }
                    else if (touch.press.wasReleasedThisFrame)
                    {
                        releasedCount++;
                    }
                }

                if (pressedCount > 1)
                {
                    isMultiTouch = true;
                    return;
                }
                if (pressedCount == 1)
                {
                    isPressed = true;
                    position = activeTouch.position.ReadValue();
                    return;
                }
                if (releasedCount > 0)
                {
                    wasReleased = true;
                    return;
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                isPressed = mouse.leftButton.isPressed;
                wasReleased = mouse.leftButton.wasReleasedThisFrame;
                position = mouse.position.ReadValue();
                return;
            }

            Pointer pointer = Pointer.current;
            if (pointer != null)
            {
                isPressed = pointer.press.isPressed;
                wasReleased = pointer.press.wasReleasedThisFrame;
                position = pointer.position.ReadValue();
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 1)
            {
                isMultiTouch = true;
                return;
            }
            if (Input.touchCount == 1)
            {
                Touch touch = Input.GetTouch(0);
                position = touch.position;
                wasReleased = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
                isPressed = !wasReleased;
                return;
            }

            isPressed = Input.GetMouseButton(0);
            wasReleased = Input.GetMouseButtonUp(0);
            position = Input.mousePosition;
#endif
        }

        #endregion
    }
}
