using System;
using System.Collections.Generic;
using UnityEngine;

namespace RuntimeLogPanel
{
    internal enum RuntimeLogGroup
    {
        Log = 0,
        Warning = 1,
        // Error / Assert / Exception 共用一个过滤组
        Error = 2,
    }

    // 槽位对象会在环形缓冲里被反复复用，Serial 是每次写入的唯一标识，用于识别复用后的失效引用
    internal sealed class RuntimeLogEntry
    {
        public int Serial;
        public LogType Type;
        public string Condition;
        public string Stacktrace;
        public float Time;
        public float MemoryMB;
        public float Fps;
        public byte SceneId;
        public int RepeatCount;
        public long PairHash;
        public bool IsGroupHead;

        string _rowText;
        string _timeText;
        string _memoryText;
        string _fpsText;

        public void Reset(int serial, LogType type, float time, float memoryMB, float fps, byte sceneId, long pairHash)
        {
            Serial = serial;
            Type = type;
            Time = time;
            MemoryMB = memoryMB;
            Fps = fps;
            SceneId = sceneId;
            RepeatCount = 1;
            PairHash = pairHash;
            IsGroupHead = false;
            _rowText = null;
            _timeText = null;
            _memoryText = null;
            _fpsText = null;
        }

        public void Release()
        {
            Serial = 0;
            Condition = null;
            Stacktrace = null;
            _rowText = null;
            _timeText = null;
            _memoryText = null;
            _fpsText = null;
        }

        // 行内只显示首行并限长，首次展示时分配一次，之后复用
        public string GetRowText()
        {
            if (_rowText != null)
                return _rowText;

            string condition = Condition;
            int limit = Math.Min(condition.Length, RuntimeLogPanelStyle.MaxRowPreviewChars);
            int cut = -1;
            for (int i = 0; i < limit; i++)
            {
                char c = condition[i];
                if (c == '\n' || c == '\r')
                {
                    cut = i;
                    break;
                }
            }

            if (cut < 0 && condition.Length <= RuntimeLogPanelStyle.MaxRowPreviewChars)
                _rowText = condition;
            else
                _rowText = condition.Substring(0, cut >= 0 ? cut : RuntimeLogPanelStyle.MaxRowPreviewChars);
            return _rowText;
        }

        public string GetTimeText()
        {
            if (_timeText == null)
                _timeText = Time.ToString("0.0");
            return _timeText;
        }

        public string GetMemoryText()
        {
            if (_memoryText == null)
                _memoryText = MemoryMB.ToString("0.0");
            return _memoryText;
        }

        public string GetFpsText()
        {
            if (_fpsText == null)
                _fpsText = Fps.ToString("0.0");
            return _fpsText;
        }
    }

    // 数据层：环形缓冲 + 重复折叠 + 过滤索引。AddLog 路径零堆分配
    internal sealed class RuntimeLogCore
    {
        const float BytesToMB = 1f / (1024f * 1024f);
        // GC 查询是原生调用，按日志条数触发会随日志密度放大 CPU 开销，改为固定间隔采样
        const float MemorySampleInterval = 0.5f;
        const int EntryOverheadBytes = 96;
        const int SceneTableSize = 256;
        const ulong HashOffset = 14695981039346656037UL;
        const ulong HashPrime = 1099511628211UL;

        readonly int _capacity;
        readonly RuntimeLogEntry[] _entries;
        readonly Dictionary<long, int> _groupHeads;
        readonly int[] _filtered;
        readonly int[] _totalCounts = new int[3];
        readonly int[] _collapsedCounts = new int[3];
        readonly string[] _sceneNames = new string[SceneTableSize];

        int _head;
        int _count;
        int _serial;
        int _version;
        int _filteredHead;
        int _filteredCount;
        long _filteredEvictedTotal;
        long _estimatedBytes;
        float _currentFps;
        float _managedMemoryMB;
        float _lastMemorySampleTime = float.NegativeInfinity;
        byte _currentSceneId;

        bool _collapse;
        bool _showLog = true;
        bool _showWarning = true;
        bool _showError = true;
        string _keyword = string.Empty;

