#if UNITY_LOGVIEW || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RuntimeGmPanel
{
    // 反射扫描器：把 [GmGroup]/[GmName]/[GmRange] 等声明映射成 GM 条目，单成员异常只影响自身
    internal static class GmReflectionScanner
    {
        const BindingFlags InstanceFlags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        const BindingFlags StaticFlags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;

        enum RangeState
        {
            None,
            Valid,
            Invalid,
        }

        readonly struct GmMeta
        {
            public readonly string Category;
            public readonly int CategorySort;
            public readonly string DisplayName;
            public readonly int Sort;

            public GmMeta(string category, int categorySort, string displayName, int sort)
            {
                Category = category;
                CategorySort = categorySort;
                DisplayName = displayName;
                Sort = sort;
            }
        }

        public static int ScanInstance(object target)
        {
            return Scan(target.GetType(), target, InstanceFlags);
        }

        public static int ScanStatic(Type type)
        {
            return Scan(type, type, StaticFlags);
        }

        static int Scan(Type type, object owner, BindingFlags flags)
        {
            int added = 0;

            PropertyInfo[] properties = type.GetProperties(flags);
            for (int i = 0; i < properties.Length; i++)
            {
                try
                {
                    if (TryAddProperty(properties[i], type, owner))
                        added++;
                }
                catch (Exception e)
                {
                    Debug.LogError("[RuntimeGmPanel] 扫描属性失败: " + type.FullName + "." + properties[i].Name + "\n" + e);
                }
            }

            MethodInfo[] methods = type.GetMethods(flags);
            for (int i = 0; i < methods.Length; i++)
            {
                try
                {
                    if (TryAddMethod(methods[i], type, owner))
                        added++;
                }
                catch (Exception e)
                {
                    Debug.LogError("[RuntimeGmPanel] 扫描方法失败: " + type.FullName + "." + methods[i].Name + "\n" + e);
                }
            }

            return added;
        }

        #region 属性

        static bool TryAddProperty(PropertyInfo property, Type ownerType, object owner)
        {
            if (property.IsSpecialName || property.GetIndexParameters().Length > 0 || IsSkipped(property))
                return false;

            string label = ownerType.FullName + "." + property.Name;
            MethodInfo getter = property.GetGetMethod();
            if (getter == null)
            {
                Debug.LogError("[RuntimeGmPanel] GM 属性缺少 public getter，已跳过: " + label);
                return false;
            }

            Type propertyType = property.PropertyType;
            bool canWrite = property.GetSetMethod() != null && !property.IsDefined(typeof(GmReadOnlyAttribute), false);
            if (!canWrite)
                return TryAddReadOnlyProperty(property, ownerType, owner, getter, label);

            if (propertyType == typeof(bool))
                return TryAddToggleProperty(property, ownerType, owner, getter);

            if (propertyType == typeof(string))
                return TryAddStringProperty(property, ownerType, owner, getter);

            if (propertyType.IsEnum)
                return TryAddEnumProperty(property, ownerType, owner, getter, label);

            if (TryMapNumber(propertyType, out bool isInteger))
                return TryAddNumberProperty(property, ownerType, owner, getter, label, isInteger);

            Debug.LogError("[RuntimeGmPanel] 不支持的 GM 属性类型: " + propertyType.FullName + " → " + label);
            return false;
        }

        static bool TryAddToggleProperty(PropertyInfo property, Type ownerType, object owner, MethodInfo getter)
        {
            GmMeta meta = MetaOf(ownerType, property);
            object instance = getter.IsStatic ? null : owner;
            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.Toggle,
                Owner = owner,
                SourceType = ownerType,
                BoolGetter = () => (bool)getter.Invoke(instance, null),
                BoolSetter = value => property.SetValue(instance, value),
            });
            return true;
        }

        static bool TryAddStringProperty(PropertyInfo property, Type ownerType, object owner, MethodInfo getter)
        {
            GmMeta meta = MetaOf(ownerType, property);
            object instance = getter.IsStatic ? null : owner;
            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.String,
                Owner = owner,
                SourceType = ownerType,
                StringGetter = () => (string)getter.Invoke(instance, null) ?? string.Empty,
                StringSetter = value => property.SetValue(instance, value ?? string.Empty),
            });
            return true;
        }

        static bool TryAddNumberProperty(PropertyInfo property, Type ownerType, object owner, MethodInfo getter, string label, bool isInteger)
        {
            RangeState rangeState = TryReadRange(property, label, out double min, out double max);
            if (rangeState == RangeState.Invalid)
                return false;

            if (!TryReadStep(property, label, out double step))
                return false;

            GmMeta meta = MetaOf(ownerType, property);
            object instance = getter.IsStatic ? null : owner;
            Type propertyType = property.PropertyType;
            MethodInfo setter = property.GetSetMethod();

            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.Number,
                Owner = owner,
                SourceType = ownerType,
                NumberGetter = () => Convert.ToDouble(getter.Invoke(instance, null), CultureInfo.InvariantCulture),
                NumberSetter = value =>
                {
                    double applied = isInteger ? Math.Round(value, MidpointRounding.AwayFromZero) : value;
                    setter.Invoke(instance, new[] { Convert.ChangeType(applied, propertyType, CultureInfo.InvariantCulture) });
                },
                HasRange = rangeState == RangeState.Valid,
                Min = min,
                Max = max,
                Step = step,
                IsInteger = isInteger,
            });
            return true;
        }

        static bool TryAddEnumProperty(PropertyInfo property, Type ownerType, object owner, MethodInfo getter, string label)
        {
            Type enumType = property.PropertyType;
            if (!TryReadEnumValues(enumType, label, out string[] names, out long[] values))
                return false;

            GmMeta meta = MetaOf(ownerType, property);
            object instance = getter.IsStatic ? null : owner;
            MethodInfo setter = property.GetSetMethod();

            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.Enum,
                Owner = owner,
                SourceType = ownerType,
                EnumType = enumType,
                EnumNames = names,
                EnumValues = values,
                EnumGetter = () => Convert.ToInt64(getter.Invoke(instance, null), CultureInfo.InvariantCulture),
                EnumSetter = value => setter.Invoke(instance, new[] { Enum.ToObject(enumType, value) }),
            });
            return true;
        }

        static bool TryAddReadOnlyProperty(PropertyInfo property, Type ownerType, object owner, MethodInfo getter, string label)
        {
            Type propertyType = property.PropertyType;
            object instance = getter.IsStatic ? null : owner;
            Func<string> reader;

            if (propertyType == typeof(bool))
                reader = () => (bool)getter.Invoke(instance, null) ? "ON" : "OFF";
            else if (propertyType == typeof(string))
                reader = () => (string)getter.Invoke(instance, null) ?? string.Empty;
            else if (propertyType.IsEnum)
            {
                if (!TryReadEnumValues(propertyType, label, out _, out _))
                    return false;
                reader = () => getter.Invoke(instance, null)?.ToString() ?? string.Empty;
            }
            else if (TryMapNumber(propertyType, out _))
                reader = () => Convert.ToDouble(getter.Invoke(instance, null), CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
            else
            {
                Debug.LogError("[RuntimeGmPanel] 只读 GM 属性类型不支持（仅 bool/数值/枚举/字符串）: " + propertyType.FullName + " → " + label);
                return false;
            }

            GmMeta meta = MetaOf(ownerType, property);
            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.ReadOnly,
                Owner = owner,
                SourceType = ownerType,
                ReadOnlyGetter = reader,
            });
            return true;
        }

        #endregion

        #region 方法

        static bool TryAddMethod(MethodInfo method, Type ownerType, object owner)
        {
            // 抽象方法无法调用，属性访问器与泛型定义也不属于 GM 入口
            if (method.IsSpecialName || method.IsGenericMethodDefinition || method.IsAbstract || IsSkipped(method))
                return false;

            string label = ownerType.FullName + "." + method.Name;
            if (method.GetParameters().Length != 0 || method.ReturnType != typeof(void))
            {
                Debug.LogError("[RuntimeGmPanel] GM 方法必须为无参 void（异步请内部 Forget），已跳过: " + label);
                return false;
            }

            GmMeta meta = MetaOf(ownerType, method);
            object instance = method.IsStatic ? null : owner;
            GmRegistry.AddScanned(new GmEntry
            {
                Category = meta.Category,
                CategorySort = meta.CategorySort,
                DisplayName = meta.DisplayName,
                Sort = meta.Sort,
                Kind = GmEntryKind.Button,
                Owner = owner,
                SourceType = ownerType,
                InvokeAction = () => method.Invoke(instance, null),
            });
            return true;
        }

        #endregion

        #region 元数据与校验

        static GmMeta MetaOf(Type ownerType, MemberInfo member)
        {
            GmGroupAttribute group = ownerType.GetCustomAttribute<GmGroupAttribute>();
            GmCategoryAttribute memberCategory = member.GetCustomAttribute<GmCategoryAttribute>();
            GmCategoryAttribute typeCategory = ownerType.GetCustomAttribute<GmCategoryAttribute>();

            string category = memberCategory != null ? memberCategory.Name
                : typeCategory != null ? typeCategory.Name
                : group != null ? group.Category
                : "Default";
            if (string.IsNullOrEmpty(category))
                category = "Default";

            GmNameAttribute name = member.GetCustomAttribute<GmNameAttribute>();
            GmSortAttribute sort = member.GetCustomAttribute<GmSortAttribute>();

            return new GmMeta(
                category,
                group != null ? group.Sort : 0,
                name != null ? name.DisplayName : member.Name,
                sort != null ? sort.Order : 0);
        }

        static bool IsSkipped(MemberInfo member)
        {
            return member.IsDefined(typeof(GmIgnoreAttribute), false)
                || member.IsDefined(typeof(CompilerGeneratedAttribute), false);
        }

        static RangeState TryReadRange(MemberInfo member, string label, out double min, out double max)
        {
            min = 0d;
            max = 0d;

            GmRangeAttribute range = member.GetCustomAttribute<GmRangeAttribute>();
            if (range == null)
                return RangeState.None;

            if (double.IsNaN(range.Min) || double.IsNaN(range.Max) || double.IsInfinity(range.Min) || double.IsInfinity(range.Max) || range.Min >= range.Max)
            {
                Debug.LogError("[RuntimeGmPanel] [GmRange] 非法，已跳过: " + label + " min=" + range.Min + " max=" + range.Max);
                return RangeState.Invalid;
            }

            min = range.Min;
            max = range.Max;
            return RangeState.Valid;
        }

        static bool TryReadStep(MemberInfo member, string label, out double step)
        {
            step = 0d;

            GmStepAttribute attribute = member.GetCustomAttribute<GmStepAttribute>();
            if (attribute == null)
                return true;

            if (double.IsNaN(attribute.Step) || double.IsInfinity(attribute.Step) || attribute.Step <= 0d)
            {
                Debug.LogError("[RuntimeGmPanel] [GmStep] 非法，已跳过: " + label + " step=" + attribute.Step);
                return false;
            }

            step = attribute.Step;
            return true;
        }

        static bool TryMapNumber(Type type, out bool isInteger)
        {
            isInteger = false;
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Int32:
                case TypeCode.Int64:
                case TypeCode.Int16:
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.UInt16:
                case TypeCode.UInt32:
                    isInteger = true;
                    return true;
                case TypeCode.Single:
                case TypeCode.Double:
                    return true;
                default:
                    return false;
            }
        }

        static bool TryReadEnumValues(Type enumType, string label, out string[] names, out long[] values)
        {
            names = null;
            values = null;

            if (enumType.IsDefined(typeof(FlagsAttribute), false))
            {
                Debug.LogError("[RuntimeGmPanel] 不支持 [Flags] 枚举: " + enumType.FullName + " → " + label);
                return false;
            }

            Array rawValues = Enum.GetValues(enumType);
            string[] rawNames = Enum.GetNames(enumType);
            if (rawValues.Length == 0 || rawValues.Length != rawNames.Length)
            {
                Debug.LogError("[RuntimeGmPanel] 枚举没有可用值: " + enumType.FullName + " → " + label);
                return false;
            }

            long[] result = new long[rawValues.Length];
            for (int i = 0; i < rawValues.Length; i++)
                result[i] = Convert.ToInt64(rawValues.GetValue(i), CultureInfo.InvariantCulture);

            names = rawNames;
            values = result;
            return true;
        }

        #endregion
    }
}
#endif