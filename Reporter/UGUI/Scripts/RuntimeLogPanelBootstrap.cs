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

        // GM 扩展页固定 Id，抽屉的「GM」按钮与插件注册共用同一常量，避免字符串双写
        public const string GmPageId = "GM";

        static RuntimeLogPanelBootstrap _instance;
        static string _userData = string.Empty;
        static readonly Dictionary<string, IRuntimePanelPage> _pages = new Dictionary<string, IRuntimePanelPage>();
        static readonly List<string> _pageOrder = new List<string>();

        // 手势状态按段累加：长时间按住拖动时每帧仍是 O(1)，不会像存点集那样越拖越慢
        int _gesturePointCount;
        float _gestureLength;
        Vector2 _gestureSum;
        Vector2 _gestureLastPoint;
        Vector2 _gestureLastDelta;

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

        // 跳转到已注册的扩展页；面板未建立时先创建，找不到页只报错不抛异常
        public static void ShowPage(string pageId)
        {
            if (string.IsNullOrEmpty(pageId) || !_pages.ContainsKey(pageId))
            {
                Debug.LogError("[RuntimeLogPanel] 未找到扩展页: " + pageId);
                return;
            }

            RuntimeLogPanelBootstrap instance = GetOrCreate();
            instance.OpenPanel();
            instance._view.ShowSubPage(pageId);
        }

        public static void ShowLogsPage()
        {
            RuntimeLogPanelBootstrap instance = GetOrCreate();
            instance.OpenPanel();
            instance._view.ShowLogsPage();
        }

        #endregion

        #region 扩展页注册

        internal static bool HasPages => _pageOrder.Count > 0;

        internal static void RegisterPage(IRuntimePanelPage page)
        {
            if (page == null || string.IsNullOrEmpty(page.Id))
            {
                Debug.LogError("[RuntimeLogPanel] 扩展页注册失败：页对象或其 Id 为空");
                return;
            }

            if (_pages.ContainsKey(page.Id))
            {
                Debug.LogWarning("[RuntimeLogPanel] 扩展页重复注册，已忽略: " + page.Id);
                return;
            }

            _pages.Add(page.Id, page);
            _pageOrder.Add(page.Id);

            // 插件可能在面板视图建立之后才注册，这里补建页容器，避免必须重开面板
            if (_instance != null && _instance._view != null)
                _instance._view.RegisterSubPage(page);
        }

        internal static void UnregisterPage(string id)
        {
            if (string.IsNullOrEmpty(id) || !_pages.Remove(id))
                return;

            _pageOrder.Remove(id);
            if (_instance != null && _instance._view != null)
                _instance._view.RemoveSubPage(id);
        }

        // 关闭 Domain Reload 时静态集合会跨播放保留，启动时必须清空
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPages()
        {
            _pages.Clear();
            _pageOrder.Clear();
            _instance = null;
        }

        #endregion

        #region 单例与生命周期

#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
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
                // 先停用再销毁：销毁在当前帧末才生效，避免重复实例的 Update 访问尚未初始化的 _core
                enabled = false;
                Destroy(gameObject);
                return;
            }
            _instance = this;

            _core = new RuntimeLogCore(RuntimeLogPanelStyle.LogCapacity);
            _launchTimeText = DateTime.Now.ToString();
            _fpsLastUpdate = Time.realtimeSinceStartup;
            _core.SampleMemory(_fpsLastUpdate);
            RegisterCurrentScene();

            // 只订阅主线程回调：回调和 AddLog 在同一线程，天然无需加锁或跨线程队列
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
            float now = Time.realtimeSinceStartup;
            _core.SampleMemory(now);
            UpdateFps(now);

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

        void UpdateFps(float now)
        {
            _fpsFrames++;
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

            // 插件页通常在视图之前注册，视图建立后按注册顺序补建容器
            for (int i = 0; i < _pageOrder.Count; i++)
                _view.RegisterSubPage(_pages[_pageOrder[i]]);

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
            _gesturePointCount = 0;
            _gestureLength = 0f;
            _gestureSum = Vector2.zero;
        }

        bool IsGestureDone()
        {
            ReadPointer(out bool isMultiTouch, out bool isPressed, out bool wasReleased, out Vector2 position);
            if (isMultiTouch || wasReleased)
            {
                ResetGesture();
                return false;
            }
            if (!isPressed)
                return false;

            if (_gesturePointCount == 0)
            {
                _gestureLastPoint = position;
                _gesturePointCount = 1;
                return false;
            }

            Vector2 delta = position - _gestureLastPoint;
            if (delta.sqrMagnitude <= GestureMinStep * GestureMinStep)
                return false;

            // 方向反转说明不是在绕圈，丢弃已累积的轨迹
            if (_gesturePointCount > 1 && Vector2.Dot(delta, _gestureLastDelta) < 0f)
            {
                ResetGesture();
                return false;
            }

            _gestureLength += delta.magnitude;
            _gestureSum += delta;
            _gestureLastDelta = delta;
            _gestureLastPoint = position;
            _gesturePointCount++;

            if (_gesturePointCount < GestureMinPoints)
                return false;

            // 路径足够长但首尾接近，判定为一次闭环
            float gestureBase = (Screen.width + Screen.height) / 4f;
            if (_gestureLength > gestureBase && _gestureSum.sqrMagnitude < gestureBase * gestureBase * 0.25f)
            {
                ResetGesture();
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
