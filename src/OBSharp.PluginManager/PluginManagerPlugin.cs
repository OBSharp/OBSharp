using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// OB# 插件管理器：在 OBS 工具菜单中提供入口，点击后打开独立的插件管理窗口。
/// </summary>
/// <remarks>
/// 由宿主通过依赖注入创建；插件自身的依赖容器负责创建其余全部对象。
/// </remarks>
public sealed partial class PluginManagerPlugin(ObsPluginInfo info, IServiceProvider serviceProvider) : ObsPlugin(info)
{
    private ILogger<PluginManagerPlugin> _logger = default!;
    private IHost? _app;
    private PluginManagerToolsMenu? _menu;
    private PluginManagerWindow? _window;

    public override string Name => Resource.PluginName;

    public override string? Description => Resource.PluginDescription;

    public override bool Load()
    {
        var builder = CreateBuilder("PluginManager");

        builder.Services.AddSingleton(_ => serviceProvider.GetRequiredService<OBSharpPluginManager>());
        builder.Services.AddPluginManager(Resource.PluginName);

        _app = builder.Build();

        // 窗口在关闭时用宿主停止自身的后台服务，因此把它也注册到容器里。
        builder.Services.AddSingleton(_app);

        _logger = _app.Services.GetRequiredService<ILogger<PluginManagerPlugin>>();

        LogLoadStarting();
        return true;
    }

    public override void PostLoad()
    {
        try
        {
            if (_app is null)
                throw new InvalidOperationException("Application is not initialized.");

            // 菜单项句柄由与宿主关联的菜单对象在 Register() 时取得，因此只有宿主启动后才注册菜单项。
            _menu = _app.Services.GetRequiredService<PluginManagerToolsMenu>();
            _menu.ShowRequested += OnShowRequested;

            // 不应等待，否则会造成阻塞
            _ = _app.StartAsync().ContinueWith(_ => _menu.Register(), TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            LogLoadFailed(ex);
        }
    }

    public override void Unload()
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

            _app?.StopAsync();
            _app = null;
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
            if (_app is null)
                throw new InvalidOperationException("Application is not initialized.");

            _window ??= _app.Services.GetRequiredService<PluginManagerWindow>();
            _window.Show();
        }
        catch (Exception ex)
        {
            LogShowFailed(ex);
        }
    }

    [LoggerMessage(LogLevel.Debug, "PluginManager: loaded")]
    private partial void LogLoadStarting();

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to register the tools menu item")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to open the window")]
    private partial void LogShowFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to unload")]
    private partial void LogUnloadFailed(Exception exception);
}