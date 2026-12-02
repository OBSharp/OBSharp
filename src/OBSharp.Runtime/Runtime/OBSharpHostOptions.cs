namespace OBSharp.Runtime;

/// <summary>
/// OBS 模块宿主的路径配置。
/// </summary>
internal sealed class OBSharpHostOptions
{
    /// <summary>
    /// 模块所在的目录，也是托管插件搜索的第一站。
    /// </summary>
    public string BinaryPath { get; internal set; } = default!;

    /// <summary>
    /// 模块的数据目录，插件列表与语言文件都在这里。
    /// </summary>
    public string DataPath { get; internal set; } = default!;
}
