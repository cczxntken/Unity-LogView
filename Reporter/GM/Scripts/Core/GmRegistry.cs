using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace RuntimeGmPanel
{
    // GM 条目注册表（唯一事实来源）：特性扫描与运行时命令都落到同一份条目集合
    public static class GmRegistry
    {
        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }
        }

#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
        static readonly List<GmEntry> _entries = new List<GmEntry>(64);
        static readonly Dictionary<int, GmEntry> _byId = new Dictionary<int, GmEntry>(64);
        static readonly HashSet<object> _registeredObjects = new HashSet<object>(ReferenceComparer.Instance);
        static readonly HashSet<Type> _registeredTypes = new HashSet<Type>();
        static readonly HashSet<Assembly> _pendingAssemblies = new HashSet<Assembly>();
        static readonly HashSet<Assembly> _scannedAssemblies = new HashSet<Assembly>();
        static readonly List<GmEntry> _snapshot = new List<GmEntry>(64);
        static int _nextId;
        static int _version;
        static int _snapshotVersion = -1;
#endif

        #region 版本与快照

        internal static int Version
        {
            get
            {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
                return _version;
#else
                return 0;
#endif
            }
        }

        internal static bool HasPendingScans
        {
            get
            {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
                return _pendingAssemblies.Count > 0;
#else
                return false;
#endif
            }
        }

        // 返回按 分类权重 → 分类名 → 条目权重 → Id 排好序的快照，版本未变时复用同一列表
        internal static IReadOnlyList<GmEntry> Snapshot()
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            PruneDestroyedOwners();
            if (_snapshotVersion == _version)
                return _snapshot;

            _snapshot.Clear();
            _snapshot.AddRange(_entries);
            _snapshot.Sort(CompareEntries);
            _snapshotVersion = _version;
            return _snapshot;
#else
            return Array.Empty<GmEntry>();
#endif
        }

#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
        static int CompareEntries(GmEntry a, GmEntry b)
        {
            int result = a.CategorySort.CompareTo(b.CategorySort);
            if (result != 0)
                return result;

            result = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
            if (result != 0)
                return result;

            result = a.Sort.CompareTo(b.Sort);
            if (result != 0)
                return result;

            return a.Id.CompareTo(b.Id);
        }

        static void PruneDestroyedOwners()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                GmEntry entry = _entries[i];
                if (!(entry.Owner is UnityEngine.Object unityObject) || unityObject != null)
                    continue;

                Debug.LogError("[RuntimeGmPanel] 所属对象已销毁，剔除 GM 条目: " + entry.Category + "/" + entry.DisplayName);
                RemoveAt(i);
            }
        }

        static void BumpVersion()
        {
            _version++;
        }

        static void RemoveAt(int index)
        {
            GmEntry entry = _entries[index];
            _entries.RemoveAt(index);
            _byId.Remove(entry.Id);
            BumpVersion();
        }

        static GmEntryHandle RegisterEntry(GmEntry entry)
        {
            entry.Category = string.IsNullOrEmpty(entry.Category) ? "Default" : entry.Category;
            entry.Id = ++_nextId;
            _entries.Add(entry);
            _byId.Add(entry.Id, entry);
            BumpVersion();
            return new GmEntryHandle(entry.Id);
        }

        internal static void AddScanned(GmEntry entry)
        {
            RegisterEntry(entry);
        }

        static bool Validate(string name, Delegate callback)
        {
            if (string.IsNullOrEmpty(name))
            {
                Debug.LogError("[RuntimeGmPanel] GM 条目名不能为空");
                return false;
            }

            if (callback == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 条目回调为空: " + name);
                return false;
            }

            return true;
        }
#endif

        #endregion

        #region 扫描入口

        public static void RegisterAssemblyForScan(Assembly assembly)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (assembly == null)
            {
                Debug.LogError("[RuntimeGmPanel] RegisterAssemblyForScan 收到空程序集");
                return;
            }

            if (_scannedAssemblies.Contains(assembly) || !_pendingAssemblies.Add(assembly))
                return;
#endif
        }

        public static bool RegisterObject(object container)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (container == null)
            {
                Debug.LogError("[RuntimeGmPanel] RegisterObject 收到空对象");
                return false;
            }

            if (container is UnityEngine.Object unityObject && unityObject == null)
            {
                Debug.LogError("[RuntimeGmPanel] RegisterObject 收到已销毁对象: " + container.GetType().FullName);
                return false;
            }

            if (!_registeredObjects.Add(container))
            {
                Debug.LogWarning("[RuntimeGmPanel] 对象重复注册，已忽略: " + container.GetType().FullName);
                return false;
            }

            GmReflectionScanner.ScanInstance(container);
            return true;
