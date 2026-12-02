namespace OBSharp.Runtime;

/// <summary>
/// 插件的状态。
/// </summary>
public enum OBSharpPluginStatus
{
    /// <summary>
    /// 已登记但未启用。
    /// </summary>
    Disabled,

    /// <summary>
    /// 已启用但尚未加载。
    /// </summary>
    NotLoaded,

    /// <summary>
    /// 正在加载。
    /// </summary>
    Loading,

    /// <summary>
    /// 已加载。
    /// </summary>
    Loaded,

    /// <summary>
    /// 正在卸载。
    /// </summary>
    Unloading,

    /// <summary>
    /// 加载或卸载失败。
    /// </summary>
    Failed,

    /// <summary>
    /// 找不到插件程序集。
    /// </summary>
    Missing,
}
