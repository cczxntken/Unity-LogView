using System;

namespace RuntimeGmPanel
{
    // 类级分组：决定分类名与分类之间的排序权重
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public sealed class GmGroupAttribute : Attribute
    {
        public readonly string Category;
        public readonly int Sort;

        public GmGroupAttribute(string category = "Default", int sort = 0)
        {
            Category = category;
            Sort = sort;
        }
    }

    // 分类覆盖：成员级优先于类级，类级优先于 [GmGroup] 的 Category
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class GmCategoryAttribute : Attribute
    {
        public readonly string Name;

        public GmCategoryAttribute(string name)
        {
            Name = name;
        }
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class GmNameAttribute : Attribute
    {
        public readonly string DisplayName;

        public GmNameAttribute(string displayName)
        {
            DisplayName = displayName;
        }
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class GmSortAttribute : Attribute
    {
        public readonly int Order;

        public GmSortAttribute(int order)
        {
            Order = order;
        }
    }

    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class GmRangeAttribute : Attribute
    {
        public readonly double Min;
        public readonly double Max;

        public GmRangeAttribute(double min, double max)
        {
            Min = min;
            Max = max;
        }
    }

    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class GmStepAttribute : Attribute
    {
        public readonly double Step;

        public GmStepAttribute(double step)
        {
            Step = step;
        }
    }

    [AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
    public sealed class GmReadOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class GmIgnoreAttribute : Attribute
    {
    }
}