#else
            return false;
#endif
        }

        public static int UnregisterObject(object container)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (container == null)
                return 0;

            _registeredObjects.Remove(container);
            return UnregisterByOwner(container);
#else
            return 0;
#endif
        }

        public static bool RegisterType(Type type)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (type == null)
            {
                Debug.LogError("[RuntimeGmPanel] RegisterType 收到空类型");
                return false;
            }

            if (!_registeredTypes.Add(type))
            {
                Debug.LogWarning("[RuntimeGmPanel] 类型重复注册，已忽略: " + type.FullName);
                return false;
            }

            RegisterTypeCore(type);
            return true;
#else
            return false;
#endif
        }

        public static int UnregisterType(Type type)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (type == null)
                return 0;

            _registeredTypes.Remove(type);
            int removed = 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].SourceType != type)
                    continue;
                RemoveAt(i);
                removed++;
            }

            return removed;
#else
            return 0;
#endif
        }

        // 程序集扫描只处理显式声明 [GmGroup] 的类型，避免实例化程序集内所有类型
        internal static void FlushPendingScans()
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_pendingAssemblies.Count == 0)
                return;

            Assembly[] pending = new Assembly[_pendingAssemblies.Count];
            _pendingAssemblies.CopyTo(pending);
            _pendingAssemblies.Clear();

            for (int i = 0; i < pending.Length; i++)
                ScanAssembly(pending[i]);
#endif
        }

#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
        static void ScanAssembly(Assembly assembly)
        {
            if (!_scannedAssemblies.Add(assembly))
                return;

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                Debug.LogError("[RuntimeGmPanel] 程序集类型加载不完整，仅处理可加载类型: " + assembly.GetName().Name + "\n" + e);
                types = e.Types;
            }

            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null || _registeredTypes.Contains(type))
                    continue;

                try
                {
                    if (type.GetCustomAttribute<GmGroupAttribute>() == null)
                        continue;
                    _registeredTypes.Add(type);
                    RegisterTypeCore(type);
                }
                catch (Exception e)
                {
                    Debug.LogError("[RuntimeGmPanel] 扫描类型失败: " + type.FullName + "\n" + e);
                }
            }
        }

        static void RegisterTypeCore(Type type)
        {
            bool isStatic = type.IsAbstract && type.IsSealed;
            int added = GmReflectionScanner.ScanStatic(type);

            if (isStatic)
                return;

            if (type.GetConstructor(Type.EmptyTypes) == null)
            {
                if (added == 0)
                    Debug.LogError("[RuntimeGmPanel] 类型既无公共无参构造也无静态 GM 成员，已跳过: " + type.FullName);
                return;
            }

            object instance;
            try
            {
                instance = Activator.CreateInstance(type);
            }
            catch (Exception e)
            {
                Debug.LogError("[RuntimeGmPanel] 实例化 GM 类型失败: " + type.FullName + "\n" + e);
                return;
            }

            added += GmReflectionScanner.ScanInstance(instance);
            if (added == 0)
                Debug.LogWarning("[RuntimeGmPanel] 类型未提供任何可用 GM 成员: " + type.FullName);
        }
#endif

        #endregion

        #region 命令式注册

        public static GmEntryHandle AddButton(string name, Action action, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, action))
                return default;

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.Button,
                Owner = owner,
                InvokeAction = action,
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddToggle(string name, Func<bool> getter, Action<bool> setter, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 开关写回调为空: " + name);
                return default;
            }

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.Toggle,
                Owner = owner,
                BoolGetter = getter,
                BoolSetter = setter,
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddNumber(string name, Func<double> getter, Action<double> setter, double min, double max, double step = 0, bool isInteger = false, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值写回调为空: " + name);
                return default;
            }

            if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max) || min >= max)
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值范围非法: " + name + " min=" + min + " max=" + max);
                return default;
            }

            if (double.IsNaN(step) || double.IsInfinity(step) || step < 0d)
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值步长非法: " + name + " step=" + step);
                return default;
            }

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.Number,
                Owner = owner,
                NumberGetter = getter,
                NumberSetter = setter,
                HasRange = true,
                Min = min,
                Max = max,
                Step = step,
                IsInteger = isInteger,
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddInt(string name, Func<int> getter, Action<int> setter, int min, int max, int step = 1, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 整数写回调为空: " + name);
                return default;
            }

            return AddNumber(name, () => getter(), value => setter((int)Math.Round(value, MidpointRounding.AwayFromZero)),
                min, max, step, true, category, sort, owner);
