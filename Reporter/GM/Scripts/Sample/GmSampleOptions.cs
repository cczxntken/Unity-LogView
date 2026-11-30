// #if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
// using UnityEngine;
// using UnityEngine.Scripting;

// namespace RuntimeGmPanel
// {
//     public enum GmSampleQuality
//     {
//         Low,
//         Medium,
//         High,
//     }

//     // 特性声明式 + 命令式两条通道的自检样例：覆盖全部控件类型，不依赖任何业务程序集
//     [Preserve]
//     [GmGroup("GM Sample", sort: 9999)]
//     internal sealed class GmSampleOptions
//     {
//         // 命令式条目的归属标记，移除时按该对象回收
//         readonly object _dynamicOwner = new object();

//         [GmName("启用示例")]
//         public bool Enabled { get; set; } = true;

//         [GmName("速度")]
//         [GmRange(0.5, 20.0)]
//         [GmStep(0.1)]
//         public float Speed { get; set; } = 5f;

//         [GmName("数量")]
//         [GmStep(1)]
//         public int Count { get; set; } = 3;

//         [GmName("画质")]
//         public GmSampleQuality Quality { get; set; } = GmSampleQuality.Medium;

//         [GmName("标签")]
//         public string Label { get; set; } = "sample";

//         [GmName("运行时长")]
//         [GmReadOnly]
//         public float Elapsed => Time.realtimeSinceStartup;

//         [GmName("输出当前配置")]
//         public void LogCurrent()
//         {
//             Debug.Log("[RuntimeGmPanel] 示例配置: Enabled=" + Enabled + " Speed=" + Speed + " Count=" + Count
//                 + " Quality=" + Quality + " Label=" + Label);
//         }

//         [GmName("添加临时按钮")]
//         [GmCategory("GM Sample Commands")]
//         public void AddTemporaryButton()
//         {
//             GmRegistry.AddButton("临时日志按钮", () => Debug.Log("[RuntimeGmPanel] 临时按钮被点击"),
//                 "GM Sample Commands", 10, _dynamicOwner);
//         }

//         [GmName("移除临时按钮")]
//         [GmCategory("GM Sample Commands")]
//         public void RemoveTemporaryButton()
//         {
//             int removed = GmRegistry.UnregisterByOwner(_dynamicOwner);
//             Debug.Log("[RuntimeGmPanel] 移除临时 GM 按钮: " + removed);
//         }
//     }
// }
// #endif