
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OBSharp.PluginManager.Resources;

namespace OBSharp.PluginManager;

/// <summary>
/// OB# 插件管理器：在 OBS 工具菜单中提供入口，点击后打开独立的插件管理窗口。
/// </summary>
/// <remarks>
/// 由宿主通过依赖注入创建；插件自身的依赖容器负责创建其余全部对象。
/// </remarks>
public sealed partial class PluginManagerPlugin(ILogger<PluginManagerPlugin> logger, IServiceProvider serviceProvider) : IOBSharpPlugin
{
    private PluginManagerToolsMenu? _menu;
    private PluginManagerWindow? _window;

    public string Name => Resource.PluginName;

    public string? Description => Resource.PluginDescription;

    public static void Initialize(IHostApplicationBuilder builder)
    {
        builder.Services
            .AddOptions<PluginManagerOptions>()
            .Configure(options => options.MenuTitle = Resource.PluginName);

        builder.Services.AddSingleton<PluginManagerToolsMenu>();
        builder.Services.AddTransient<PluginManagerWindow>();
        builder.Services.AddTransient<PluginManagerPanel>();
    }


    public bool Load()
    {
        LogLoadStarting();
        return true;
    }

    public void PostLoad()
    {
        try
        {
            _menu = serviceProvider.GetRequiredService<PluginManagerToolsMenu>();
            _menu.ShowRequested += OnShowRequested;
            _menu.Register();
        }
        catch (Exception ex)
        {
            LogLoadFailed(ex);
        }
    }

    public void Unload()
    {
        try
        {
            if (_menu is not null)
            {
                _menu.ShowRequested -= OnShowRequested;
                _menu.Unregister();
                _menu = null;
            }

            _window?.Dispose();
            _window = null;
        }
        catch (Exception ex)
        {
            LogUnloadFailed(ex);
        }
    }

    private void OnShowRequested(object? sender, EventArgs e)
    {
        try
        {
            _window ??= serviceProvider.GetRequiredService<PluginManagerWindow>();
            _window.Show();
        }
        catch (Exception ex)
        {
            LogShowFailed(ex);
        }
    }

    [LoggerMessage(LogLevel.Debug, "PluginManager: loaded")]
    private partial void LogLoadStarting();

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to initialize")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to open the window")]
    private partial void LogShowFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to unload")]
    private partial void LogUnloadFailed(Exception exception);
}