#else
            return default;
#endif
        }

        public static GmEntryHandle AddFloat(string name, Func<float> getter, Action<float> setter, float min, float max, float step = 0.1f, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 浮点写回调为空: " + name);
                return default;
            }

            return AddNumber(name, () => getter(), value => setter((float)value),
                min, max, step, false, category, sort, owner);
#else
            return default;
#endif
        }

        public static GmEntryHandle AddNumberInput(string name, Func<double> getter, Action<double> setter, double step = 1, bool isInteger = false, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值写回调为空: " + name);
                return default;
            }

            if (double.IsNaN(step) || double.IsInfinity(step) || step < 0d)
            {
                Debug.LogError("[RuntimeGmPanel] GM 数值步长非法: " + name + " step=" + step);
                return default;
            }

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.Number,
                Owner = owner,
                NumberGetter = getter,
                NumberSetter = setter,
                HasRange = false,
                Step = step,
                IsInteger = isInteger,
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddEnum(string name, Type enumType, Func<int> getter, Action<int> setter, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 枚举写回调为空: " + name);
                return default;
            }

            if (enumType == null || !enumType.IsEnum)
            {
                Debug.LogError("[RuntimeGmPanel] AddEnum 需要枚举类型: " + name);
                return default;
            }

            if (enumType.IsDefined(typeof(FlagsAttribute), false))
            {
                Debug.LogError("[RuntimeGmPanel] 不支持 [Flags] 枚举: " + enumType.FullName);
                return default;
            }

            string[] names = Enum.GetNames(enumType);
            Array values = Enum.GetValues(enumType);
            if (names.Length == 0 || values.Length != names.Length)
            {
                Debug.LogError("[RuntimeGmPanel] 枚举没有可用值: " + enumType.FullName);
                return default;
            }

            long[] longValues = new long[values.Length];
            for (int i = 0; i < values.Length; i++)
                longValues[i] = Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture);

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.Enum,
                Owner = owner,
                EnumType = enumType,
                EnumNames = names,
                EnumValues = longValues,
                EnumGetter = () => getter(),
                EnumSetter = value => setter((int)value),
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddString(string name, Func<string> getter, Action<string> setter, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;
            if (setter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 字符串写回调为空: " + name);
                return default;
            }

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.String,
                Owner = owner,
                StringGetter = getter,
                StringSetter = setter,
            });
#else
            return default;
#endif
        }

        public static GmEntryHandle AddReadOnly(string name, Func<string> getter, string category = "Default", int sort = 0, object owner = null)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Validate(name, getter))
                return default;

            return RegisterEntry(new GmEntry
            {
                Category = category,
                DisplayName = name,
                Sort = sort,
                Kind = GmEntryKind.ReadOnly,
                Owner = owner,
                ReadOnlyGetter = getter,
            });
#else
            return default;
#endif
        }

        public static bool Unregister(GmEntryHandle handle)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!handle.IsValid || !_byId.ContainsKey(handle.Id))
                return false;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id != handle.Id)
                    continue;
                RemoveAt(i);
                return true;
            }

            return false;
#else
            return false;
#endif
        }

        public static int UnregisterByOwner(object owner)
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            if (owner == null)
                return 0;

            int removed = 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_entries[i].Owner, owner))
                    continue;
                RemoveAt(i);
                removed++;
            }

            return removed;
#else
            return 0;
#endif
        }

        public static void ClearAll()
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            _entries.Clear();
            _byId.Clear();
            _registeredObjects.Clear();
            _registeredTypes.Clear();
            _pendingAssemblies.Clear();
            _scannedAssemblies.Clear();
            _snapshot.Clear();
            _snapshotVersion = -1;
            _nextId = 0;
            BumpVersion();
#endif
        }

        #endregion

        // 关闭 Domain Reload 时静态状态会跨播放保留，启动时统一清空
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
            _entries.Clear();
            _byId.Clear();
            _registeredObjects.Clear();
            _registeredTypes.Clear();
            _pendingAssemblies.Clear();
            _scannedAssemblies.Clear();
            _snapshot.Clear();
            _nextId = 0;
            _version = 0;
            _snapshotVersion = -1;
#endif
        }
    }
}