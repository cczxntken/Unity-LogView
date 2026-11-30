using System;

namespace RuntimeGmPanel
{
    public enum GmEntryKind
    {
        Button,
        Toggle,
        Number,
        Enum,
        String,
        ReadOnly,
    }

    // 命令式注册返回的句柄：Id <= 0 表示注册被拒绝（参数非法），UI 侧不依赖句柄存活
    public readonly struct GmEntryHandle : IEquatable<GmEntryHandle>
    {
        public readonly int Id;

        public GmEntryHandle(int id)
        {
            Id = id;
        }

        public bool IsValid => Id > 0;

        public bool Equals(GmEntryHandle other)
        {
            return Id == other.Id;
        }

        public override bool Equals(object obj)
        {
            return obj is GmEntryHandle other && Equals(other);
        }

        public override int GetHashCode()
        {
            return Id;
        }
    }

    // 单条 GM 条目：字段按 Kind 取用，避免为每种控件建子类
    internal sealed class GmEntry
    {
        public int Id;
        public string Category;
        public int CategorySort;
        public string DisplayName;
        public int Sort;
        public GmEntryKind Kind;
        public object Owner;
        public Type SourceType;

        public Action InvokeAction;

        public Func<bool> BoolGetter;
        public Action<bool> BoolSetter;

        public Func<double> NumberGetter;
        public Action<double> NumberSetter;
        public bool HasRange;
        public double Min;
        public double Max;
        public double Step;
        public bool IsInteger;

        public Type EnumType;
        public string[] EnumNames;
        public long[] EnumValues;
        public Func<long> EnumGetter;
        public Action<long> EnumSetter;

        public Func<string> StringGetter;
        public Action<string> StringSetter;

        public Func<string> ReadOnlyGetter;

        // 读取失败的节流开关：同一入口连续失败只报一次日志
        public bool LastReadFailed;
    }
}