        public RuntimeLogCore(int capacity)
        {
            _capacity = capacity;
            _entries = new RuntimeLogEntry[capacity];
            for (int i = 0; i < capacity; i++)
                _entries[i] = new RuntimeLogEntry();
            _groupHeads = new Dictionary<long, int>(capacity);
            _filtered = new int[capacity];
        }

        #region 状态访问

        // 任何数据或过滤结果变化都会自增，视图用它判断是否需要刷新
        public int Version => _version;
        public int Count => _count;
        public int FilteredCount => _filteredCount;
        public long FilteredEvictedTotal => _filteredEvictedTotal;
        public bool Collapse => _collapse;
        public float CurrentFps => _currentFps;
        public byte CurrentSceneId => _currentSceneId;
        public float LogsMemoryMB => _estimatedBytes * BytesToMB;
        // 日志条目的内存列与 Info/Drawer 共用同一份采样值，避免各自触发原生 GC 查询
        public float ManagedMemoryMB => _managedMemoryMB;
        public bool ClearOnSceneLoaded { get; set; }

        public int GetTotalCount(RuntimeLogGroup group)
        {
            return _totalCounts[(int)group];
        }

        public int GetCollapsedCount(RuntimeLogGroup group)
        {
            return _collapsedCounts[(int)group];
        }

        public bool IsTypeVisible(RuntimeLogGroup group)
        {
            switch (group)
            {
                case RuntimeLogGroup.Log: return _showLog;
                case RuntimeLogGroup.Warning: return _showWarning;
                default: return _showError;
            }
        }

        public RuntimeLogEntry GetFiltered(int index)
        {
            int position = _filteredHead + index;
            if (position >= _capacity)
                position -= _capacity;
            return _entries[_filtered[position]];
        }

        // 按写入先后顺序访问，0 为最旧
        public RuntimeLogEntry GetEntry(int index)
        {
            int slot = _head + index;
            if (slot >= _capacity)
                slot -= _capacity;
            return _entries[slot];
        }

        public string GetSceneName(byte sceneId)
        {
            return _sceneNames[sceneId] ?? string.Empty;
        }

        #endregion

        #region 采样上下文

        public void SetFps(float fps)
        {
            _currentFps = fps;
        }

        public void SampleMemory(float now)
        {
            if (now - _lastMemorySampleTime < MemorySampleInterval)
                return;
            _lastMemorySampleTime = now;
            _managedMemoryMB = GC.GetTotalMemory(false) * BytesToMB;
        }

        public void SetCurrentScene(byte sceneId, string sceneName)
        {
            _sceneNames[sceneId] = sceneName;
            _currentSceneId = sceneId;
        }

        #endregion

        #region 写入

        public void AddLog(string condition, string stacktrace, LogType type)
        {
            if (_count == _capacity)
                EvictOldest();

            int slot = _head + _count;
            if (slot >= _capacity)
                slot -= _capacity;
            _count++;

            long hash = ComputePairHash(condition, stacktrace);
            RuntimeLogEntry entry = _entries[slot];
            entry.Reset(++_serial, type, UnityEngine.Time.realtimeSinceStartup,
                _managedMemoryMB, _currentFps, _currentSceneId, hash);

            int group = (int)GroupOf(type);
            bool isGroupHead;
            if (_groupHeads.TryGetValue(hash, out int headSlot))
            {
                RuntimeLogEntry head = _entries[headSlot];
                head.RepeatCount++;
                entry.Condition = head.Condition;
                entry.Stacktrace = head.Stacktrace;
                isGroupHead = false;
            }
            else
            {
                entry.Condition = condition;
                entry.Stacktrace = stacktrace;
                entry.IsGroupHead = true;
                _groupHeads.Add(hash, slot);
                _collapsedCounts[group]++;
                _estimatedBytes += StringBytes(condition) + StringBytes(stacktrace);
                isGroupHead = true;
            }

            _totalCounts[group]++;
            _estimatedBytes += EntryOverheadBytes;

            if ((!_collapse || isGroupHead) && PassesFilter(entry))
            {
                int position = _filteredHead + _filteredCount;
                if (position >= _capacity)
                    position -= _capacity;
                _filtered[position] = slot;
                _filteredCount++;
            }

            _version++;
        }

