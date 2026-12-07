namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器的配置项。
/// </summary>
internal sealed class PluginManagerOptions
{
    /// <summary>
    /// OBS 工具菜单项的标题。
    /// </summary>
    public required string MenuTitle { get; set; }
}