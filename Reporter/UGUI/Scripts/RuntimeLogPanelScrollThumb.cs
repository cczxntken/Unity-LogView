using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RuntimeLogPanel
{
    // 虚拟列表右侧的拖拽滑轨：1 万行内容仅靠手指拖动列表过于低效，需要可直接定位的滑块
    internal sealed class RuntimeLogPanelScrollThumb : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public RectTransform Track;
        // 参数为指针位置距滑轨顶部的距离（参考分辨率单位）
        public Action<float> Dragged;

        public void OnPointerDown(PointerEventData eventData)
        {
            Apply(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            Apply(eventData);
        }

        void Apply(PointerEventData eventData)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Track, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;
            Dragged?.Invoke(Track.rect.yMax - local.y);
        }
    }
}
