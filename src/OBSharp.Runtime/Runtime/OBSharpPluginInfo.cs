namespace OBSharp.Runtime;

/// <summary>
/// 宿主内部跟踪的一个插件。
/// </summary>
internal sealed class OBSharpPluginInfo(string name, string path)
{
    /// <summary>
    /// 插件列表里的键。
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// 插件程序集的绝对路径。
    /// </summary>
    public string Path { get; set; } = path;

    /// <summary>
    /// 当前状态。
    /// </summary>
    public OBSharpPluginStatus Status { get; set; }

    /// <summary>
    /// 插件程序集的加载上下文。
    /// </summary>
    public OBSharpPluginLoadContext? LoadContext { get; set; }

    /// <summary>
    /// 插件实例。
    /// </summary>
    public IOBSharpPlugin? Instance
    {
        get;
        set
        {
            field = value;
            Title = value?.Name;
            Description = value?.Description;
        }
    }

    /// <summary>
    /// 插件自报的名称。
    /// </summary>
    public string? Title
    {
        get => field ?? Name;
        private set;
    }


    /// <summary>
    /// 插件自报的描述。
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// 最近一次失败抛出的异常。
    /// </summary>
    public Exception? Exception { get; set; }
}
