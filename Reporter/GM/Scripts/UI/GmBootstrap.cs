#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using RuntimeLogPanel;

namespace RuntimeGmPanel
{
    // GM 插件自启：只登记扩展页与待扫描程序集，Canvas/EventSystem/生命周期全部复用日志面板
    internal static class GmBootstrap
    {
        #if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            RuntimeLogPanelBootstrap.RegisterPage(new GmPanelPage());
            GmRegistry.RegisterAssemblyForScan(typeof(GmBootstrap).Assembly);
        }
        #endif
    }
}
#endif