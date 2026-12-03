namespace OBSharp.Runtime;

/// <summary>
/// 插件管理界面使用的只读快照，对应插件列表中的一行。
/// </summary>
public sealed record OBSharpPluginEntry
{
    /// <summary>
    /// 插件列表里的键，也就是插件程序集或目录名。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 插件自报的名称；未加载时为 <see langword="null"/>。
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// 程序集的绝对路径；找不到时为 <see langword="null"/>。
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// 插件自报的描述。
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// 运行时状态。
    /// </summary>
    public OBSharpPluginStatus State { get; init; }

    /// <summary>
    /// 最近一次失败的错误消息。
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// 插件是否位于运行时目录，即随 OB# 模块一起分发、界面不提供启停的内置插件。
    /// </summary>
    public bool IsBuiltIn { get; init; }
}
