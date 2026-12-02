namespace OBSharp;

/// <summary>
/// 创建插件实例时传给插件基类的宿主信息。
/// </summary>
public sealed class ObsPluginInfo
{
    /// <summary>
    /// 插件程序集所在的目录。
    /// </summary>
    public string PluginFolder { get; }

    internal ObsPluginInfo(string pluginFolder)
    {
        PluginFolder = pluginFolder;
    }
}
