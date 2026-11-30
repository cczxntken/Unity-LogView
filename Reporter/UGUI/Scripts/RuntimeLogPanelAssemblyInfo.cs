using System.Runtime.CompilerServices;

// GM 插件作为独立程序集只做单向依赖：通过 InternalsVisibleTo 读取面板的样式、控件工厂与扩展页接口
[assembly: InternalsVisibleTo("RuntimeGmPanel")]