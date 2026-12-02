using System.Globalization;
using System.Text;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件状态的显示文案与列表摘要。
/// </summary>
internal static class PluginManagerStrings
{
    private static readonly CompositeFormat SummaryFormat = CompositeFormat.Parse(Resource.SummaryFormat);

    /// <summary>
    /// 插件状态的显示文案。
    /// </summary>
    public static string StateText(OBSharpPluginStatus state) => state switch
    {
        OBSharpPluginStatus.Disabled => Resource.StateDisabled,
        OBSharpPluginStatus.NotLoaded => Resource.StateNotLoaded,
        OBSharpPluginStatus.Loading => Resource.StateLoading,
        OBSharpPluginStatus.Loaded => Resource.StateLoaded,
        OBSharpPluginStatus.Unloading => Resource.StateUnloading,
        OBSharpPluginStatus.Failed => Resource.StateFailed,
        OBSharpPluginStatus.Missing => Resource.StateMissing,
        _ => state.ToString(),
    };

    /// <summary>
    /// 插件列表的摘要。
    /// </summary>
    public static string Summary(int total, int loaded, int failed, int disabled, int missing)
        => string.Format(CultureInfo.CurrentCulture, SummaryFormat, total, loaded, failed, disabled, missing);
}
