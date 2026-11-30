using UnityEngine;

namespace RuntimeLogPanel
{
    // 日志面板内的扩展页协议：由外部插件实现并通过 RuntimeLogPanelBootstrap.RegisterPage 挂入同一 Canvas
    internal interface IRuntimePanelPage
    {
        string Id { get; }

        string Title { get; }

        void Build(RectTransform pageRoot);

        void Layout(float width, float height, float rowHeight);

        void OnShown();

        void OnHidden();

        void Tick(float deltaTime);
    }
}