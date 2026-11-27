using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RuntimeLogPanel
{
    // 与目标控件自身的点击处理并存，仅把按下事件上报给视图，用于点击搜索框/遮挡层时收起抽屉
    internal sealed class RuntimeLogPanelPointerDownRelay : MonoBehaviour, IPointerDownHandler
    {
        public Action PointerDown;

        public void OnPointerDown(PointerEventData eventData)
        {
            PointerDown?.Invoke();
        }
    }
}
