using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RuntimeLogPanel.Editor
{
    // 每次编译结束写入 StreamingAssets/build_info，供 Info 页展示构建来源
    [InitializeOnLoad]
    internal static class RuntimeLogPanelBuildInfo
    {
        const string BuildInfoFileName = "build_info";

        static bool _wasCompiling = true;

        static RuntimeLogPanelBuildInfo()
        {
            EditorApplication.update += Update;
        }

        static void Update()
        {
            if (!EditorApplication.isCompiling && _wasCompiling)
                WriteBuildInfo();
            _wasCompiling = EditorApplication.isCompiling;
        }

        static void WriteBuildInfo()
        {
            string directory = Path.Combine(Application.dataPath, "StreamingAssets");
            string path = Path.Combine(directory, BuildInfoFileName);
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path, "Build from " + SystemInfo.deviceName + " at " + DateTime.Now);
            }
            catch (Exception e)
            {
                Debug.LogError("[RuntimeLogPanel] 写入 build_info 失败: " + path + "\n" + e);
            }
        }
    }
}