        void EvictOldest()
        {
            int slot = _head;
            RuntimeLogEntry entry = _entries[slot];
            int group = (int)GroupOf(entry.Type);

            _totalCounts[group]--;
            _estimatedBytes -= EntryOverheadBytes;
            if (entry.IsGroupHead)
            {
                _groupHeads.Remove(entry.PairHash);
                _collapsedCounts[group]--;
                _estimatedBytes -= StringBytes(entry.Condition) + StringBytes(entry.Stacktrace);
            }

            // 过滤结果与写入顺序一致，被淘汰的最旧条目若在其中必然位于队首
            if (_filteredCount > 0 && _filtered[_filteredHead] == slot)
            {
                _filteredHead = _filteredHead + 1 == _capacity ? 0 : _filteredHead + 1;
                _filteredCount--;
                _filteredEvictedTotal++;
            }

            _head = _head + 1 == _capacity ? 0 : _head + 1;
            _count--;
        }

        public void Clear()
        {
            for (int i = 0; i < _count; i++)
                GetEntry(i).Release();

            _head = 0;
            _count = 0;
            _groupHeads.Clear();
            _filteredHead = 0;
            _filteredCount = 0;
            Array.Clear(_totalCounts, 0, _totalCounts.Length);
            Array.Clear(_collapsedCounts, 0, _collapsedCounts.Length);
            _estimatedBytes = 0;
            _version++;
        }

        #endregion

        #region 过滤

        public void SetCollapse(bool collapse)
        {
            if (_collapse == collapse)
                return;
            _collapse = collapse;
            RebuildFiltered();
        }

        public void SetTypeVisible(RuntimeLogGroup group, bool visible)
        {
            if (IsTypeVisible(group) == visible)
                return;
            switch (group)
            {
                case RuntimeLogGroup.Log: _showLog = visible; break;
                case RuntimeLogGroup.Warning: _showWarning = visible; break;
                default: _showError = visible; break;
            }
            RebuildFiltered();
        }

        public void SetSearch(string keyword)
        {
            string normalized = keyword ?? string.Empty;
            if (_keyword == normalized)
                return;
            _keyword = normalized;
            RebuildFiltered();
        }

        void RebuildFiltered()
        {
            _filteredHead = 0;
            _filteredCount = 0;
            for (int i = 0; i < _count; i++)
            {
                int slot = _head + i;
                if (slot >= _capacity)
                    slot -= _capacity;

                RuntimeLogEntry entry = _entries[slot];
                if (_collapse && !entry.IsGroupHead)
                    continue;
                if (!PassesFilter(entry))
                    continue;
                _filtered[_filteredCount++] = slot;
            }
            _version++;
        }

        bool PassesFilter(RuntimeLogEntry entry)
        {
            if (!IsTypeVisible(GroupOf(entry.Type)))
                return false;
            return _keyword.Length == 0 || entry.Condition.IndexOf(_keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        #endregion

        #region 工具

        static RuntimeLogGroup GroupOf(LogType type)
        {
            switch (type)
            {
                case LogType.Log: return RuntimeLogGroup.Log;
                case LogType.Warning: return RuntimeLogGroup.Warning;
                default: return RuntimeLogGroup.Error;
            }
        }

        static int StringBytes(string value)
        {
            return string.IsNullOrEmpty(value) ? 0 : value.Length * sizeof(char) + IntPtr.Size;
        }

        // 64 位 FNV-1a：正文与堆栈之间插入分隔符，避免两段拼接后产生歧义碰撞
        static long ComputePairHash(string condition, string stacktrace)
        {
            unchecked
            {
                ulong hash = HashOffset;
                for (int i = 0; i < condition.Length; i++)
                {
                    hash ^= condition[i];
                    hash *= HashPrime;
                }
                hash ^= 0x1F;
                hash *= HashPrime;
                for (int i = 0; i < stacktrace.Length; i++)
                {
                    hash ^= stacktrace[i];
                    hash *= HashPrime;
                }
                return (long)hash;
            }
        }

        #endregion
    }
}
