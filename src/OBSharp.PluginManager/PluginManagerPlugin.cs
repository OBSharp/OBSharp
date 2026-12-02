using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// OB# 插件管理器：在 OBS 工具菜单中提供入口，点击后打开独立的插件管理窗口。
/// </summary>
/// <remarks>
/// 由宿主通过依赖注入创建。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "菜单项句柄由 OBS 菜单释放。")]
public sealed partial class PluginManagerPlugin(
    ObsPluginInfo info,
    OBSharpPluginManager manager,
    ILogger<PluginManagerPlugin> logger,
    ILoggerFactory loggerFactory) : ObsPlugin(info)
{
    private QAction? _menuAction;
    private EventHandler<QActionTriggeredEventArgs>? _menuHandler;
    private PluginManagerWindow? _window;

    public override string Name => Resource.PluginName;

    public override string? Description => Resource.PluginDescription;

    public override bool Load()
    {
        LogLoadStarting();
        return true;
    }

    public override void PostLoad()
    {
        try
        {
            if (_menuAction is not null)
                return;

            var handle = ObsFrontend.AddToolsMenuQaction(Resource.PluginName);
            if (handle is 0)
            {
                LogMenuRegisterFailed();
                return;
            }

            _menuHandler = OnMenuTriggered;
            _menuAction = new QAction(handle, ownsHandle: false);
            _menuAction.Triggered += _menuHandler;
            LogMenuRegistered();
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
            if (_menuAction is not null)
            {
                if (_menuHandler is not null)
                    _menuAction.Triggered -= _menuHandler;

                _menuAction.SetVisible(false);
                _menuAction = null;
                _menuHandler = null;
            }

            _window?.Hide();
            _window = null;
        }
        catch (Exception ex)
        {
            LogUnloadFailed(ex);
        }
        finally
        {
            QtCompat.ReleaseNoFlags();
        }
    }

    private void OnMenuTriggered(object? sender, QActionTriggeredEventArgs e)
    {
        try
        {
            _window ??= new PluginManagerWindow(manager, loggerFactory, typeof(PluginManagerPlugin).Assembly.Location);

            _window.Show();
        }
        catch (Exception ex)
        {
            LogShowFailed(ex);
        }
    }

    [LoggerMessage(LogLevel.Debug, "PluginManager: loaded")]
    private partial void LogLoadStarting();

    [LoggerMessage(LogLevel.Information, "PluginManager: tools menu item registered")]
    private partial void LogMenuRegistered();

    [LoggerMessage(LogLevel.Error, "PluginManager: OBS refused the tools menu item (no main window?)")]
    private partial void LogMenuRegisterFailed();

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to open the window")]
    private partial void LogShowFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to register the tools menu item")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to unload")]
    private partial void LogUnloadFailed(Exception exception);
}
