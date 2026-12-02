using System.Globalization;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

namespace OBSharp.Runtime;

/// <summary>
/// OB# 模块的宿主：接收 OBS 的生命周期回调，交由 <see cref="OBSharpPluginManager"/> 处理，并同步语言。
/// </summary>
internal sealed partial class OBSharpHost(
    OBSharpPluginRegister register,
    OBSharpPluginManager pluginManager,
    ILogger<OBSharpHost> logger)
{
    /// <summary>
    /// 插件管理入口，供插件管理器启停插件使用。
    /// </summary>
    public OBSharpPluginManager PluginManager => pluginManager;

    public string Name
    {
        get
        {
            LogMethod(nameof(Name));
            return "OB#";
        }
    }

    public string Description
    {
        get
        {
            LogMethod(nameof(Description));
            return "通过 CoreCLR 运行插件";
        }
    }

    public bool Load()
    {
        LogMethod(nameof(Load));
        try
        {
            register.Load();
            LogLifecycleBegin("Load", pluginManager.Plugins.Count);
            pluginManager.LoadAll();
            LogLifecycleEnd("Load", "ok");
            return true;
        }
        catch (Exception ex)
        {
            LogLifecycleEnd("Load", "failed");
            LogError(ex);
            return false;
        }
    }

    public void PostLoad()
    {
        LogMethod(nameof(PostLoad));
        try
        {
            LogLifecycleBegin("PostLoad", pluginManager.Plugins.Count);
            pluginManager.CanLoadedAll = true;
            LogCanLoadedAllSet();
            pluginManager.InvokeAll(static i => i.PostLoad());
            LogLifecycleEnd("PostLoad", "ok");
        }
        catch (Exception ex)
        {
            LogLifecycleEnd("PostLoad", "failed");
            LogError(ex);
        }
    }

    public void Unload()
    {
        LogMethod(nameof(Unload));
        try
        {
            LogLifecycleBegin("Unload", pluginManager.Plugins.Count);
            pluginManager.UnloadAll();
            LogLifecycleEnd("Unload", "ok");
        }
        catch (Exception ex)
        {
            LogLifecycleEnd("Unload", "failed");
            LogError(ex);
        }
    }

    public void SetLocale(string? locale)
    {
        LogMethod(nameof(SetLocale));
        try
        {
            LogLocale(locale);
            if (locale is not null && CultureInfo.GetCultureInfo(locale) is { } culture)
            {
                LogCultureInfo(culture);

                CultureInfo.CurrentUICulture = culture;
                CultureInfo.CurrentCulture = culture;
                CultureInfo.DefaultThreadCurrentUICulture = culture;
                CultureInfo.DefaultThreadCurrentCulture = culture;
            }
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    public void FreeLocale()
    {
        LogMethod(nameof(FreeLocale));
        try
        {
            CultureInfo.DefaultThreadCurrentUICulture = null;
            CultureInfo.DefaultThreadCurrentCulture = null;
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    [LoggerMessage(LogLevel.Debug, "Lifecycle {Phase}: begin ({PluginCount} plugin(s))")]
    private partial void LogLifecycleBegin(string phase, int pluginCount);

    [LoggerMessage(LogLevel.Debug, "Lifecycle {Phase}: {Result}")]
    private partial void LogLifecycleEnd(string phase, string result);

    [LoggerMessage(LogLevel.Debug, "CanLoadedAll is now true; later loads will call PostLoad immediately")]
    private partial void LogCanLoadedAllSet();

    [LoggerMessage(LogLevel.Debug, "Method \"{method}\" invoked.")]
    private partial void LogMethod(string? method);

    [LoggerMessage(LogLevel.Information, "Locale: {Locale}")]
    private partial void LogLocale(string? locale);

    [LoggerMessage(LogLevel.Information, "CultureInfo: {culture}")]
    private partial void LogCultureInfo(CultureInfo culture);

    [LoggerMessage(LogLevel.Error, "Unhandled Exception in {Method}")]
    private partial void LogError(Exception ex, [CallerMemberName] string method = "");
}
